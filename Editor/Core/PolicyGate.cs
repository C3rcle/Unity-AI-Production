using System;
using System.Collections.Generic;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Unified policy gate used before dispatch. Enforces fail-closed behavior for
    /// every adapter (default JSON or host-registered custom): null/invalid
    /// adapter, LoadProfile exceptions, null results, invalid profiles, and
    /// adapters whose behavior contradicts their own valid profile are refused.
    /// </summary>
    public static class PolicyGate
    {
        public static ProfileLoadResult LoadProfile(IProjectAdapter adapter)
        {
            if (adapter == null)
                return Fail(ResponseCodes.ADAPTER_UNAVAILABLE, "No policy adapter was provided.");

            ProfileLoadResult r;
            try
            {
                r = adapter.LoadProfile();
            }
            catch (Exception e)
            {
                return Fail(ResponseCodes.ADAPTER_UNAVAILABLE,
                    "Policy adapter LoadProfile threw: " + e.GetType().Name + ": " + e.Message);
            }

            if (r == null)
                return Fail(ResponseCodes.ADAPTER_INVALID, "Policy adapter returned a null profile result.");

            if (!r.ok)
            {
                if (string.IsNullOrEmpty(r.code)) r.code = ResponseCodes.PROFILE_INVALID;
                if (string.IsNullOrEmpty(r.message)) r.message = "Policy profile is unavailable or invalid.";
                return r;
            }

            if (r.profile == null)
                return Fail(ResponseCodes.ADAPTER_INVALID,
                    "Policy adapter reported success but returned no ProjectProfile.");

            var errors = new List<ProfileValidationError>();
            ProfileValidator.Validate(r.profile, errors);
            ValidateConsistency(adapter, r.profile, errors);

            if (errors.Count > 0)
            {
                var result = new ProfileLoadResult
                {
                    ok = false,
                    code = ResponseCodes.ADAPTER_INVALID,
                    profilePath = r.profilePath ?? "",
                    errors = errors.ToArray(),
                    errorsJson = ProfileValidator.ErrorsToJson(errors)
                };
                var first = errors[0];
                result.message = "Policy adapter inconsistent with its profile at '" + first.field +
                    "': " + first.reason + " (" + first.suggestion + ")";
                return result;
            }

            return r;
        }

        private static void ValidateConsistency(IProjectAdapter adapter, ProjectProfile p,
            List<ProfileValidationError> errors)
        {
            // Protected scenes must actually be reported as protected by the adapter.
            if (p.protectedScenes != null)
            {
                foreach (string raw in p.protectedScenes)
                {
                    string path = ProfileValidator.NormalizePath(raw);
                    if (string.IsNullOrEmpty(path)) continue;
                    if (!adapter.IsProtectedScene(path))
                    {
                        errors.Add(ProfileValidator.Err("protectedScenes",
                            "Adapter does not report protected scene as protected: " + path,
                            "Adapter.IsProtectedScene must agree with ProjectProfile.protectedScenes."));
                        break;
                    }
                    if (adapter.IsTestScenePath(path) ||
                        adapter.IsAllowedDiscardScene(path) ||
                        adapter.IsAllowedBuildSettingsRemove(path))
                    {
                        errors.Add(ProfileValidator.Err("protectedScenes",
                            "Adapter allows a protected scene through test/discard/remove rules: " + path,
                            "Protected scenes must never be classified as test/discard/remove targets."));
                        break;
                    }
                }
            }

            // Prefix/root/probe values reported by the adapter must match the profile exactly.
            Compare("testScenePrefix", p.testScenePrefix, adapter.TestScenePrefix, errors);
            Compare("testAssetRoot", p.testAssetRoot, adapter.TestAssetRoot, errors);
            Compare("probeScriptPath", p.probeScriptPath, adapter.ProbeScriptPath, errors);

            // The same runtime cleanup scope guard used by the cleanup module.
            string scopeReason;
            if (!TestCleanupModule.IsCleanupScopeSafe(adapter, out scopeReason))
            {
                errors.Add(ProfileValidator.Err("cleanupScope",
                    "Adapter cleanup scope is unsafe: " + scopeReason,
                    "Align adapter.TestAssetRoot / ProbeScriptPath with a safe profile scope."));
            }
        }

        private static void Compare(string field, string profileValue, string adapterValue,
            List<ProfileValidationError> errors)
        {
            string a = ProfileValidator.NormalizePath(profileValue).TrimEnd('/');
            string b = ProfileValidator.NormalizePath(adapterValue).TrimEnd('/');
            if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(ProfileValidator.Err(field,
                    "Adapter value '" + (adapterValue ?? "") + "' does not match profile value '" +
                    (profileValue ?? "") + "'.",
                    "Adapter " + field + " must equal the ProjectProfile value."));
            }
        }

        private static ProfileLoadResult Fail(string code, string message)
        {
            var errors = new List<ProfileValidationError>
            {
                ProfileValidator.Err("policyAdapter", message,
                    "Register a valid IProjectAdapter from trusted host code before dispatching requests.")
            };
            return new ProfileLoadResult
            {
                ok = false,
                code = code,
                message = message,
                profilePath = "",
                errors = errors.ToArray(),
                errorsJson = ProfileValidator.ErrorsToJson(errors)
            };
        }
    }
}
