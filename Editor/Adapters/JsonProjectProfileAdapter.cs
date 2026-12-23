using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Reads the per-project ProjectProfile.json from the project (read-only).
    /// Default location: <ProjectRoot>/ProjectSettings/AIProduction/ProjectProfile.json.
    /// When the profile is missing or invalid all operations are refused with
    /// PROFILE_MISSING / PROFILE_INVALID rather than running with relaxed safety.
    /// </summary>
    public class JsonProjectProfileAdapter : IProjectAdapter
    {
        public const string ProfileRelativePath = "ProjectSettings/AIProduction/ProjectProfile.json";

        private readonly string _projectRoot;
        private readonly string _workspaceRoot;
        private ProfileLoadResult _cached;
        private bool _loaded;

        public JsonProjectProfileAdapter(string projectRoot = null, string workspaceRoot = null)
        {
            _projectRoot = string.IsNullOrEmpty(projectRoot)
                ? Path.GetDirectoryName(Application.dataPath)
                : projectRoot;
            _workspaceRoot = string.IsNullOrEmpty(workspaceRoot)
                ? Path.GetDirectoryName(_projectRoot)
                : workspaceRoot;
        }

        public string ProjectRoot { get { return _projectRoot; } }
        public string WorkspaceRoot { get { return _workspaceRoot; } }

        public string ProfileFullPath
        {
            get
            {
                return Path.Combine(_projectRoot,
                    ProfileRelativePath.Replace('/', Path.DirectorySeparatorChar));
            }
        }

        public ProfileLoadResult LoadProfile()
        {
            if (_loaded && _cached != null) return _cached;
            var result = new ProfileLoadResult();
            result.profilePath = ProfileFullPath;

            try
            {
                if (!File.Exists(ProfileFullPath))
                {
                    result.ok = false;
                    result.code = ResponseCodes.PROFILE_MISSING;
                    result.message = "ProjectProfile not found: " + ProfileFullPath;
                    _cached = result;
                    _loaded = true;
                    return result;
                }

                string json = File.ReadAllText(ProfileFullPath);
                ProjectProfile p = JsonUtility.FromJson<ProjectProfile>(json);
                if (p == null)
                {
                    result.ok = false;
                    result.code = ResponseCodes.PROFILE_INVALID;
                    result.message = "ProjectProfile could not be parsed: " + ProfileFullPath;
                    _cached = result;
                    _loaded = true;
                    return result;
                }

                if (string.IsNullOrEmpty(p.projectId))
                {
                    result.ok = false;
                    result.code = ResponseCodes.PROFILE_INVALID;
                    result.message = "ProjectProfile.projectId is required: " + ProfileFullPath;
                    _cached = result;
                    _loaded = true;
                    return result;
                }

                // Resolve relative directories against the project root.
                if (p.workDir == null) p.workDir = "";
                if (p.logDir == null) p.logDir = "";
                if (p.workDir.Length == 0) p.workDir = ".ai-work";
                if (p.logDir.Length == 0) p.logDir = ".ai-logs";

                p.workDir = Path.GetFullPath(Path.IsPathRooted(p.workDir)
                    ? p.workDir
                    : Path.Combine(_projectRoot, p.workDir));
                p.logDir = Path.GetFullPath(Path.IsPathRooted(p.logDir)
                    ? p.logDir
                    : Path.Combine(_projectRoot, p.logDir));

                if (string.IsNullOrEmpty(p.requestFile) || !Path.IsPathRooted(p.requestFile))
                    p.requestFile = Path.Combine(p.workDir, string.IsNullOrEmpty(p.requestFile) ? "ai_request.json" : p.requestFile);
                if (string.IsNullOrEmpty(p.responseFile) || !Path.IsPathRooted(p.responseFile))
                    p.responseFile = Path.Combine(p.workDir, string.IsNullOrEmpty(p.responseFile) ? "ai_response.json" : p.responseFile);
                if (string.IsNullOrEmpty(p.logFile) || !Path.IsPathRooted(p.logFile))
                    p.logFile = Path.Combine(p.logDir, string.IsNullOrEmpty(p.logFile) ? "operations.jsonl" : p.logFile);

                result.ok = true;
                result.code = ResponseCodes.OK;
                result.message = "OK";
                result.profile = p;
                _cached = result;
                _loaded = true;
                return result;
            }
            catch (Exception e)
            {
                result.ok = false;
                result.code = ResponseCodes.PROFILE_INVALID;
                result.message = "ProjectProfile load failed: " + e.Message;
                _cached = result;
                _loaded = true;
                return result;
            }
        }

        private ProjectProfile SafeProfile()
        {
            var r = LoadProfile();
            return r.ok ? r.profile : null;
        }

        public bool IsProtectedScene(string path)
        {
            var p = SafeProfile();
            if (p == null || p.protectedScenes == null || string.IsNullOrEmpty(path)) return false;
            foreach (string s in p.protectedScenes)
            {
                if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool MatchesPrefix(string path, string[] prefixes)
        {
            if (path == null || prefixes == null) return false;
            foreach (string prefix in prefixes)
            {
                if (!string.IsNullOrEmpty(prefix) &&
                    path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool IsAllowedDiscardScene(string path)
        {
            var p = SafeProfile();
            if (p == null) return false;
            if (path == null) return false;
            if (IsProtectedScene(path)) return false;
            return MatchesPrefix(path, p.allowedDiscardPrefixes);
        }

        public bool IsAllowedBuildSettingsRemove(string path)
        {
            var p = SafeProfile();
            if (p == null) return false;
            if (path == null) return false;
            if (IsProtectedScene(path)) return false;
            return MatchesPrefix(path, p.allowedBuildSettingsRemovePrefixes);
        }

        public bool IsTestScenePath(string path)
        {
            var p = SafeProfile();
            if (p == null || string.IsNullOrEmpty(p.testScenePrefix) || string.IsNullOrEmpty(path)) return false;
            return path.StartsWith(p.testScenePrefix, StringComparison.OrdinalIgnoreCase)
                && path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                && !IsProtectedScene(path);
        }

        public string TestScenePrefix
        {
            get { var p = SafeProfile(); return p == null ? "" : (p.testScenePrefix ?? ""); }
        }

        public string TestAssetRoot
        {
            get { var p = SafeProfile(); return p == null ? "" : (p.testAssetRoot ?? ""); }
        }

        public string ProbeScriptPath
        {
            get { var p = SafeProfile(); return p == null ? "" : (p.probeScriptPath ?? ""); }
        }

        public string[] CleanupFallbackScenes
        {
            get { var p = SafeProfile(); return p == null ? new string[0] : (p.cleanupFallbackScenes ?? new string[0]); }
        }

        public string WorkDir { get { var p = SafeProfile(); return p == null ? Path.Combine(_projectRoot, ".ai-work") : p.workDir; } }
        public string LogDir { get { var p = SafeProfile(); return p == null ? Path.Combine(_projectRoot, ".ai-logs") : p.logDir; } }
        public string RequestFile { get { var p = SafeProfile(); return p == null ? Path.Combine(WorkDir, "ai_request.json") : p.requestFile; } }
        public string ResponseFile { get { var p = SafeProfile(); return p == null ? Path.Combine(WorkDir, "ai_response.json") : p.responseFile; } }
        public string LogFile { get { var p = SafeProfile(); return p == null ? Path.Combine(LogDir, "operations.jsonl") : p.logFile; } }

        public string SessionStatePrefix
        {
            get { var p = SafeProfile(); return "AIProduction." + (p == null ? "unconfigured" : p.projectId) + "."; }
        }

        /// <summary>Helper used by modules that need a configured profile or a refusal.</summary>
        public ProjectProfile RequireProfile()
        {
            var r = LoadProfile();
            if (!r.ok)
                throw new AiOpException(r.code, r.message,
                    "{\"profilePath\":" + AiProductionCore.Q(r.profilePath ?? "") + "}");
            return r.profile;
        }
    }
}
