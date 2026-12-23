using System.IO;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Read-only view of the pre-migration workspace layout
    /// (<WorkspaceRoot>/.ai-work and <WorkspaceRoot>/.ai-logs). Used for
    /// diagnostics and parallel-verification comparison; never written to.
    /// </summary>
    public class LegacyWorkspaceAdapter
    {
        private readonly string _workspaceRoot;

        public LegacyWorkspaceAdapter(string workspaceRoot)
        {
            _workspaceRoot = workspaceRoot;
        }

        public string WorkDir { get { return Path.Combine(_workspaceRoot, ".ai-work"); } }
        public string LogDir { get { return Path.Combine(_workspaceRoot, ".ai-logs"); } }
        public string RequestFile { get { return Path.Combine(WorkDir, "ai_request.json"); } }
        public string ResponseFile { get { return Path.Combine(WorkDir, "ai_response.json"); } }
        public string LogFile { get { return Path.Combine(LogDir, "operations.jsonl"); } }

        public bool Exists { get { return Directory.Exists(WorkDir) || Directory.Exists(LogDir); } }
    }
}
