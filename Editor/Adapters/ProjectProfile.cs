using System;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Per-project configuration. Serialized to/from JSON; owned by the project,
    /// never written by the package.
    /// </summary>
    [Serializable]
    public class ProjectProfile
    {
        public int schemaVersion = 1;
        public string projectId = "";
        public string[] protectedScenes = new string[0];
        public string testScenePrefix = "";
        public string testAssetRoot = "";
        public string probeScriptPath = "";
        public string[] cleanupFallbackScenes = new string[0];
        public string[] allowedDiscardPrefixes = new string[0];
        public string[] allowedBuildSettingsRemovePrefixes = new string[0];
        public string workDir = "";
        public string logDir = "";
        public string requestFile = "";
        public string responseFile = "";
        public string logFile = "";
    }

    public class ProfileLoadResult
    {
        public bool ok;
        public string code;
        public string message;
        public ProjectProfile profile;
        public string profilePath;
        public ProfileValidationError[] errors = new ProfileValidationError[0];
        public string errorsJson;
    }

    [Serializable]
    public class ProfileValidationError
    {
        public string field;
        public string reason;
        public string suggestion;
    }
}
