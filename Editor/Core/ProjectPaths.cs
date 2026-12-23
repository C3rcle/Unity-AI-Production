using System;
using System.IO;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Static entry point helpers; resolves an adapter through PolicyRegistry so
    /// every default entry point (menu, request dispatch, self check, recovery)
    /// observes the same trusted-host registration or the default JSON adapter.
    /// </summary>
    public static class ProjectPaths
    {
        public static IProjectAdapter Default
        {
            get { return PolicyRegistry.ResolveAdapter(); }
        }
    }

    public static class PathGuard
    {
        public static string NormalizeAssetPath(IProjectAdapter adapter, string raw, string requiredExtension)
        {
            if (string.IsNullOrWhiteSpace(raw))
                throw new AiOpException(ResponseCodes.PATH_REQUIRED, "path is required");

            string p = raw.Trim().Replace('\\', '/');
            while (p.Contains("//")) p = p.Replace("//", "/");
            if (!p.StartsWith("Assets/", StringComparison.Ordinal))
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path must start with Assets/: " + p);
            if (p.Contains(".."))
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path must not contain '..': " + p);
            if (p.Contains(":"))
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path must not contain ':': " + p);
            if (p.Length <= "Assets/".Length)
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path is too short: " + p);
            if (!string.IsNullOrEmpty(requiredExtension)
                && !p.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path must end with " + requiredExtension + ": " + p);

            string root = adapter.ProjectRoot;
            string full = Path.GetFullPath(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar)));
            string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                throw new AiOpException(ResponseCodes.INVALID_PATH, "path escapes the project Assets root: " + p);

            return p;
        }

        public static string ToFullPath(IProjectAdapter adapter, string assetPath)
        {
            return Path.GetFullPath(Path.Combine(adapter.ProjectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar)));
        }

        public static bool ExistsOnDisk(IProjectAdapter adapter, string assetPath)
        {
            string full = ToFullPath(adapter, assetPath);
            return File.Exists(full) || Directory.Exists(full);
        }
    }
}
