using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Menu entry points for the package. External orchestrators trigger these
    /// menu items after writing a request file (see Documentation~/Protocol.md).
    /// </summary>
    public static class AIProductionMenu
    {
        public const string ProcessRequestPath = "AI Production/Process Request";
        public const string StatusSummaryPath = "AI Production/Status Summary";
        public const string SelfCheckPath = "AI Production/Self Check";
        public const string BaselineVerifyPath = "AI Production/Baseline/Verify Protected Assets";
        public const string BaselineUpdatePath = "AI Production/Baseline/Update Protected Assets (Confirm)";

        [MenuItem(ProcessRequestPath)]
        public static void ProcessRequest()
        {
            var adapter = ProjectPaths.Default;
            var info = PolicyRegistry.DescribeAdapter(adapter);
            if (!info.IsUsable || string.IsNullOrEmpty(adapter.RequestFile))
            {
                UnityEngine.Debug.LogWarning("[AIProduction] Process Request refused: policy adapter unavailable (" +
                    info.Describe() + ").");
                return;
            }
            if (!File.Exists(adapter.RequestFile))
            {
                WriteResponse(adapter, AiProductionCore.BuildResponse(false, "", ResponseCodes.NO_REQUEST,
                    "Request file not found: " + adapter.RequestFile, null));
                return;
            }

            string json = File.ReadAllText(adapter.RequestFile, Encoding.UTF8);
            string response = AiProductionCore.Execute(adapter, json);
            WriteResponse(adapter, response);
        }

        [MenuItem(StatusSummaryPath)]
        public static void StatusSummary()
        {
            var adapter = ProjectPaths.Default;
            var info = PolicyRegistry.DescribeAdapter(adapter);
            if (!info.IsUsable || string.IsNullOrEmpty(adapter.ResponseFile))
            {
                UnityEngine.Debug.LogWarning("[AIProduction] Status Summary refused: policy adapter unavailable (" +
                    info.Describe() + ").");
                return;
            }
            try
            {
                var prof = PolicyGate.LoadProfile(adapter);
                if (!prof.ok)
                {
                    WriteResponse(adapter, AiProductionCore.BuildResponse(false, "ai.status.summary",
                        prof.code, prof.message,
                        AiProductionCore.ProfileFailureData(prof)));
                    return;
                }
                string data = "{\"dirty\":" + SceneModule.DirtyStatus(adapter) +
                              ",\"buildSettings\":" + BuildSettingsModule.Read() +
                              ",\"compile\":" + CompileDiagnosticsModule.Status(adapter) +
                              ",\"profilePath\":" + AiProductionCore.Q(prof.profilePath ?? "") +
                              ",\"workDir\":" + AiProductionCore.Q(adapter.WorkDir) +
                              ",\"logDir\":" + AiProductionCore.Q(adapter.LogDir) +
                              ",\"policyAdapter\":" + AiProductionCore.Q(info.Describe()) + "}";
                string json = AiProductionCore.BuildResponse(true, "ai.status.summary", ResponseCodes.OK, "OK", data);
                WriteResponse(adapter, json);
            }
            catch (Exception e)
            {
                WriteResponse(adapter, AiProductionCore.BuildResponse(false, "ai.status.summary",
                    ResponseCodes.EXCEPTION, e.Message, null));
            }
        }

        /// <summary>
        /// Console-only read-only diagnostics. Never writes the response file or the
        /// operation audit log; runs even when the profile is missing or invalid.
        /// </summary>
        [MenuItem(SelfCheckPath)]
        public static void SelfCheckMenu()
        {
            try { SelfCheckModule.RunMenuDiagnostics(); }
            catch (Exception e)
            {
                Debug.LogWarning("[AIProduction] Self Check failed: " + e.Message);
            }
        }

        /// <summary>Read-only baseline verification, output to the Unity Console.</summary>
        [MenuItem(BaselineVerifyPath)]
        public static void BaselineVerifyMenu()
        {
            try
            {
                var adapter = ProjectPaths.Default;
                var info = PolicyRegistry.DescribeAdapter(adapter);
                if (!info.IsUsable)
                {
                    Debug.LogWarning("[AIProduction] Protected baseline verify refused: adapter unavailable (" + info.Describe() + ").");
                    return;
                }
                string data = ProtectedBaselineModule.Verify(adapter);
                Debug.Log("[AIProduction] Protected baseline verify: " + data);
            }
            catch (AiOpException e)
            {
                Debug.LogWarning("[AIProduction] Protected baseline verify: " + e.Code + ": " + e.Message);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AIProduction] Protected baseline verify failed: " + e.Message);
            }
        }

        /// <summary>
        /// Explicit baseline update: requires human confirmation; writes the baseline
        /// file and appends a change record. Never runs automatically.
        /// </summary>
        [MenuItem(BaselineUpdatePath)]
        public static void BaselineUpdateMenu()
        {
            var adapter = ProjectPaths.Default;
            var info = PolicyRegistry.DescribeAdapter(adapter);
            if (!info.IsUsable || string.IsNullOrEmpty(adapter.ProjectRoot))
            {
                Debug.LogWarning("[AIProduction] Baseline update refused: adapter unavailable (" + info.Describe() + ").");
                return;
            }
            var prof = PolicyGate.LoadProfile(adapter);
            if (!prof.ok)
            {
                Debug.LogWarning("[AIProduction] Baseline update refused: " + prof.code + ": " + prof.message);
                return;
            }
            string baselinePath = ProtectedBaselineModule.BaselinePathFor(adapter.ProjectRoot);
            bool confirmed = EditorUtility.DisplayDialog(
                "Update Protected Asset Baseline",
                "Write/refresh the protected-scene baseline at:\n" + baselinePath +
                "\n\nThis records current file hashes only. It does not restore or block anything.",
                "Update baseline", "Cancel");
            if (!confirmed) return;

            try
            {
                string json = ProtectedBaselineModule.CreateBaselineJson(
                    prof.profile.projectId, prof.profile.protectedScenes, adapter.ProjectRoot);
                string error;
                if (!ProtectedBaselineModule.TryWriteBaseline(adapter.ProjectRoot, json, out error))
                {
                    Debug.LogWarning("[AIProduction] Baseline update failed: " + error);
                    return;
                }
                int count = prof.profile.protectedScenes == null ? 0 : prof.profile.protectedScenes.Length;
                ProtectedBaselineModule.AppendChangeRecord(baselinePath, prof.profile.projectId, count,
                    "Manual baseline update via menu (human confirmed).");
                Debug.Log("[AIProduction] Protected baseline updated: " + baselinePath + " (" + count + " entries)");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AIProduction] Baseline update failed: " + e.Message);
            }
        }

        private static void WriteResponse(IProjectAdapter adapter, string json)
        {
            try
            {
                string responseFile = adapter == null ? null : adapter.ResponseFile;
                if (string.IsNullOrEmpty(responseFile))
                {
                    Debug.LogError("[AIProduction] Failed to write response: policy adapter has no response path.");
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(responseFile));
                string tmp = responseFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(responseFile)) File.Delete(responseFile);
                File.Move(tmp, responseFile);
            }
            catch (Exception e)
            {
                Debug.LogError("[AIProduction] Failed to write response: " + e.Message);
            }
        }
    }
}
