namespace Codewhale.AIProduction
{
    /// <summary>
    /// Project integration seam. All project-specific rules (protected scenes,
    /// test prefixes, log/work locations, fallback scenes) flow through this.
    /// </summary>
    public interface IProjectAdapter
    {
        string ProjectRoot { get; }
        string WorkspaceRoot { get; }

        ProfileLoadResult LoadProfile();

        bool IsProtectedScene(string path);
        bool IsAllowedDiscardScene(string path);
        bool IsAllowedBuildSettingsRemove(string path);
        bool IsTestScenePath(string path);
        string TestScenePrefix { get; }
        string TestAssetRoot { get; }
        string ProbeScriptPath { get; }
        string[] CleanupFallbackScenes { get; }

        string WorkDir { get; }
        string LogDir { get; }
        string RequestFile { get; }
        string ResponseFile { get; }
        string LogFile { get; }

        string SessionStatePrefix { get; }
    }
}
