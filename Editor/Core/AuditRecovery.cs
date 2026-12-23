using System;
using System.IO;
using System.Text;
using UnityEditor;

namespace Codewhale.AIProduction
{
    [Serializable]
    public class PendingOperationState
    {
        public string requestId;
        public string op;
        public string argsJson;
        public string stateBeforeJson;
        public string startedAt;
    }

    /// <summary>
    /// Domain-reload / editor-restart reconciliation for in-flight mutating
    /// operations. On load, an unresolved pending state file is closed with an
    /// INTERRUPTED END record (result UNKNOWN). Recovery never re-runs the
    /// operation, never deletes project files, and never guesses an operation
    /// result. If the profile is invalid, no log path can be determined safely
    /// and reconciliation is skipped.
    /// </summary>
    [InitializeOnLoad]
    public static class AuditRecovery
    {
        public const string PendingFileName = "pending_operation.json";

        static AuditRecovery()
        {
            try
            {
                var info = PolicyRegistry.Describe();
                if (!info.IsUsable)
                {
                    // Custom adapter registered before a domain reload has not been
                    // re-registered yet; no safe log path is known. Defer one attempt
                    // until after host InitializeOnLoad code runs; never guess paths.
                    EditorApplication.delayCall += DelayedReconcile;
                    return;
                }
                Reconcile(ProjectPaths.Default);
            }
            catch { /* Recovery must never break editor startup. */ }
        }

        private static void DelayedReconcile()
        {
            try
            {
                var info = PolicyRegistry.Describe();
                if (!info.IsUsable)
                {
                    UnityEngine.Debug.LogWarning("[AIProduction] Pending audit recovery skipped: policy adapter is unavailable (" +
                        info.Describe() + "). Re-register the adapter to allow reconciliation.");
                    return;
                }
                Reconcile(ProjectPaths.Default);
            }
            catch { }
        }

        public static string PendingPathFor(string logFile)
        {
            if (string.IsNullOrEmpty(logFile)) return "";
            string dir = Path.GetDirectoryName(logFile);
            if (string.IsNullOrEmpty(dir)) return "";
            return Path.Combine(dir, PendingFileName);
        }

        public static bool TryWritePending(string pendingPath, string requestId, string op,
            string argsJson, string stateBeforeJson, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrEmpty(pendingPath))
                {
                    error = "pending state path is empty";
                    return false;
                }
                string dir = Path.GetDirectoryName(pendingPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var state = new PendingOperationState
                {
                    requestId = requestId ?? "",
                    op = op ?? "",
                    argsJson = argsJson ?? "{}",
                    stateBeforeJson = stateBeforeJson ?? "",
                    startedAt = DateTime.Now.ToString("o")
                };
                string json = UnityEngine.JsonUtility.ToJson(state);
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                using (var fs = new FileStream(pendingPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                return true;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        public static void TryDeletePending(string pendingPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(pendingPath) && File.Exists(pendingPath))
                    File.Delete(pendingPath);
            }
            catch { }
        }

        /// <summary>
        /// Returns true when an INTERRUPTED END record was written.
        /// </summary>
        public static bool Reconcile(IProjectAdapter adapter)
        {
            if (adapter == null) return false;
            var profile = PolicyGate.LoadProfile(adapter);
            if (!profile.ok) return false;

            string logFile = adapter.LogFile;
            if (string.IsNullOrEmpty(logFile)) return false;
            string pendingPath = PendingPathFor(logFile);
            if (string.IsNullOrEmpty(pendingPath) || !File.Exists(pendingPath)) return false;

            PendingOperationState state;
            try
            {
                string json = File.ReadAllText(pendingPath, Encoding.UTF8);
                state = UnityEngine.JsonUtility.FromJson<PendingOperationState>(json);
            }
            catch
            {
                state = null;
            }

            if (state == null || string.IsNullOrEmpty(state.op))
            {
                // Corrupt or unreadable state: report honestly, do not guess what ran.
                string corruptLine = "{\"time\":" + JsonText.Q(DateTime.Now.ToString("o")) +
                    ",\"requestId\":\"\",\"op\":\"\",\"args\":{},\"ok\":false,\"code\":" +
                    JsonText.Q(ResponseCodes.INTERRUPTED) +
                    ",\"message\":" + JsonText.Q("Pending audit state was unreadable/corrupt; previous operation result UNKNOWN. Recovery did not re-run anything.") +
                    ",\"durationMs\":0,\"stateBefore\":null,\"stateAfter\":null,\"phase\":\"END\",\"auditStatus\":\"UNKNOWN\"}";
                string err;
                AuditLog.TryAppendLine(logFile, corruptLine, out err);
                TryDeletePending(pendingPath);
                return true;
            }

            if (AlreadyHasEnd(logFile, state.requestId))
            {
                TryDeletePending(pendingPath);
                return false;
            }

            string before = string.IsNullOrEmpty(state.stateBeforeJson) ? "null" : state.stateBeforeJson;
            string args = string.IsNullOrEmpty(state.argsJson) ? "{}" : state.argsJson;
            string line = "{\"time\":" + JsonText.Q(DateTime.Now.ToString("o")) +
                ",\"requestId\":" + JsonText.Q(state.requestId ?? "") +
                ",\"op\":" + JsonText.Q(state.op ?? "") +
                ",\"args\":" + args +
                ",\"ok\":false" +
                ",\"code\":" + JsonText.Q(ResponseCodes.INTERRUPTED) +
                ",\"message\":" + JsonText.Q("Operation result UNKNOWN: execution was interrupted (domain reload or editor restart). Recovery did not re-run the operation.") +
                ",\"durationMs\":0" +
                ",\"stateBefore\":" + before +
                ",\"stateAfter\":null" +
                ",\"phase\":\"END\"" +
                ",\"auditStatus\":\"UNKNOWN\"}";
            string error;
            bool appended = AuditLog.TryAppendLine(logFile, line, out error);
            if (appended) TryDeletePending(pendingPath);
            return appended;
        }

        private static bool AlreadyHasEnd(string logFile, string requestId)
        {
            try
            {
                if (!File.Exists(logFile)) return false;
                string needleId = "\"requestId\":" + JsonText.Q(requestId ?? "");
                foreach (string line in File.ReadAllLines(logFile, Encoding.UTF8))
                {
                    if (line.Contains("\"phase\":\"END\"") && line.Contains(needleId))
                        return true;
                }
            }
            catch { }
            return false;
        }
    }
}
