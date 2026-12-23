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
        public static string Cleanup(IProjectAdapter adapter, AiRequestData req)
        {
            var profile = adapter.LoadProfile();
            if (!profile.ok)
                throw new AiOpException(profile.code, profile.message,
                    "{\"profilePath\":" + AiProductionCore.Q(profile.profilePath ?? "") + "}");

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
                    if (!adapter.IsTestScenePath(assetPath)) continue;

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
            if (!string.IsNullOrEmpty(probePath))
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
