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
        private static readonly object LogLock = new object();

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
            try
            {
                string logFile = adapter.LogFile;
                if (string.IsNullOrEmpty(logFile)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(logFile));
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
                sb.Append('}');
                lock (LogLock)
                {
                    File.AppendAllText(logFile, sb.ToString() + "\n", new UTF8Encoding(false));
                }
            }
            catch
            {
                // Logging must never break the operation itself.
            }
        }

        public static string BuildResponse(bool ok, string op, string code, string message,
            string dataJson, string requestId = "")
        {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":").Append(ok ? "true" : "false");
            sb.Append(",\"op\":").Append(Q(op));
            sb.Append(",\"code\":").Append(Q(code));
            sb.Append(",\"message\":").Append(Q(message));
            if (!string.IsNullOrEmpty(requestId)) sb.Append(",\"requestId\":").Append(Q(requestId));
            sb.Append(",\"data\":").Append(string.IsNullOrEmpty(dataJson) ? "null" : dataJson);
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
            sb.Append(",\"empty\":").Append(r.empty ? "true" : "false");
            sb.Append(",\"additive\":").Append(r.additive ? "true" : "false");
            sb.Append(",\"enabled\":").Append(r.enabled ? "true" : "false");
            sb.Append(",\"color\":[").Append(r.r.ToString(inv)).Append(',')
                .Append(r.g.ToString(inv)).Append(',')
                .Append(r.b.ToString(inv)).Append(',')
                .Append(r.a.ToString(inv)).Append("]}");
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
            var profileResult = adapter.LoadProfile();
            if (!profileResult.ok)
            {
                string code = profileResult.code;
                string msg = profileResult.message;
                string data = "{\"profilePath\":" + Q(profileResult.profilePath ?? "") + "}";
                AppendLog(adapter, requestId, op, false, code, msg, 0, null, null, "{}");
                return BuildResponse(false, op, code, msg, data, requestId);
            }

            string before = SnapshotState();
            string argsSummary = ArgsSummary(req);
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
            AppendLog(adapter, requestId, op, ok, resultCode, message, sw.ElapsedMilliseconds,
                before, after, argsSummary);
            return BuildResponse(ok, op, resultCode, message, resultData, requestId);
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
                default: throw new AiOpException(ResponseCodes.UNKNOWN_OP, "Unknown operation: " + req.op);
            }
        }
    }
}
