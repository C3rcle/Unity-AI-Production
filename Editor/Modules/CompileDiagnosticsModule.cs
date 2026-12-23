using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Captures compiler errors via assemblyCompilationFinished. SessionState keys
    /// are namespaced by the project id from the active ProjectProfile.
    /// </summary>
    [InitializeOnLoad]
    public static class CompileDiagnosticsModule
    {
        private const string KeyTimeSuffix = "LastCompileTime";
        private const string KeyErrorsSuffix = "LastCompileErrors";
        private const string KeyMessagesSuffix = "LastCompileMessages";

        static CompileDiagnosticsModule()
        {
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyFinished;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyFinished;

            // On a successful compile the domain reloads, so the success event is
            // missed by this handler; clear stale errors from a previous failed compile.
            try
            {
                if (!UnityVersionAdapter.IsCompilationFailed())
                {
                    var adapter = ProjectPaths.Default;
                    string prefix = AdapterPrefix(adapter);
                    SessionState.SetInt(prefix + KeyErrorsSuffix, 0);
                    SessionState.SetString(prefix + KeyMessagesSuffix, "[]");
                }
            }
            catch
            {
                // Diagnostics must never break compilation.
            }
        }

        private static string AdapterPrefix(IProjectAdapter adapter)
        {
            try
            {
                return adapter.SessionStatePrefix;
            }
            catch
            {
                return "AIProduction.unconfigured.";
            }
        }

        private static void OnAssemblyFinished(string assemblyPath, CompilerMessage[] messages)
        {
            try
            {
                string prefix = AdapterPrefix(ProjectPaths.Default);
                int errCount = 0;
                int added = 0;
                var sb = new StringBuilder();
                sb.Append('[');
                if (messages != null)
                {
                    for (int i = 0; i < messages.Length; i++)
                    {
                        var m = messages[i];
                        if (UnityVersionAdapter.IsCompilerError(m))
                        {
                            errCount++;
                            if (added < 20)
                            {
                                if (added > 0) sb.Append(',');
                                sb.Append("{\"assembly\":").Append(AiProductionCore.Q(Path.GetFileName(assemblyPath)));
                                sb.Append(",\"file\":").Append(AiProductionCore.Q(m.file ?? ""));
                                sb.Append(",\"line\":").Append(m.line);
                                sb.Append(",\"column\":").Append(m.column);
                                sb.Append(",\"message\":").Append(AiProductionCore.Q(m.message ?? ""));
                                sb.Append('}');
                                added++;
                            }
                        }
                    }
                }
                sb.Append(']');
                SessionState.SetString(prefix + KeyTimeSuffix, DateTime.Now.ToString("o"));
                SessionState.SetInt(prefix + KeyErrorsSuffix, errCount);
                SessionState.SetString(prefix + KeyMessagesSuffix, sb.ToString());
            }
            catch
            {
                // Diagnostics must never break compilation.
            }
        }

        public static string Status(IProjectAdapter adapter)
        {
            string prefix = AdapterPrefix(adapter);
            bool compileFailed = UnityVersionAdapter.IsCompilationFailed();
            int errCount = compileFailed ? SessionState.GetInt(prefix + KeyErrorsSuffix, 0) : 0;
            string time = SessionState.GetString(prefix + KeyTimeSuffix, "");
            string msgs = compileFailed ? SessionState.GetString(prefix + KeyMessagesSuffix, "[]") : "[]";
            var sb = new StringBuilder();
            sb.Append("{\"isCompiling\":").Append(EditorApplication.isCompiling ? "true" : "false");
            sb.Append(",\"isUpdating\":").Append(EditorApplication.isUpdating ? "true" : "false");
            sb.Append(",\"scriptCompilationFailed\":").Append(compileFailed ? "true" : "false");
            sb.Append(",\"lastCompileTime\":").Append(AiProductionCore.Q(time));
            sb.Append(",\"errorCount\":").Append(errCount);
            sb.Append(",\"messages\":").Append(string.IsNullOrEmpty(msgs) ? "[]" : msgs);
            sb.Append('}');
            return sb.ToString();
        }
    }
}
