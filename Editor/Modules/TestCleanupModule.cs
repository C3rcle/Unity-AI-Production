using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Cleanup only touches artifacts permitted by the ProjectProfile:
    /// test scenes matching testScenePrefix, testAssetRoot and probeScriptPath.
    /// Any path outside those rules is left untouched.
    /// </summary>
    public static class TestCleanupModule
    {
        /// <summary>
        /// Final-target guard: a cleanup target is only eligible when it is a
        /// configured test path AND not a protected scene. Re-checked at target
        /// resolution so a protected scene can never be removed via test prefixes.
        /// </summary>
        public static bool IsCleanupTargetAllowed(IProjectAdapter adapter, string assetPath)
        {
            if (adapter == null || string.IsNullOrEmpty(assetPath)) return false;
            if (adapter.IsProtectedScene(assetPath)) return false;
            return adapter.IsTestScenePath(assetPath);
        }

        /// <summary>
        /// Runtime scope guard (defense in depth): the configured cleanup root /
        /// probe path must not be over-broad or overlap a protected scene. The
        /// profile loader also enforces this, but custom adapters or future
        /// profile versions must not be able to widen cleanup scope silently.
        /// </summary>
        public static bool IsCleanupScopeSafe(IProjectAdapter adapter, out string reason)
        {
            reason = "";
            if (adapter == null)
            {
                reason = "adapter is null";
                return false;
            }
            string root = adapter.TestAssetRoot;
            if (!string.IsNullOrEmpty(root))
            {
                string normalized = root.Trim().Replace('\\', '/').TrimEnd('/');
                if (string.Equals(normalized, "Assets", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normalized, "Assets/Scenes", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normalized, "Assets/Scripts", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normalized, "Assets/Editor", System.StringComparison.OrdinalIgnoreCase))
                {
                    reason = "testAssetRoot is too broad: " + root;
                    return false;
                }
                if (adapter.IsProtectedScene(root))
                {
                    reason = "testAssetRoot is a protected path: " + root;
                    return false;
                }
            }
            string probe = adapter.ProbeScriptPath;
            if (!string.IsNullOrEmpty(probe) && adapter.IsProtectedScene(probe))
            {
                reason = "probeScriptPath is a protected path: " + probe;
                return false;
            }
            return true;
        }

        public static string Cleanup(IProjectAdapter adapter, AiRequestData req)
        {
            var profile = PolicyGate.LoadProfile(adapter);
            if (!profile.ok)
                throw new AiOpException(profile.code, profile.message,
                    AiProductionCore.ProfileFailureData(profile));

            string scopeReason;
            if (!IsCleanupScopeSafe(adapter, out scopeReason))
                throw new AiOpException(ResponseCodes.PROFILE_INVALID,
                    "Cleanup scope refused: " + scopeReason,
                    "{\"scopeError\":" + AiProductionCore.Q(scopeReason) + "}");

            string testScenePrefix = adapter.TestScenePrefix;
            if (string.IsNullOrEmpty(testScenePrefix))
                throw new AiOpException(ResponseCodes.PROFILE_INVALID,
                    "testScenePrefix is required in ProjectProfile for cleanup.");

            var closed = new List<string>();
            var deleted = new List<string>();

            bool hasNonTestLoaded = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!adapter.IsTestScenePath(s.path)) { hasNonTestLoaded = true; break; }
            }

            if (!hasNonTestLoaded)
            {
                string fallback = null;
                foreach (string candidate in adapter.CleanupFallbackScenes)
                {
                    if (!string.IsNullOrEmpty(candidate) &&
                        File.Exists(PathGuard.ToFullPath(adapter, candidate)))
                    {
                        fallback = candidate;
                        break;
                    }
                }
                if (fallback == null)
                    throw new AiOpException(ResponseCodes.NOT_FOUND,
                        "No cleanupFallbackScenes from ProjectProfile exist on disk; refusing to leave editor without a scene.");
                EditorSceneManager.OpenScene(fallback, OpenSceneMode.Single);
            }
            else
            {
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (adapter.IsTestScenePath(s.path) && SceneManager.sceneCount > 1)
                    {
                        closed.Add(s.path);
                        EditorSceneManager.CloseScene(s, true);
                    }
                }
            }

            string prefixDir = Path.GetDirectoryName(testScenePrefix).Replace('\\', '/');
            string prefixFile = Path.GetFileName(testScenePrefix);
            string scenesDir = Path.Combine(adapter.ProjectRoot, prefixDir.Replace('/', Path.DirectorySeparatorChar));
            if (!string.IsNullOrEmpty(prefixFile) && Directory.Exists(scenesDir))
            {
                string[] files = Directory.GetFiles(scenesDir, prefixFile + "*.unity");
                foreach (string full in files)
                {
                    string assetPath = prefixDir + "/" + Path.GetFileName(full);
                    if (!IsCleanupTargetAllowed(adapter, assetPath)) continue;

                    var loaded = SceneManager.GetSceneByPath(assetPath);
                    if (loaded.IsValid() && loaded.isLoaded && SceneManager.sceneCount > 1)
                    {
                        closed.Add(assetPath);
                        EditorSceneManager.CloseScene(loaded, true);
                    }

                    if (AssetDatabase.DeleteAsset(assetPath))
                    {
                        deleted.Add(assetPath);
                    }
                    else if (File.Exists(full))
                    {
                        File.Delete(full);
                        string meta = full + ".meta";
                        if (File.Exists(meta)) File.Delete(meta);
                        deleted.Add(assetPath);
                    }
                }
            }

            bool assetsDeleted = false;
            string testAssetRoot = adapter.TestAssetRoot;
            if (!string.IsNullOrEmpty(testAssetRoot) &&
                !IsCleanupScopeSafe(adapter, out _))
            {
                // Scope was already refused above; never delete a root that could
                // overlap protected content.
                testAssetRoot = null;
            }
            if (!string.IsNullOrEmpty(testAssetRoot))
            {
                string assetRootFull = PathGuard.ToFullPath(adapter, testAssetRoot);
                if (AssetDatabase.IsValidFolder(testAssetRoot))
                {
                    assetsDeleted = AssetDatabase.DeleteAsset(testAssetRoot);
                }
                if (!assetsDeleted && Directory.Exists(assetRootFull))
                {
                    Directory.Delete(assetRootFull, true);
                    string meta = assetRootFull + ".meta";
                    if (File.Exists(meta)) File.Delete(meta);
                    assetsDeleted = true;
                }
            }

            bool probeDeleted = false;
            string probePath = adapter.ProbeScriptPath;
            if (!string.IsNullOrEmpty(probePath) && !adapter.IsProtectedScene(probePath))
            {
                string probeFull = PathGuard.ToFullPath(adapter, probePath);
                if (File.Exists(probeFull))
                {
                    File.Delete(probeFull);
                    string meta = probeFull + ".meta";
                    if (File.Exists(meta)) File.Delete(meta);
                    probeDeleted = true;
                }
            }

            AssetDatabase.Refresh();
            var sb = new StringBuilder();
            sb.Append("{\"closedTestScenes\":");
            JsonText.AppendStringArray(sb, closed);
            sb.Append(",\"deletedScenes\":");
            JsonText.AppendStringArray(sb, deleted);
            sb.Append(",\"testAssetRootDeleted\":").Append(assetsDeleted ? "true" : "false");
            sb.Append(",\"probeDeleted\":").Append(probeDeleted ? "true" : "false");
            sb.Append('}');
            return sb.ToString();
        }
    }

    public static class LogNoteModule
    {
        public static string Append(AiRequestData req)
        {
            return "{\"logged\":true,\"note\":\"" + AiProductionCore.Escape(req.text ?? "") + "\"}";
        }
    }
}
