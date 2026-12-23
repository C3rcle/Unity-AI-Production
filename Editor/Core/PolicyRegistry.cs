using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Codewhale.AIProduction
{
    public enum PolicyAdapterStatus
    {
        DefaultJson,
        CustomRegistered,
        CustomLostAfterReload,
        CustomInitFailed,
        DirectCallerProvided,
        Unavailable
    }

    public sealed class PolicyAdapterInfo
    {
        public PolicyAdapterStatus Status;
        public string AdapterType = "";
        public string Source = "";
        public string Detail = "";
        public bool IsUsable;

        public string Describe()
        {
            string s = "status=" + Status + "; type=" + (AdapterType ?? "") + "; source=" + (Source ?? "");
            if (!string.IsNullOrEmpty(Detail)) s += "; detail=" + Detail;
            return s;
        }
    }

    public sealed class PolicyRegistrationResult
    {
        public bool ok;
        public string code = ResponseCodes.OK;
        public string message = "OK";
    }

    /// <summary>
    /// Trusted host-code registration point for the policy adapter. Only compiled
    /// host code (never request JSON, assets or MCP parameters) can register or
    /// clear an adapter. The default is the project-owned JsonProjectProfileAdapter
    /// at its fixed path. Registered adapters are not persisted across a full
    /// editor restart (SessionState is cleared and the default JSON adapter is used
    /// until the host registers again). Across a domain reload SessionState survives
    /// and an unregistered custom adapter fails closed as ADAPTER_UNAVAILABLE.
    /// </summary>
    public static class PolicyRegistry
    {
        private const string KeyCustom = "AIProduction.Policy.CustomRegistered";
        private const string KeySource = "AIProduction.Policy.Source";
        private const string KeyType = "AIProduction.Policy.AdapterType";

        private static IProjectAdapter _registered;
        private static string _registeredSource;
        private static string _initFailure;
        private static int _executionDepth;

        public static PolicyRegistrationResult RegisterAdapter(Func<IProjectAdapter> factory, string source = null)
        {
            if (_executionDepth > 0)
                return Fail(ResponseCodes.ADAPTER_SWITCH_DENIED,
                    "Policy adapter cannot be changed while a request is executing.");

            if (factory == null)
                return FailRegistration(ResponseCodes.ADAPTER_INVALID,
                    "Policy adapter factory is null.", source, "");

            string resolvedSource = string.IsNullOrEmpty(source)
                ? (factory.Method.DeclaringType != null
                    ? factory.Method.DeclaringType.AssemblyQualifiedName
                    : "unknown")
                : source;

            IProjectAdapter previous = _registered;
            string previousSource = _registeredSource;

            // Record the intent in SessionState before invoking the factory so an
            // interrupted/failed initialization still fails closed after reload.
            SessionState.SetString(KeyCustom, "1");
            SessionState.SetString(KeySource, resolvedSource ?? "");

            try
            {
                IProjectAdapter created = factory();
                if (created == null)
                {
                    return FailRegistration(ResponseCodes.ADAPTER_UNAVAILABLE,
                        "Policy adapter factory returned null.", resolvedSource, "");
                }

                if (previous != null)
                {
                    Debug.LogWarning("[AIProduction] Policy adapter overridden: old=" +
                        previous.GetType().FullName + " (source=" + (previousSource ?? "") +
                        ") -> new=" + created.GetType().FullName +
                        " (source=" + resolvedSource + ")");
                }

                _registered = created;
                _registeredSource = resolvedSource;
                _initFailure = null;
                SessionState.SetString(KeyType, created.GetType().FullName ?? "");
                return new PolicyRegistrationResult { ok = true, code = ResponseCodes.OK, message = "OK" };
            }
            catch (Exception e)
            {
                return FailRegistration(ResponseCodes.ADAPTER_UNAVAILABLE,
                    "Policy adapter factory failed: " + e.GetType().Name + ": " + e.Message,
                    resolvedSource, "");
            }
        }

        private static PolicyRegistrationResult FailRegistration(string code, string message,
            string source, string typeName)
        {
            _registered = null;
            _registeredSource = source;
            _initFailure = message;
            SessionState.SetString(KeyCustom, "1");
            SessionState.SetString(KeySource, source ?? "");
            SessionState.SetString(KeyType, typeName ?? "");
            return new PolicyRegistrationResult { ok = false, code = code, message = message };
        }

        private static PolicyRegistrationResult Fail(string code, string message)
        {
            return new PolicyRegistrationResult { ok = false, code = code, message = message };
        }

        /// <summary>Clears a registered or failed custom adapter and restores default JSON.</summary>
        public static PolicyRegistrationResult ClearAdapter()
        {
            if (_executionDepth > 0)
                return Fail(ResponseCodes.ADAPTER_SWITCH_DENIED,
                    "Policy adapter cannot be changed while a request is executing.");

            _registered = null;
            _registeredSource = null;
            _initFailure = null;
            try
            {
                SessionState.EraseString(KeyCustom);
                SessionState.EraseString(KeySource);
                SessionState.EraseString(KeyType);
            }
            catch { }
            return new PolicyRegistrationResult { ok = true, code = ResponseCodes.OK, message = "OK" };
        }

        /// <summary>
        /// Resolution used by every default entry point. Never returns null.
        /// </summary>
        public static IProjectAdapter ResolveAdapter()
        {
            if (_registered != null) return _registered;
            if (!string.IsNullOrEmpty(_initFailure)) return UnavailablePolicyAdapter.Instance;
            if (SessionState.GetString(KeyCustom, "") == "1")
                return UnavailablePolicyAdapter.Instance;
            return new JsonProjectProfileAdapter();
        }

        public static PolicyAdapterInfo Describe()
        {
            if (_registered != null)
            {
                return new PolicyAdapterInfo
                {
                    Status = PolicyAdapterStatus.CustomRegistered,
                    AdapterType = _registered.GetType().FullName ?? "",
                    Source = _registeredSource ?? "",
                    Detail = "Custom adapter registered by trusted host code.",
                    IsUsable = true
                };
            }
            if (!string.IsNullOrEmpty(_initFailure))
            {
                return new PolicyAdapterInfo
                {
                    Status = PolicyAdapterStatus.CustomInitFailed,
                    AdapterType = SessionState.GetString(KeyType, ""),
                    Source = SessionState.GetString(KeySource, _registeredSource ?? ""),
                    Detail = _initFailure,
                    IsUsable = false
                };
            }
            if (SessionState.GetString(KeyCustom, "") == "1")
            {
                return new PolicyAdapterInfo
                {
                    Status = PolicyAdapterStatus.CustomLostAfterReload,
                    AdapterType = SessionState.GetString(KeyType, ""),
                    Source = SessionState.GetString(KeySource, ""),
                    Detail = "Custom adapter was registered before a domain reload and has not re-registered in this domain; fail-closed until re-registered.",
                    IsUsable = false
                };
            }
            return new PolicyAdapterInfo
            {
                Status = PolicyAdapterStatus.DefaultJson,
                AdapterType = typeof(JsonProjectProfileAdapter).FullName ?? "",
                Source = JsonProjectProfileAdapter.ProfileRelativePath,
                Detail = "Default project-owned JSON profile adapter.",
                IsUsable = true
            };
        }

        public static PolicyAdapterInfo DescribeAdapter(IProjectAdapter adapter)
        {
            if (adapter == null)
            {
                return new PolicyAdapterInfo
                {
                    Status = PolicyAdapterStatus.Unavailable,
                    Detail = "No policy adapter was provided.",
                    IsUsable = false
                };
            }
            if (ReferenceEquals(adapter, _registered)) return Describe();
            if (adapter is UnavailablePolicyAdapter)
            {
                var info = Describe();
                if (info.Status == PolicyAdapterStatus.DefaultJson)
                {
                    info.Status = PolicyAdapterStatus.Unavailable;
                    info.IsUsable = false;
                    info.Detail = "Adapter is unavailable.";
                }
                return info;
            }
            if (adapter is JsonProjectProfileAdapter)
            {
                return new PolicyAdapterInfo
                {
                    Status = PolicyAdapterStatus.DefaultJson,
                    AdapterType = adapter.GetType().FullName ?? "",
                    Source = JsonProjectProfileAdapter.ProfileRelativePath,
                    Detail = "Default JSON profile adapter instance.",
                    IsUsable = true
                };
            }
            return new PolicyAdapterInfo
            {
                Status = PolicyAdapterStatus.DirectCallerProvided,
                AdapterType = adapter.GetType().FullName ?? "",
                Source = "direct caller",
                Detail = "Adapter instance supplied directly to an execution call (not via PolicyRegistry).",
                IsUsable = true
            };
        }

        internal static void BeginExecution()
        {
            _executionDepth++;
        }

        internal static void EndExecution()
        {
            if (_executionDepth > 0) _executionDepth--;
        }

        /// <summary>Test-only: simulates a Domain Reload clearing static fields while SessionState survives.</summary>
        internal static void SimulateDomainReloadForTest()
        {
            _registered = null;
            _registeredSource = null;
            _initFailure = null;
            _executionDepth = 0;
        }

        internal static int ExecutionDepthForTest { get { return _executionDepth; } }
    }

    /// <summary>
    /// Fail-closed adapter returned when a custom adapter failed to initialize or
    /// was lost across a domain reload. It never permits an operation and never
    /// exposes default paths that could cause writes.
    /// </summary>
    public sealed class UnavailablePolicyAdapter : IProjectAdapter
    {
        public static readonly UnavailablePolicyAdapter Instance = new UnavailablePolicyAdapter();

        public string ProjectRoot { get { return ""; } }
        public string WorkspaceRoot { get { return ""; } }

        public ProfileLoadResult LoadProfile()
        {
            var info = PolicyRegistry.Describe();
            var result = new ProfileLoadResult
            {
                ok = false,
                code = ResponseCodes.ADAPTER_UNAVAILABLE,
                message = "Policy adapter is unavailable (" + info.Status + "): " + info.Detail,
                profilePath = ""
            };
            var err = new ProfileValidationError
            {
                field = "policyAdapter",
                reason = "Policy adapter is unavailable (" + info.Status + ")",
                suggestion = "Re-register a valid IProjectAdapter from trusted host code before dispatching requests."
            };
            result.errors = new[] { err };
            result.errorsJson = "[{\"field\":\"policyAdapter\",\"reason\":" + JsonText.Q(err.reason) +
                ",\"suggestion\":" + JsonText.Q(err.suggestion) + "}]";
            return result;
        }

        public bool IsProtectedScene(string path) { return true; }
        public bool IsAllowedDiscardScene(string path) { return false; }
        public bool IsAllowedBuildSettingsRemove(string path) { return false; }
        public bool IsTestScenePath(string path) { return false; }
        public string TestScenePrefix { get { return ""; } }
        public string TestAssetRoot { get { return ""; } }
        public string ProbeScriptPath { get { return ""; } }
        public string[] CleanupFallbackScenes { get { return new string[0]; } }
        public string WorkDir { get { return ""; } }
        public string LogDir { get { return ""; } }
        public string RequestFile { get { return ""; } }
        public string ResponseFile { get { return ""; } }
        public string LogFile { get { return ""; } }
        public string SessionStatePrefix { get { return "AIProduction.unavailable."; } }
    }
}
