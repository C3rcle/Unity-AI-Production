using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Codewhale.AIProduction
{
    [Serializable]
    public class ProtectedAssetBaseline
    {
        public int schemaVersion = 1;
        public string projectId = "";
        public string updatedAt = "";
        public ProtectedAssetBaselineEntry[] entries = new ProtectedAssetBaselineEntry[0];
    }

    [Serializable]
    public class ProtectedAssetBaselineEntry
    {
        public string path = "";
        public string sha256 = "";
        public long size = 0;
        public string lastWriteUtc = "";
    }

    /// <summary>
    /// Read-only verification of protectedScenes content against a project-owned
    /// baseline at ProjectSettings/AIProduction/ProtectedAssetBaseline.json.
    /// A hash proves content difference only, not who changed a file or when.
    /// Verification never modifies the baseline and never restores or blocks files.
    /// Baseline updates happen only through the explicit menu action with confirmation.
    /// </summary>
    public static class ProtectedBaselineModule
    {
        public const string BaselineRelativePath = "ProjectSettings/AIProduction/ProtectedAssetBaseline.json";
        public const string ChangeLogFileName = "ProtectedAssetBaseline.changes.jsonl";

        public static string BaselinePathFor(string projectRoot)
        {
            if (string.IsNullOrEmpty(projectRoot)) return "";
            return Path.Combine(projectRoot, BaselineRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        public static string ChangeLogPathFor(string baselinePath)
        {
            if (string.IsNullOrEmpty(baselinePath)) return "";
            return Path.Combine(Path.GetDirectoryName(baselinePath) ?? "", ChangeLogFileName);
        }

        public static string ComputeSha256(string fullPath)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Explicit, menu-driven baseline update. Returns the baseline JSON written.</summary>
        public static string CreateBaselineJson(string projectId, string[] protectedScenes, string projectRoot)
        {
            var entries = new List<ProtectedAssetBaselineEntry>();
            if (protectedScenes != null)
            {
                foreach (string assetPath in protectedScenes)
                {
                    if (string.IsNullOrEmpty(assetPath)) continue;
                    string full = PathGuard.ToFullPath(new RootAdapter(projectRoot), assetPath);
                    var entry = new ProtectedAssetBaselineEntry { path = assetPath };
                    if (File.Exists(full))
                    {
                        var fi = new FileInfo(full);
                        entry.size = fi.Length;
                        entry.lastWriteUtc = fi.LastWriteTimeUtc.ToString("o");
                        try { entry.sha256 = ComputeSha256(full); }
                        catch { entry.sha256 = ""; }
                    }
                    entries.Add(entry);
                }
            }
            var baseline = new ProtectedAssetBaseline
            {
                schemaVersion = 1,
                projectId = projectId ?? "",
                updatedAt = DateTime.UtcNow.ToString("o"),
                entries = entries.ToArray()
            };
            return JsonUtility.ToJson(baseline, true);
        }

        public static bool TryWriteBaseline(string projectRoot, string baselineJson, out string error)
        {
            error = "";
            try
            {
                string path = BaselinePathFor(projectRoot);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, baselineJson, new UTF8Encoding(false));
                return true;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        public static void AppendChangeRecord(string baselinePath, string projectId, int entryCount, string note)
        {
            try
            {
                string changeLog = ChangeLogPathFor(baselinePath);
                if (string.IsNullOrEmpty(changeLog)) return;
                string line = "{\"time\":" + JsonText.Q(DateTime.UtcNow.ToString("o")) +
                    ",\"projectId\":" + JsonText.Q(projectId ?? "") +
                    ",\"entries\":" + entryCount +
                    ",\"note\":" + JsonText.Q(note ?? "") + "}\n";
                File.AppendAllText(changeLog, line, new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>
        /// Read-only verification for the given protected scene list. Used by the
        /// dispatched operation and by tests against temp directories.
        /// </summary>
        public static string Verify(string projectRoot, string baselinePath, string[] protectedScenes)
        {
            var sb = new StringBuilder();
            bool baselineExists = !string.IsNullOrEmpty(baselinePath) && File.Exists(baselinePath);
            sb.Append("{\"baselinePath\":").Append(AiProductionCore.Q(baselinePath ?? ""));
            sb.Append(",\"baselineExists\":").Append(baselineExists ? "true" : "false");
            if (!baselineExists)
            {
                sb.Append(",\"entries\":[],\"modified\":0,\"missing\":0,\"notInBaseline\":0,\"baselineCorrupt\":false}");
                return sb.ToString();
            }

            ProtectedAssetBaseline baseline = null;
            bool corrupt = false;
            try
            {
                string json = File.ReadAllText(baselinePath, Encoding.UTF8);
                baseline = JsonUtility.FromJson<ProtectedAssetBaseline>(json);
                if (baseline == null || baseline.entries == null) corrupt = true;
            }
            catch { corrupt = true; }

            if (corrupt)
            {
                sb.Append(",\"entries\":[],\"modified\":0,\"missing\":0,\"notInBaseline\":0,\"baselineCorrupt\":true}");
                return sb.ToString();
            }

            var byPath = new Dictionary<string, ProtectedAssetBaselineEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in baseline.entries)
            {
                if (e != null && !string.IsNullOrEmpty(e.path)) byPath[e.path] = e;
            }

            int modified = 0, missing = 0, notInBaseline = 0, okCount = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            sb.Append(",\"entries\":[");
            int emitted = 0;

            Action<string, string, string, string> emit = (path, status, expected, actual) =>
            {
                if (emitted > 0) sb.Append(',');
                sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
                sb.Append(",\"status\":").Append(AiProductionCore.Q(status));
                sb.Append(",\"expectedSha256\":").Append(AiProductionCore.Q(expected ?? ""));
                sb.Append(",\"actualSha256\":").Append(AiProductionCore.Q(actual ?? ""));
                sb.Append('}');
                emitted++;
            };

            if (protectedScenes != null)
            {
                foreach (string assetPath in protectedScenes)
                {
                    if (string.IsNullOrEmpty(assetPath)) continue;
                    seen.Add(assetPath);
                    string full = Path.Combine(projectRoot,
                        assetPath.Replace('/', Path.DirectorySeparatorChar));
                    ProtectedAssetBaselineEntry expected;
                    bool inBaseline = byPath.TryGetValue(assetPath, out expected);
                    if (!File.Exists(full))
                    {
                        missing++;
                        emit(assetPath, inBaseline ? "MISSING" : "NOT_IN_BASELINE", inBaseline ? expected.sha256 : "", "");
                        if (!inBaseline) notInBaseline++;
                        continue;
                    }
                    string actual = "";
                    try { actual = ComputeSha256(full); } catch { actual = ""; }
                    if (!inBaseline)
                    {
                        notInBaseline++;
                        emit(assetPath, "NOT_IN_BASELINE", "", actual);
                    }
                    else if (!string.Equals(expected.sha256, actual, StringComparison.OrdinalIgnoreCase))
                    {
                        modified++;
                        emit(assetPath, "MODIFIED", expected.sha256, actual);
                    }
                    else
                    {
                        okCount++;
                        emit(assetPath, "OK", expected.sha256, actual);
                    }
                }
            }

            // Baseline entries that are no longer configured as protected scenes.
            foreach (var e in baseline.entries)
            {
                if (e == null || string.IsNullOrEmpty(e.path)) continue;
                if (!seen.Contains(e.path))
                    emit(e.path, "REMOVED_FROM_PROFILE", e.sha256, "");
            }

            sb.Append("]");
            sb.Append(",\"okCount\":").Append(okCount);
            sb.Append(",\"modified\":").Append(modified);
            sb.Append(",\"missing\":").Append(missing);
            sb.Append(",\"notInBaseline\":").Append(notInBaseline);
            sb.Append(",\"baselineCorrupt\":false}");
            return sb.ToString();
        }

        public static string Verify(IProjectAdapter adapter)
        {
            var profileResult = PolicyGate.LoadProfile(adapter);
            if (!profileResult.ok)
                throw new AiOpException(profileResult.code, profileResult.message,
                    AiProductionCore.ProfileFailureData(profileResult));
            string baselinePath = BaselinePathFor(adapter.ProjectRoot);
            if (string.IsNullOrEmpty(baselinePath) || !File.Exists(baselinePath))
                throw new AiOpException(ResponseCodes.BASELINE_MISSING,
                    "Protected asset baseline not found: " + baselinePath,
                    "{\"baselinePath\":" + AiProductionCore.Q(baselinePath ?? "") + "}");
            return Verify(adapter.ProjectRoot, baselinePath,
                profileResult.profile.protectedScenes ?? new string[0]);
        }

        /// <summary>Minimal adapter used only to resolve paths (no profile IO).</summary>
        private class RootAdapter : IProjectAdapter
        {
            private readonly string _root;
            public RootAdapter(string root) { _root = root; }
            public string ProjectRoot { get { return _root; } }
            public string WorkspaceRoot { get { return _root; } }
            public ProfileLoadResult LoadProfile() { return new ProfileLoadResult(); }
            public bool IsProtectedScene(string path) { return false; }
            public bool IsAllowedDiscardScene(string path) { return false; }
            public bool IsAllowedBuildSettingsRemove(string path) { return false; }
            public bool IsTestScenePath(string path) { return false; }
            public string TestScenePrefix { get { return ""; } }
            public string TestAssetRoot { get { return ""; } }
            public string ProbeScriptPath { get { return ""; } }
            public string[] CleanupFallbackScenes { get { return new string[0]; } }
            public string WorkDir { get { return ""; } }
            public string LogDir { get { return ""; } }
            public string RequestFile { get { return ""; } }
            public string ResponseFile { get { return ""; } }
            public string LogFile { get { return ""; } }
            public string SessionStatePrefix { get { return ""; } }
        }
    }
}
