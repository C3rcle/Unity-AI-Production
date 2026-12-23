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
                    return FailValidation(result, new List<ProfileValidationError> {
                        ProfileValidator.Err("$", "ProjectProfile could not be parsed", "Fix the JSON syntax and ensure the root object is valid.")
                    });
                }

                var errors = new List<ProfileValidationError>();
                ProfileValidator.Validate(p, errors);
                if (errors.Count > 0)
                    return FailValidation(result, errors);

                // Normalize validated fields (validation itself never mutates).
                p.schemaVersion = 1;
                p.protectedScenes = NormalizeArray(p.protectedScenes);
                p.cleanupFallbackScenes = NormalizeArray(p.cleanupFallbackScenes);
                p.allowedDiscardPrefixes = NormalizeArray(p.allowedDiscardPrefixes);
                p.allowedBuildSettingsRemovePrefixes = NormalizeArray(p.allowedBuildSettingsRemovePrefixes);
                p.testScenePrefix = ProfileValidator.NormalizePath(p.testScenePrefix);
                p.testAssetRoot = ProfileValidator.NormalizePath(p.testAssetRoot);
                p.probeScriptPath = ProfileValidator.NormalizePath(p.probeScriptPath);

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
                var errors = new List<ProfileValidationError> {
                    ProfileValidator.Err("$", "ProjectProfile load/parse failed: " + e.Message,
                        "Fix the JSON syntax and ensure the root object is valid.")
                };
                return FailValidation(result, errors);
            }
        }

        private static string[] NormalizeArray(string[] values)
        {
            if (values == null) return new string[0];
            var list = new List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                string p = ProfileValidator.NormalizePath(values[i]);
                if (!string.IsNullOrEmpty(p)) list.Add(p);
            }
            return list.ToArray();
        }

        private ProfileLoadResult FailValidation(ProfileLoadResult result, List<ProfileValidationError> errors)
        {
            result.ok = false;
            result.code = ResponseCodes.PROFILE_INVALID;
            result.errors = errors.ToArray();
            result.errorsJson = ProfileValidator.ErrorsToJson(errors);
            var first = errors.Count > 0 ? errors[0] : null;
            result.message = first == null
                ? "ProjectProfile invalid: " + result.profilePath
                : "ProjectProfile invalid at '" + first.field + "': " + first.reason + " (" + first.suggestion + ")";
            _cached = result;
            _loaded = true;
            return result;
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
                throw new AiOpException(r.code, r.message, AiProductionCore.ProfileFailureData(r));
            return r.profile;
        }
    }
}
