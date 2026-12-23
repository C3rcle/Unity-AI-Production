using System;
using System.Collections.Generic;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Shared, side-effect-free validation rules for a ProjectProfile. Used by the
    /// JSON profile adapter and by the policy gate that guards every adapter
    /// (including custom host-registered ones), so that a profile that would be
    /// rejected on disk can never be accepted through another adapter.
    /// </summary>
    public static class ProfileValidator
    {
        public static ProfileValidationError Err(string field, string reason, string suggestion)
        {
            return new ProfileValidationError { field = field, reason = reason, suggestion = suggestion };
        }

        public static string NormalizePath(string raw)
        {
            if (raw == null) return "";
            string p = raw.Trim().Replace('\\', '/');
            while (p.Contains("//")) p = p.Replace("//", "/");
            return p;
        }

        public static bool IsValidAssetPath(string p, string requiredExtension)
        {
            if (string.IsNullOrEmpty(p)) return false;
            if (!p.StartsWith("Assets/", StringComparison.Ordinal)) return false;
            if (p.Length <= "Assets/".Length) return false;
            if (p.Contains("..") || p.Contains(":")) return false;
            if (!string.IsNullOrEmpty(requiredExtension) &&
                !p.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public static bool IsValidPrefix(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            if (!p.StartsWith("Assets/", StringComparison.Ordinal)) return false;
            if (p.Length <= "Assets/".Length) return false;
            if (p.Contains("..") || p.Contains(":")) return false;
            return true;
        }

        public static bool IsSameOrAncestor(string candidate, string path)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(path)) return false;
            if (string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase)) return true;
            return path.StartsWith(candidate.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
        }

        public static bool PathsOverlap(string a, string b)
        {
            return IsSameOrAncestor(a, b) || IsSameOrAncestor(b, a);
        }

        public static bool IsTooBroadRoot(string root)
        {
            string normalized = NormalizePath(root).TrimEnd('/');
            return string.Equals(normalized, "Assets", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(normalized, "Assets/Scenes", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(normalized, "Assets/Scripts", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(normalized, "Assets/Editor", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Validates profile content without mutating it. Append-only: caller
        /// decides whether to refuse on any error.
        /// </summary>
        public static void Validate(ProjectProfile p, List<ProfileValidationError> errors)
        {
            if (p == null)
            {
                errors.Add(Err("$", "ProjectProfile is null.", "Provide a ProjectProfile object."));
                return;
            }
            if (p.schemaVersion != 0 && p.schemaVersion != 1)
                errors.Add(Err("schemaVersion", "Unsupported schemaVersion: " + p.schemaVersion,
                    "Use schemaVersion 1."));

            if (string.IsNullOrWhiteSpace(p.projectId))
                errors.Add(Err("projectId", "projectId is required",
                    "Set projectId to a non-empty project identifier."));

            ValidatePathList("protectedScenes", p.protectedScenes, ".unity", errors, false);
            ValidatePathList("cleanupFallbackScenes", p.cleanupFallbackScenes, ".unity", errors, false);
            ValidatePathList("allowedDiscardPrefixes", p.allowedDiscardPrefixes, null, errors, true);
            ValidatePathList("allowedBuildSettingsRemovePrefixes", p.allowedBuildSettingsRemovePrefixes, null, errors, true);

            ValidatePrefix("testScenePrefix", p.testScenePrefix, errors);
            ValidateAssetField("testAssetRoot", p.testAssetRoot, errors);
            ValidateAssetField("probeScriptPath", p.probeScriptPath, errors);

            if (!string.IsNullOrEmpty(p.probeScriptPath) &&
                !NormalizePath(p.probeScriptPath).EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Err("probeScriptPath", "probeScriptPath must end with .cs: " + p.probeScriptPath,
                    "Point probeScriptPath to a C# script under Assets/."));
            }

            ValidateCleanupScope(p, errors);
        }

        private static void ValidatePathList(string field, string[] values, string requiredExtension,
            List<ProfileValidationError> errors, bool isPrefix)
        {
            if (values == null) return;
            for (int i = 0; i < values.Length; i++)
            {
                string raw = values[i];
                string p = NormalizePath(raw);
                if (string.IsNullOrEmpty(p)) continue;
                bool ok = isPrefix ? IsValidPrefix(p) : IsValidAssetPath(p, requiredExtension);
                if (!ok)
                {
                    errors.Add(Err(field + "[" + i + "]",
                        "Invalid asset path: " + raw,
                        "Use a normalized path starting with Assets/" +
                        (string.IsNullOrEmpty(requiredExtension) ? "." : " and ending with " + requiredExtension + ".")));
                }
            }
        }

        private static void ValidatePrefix(string field, string raw, List<ProfileValidationError> errors)
        {
            string p = NormalizePath(raw);
            if (string.IsNullOrEmpty(p)) return;
            if (!IsValidPrefix(p))
            {
                errors.Add(Err(field, "Invalid prefix: " + raw,
                    "Use a normalized prefix starting with Assets/ and narrower than Assets/."));
            }
        }

        private static void ValidateAssetField(string field, string raw, List<ProfileValidationError> errors)
        {
            string p = NormalizePath(raw);
            if (string.IsNullOrEmpty(p)) return;
            if (!IsValidAssetPath(p, null))
            {
                errors.Add(Err(field, "Invalid asset path: " + raw,
                    "Use a normalized path starting with Assets/."));
            }
        }

        private static void ValidateCleanupScope(ProjectProfile p, List<ProfileValidationError> errors)
        {
            string root = NormalizePath(p.testAssetRoot).TrimEnd('/');
            if (!string.IsNullOrEmpty(root))
            {
                if (IsTooBroadRoot(root))
                {
                    errors.Add(Err("testAssetRoot", "testAssetRoot is too broad for recursive cleanup: " + p.testAssetRoot,
                        "Point testAssetRoot at a dedicated test folder under Assets/."));
                }
                if (p.protectedScenes != null)
                {
                    foreach (string raw in p.protectedScenes)
                    {
                        string protectedPath = NormalizePath(raw);
                        if (string.IsNullOrEmpty(protectedPath)) continue;
                        if (PathsOverlap(root, protectedPath))
                        {
                            errors.Add(Err("testAssetRoot", "testAssetRoot overlaps protected path: " + p.testAssetRoot,
                                "Choose a testAssetRoot that is disjoint from protectedScenes."));
                            break;
                        }
                    }
                }
            }

            string probe = NormalizePath(p.probeScriptPath);
            if (!string.IsNullOrEmpty(probe) && p.protectedScenes != null)
            {
                foreach (string raw in p.protectedScenes)
                {
                    string protectedPath = NormalizePath(raw);
                    if (string.IsNullOrEmpty(protectedPath)) continue;
                    if (PathsOverlap(probe, protectedPath))
                    {
                        errors.Add(Err("probeScriptPath", "probeScriptPath overlaps protected path: " + p.probeScriptPath,
                            "Choose a probeScriptPath that is disjoint from protectedScenes."));
                        break;
                    }
                }
            }
        }

        public static string ErrorsToJson(IList<ProfileValidationError> errors)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append('[');
            for (int i = 0; i < errors.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"field\":").Append(JsonText.Q(errors[i].field ?? ""));
                sb.Append(",\"reason\":").Append(JsonText.Q(errors[i].reason ?? ""));
                sb.Append(",\"suggestion\":").Append(JsonText.Q(errors[i].suggestion ?? ""));
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }
    }
}
