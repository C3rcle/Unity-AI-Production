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
    public static class SceneModule
    {
        public static string PathStatus(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            bool existsDb = AiProductionCore.ExistsInAssetDatabase(path);
            bool existsDisk = File.Exists(PathGuard.ToFullPath(adapter, path));
            bool isLoaded = false, isActive = false, isDirty = false;
            var scene = SceneManager.GetSceneByPath(path);
            if (scene.IsValid() && scene.isLoaded)
            {
                isLoaded = true;
                isDirty = scene.isDirty;
                isActive = scene == SceneManager.GetActiveScene();
            }
            bool inBuild = false;
            foreach (var bs in EditorBuildSettings.scenes)
            {
                if (string.Equals(bs.path, path, StringComparison.OrdinalIgnoreCase)) { inBuild = true; break; }
            }

            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"existsInAssetDatabase\":").Append(existsDb ? "true" : "false");
            sb.Append(",\"existsOnDisk\":").Append(existsDisk ? "true" : "false");
            sb.Append(",\"isLoaded\":").Append(isLoaded ? "true" : "false");
            sb.Append(",\"isActive\":").Append(isActive ? "true" : "false");
            sb.Append(",\"isDirty\":").Append(isDirty ? "true" : "false");
            sb.Append(",\"inBuildSettings\":").Append(inBuild ? "true" : "false");
            sb.Append(",\"isProtected\":").Append(adapter.IsProtectedScene(path) ? "true" : "false");
            sb.Append(",\"isTestScene\":").Append(adapter.IsTestScenePath(path) ? "true" : "false");
            sb.Append('}');
            return sb.ToString();
        }

        public static string DirtyStatus(IProjectAdapter adapter)
        {
            var sb = new StringBuilder();
            var active = SceneManager.GetActiveScene();
            sb.Append("{\"activeScene\":").Append(AiProductionCore.Q(active.IsValid() ? active.path : ""));
            sb.Append(",\"loaded\":[");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (i > 0) sb.Append(',');
                var s = SceneManager.GetSceneAt(i);
                sb.Append("{\"name\":").Append(AiProductionCore.Q(s.name));
                sb.Append(",\"path\":").Append(AiProductionCore.Q(s.path));
                sb.Append(",\"isActive\":").Append(s == active ? "true" : "false");
                sb.Append(",\"isDirty\":").Append(s.isDirty ? "true" : "false");
                sb.Append(",\"rootCount\":").Append(s.rootCount);
                sb.Append(",\"isProtected\":").Append(adapter.IsProtectedScene(s.path) ? "true" : "false");
                sb.Append(",\"isTestScene\":").Append(adapter.IsTestScenePath(s.path) ? "true" : "false");
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string DirtyScenesJson(List<Scene> dirty)
        {
            var names = new List<string>();
            foreach (var s in dirty) names.Add(s.path);
            var sb = new StringBuilder();
            JsonText.AppendStringArray(sb, names);
            return sb.ToString();
        }

        private static List<Scene> GetDirtyLoadedScenes()
        {
            var list = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.isLoaded && s.isDirty) list.Add(s);
            }
            return list;
        }

        private static void VerifyDiscarded(List<string> discarded)
        {
            foreach (string path in discarded)
            {
                var s = SceneManager.GetSceneByPath(path);
                if (s.IsValid() && s.isLoaded && s.isDirty)
                    throw new AiOpException(ResponseCodes.DISCARD_FAILED,
                        "Dirty scene was not discarded as requested: " + path,
                        "{\"path\":" + AiProductionCore.Q(path) + "}");
            }
        }

        /// <summary>
        /// abort: refuse; save: save dirty non-protected scenes; discard: allowed only
        /// for paths matched by the profile's allowedDiscardPrefixes. In additive mode
        /// dirty scenes are explicitly closed and verified; in single mode the follow-up
        /// single open/new replaces them.
        /// </summary>
        private static List<string> ApplyDirtyPolicy(IProjectAdapter adapter, string policyRaw, bool additive)
        {
            string policy = string.IsNullOrEmpty(policyRaw) ? "abort" : policyRaw.Trim().ToLowerInvariant();
            var dirty = GetDirtyLoadedScenes();
            var discarded = new List<string>();
            if (dirty.Count == 0) return discarded;

            if (policy == "abort")
            {
                throw new AiOpException(ResponseCodes.DIRTY_SCENES,
                    "Dirty scenes are open; choose an explicit dirtyPolicy (save or discard). Dirty: " + DirtyScenesJson(dirty),
                    "{\"dirtyScenes\":" + DirtyScenesJson(dirty) + "}");
            }
            if (policy == "save")
            {
                foreach (var s in dirty)
                {
                    if (adapter.IsProtectedScene(s.path))
                        throw new AiOpException(ResponseCodes.PROTECTED_DIRTY_SCENE,
                            "Refusing to save protected scene: " + s.path);
                    if (!EditorSceneManager.SaveScene(s))
                        throw new AiOpException(ResponseCodes.SAVE_FAILED, "Failed to save dirty scene: " + s.path);
                }
                return discarded;
            }
            if (policy == "discard")
            {
                foreach (var s in dirty)
                {
                    if (!adapter.IsAllowedDiscardScene(s.path))
                        throw new AiOpException(ResponseCodes.DISCARD_NOT_ALLOWED,
                            "Discard is only allowed for configured test scenes; refusing: " + s.path);
                }
                if (additive)
                {
                    if (dirty.Count >= SceneManager.sceneCount)
                        throw new AiOpException(ResponseCodes.DISCARD_FAILED,
                            "Cannot explicitly discard every loaded scene in additive mode; at least one scene must remain loaded.");
                    foreach (var s in dirty)
                    {
                        bool closed = EditorSceneManager.CloseScene(s, true);
                        if (!closed)
                            throw new AiOpException(ResponseCodes.DISCARD_FAILED,
                                "Failed to close dirty scene during discard: " + s.path,
                                "{\"path\":" + AiProductionCore.Q(s.path) + "}");
                        discarded.Add(s.path);
                    }
                }
                else
                {
                    foreach (var s in dirty) discarded.Add(s.path);
                }
                return discarded;
            }
            throw new AiOpException(ResponseCodes.INVALID_POLICY,
                "dirtyPolicy must be abort, save or discard: " + policyRaw);
        }

        public static string CreateExclusive(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            if (adapter.IsProtectedScene(path))
                throw new AiOpException(ResponseCodes.PROTECTED_PATH, "Refusing to touch protected scene path: " + path);

            bool existsDb = AiProductionCore.ExistsInAssetDatabase(path);
            bool existsDisk = File.Exists(PathGuard.ToFullPath(adapter, path));
            if (existsDb || existsDisk)
                throw new AiOpException(ResponseCodes.PATH_EXISTS,
                    "Target scene already exists; refusing to overwrite: " + path,
                    "{\"path\":" + AiProductionCore.Q(path) +
                    ",\"existsInAssetDatabase\":" + (existsDb ? "true" : "false") +
                    ",\"existsOnDisk\":" + (existsDisk ? "true" : "false") + "}");

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
                throw new AiOpException(ResponseCodes.PARENT_MISSING,
                    "Parent folder does not exist in AssetDatabase: " + parent);

            bool additive = req.additive;
            var discarded = ApplyDirtyPolicy(adapter, req.dirtyPolicy, additive);

            var scene = EditorSceneManager.NewScene(
                req.empty ? NewSceneSetup.EmptyScene : NewSceneSetup.DefaultGameObjects,
                additive ? NewSceneMode.Additive : NewSceneMode.Single);

            VerifyDiscarded(discarded);

            bool saved = EditorSceneManager.SaveScene(scene, path);
            bool fileExists = File.Exists(PathGuard.ToFullPath(adapter, path));
            if (!saved || !fileExists || scene.isDirty)
            {
                throw new AiOpException(ResponseCodes.SAVE_FAILED,
                    "Scene creation/save verification failed. saved=" + saved + " fileExists=" + fileExists + " isDirty=" + scene.isDirty,
                    "{\"path\":" + AiProductionCore.Q(path) +
                    ",\"saved\":" + (saved ? "true" : "false") +
                    ",\"fileExists\":" + (fileExists ? "true" : "false") +
                    ",\"isDirty\":" + (scene.isDirty ? "true" : "false") + "}");
            }

            string guid = AssetDatabase.AssetPathToGUID(path);
            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"saved\":true");
            sb.Append(",\"fileExists\":true");
            sb.Append(",\"isDirty\":").Append(scene.isDirty ? "true" : "false");
            sb.Append(",\"additive\":").Append(additive ? "true" : "false");
            sb.Append(",\"empty\":").Append(req.empty ? "true" : "false");
            sb.Append(",\"dirtyPolicy\":").Append(AiProductionCore.Q(string.IsNullOrEmpty(req.dirtyPolicy) ? "abort" : req.dirtyPolicy));
            sb.Append(",\"discarded\":");
            JsonText.AppendStringArray(sb, discarded);
            sb.Append(",\"guid\":").Append(AiProductionCore.Q(guid));
            sb.Append('}');
            return sb.ToString();
        }

        public static string SaveTarget(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            if (adapter.IsProtectedScene(path))
                throw new AiOpException(ResponseCodes.PROTECTED_PATH, "Refusing to save protected scene: " + path);

            var target = SceneManager.GetSceneByPath(path);
            if (!target.IsValid() || !target.isLoaded)
                throw new AiOpException(ResponseCodes.NOT_LOADED, "Scene is not loaded: " + path);

            var beforeOthers = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s == target) continue;
                beforeOthers.Add(s.path + "|" + (s.isDirty ? "1" : "0"));
            }

            bool saved = EditorSceneManager.SaveScene(target);
            if (!saved)
                throw new AiOpException(ResponseCodes.SAVE_FAILED,
                    "EditorSceneManager.SaveScene returned false for " + path);

            var afterOthers = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s == target) continue;
                afterOthers.Add(s.path + "|" + (s.isDirty ? "1" : "0"));
            }

            bool othersUnchanged = beforeOthers.Count == afterOthers.Count;
            if (othersUnchanged)
            {
                for (int i = 0; i < beforeOthers.Count; i++)
                {
                    if (beforeOthers[i] != afterOthers[i]) { othersUnchanged = false; break; }
                }
            }

            if (!othersUnchanged)
                throw new AiOpException(ResponseCodes.OTHER_SCENES_CHANGED,
                    "Saving target changed another loaded scene's dirty state.",
                    "{\"path\":" + AiProductionCore.Q(path) + ",\"otherScenesUnchanged\":false}");

            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"saved\":true");
            sb.Append(",\"isDirtyAfter\":").Append(target.isDirty ? "true" : "false");
            sb.Append(",\"otherScenesUnchanged\":true");
            sb.Append(",\"otherScenes\":");
            JsonText.AppendStringArray(sb, afterOthers);
            sb.Append('}');
            return sb.ToString();
        }

        public static string OpenWithPolicy(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            if (!AiProductionCore.ExistsInAssetDatabase(path) && !File.Exists(PathGuard.ToFullPath(adapter, path)))
                throw new AiOpException(ResponseCodes.NOT_FOUND, "Scene does not exist: " + path);

            bool additive = req.additive;
            var discarded = ApplyDirtyPolicy(adapter, req.dirtyPolicy, additive);

            var scene = EditorSceneManager.OpenScene(path, additive ? OpenSceneMode.Additive : OpenSceneMode.Single);
            VerifyDiscarded(discarded);
            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(scene.path));
            sb.Append(",\"name\":").Append(AiProductionCore.Q(scene.name));
            sb.Append(",\"mode\":").Append(AiProductionCore.Q(additive ? "additive" : "single"));
            sb.Append(",\"discarded\":");
            JsonText.AppendStringArray(sb, discarded);
            sb.Append('}');
            return sb.ToString();
        }
    }
}
