using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Codewhale.AIProduction
{
    public static class AssetModule
    {
        private static string F(float v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        public static string PathExists(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, null);
            string full = PathGuard.ToFullPath(adapter, path);
            bool diskFile = File.Exists(full);
            bool diskDir = Directory.Exists(full);
            bool isFolder = AssetDatabase.IsValidFolder(path);
            string guid = AssetDatabase.AssetPathToGUID(path);
            bool dbExists = isFolder || (!string.IsNullOrEmpty(guid) && AssetDatabase.LoadMainAssetAtPath(path) != null);

            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"existsInAssetDatabase\":").Append(dbExists ? "true" : "false");
            sb.Append(",\"existsOnDisk\":").Append((diskFile || diskDir) ? "true" : "false");
            sb.Append(",\"diskFile\":").Append(diskFile ? "true" : "false");
            sb.Append(",\"diskDirectory\":").Append(diskDir ? "true" : "false");
            sb.Append(",\"isFolder\":").Append(isFolder ? "true" : "false");
            sb.Append(",\"guid\":").Append(AiProductionCore.Q(guid ?? ""));
            sb.Append('}');
            return sb.ToString();
        }

        public static string CreateFolder(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, null);
            string full = PathGuard.ToFullPath(adapter, path);
            if (File.Exists(full))
                throw new AiOpException(ResponseCodes.PATH_IS_FILE, "A file exists at the target folder path: " + path);
            if (Directory.Exists(full) || AssetDatabase.IsValidFolder(path))
                throw new AiOpException(ResponseCodes.PATH_EXISTS, "Folder already exists: " + path,
                    "{\"path\":" + AiProductionCore.Q(path) + "}");

            Directory.CreateDirectory(full);
            AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(path))
                throw new AiOpException(ResponseCodes.VERIFY_FAILED,
                    "Folder created on disk but is not a valid AssetDatabase folder: " + path);

            string guid = AssetDatabase.AssetPathToGUID(path);
            return "{\"path\":" + AiProductionCore.Q(path) + ",\"created\":true,\"guid\":" +
                   AiProductionCore.Q(guid ?? "") + "}";
        }

        public static string CreateMaterialExclusive(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, ".mat");
            if (PathGuard.ExistsOnDisk(adapter, path) || AiProductionCore.ExistsInAssetDatabase(path))
                throw new AiOpException(ResponseCodes.PATH_EXISTS,
                    "Material path already exists; refusing to overwrite: " + path);

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
                throw new AiOpException(ResponseCodes.PARENT_MISSING, "Parent folder does not exist: " + parent);

            string shaderName = string.IsNullOrEmpty(req.shader) ? "Standard" : req.shader;
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new AiOpException(ResponseCodes.SHADER_NOT_FOUND, "Shader not found: " + shaderName);

            var mat = new Material(shader);
            mat.name = Path.GetFileNameWithoutExtension(path);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", new Color(req.r, req.g, req.b, req.a));

            AssetDatabase.CreateAsset(mat, path);
            AssetDatabase.SaveAssets();

            var loaded = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fileExists = File.Exists(PathGuard.ToFullPath(adapter, path));
            if (loaded == null || !fileExists)
                throw new AiOpException(ResponseCodes.VERIFY_FAILED,
                    "Material creation could not be verified. loaded=" + (loaded != null) + " fileExists=" + fileExists);

            string guid = AssetDatabase.AssetPathToGUID(path);
            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"created\":true");
            sb.Append(",\"shader\":").Append(AiProductionCore.Q(shaderName));
            sb.Append(",\"color\":[").Append(F(req.r)).Append(',').Append(F(req.g)).Append(',')
                .Append(F(req.b)).Append(',').Append(F(req.a)).Append(']');
            sb.Append(",\"guid\":").Append(AiProductionCore.Q(guid ?? ""));
            sb.Append('}');
            return sb.ToString();
        }

        public static string Refresh(IProjectAdapter adapter, AiRequestData req)
        {
            AssetDatabase.Refresh();
            return "{\"refreshed\":true,\"isCompiling\":" + (EditorApplication.isCompiling ? "true" : "false") + "}";
        }

        public static string GuidAndRefs(IProjectAdapter adapter, AiRequestData req)
        {
            string path = PathGuard.NormalizeAssetPath(adapter, req.path, null);
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
                throw new AiOpException(ResponseCodes.NOT_FOUND, "Asset not found in AssetDatabase: " + path);

            string[] deps = AssetDatabase.GetDependencies(path, true);
            var refs = new List<string>();
            int scanned = 0;
            int depsOut = 0;
            foreach (string p in AssetDatabase.GetAllAssetPaths())
            {
                if (!p.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                if (string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) continue;
                if (AssetDatabase.IsValidFolder(p)) continue;
                scanned++;
                if (scanned > 5000) break;

                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".cs" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".psd" || ext == ".tga")
                    continue;

                string[] d = AssetDatabase.GetDependencies(p, false);
                for (int i = 0; i < d.Length; i++)
                {
                    if (string.Equals(d[i], path, StringComparison.OrdinalIgnoreCase))
                    {
                        refs.Add(p);
                        break;
                    }
                }
                if (refs.Count >= 50) break;
            }

            var sb = new StringBuilder();
            sb.Append("{\"path\":").Append(AiProductionCore.Q(path));
            sb.Append(",\"guid\":").Append(AiProductionCore.Q(guid));
            sb.Append(",\"dependencies\":[");
            for (int i = 0; i < deps.Length && depsOut < 100; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(AiProductionCore.Q(deps[i]));
                depsOut++;
            }
            sb.Append("],\"referencedBy\":");
            JsonText.AppendStringArray(sb, refs);
            sb.Append(",\"scannedAssets\":").Append(scanned);
            sb.Append('}');
            return sb.ToString();
        }
    }
}
