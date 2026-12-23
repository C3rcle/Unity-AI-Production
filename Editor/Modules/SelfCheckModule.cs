using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Read-only self diagnostics.
    /// - ai.selfcheck: dispatched as a normal read-only operation (requires a valid
    ///   profile, covered by the normal operation audit).
    /// - Menu "AI Production / Self Check": always read-only. When the profile is
    ///   missing or invalid it outputs only to the Unity Console, does not write the
    ///   response file or the operation audit log, and never guesses log/response paths.
    /// Self Check never repairs anything and never writes except the normal response
    /// file when run as a dispatched operation.
    /// </summary>
    public static class SelfCheckModule
    {
        private static string Check(string name, bool ok, string detail)
        {
            return "{\"name\":" + AiProductionCore.Q(name) +
                   ",\"ok\":" + (ok ? "true" : "false") +
                   ",\"detail\":" + AiProductionCore.Q(detail ?? "") + "}";
        }

        public static string Run(IProjectAdapter adapter)
        {
            var profileResult = PolicyGate.LoadProfile(adapter);
            if (!profileResult.ok)
            {
                // Should not happen when dispatched (Execute refuses earlier), but keep
                // the diagnostic useful if called directly.
                return "{\"profileValid\":false,\"checks\":[" +
                       Check("profile", false, profileResult.message ?? "profile invalid") +
                       "],\"protectedScenesCount\":0,\"allChecksOk\":false}";
            }

            var profile = profileResult.profile;
            var sb = new StringBuilder();
            sb.Append("{\"profileValid\":true,\"checks\":[");

            int checkCount = 0;
            bool allChecksOk = true;
            Action<string, bool, string> add = (name, ok, detail) =>
            {
                if (checkCount > 0) sb.Append(',');
                sb.Append(Check(name, ok, detail));
                if (!ok) allChecksOk = false;
                checkCount++;
            };

            add("profile", true, "ProjectProfile loaded: " + (profileResult.profilePath ?? ""));

            var adapterInfo = PolicyRegistry.DescribeAdapter(adapter);
            add("policyAdapter", adapterInfo.IsUsable, adapterInfo.Describe());

            // Protected scene existence (read-only, disk only).
            int missingProtected = 0;
            if (profile.protectedScenes != null)
            {
                foreach (string p in profile.protectedScenes)
                {
                    if (!string.IsNullOrEmpty(p) && !File.Exists(PathGuard.ToFullPath(adapter, p)))
                        missingProtected++;
                }
            }
            add("protectedScenesExist", missingProtected == 0,
                missingProtected == 0
                    ? "All configured protected scenes exist on disk."
                    : missingProtected + " configured protected scene(s) are missing on disk.");

            // Cleanup scope (same guard the cleanup module uses at runtime).
            string scopeReason;
            bool scopeSafe = TestCleanupModule.IsCleanupScopeSafe(adapter, out scopeReason);
            add("cleanupScope", scopeSafe, scopeSafe ? "Cleanup scope is within configured safe bounds." : scopeReason);

            // Directory existence only; never probe writability by writing.
            bool workExists = Directory.Exists(profile.workDir);
            bool logExists = Directory.Exists(profile.logDir);
            add("workDirExists", workExists, workExists ? profile.workDir : "workDir does not exist yet: " + profile.workDir);
            add("logDirExists", logExists, logExists ? profile.logDir : "logDir does not exist yet: " + profile.logDir);

            // Compile state is reported, not modified.
            string compile = CompileDiagnosticsModule.Status(adapter);
            add("compileStatus", true, compile);

            sb.Append("],\"protectedScenesCount\":");
            sb.Append(profile.protectedScenes == null ? 0 : profile.protectedScenes.Length);
            sb.Append(",\"policyAdapter\":{\"status\":").Append(AiProductionCore.Q(adapterInfo.Status.ToString()));
            sb.Append(",\"type\":").Append(AiProductionCore.Q(adapterInfo.AdapterType ?? ""));
            sb.Append(",\"source\":").Append(AiProductionCore.Q(adapterInfo.Source ?? ""));
            sb.Append(",\"usable\":").Append(adapterInfo.IsUsable ? "true" : "false").Append('}');
            sb.Append(",\"allChecksOk\":");
            sb.Append(allChecksOk ? "true" : "false");
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Console-only diagnostics used by the menu entry. Never writes the response
        /// file or the operation audit log. When the profile is missing or invalid it
        /// prints field-level reasons and suggestions, and does not touch any path.
        /// </summary>
        public static void RunMenuDiagnostics()
        {
            var adapter = ProjectPaths.Default;
            var info = PolicyRegistry.DescribeAdapter(adapter);
            Debug.LogWarning("[AIProduction] Self Check policy adapter: " + info.Describe());
            if (!info.IsUsable)
            {
                return;
            }
            var profileResult = PolicyGate.LoadProfile(adapter);
            if (!profileResult.ok)
            {
                var sb = new StringBuilder();
                sb.Append("[AIProduction] Self Check: profile is not usable (")
                  .Append(profileResult.code).Append("): ").Append(profileResult.message);
                if (profileResult.errors != null)
                {
                    foreach (var e in profileResult.errors)
                    {
                        string line = "\n  - " + e.field + ": " + e.reason + " -> " + e.suggestion;
                        sb.Append(line);
                        Debug.LogWarning("[AIProduction] Self Check" + line);
                    }
                }
                Debug.LogWarning(sb.ToString());
                return;
            }
            string json = Run(adapter);
            Debug.Log("[AIProduction] Self Check: " + json);
        }
    }
}
