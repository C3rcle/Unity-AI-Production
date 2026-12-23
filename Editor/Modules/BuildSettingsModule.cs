using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Codewhale.AIProduction
{
    public static class BuildSettingsModule
    {
        private static string EntriesJson(EditorBuildSettingsScene[] arr)
        {
            var sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < arr.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"path\":").Append(AiProductionCore.Q(arr[i].path));
                sb.Append(",\"enabled\":").Append(arr[i].enabled ? "true" : "false");
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string Snapshot(EditorBuildSettingsScene[] arr)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < arr.Length; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(arr[i].path).Append('|').Append(arr[i].enabled ? '1' : '0');
            }
            return sb.ToString();
        }

        public static string Read()
        {
            var arr = EditorBuildSettings.scenes;
            return "{\"count\":" + arr.Length + ",\"entries\":" + EntriesJson(arr) + "}";
        }

        public static string Append(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            if (adapter.IsProtectedScene(path))
                throw new AiOpException(ResponseCodes.PROTECTED_PATH,
                    "Refusing to append protected scene to Build Settings: " + path,
                    "{\"path\":" + AiProductionCore.Q(path) + "}");
            if (!File.Exists(PathGuard.ToFullPath(adapter, path)) &&
                AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                throw new AiOpException(ResponseCodes.NOT_FOUND, "Scene asset does not exist: " + path);

            var original = EditorBuildSettings.scenes;
            foreach (var e in original)
            {
                if (string.Equals(e.path, path, StringComparison.OrdinalIgnoreCase))
                {
                    return "{\"alreadyPresent\":true,\"path\":" + AiProductionCore.Q(path) +
                           ",\"count\":" + original.Length + ",\"entries\":" + EntriesJson(original) + "}";
                }
            }

            string originalSnapshot = Snapshot(original);
            var updated = new EditorBuildSettingsScene[original.Length + 1];
            Array.Copy(original, updated, original.Length);
            updated[original.Length] = new EditorBuildSettingsScene(path, req.enabled);
            EditorBuildSettings.scenes = updated;
            AssetDatabase.SaveAssets();

            var after = EditorBuildSettings.scenes;
            bool ok = after.Length == original.Length + 1;
            if (ok)
            {
                for (int i = 0; i < original.Length; i++)
                {
                    if (after[i].path != original[i].path || after[i].enabled != original[i].enabled)
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok && !string.Equals(after[after.Length - 1].path, path, StringComparison.OrdinalIgnoreCase))
                    ok = false;
            }

            if (!ok)
            {
                EditorBuildSettings.scenes = original;
                AssetDatabase.SaveAssets();
                throw new AiOpException(ResponseCodes.VERIFY_FAILED,
                    "Build Settings append verification failed; original list restored.",
                    "{\"original\":" + EntriesJson(original) + ",\"observed\":" + EntriesJson(after) + "}");
            }

            var sb = new StringBuilder();
            sb.Append("{\"added\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"enabled\":").Append(req.enabled ? "true" : "false");
            sb.Append(",\"originalCount\":").Append(original.Length);
            sb.Append(",\"newCount\":").Append(after.Length);
            sb.Append(",\"originalPreserved\":true");
            sb.Append(",\"originalSnapshot\":").Append(AiProductionCore.Q(originalSnapshot));
            sb.Append(",\"entries\":").Append(EntriesJson(after));
            sb.Append('}');
            return sb.ToString();
        }

        public static string RemoveTestPath(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".unity");
            if (!adapter.IsAllowedBuildSettingsRemove(path))
                throw new AiOpException(ResponseCodes.REMOVE_NOT_ALLOWED,
                    "Only configured test scenes may be removed from Build Settings: " + path);

            var original = EditorBuildSettings.scenes;
            bool found = false;
            foreach (var e in original)
            {
                if (string.Equals(e.path, path, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            }
            if (!found)
            {
                return "{\"removed\":false,\"notPresent\":true,\"count\":" + original.Length +
                       ",\"entries\":" + EntriesJson(original) + "}";
            }

            var kept = new List<EditorBuildSettingsScene>();
            foreach (var e in original)
            {
                if (string.Equals(e.path, path, StringComparison.OrdinalIgnoreCase)) continue;
                kept.Add(e);
            }

            EditorBuildSettings.scenes = kept.ToArray();
            AssetDatabase.SaveAssets();
            var after = EditorBuildSettings.scenes;

            bool ok = after.Length == kept.Count;
            if (ok)
            {
                for (int i = 0; i < kept.Count; i++)
                {
                    if (after[i].path != kept[i].path || after[i].enabled != kept[i].enabled)
                    {
                        ok = false;
                        break;
                    }
                }
            }

            if (!ok)
            {
                EditorBuildSettings.scenes = original;
                AssetDatabase.SaveAssets();
                throw new AiOpException(ResponseCodes.VERIFY_FAILED,
                    "Build Settings removal verification failed; original list restored.",
                    "{\"original\":" + EntriesJson(original) + ",\"observed\":" + EntriesJson(after) + "}");
            }

            var sb = new StringBuilder();
            sb.Append("{\"removed\":true,\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"originalCount\":").Append(original.Length);
            sb.Append(",\"newCount\":").Append(after.Length);
            sb.Append(",\"entries\":").Append(EntriesJson(after));
            sb.Append('}');
            return sb.ToString();
        }
    }
}
