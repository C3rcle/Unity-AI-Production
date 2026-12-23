using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Request/response execution core: snapshot, dispatch, logging and
    /// response building. Project-specific rules come from the adapter.
    /// </summary>
    public static class AiProductionCore
    {
        public static string Q(string s) { return JsonText.Q(s); }
        public static string Escape(string s) { return JsonText.Escape(s); }

        public static bool ExistsInAssetDatabase(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return true;
            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            return !string.IsNullOrEmpty(guid) && AssetDatabase.LoadMainAssetAtPath(assetPath) != null;
        }

        public static string SnapshotState()
        {
            var sb = new StringBuilder();
            var active = SceneManager.GetActiveScene();
            sb.Append("{\"active\":").Append(Q(active.IsValid() ? active.path : ""));
            sb.Append(",\"loaded\":[");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (i > 0) sb.Append(',');
                var s = SceneManager.GetSceneAt(i);
                sb.Append("{\"path\":").Append(Q(s.path));
                sb.Append(",\"dirty\":").Append(s.isDirty ? "true" : "false");
                sb.Append('}');
            }
            sb.Append("],\"buildSettings\":[");
            var bs = EditorBuildSettings.scenes;
            for (int i = 0; i < bs.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"path\":").Append(Q(bs[i].path));
                sb.Append(",\"enabled\":").Append(bs[i].enabled ? "true" : "false");
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static void AppendLog(IProjectAdapter adapter, string requestId, string op, bool ok,
            string code, string message, long durationMs, string before, string after, string argsSummary)
        {
            string err;
            TryAppendLog(adapter, requestId, op, ok, code, message, durationMs, before, after,
                argsSummary, null, null, out err);
        }

        private static string BuildLogLine(string requestId, string op, string argsSummary, bool ok,
            string code, string message, long durationMs, string before, string after,
            string phase, string auditStatus)
        {
            var sb = new StringBuilder();
            sb.Append("{\"time\":").Append(Q(DateTime.Now.ToString("o")));
            sb.Append(",\"requestId\":").Append(Q(requestId ?? ""));
            sb.Append(",\"op\":").Append(Q(op ?? ""));
            sb.Append(",\"args\":").Append(string.IsNullOrEmpty(argsSummary) ? "{}" : argsSummary);
            sb.Append(",\"ok\":").Append(ok ? "true" : "false");
            sb.Append(",\"code\":").Append(Q(code ?? ""));
            sb.Append(",\"message\":").Append(Q(message ?? ""));
            sb.Append(",\"durationMs\":").Append(durationMs);
            sb.Append(",\"stateBefore\":").Append(string.IsNullOrEmpty(before) ? "null" : before);
            sb.Append(",\"stateAfter\":").Append(string.IsNullOrEmpty(after) ? "null" : after);
            if (!string.IsNullOrEmpty(phase)) sb.Append(",\"phase\":").Append(Q(phase));
            if (!string.IsNullOrEmpty(auditStatus)) sb.Append(",\"auditStatus\":").Append(Q(auditStatus));
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Durable, flushed append. Returns false and sets error when the audit
        /// record could not be persisted; never throws.
        /// </summary>
        public static bool TryAppendLog(IProjectAdapter adapter, string requestId, string op, bool ok,
            string code, string message, long durationMs, string before, string after,
            string argsSummary, string phase, string auditStatus, out string error)
        {
            error = "";
            try
            {
                string logFile = adapter == null ? null : adapter.LogFile;
                if (string.IsNullOrEmpty(logFile))
                {
                    error = "audit log path is not configured";
                    return false;
                }
                string line = BuildLogLine(requestId, op, argsSummary, ok, code, message,
                    durationMs, before, after, phase, auditStatus);
                return AuditLog.TryAppendLine(logFile, line, out error);
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        public static string BuildResponse(bool ok, string op, string code, string message,
            string dataJson, string requestId = "")
        {
            return BuildResponse(ok, op, code, message, dataJson, requestId, null);
        }

        public static string BuildResponse(bool ok, string op, string code, string message,
            string dataJson, string requestId, string auditWarning)
        {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":").Append(ok ? "true" : "false");
            sb.Append(",\"op\":").Append(Q(op));
            sb.Append(",\"code\":").Append(Q(code));
            sb.Append(",\"message\":").Append(Q(message));
            if (!string.IsNullOrEmpty(requestId)) sb.Append(",\"requestId\":").Append(Q(requestId));
            sb.Append(",\"data\":").Append(string.IsNullOrEmpty(dataJson) ? "null" : dataJson);
            if (!string.IsNullOrEmpty(auditWarning))
                sb.Append(",\"auditWarning\":").Append(Q(auditWarning));
            sb.Append('}');
            return sb.ToString();
        }

        private static string ArgsSummary(AiRequestData r)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(Q(r.path ?? ""));
            if (!string.IsNullOrEmpty(r.targetPath)) sb.Append(",\"targetPath\":").Append(Q(r.targetPath));
            if (!string.IsNullOrEmpty(r.dirtyPolicy)) sb.Append(",\"dirtyPolicy\":").Append(Q(r.dirtyPolicy));
            if (!string.IsNullOrEmpty(r.shader)) sb.Append(",\"shader\":").Append(Q(r.shader));
            if (r.text != null) sb.Append(",\"text\":").Append(Q(r.text));
            sb.Append(",\"empty\":").Append(r.empty ? "true" : "false");
            sb.Append(",\"additive\":").Append(r.additive ? "true" : "false");
            sb.Append(",\"enabled\":").Append(r.enabled ? "true" : "false");
            sb.Append(",\"color\":[").Append(r.r.ToString(inv)).Append(',')
                .Append(r.g.ToString(inv)).Append(',')
                .Append(r.b.ToString(inv)).Append(',')
                .Append(r.a.ToString(inv)).Append("]}");
            return sb.ToString();
        }

        public static string ProfileFailureData(ProfileLoadResult profileResult)
        {
            var sb = new StringBuilder();
            sb.Append("{\"profilePath\":").Append(Q(profileResult == null ? "" : (profileResult.profilePath ?? "")));
            if (profileResult != null && !string.IsNullOrEmpty(profileResult.errorsJson))
                sb.Append(",\"errors\":").Append(profileResult.errorsJson);
            sb.Append('}');
            return sb.ToString();
        }

        public static string Execute(IProjectAdapter adapter, string requestJson)
        {
            AiRequestData req;
            try
            {
                req = Json.ParseRequest(requestJson);
            }
            catch (Exception e)
            {
                return BuildResponse(false, "", ResponseCodes.BAD_REQUEST,
                    "Request JSON parse error: " + e.Message, null);
            }
            if (req == null)
                return BuildResponse(false, "", ResponseCodes.BAD_REQUEST, "Request is null", null);

            string op = req.op ?? "";
            string requestId = req.requestId ?? "";

            // Operations that are allowed to run without a project profile:
            // none — every op requires a valid profile (fail-closed safety).
            PolicyRegistry.BeginExecution();
            try
            {
                return ExecuteGuarded(adapter, req, requestId, op);
            }
            finally
            {
                PolicyRegistry.EndExecution();
            }
        }

        private static string ExecuteGuarded(IProjectAdapter adapter, AiRequestData req,
            string requestId, string op)
        {
            var profileResult = PolicyGate.LoadProfile(adapter);
            if (!profileResult.ok)
            {
                string code = profileResult.code;
                string msg = profileResult.message;
                string data = ProfileFailureData(profileResult);
                if (adapter != null)
                    TryAppendLog(adapter, requestId, op, false, code, msg, 0, null, null, "{}", null, null, out _);
                return BuildResponse(false, op, code, msg, data, requestId);
            }

            string before = SnapshotState();
            string argsSummary = ArgsSummary(req);
            bool mutating = AuditPolicy.IsMutating(op);
            string pendingPath = "";
            string auditWarning = null;

            if (mutating)
            {
                // Fail-closed: a mutating operation must not start until its BEGIN
                // record is durably persisted.
                string auditError;
                bool beginOk = TryAppendLog(adapter, requestId, op, false, ResponseCodes.IN_PROGRESS,
                    "Operation started; result follows in the END record.", 0, before, null,
                    argsSummary, "BEGIN", null, out auditError);
                if (!beginOk)
                {
                    string msg = "Audit BEGIN record could not be persisted; mutating operation refused: " + auditError;
                    return BuildResponse(false, op, ResponseCodes.AUDIT_UNAVAILABLE, msg,
                        "{\"audit\":\"BEGIN_FAILED\"}", requestId);
                }

                if (AuditPolicy.IsReloadProne(op))
                {
                    string pendingErr;
                    pendingPath = AuditRecovery.PendingPathFor(adapter.LogFile);
                    if (!AuditRecovery.TryWritePending(pendingPath, requestId, op, argsSummary,
                            before, out pendingErr))
                    {
                        auditWarning = "Pending-state persistence failed; an interrupted result may not be reconcilable: " + pendingErr;
                        pendingPath = "";
                    }
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool ok = false;
            string resultCode = ResponseCodes.OK;
            string message = "";
            string resultData = null;
            try
            {
                resultData = Dispatch(adapter, req);
                ok = true;
                message = "OK";
            }
            catch (AiOpException e)
            {
                ok = false;
                resultCode = e.Code;
                message = e.Message;
                resultData = e.DataJson;
            }
            catch (Exception e)
            {
                ok = false;
                resultCode = ResponseCodes.EXCEPTION;
                message = e.GetType().Name + ": " + e.Message;
            }
            sw.Stop();
            string after = SnapshotState();

            string endError;
            bool endOk = TryAppendLog(adapter, requestId, op, ok, resultCode, message,
                sw.ElapsedMilliseconds, before, after, argsSummary, mutating ? "END" : null, null,
                out endError);
            if (!endOk)
            {
                string warn = mutating
                    ? "Operation executed; audit END record could not be persisted (" + endError +
                      "). Do not blindly retry the request; inspect the operation result."
                    : "Read-only operation executed; audit record could not be persisted: " + endError;
                auditWarning = string.IsNullOrEmpty(auditWarning) ? warn : auditWarning + " | " + warn;
                if (!string.IsNullOrEmpty(pendingPath))
                {
                    // Keep the pending state so a later start can reconcile as INTERRUPTED.
                }
            }
            else if (!string.IsNullOrEmpty(pendingPath))
            {
                AuditRecovery.TryDeletePending(pendingPath);
            }

            return BuildResponse(ok, op, resultCode, message, resultData, requestId, auditWarning);
        }

        private static string Dispatch(IProjectAdapter adapter, AiRequestData req)
        {
            switch (req.op)
            {
                case "ai.scene.pathStatus": return SceneModule.PathStatus(adapter, req);
                case "ai.scene.dirtyStatus": return SceneModule.DirtyStatus(adapter);
                case "ai.scene.createExclusive": return SceneModule.CreateExclusive(adapter, req);
                case "ai.scene.saveTarget": return SceneModule.SaveTarget(adapter, req);
                case "ai.scene.openWithPolicy": return SceneModule.OpenWithPolicy(adapter, req);
                case "ai.asset.pathExists": return AssetModule.PathExists(adapter, req);
                case "ai.asset.createFolder": return AssetModule.CreateFolder(adapter, req);
                case "ai.asset.createMaterialExclusive": return AssetModule.CreateMaterialExclusive(adapter, req);
                case "ai.asset.refresh": return AssetModule.Refresh(adapter, req);
                case "ai.asset.guidAndRefs": return AssetModule.GuidAndRefs(adapter, req);
                case "ai.buildsettings.read": return BuildSettingsModule.Read();
                case "ai.buildsettings.append": return BuildSettingsModule.Append(adapter, req);
                case "ai.buildsettings.removeTestPath": return BuildSettingsModule.RemoveTestPath(adapter, req);
                case "ai.compile.status": return CompileDiagnosticsModule.Status(adapter);
                case "ai.test.cleanup": return TestCleanupModule.Cleanup(adapter, req);
                case "ai.log.append": return LogNoteModule.Append(req);
                case "ai.selfcheck": return SelfCheckModule.Run(adapter);
                case "ai.protectedBaseline.verify": return ProtectedBaselineModule.Verify(adapter);
                default: throw new AiOpException(ResponseCodes.UNKNOWN_OP, "Unknown operation: " + req.op);
            }
        }
    }
}
