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

        [MenuItem(ProcessRequestPath)]
        public static void ProcessRequest()
        {
            var adapter = ProjectPaths.Default;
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
            try
            {
                var prof = adapter.LoadProfile();
                if (!prof.ok)
                {
                    WriteResponse(adapter, AiProductionCore.BuildResponse(false, "ai.status.summary",
                        prof.code, prof.message,
                        "{\"profilePath\":" + AiProductionCore.Q(prof.profilePath ?? "") + "}"));
                    return;
                }
                string data = "{\"dirty\":" + SceneModule.DirtyStatus(adapter) +
                              ",\"buildSettings\":" + BuildSettingsModule.Read() +
                              ",\"compile\":" + CompileDiagnosticsModule.Status(adapter) +
                              ",\"profilePath\":" + AiProductionCore.Q(prof.profilePath ?? "") +
                              ",\"workDir\":" + AiProductionCore.Q(adapter.WorkDir) +
                              ",\"logDir\":" + AiProductionCore.Q(adapter.LogDir) + "}";
                string json = AiProductionCore.BuildResponse(true, "ai.status.summary", ResponseCodes.OK, "OK", data);
                WriteResponse(adapter, json);
            }
            catch (Exception e)
            {
                WriteResponse(adapter, AiProductionCore.BuildResponse(false, "ai.status.summary",
                    ResponseCodes.EXCEPTION, e.Message, null));
            }
        }

        private static void WriteResponse(IProjectAdapter adapter, string json)
        {
            try
            {
                string responseFile = adapter.ResponseFile;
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
