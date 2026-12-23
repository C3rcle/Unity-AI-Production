using System;
using System.Collections.Generic;
using System.Text;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Operation classification for the audit policy: mutating operations require a
    /// durably persisted BEGIN record before execution (fail-closed); read-only
    /// operations are best-effort and report an explicit audit warning on failure.
    /// </summary>
    public static class AuditPolicy
    {
        private static readonly HashSet<string> MutatingOps = new HashSet<string>(StringComparer.Ordinal)
        {
            "ai.scene.createExclusive",
            "ai.scene.saveTarget",
            "ai.scene.openWithPolicy",
            "ai.asset.createFolder",
            "ai.asset.createMaterialExclusive",
            "ai.asset.refresh",
            "ai.buildsettings.append",
            "ai.buildsettings.removeTestPath",
            "ai.test.cleanup"
        };

        private static readonly HashSet<string> ReloadProneOps = new HashSet<string>(StringComparer.Ordinal)
        {
            "ai.asset.refresh",
            "ai.test.cleanup"
        };

        public static bool IsMutating(string op)
        {
            return !string.IsNullOrEmpty(op) && MutatingOps.Contains(op);
        }

        public static bool IsReloadProne(string op)
        {
            return !string.IsNullOrEmpty(op) && ReloadProneOps.Contains(op);
        }

        public static IEnumerable<string> MutatingOperations { get { return MutatingOps; } }
    }

    /// <summary>
    /// Durable (flushed) append for the operation audit log. Failure is reported to
    /// the caller so the execution core can decide fail-closed vs. auditWarning.
    /// </summary>
    public static class AuditLog
    {
        private static readonly object LockObject = new object();

        /// <summary>Test seam: when set, replaces the real file append. Null in production.</summary>
        public static Func<string, string, bool> AppendLineForTest;

        public static bool TryAppendLine(string logFile, string line, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrEmpty(logFile))
                {
                    error = "log path is empty";
                    return false;
                }
                var hook = AppendLineForTest;
                if (hook != null)
                {
                    bool ok = hook(logFile, line);
                    if (!ok) error = "audit append failed (test override)";
                    return ok;
                }
                string dir = System.IO.Path.GetDirectoryName(logFile);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                byte[] bytes = new UTF8Encoding(false).GetBytes(line + "\n");
                lock (LockObject)
                {
                    using (var fs = new System.IO.FileStream(logFile, System.IO.FileMode.Append,
                               System.IO.FileAccess.Write, System.IO.FileShare.Read))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }
    }
}
