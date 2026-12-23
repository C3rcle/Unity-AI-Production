using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 2 regression tests: mutating classification, two-phase BEGIN/END
    /// audit, fail-closed BEGIN failure, END failure auditWarning, and recovery
    /// reconciliation for interrupted operations. These tests exercise the audit
    /// seam and state-machine logic; they are not a real Unity domain-reload test.
    /// </summary>
    public class AuditPolicyTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionAuditTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            AuditLog.AppendLineForTest = null;
        }

        [TearDown]
        public void TearDown()
        {
            AuditLog.AppendLineForTest = null;
            try { Directory.Delete(_root, true); } catch { }
        }

        private JsonProjectProfileAdapter WriteProfile(string extra = "")
        {
            string dir = Path.Combine(_root, "ProjectSettings", "AIProduction");
            Directory.CreateDirectory(dir);
            string json = "{\"projectId\":\"p\"" + extra + "}";
            File.WriteAllText(Path.Combine(dir, "ProjectProfile.json"), json, new UTF8Encoding(false));
            return new JsonProjectProfileAdapter(_root, _root);
        }

        [Test]
        public void MutatingOperations_AreClassified()
        {
            Assert.IsTrue(AuditPolicy.IsMutating("ai.scene.createExclusive"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.scene.saveTarget"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.scene.openWithPolicy"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.asset.createFolder"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.asset.createMaterialExclusive"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.asset.refresh"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.buildsettings.append"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.buildsettings.removeTestPath"));
            Assert.IsTrue(AuditPolicy.IsMutating("ai.test.cleanup"));

            Assert.IsFalse(AuditPolicy.IsMutating("ai.scene.pathStatus"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.scene.dirtyStatus"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.asset.pathExists"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.asset.guidAndRefs"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.buildsettings.read"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.compile.status"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.log.append"));
            Assert.IsFalse(AuditPolicy.IsMutating("ai.unknown"));
            Assert.IsFalse(AuditPolicy.IsMutating(null));
            Assert.IsFalse(AuditPolicy.IsMutating(""));
        }

        [Test]
        public void ReloadProneOperations_AreClassified()
        {
            Assert.IsTrue(AuditPolicy.IsReloadProne("ai.asset.refresh"));
            Assert.IsTrue(AuditPolicy.IsReloadProne("ai.test.cleanup"));
            Assert.IsFalse(AuditPolicy.IsReloadProne("ai.scene.createExclusive"));
            Assert.IsFalse(AuditPolicy.IsReloadProne(null));
        }

        [Test]
        public void MutatingOp_WithoutProfile_IsStillRefusedBeforeAnyAuditBegin()
        {
            var a = new JsonProjectProfileAdapter(_root, _root);
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.scene.createExclusive\",\"requestId\":\"m-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROFILE_MISSING, response);
            // The refusal is itself recorded (single-line, no phase), but no BEGIN/END
            // records and no mutating execution may happen without a valid profile.
            if (File.Exists(a.LogFile))
            {
                string log = File.ReadAllText(a.LogFile);
                StringAssert.DoesNotContain("\"phase\":\"BEGIN\"", log);
                StringAssert.DoesNotContain("\"phase\":\"END\"", log);
            }
        }

        [Test]
        public void ReadOnlyOp_RemainsBestEffort_NoPhaseField()
        {
            var a = WriteProfile();
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.unknown\",\"requestId\":\"ro-1\"}");
            StringAssert.Contains(ResponseCodes.UNKNOWN_OP, response);
            string log = File.ReadAllText(a.LogFile);
            StringAssert.DoesNotContain("\"phase\":\"BEGIN\"", log);
            StringAssert.DoesNotContain("\"phase\":\"END\"", log);
        }

        [Test]
        public void ReadOnlyOp_WhenAuditFails_ReturnsAuditWarning_AndKeepsRealResult()
        {
            var a = WriteProfile();
            AuditLog.AppendLineForTest = (path, line) => false;
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.unknown\",\"requestId\":\"ro-2\"}");
            StringAssert.Contains(ResponseCodes.UNKNOWN_OP, response);
            StringAssert.Contains("\"auditWarning\"", response);
        }

        [Test]
        public void MutatingOp_WhenBeginFails_IsRefusedWithAuditUnavailable()
        {
            var a = WriteProfile();
            // An invalid path would produce INVALID_PATH if dispatch ran. AUDIT_UNAVAILABLE proves the
            // refusal happened before dispatch and the real operation never started.
            AuditLog.AppendLineForTest = (path, line) => false;
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.asset.createFolder\",\"path\":\"NotAnAssetPath\",\"requestId\":\"m-2\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.AUDIT_UNAVAILABLE, response);
            StringAssert.DoesNotContain(ResponseCodes.INVALID_PATH, response);
            StringAssert.Contains("\"audit\":\"BEGIN_FAILED\"", response);
        }

        [Test]
        public void MutatingOp_WhenBeginSucceedsAndEndFails_ReportsRealResultWithAuditWarning()
        {
            var a = WriteProfile();
            int calls = 0;
            string logPath = a.LogFile;
            AuditLog.AppendLineForTest = (path, line) =>
            {
                calls++;
                if (calls == 1)
                {
                    // BEGIN: persist a real line so the record exists.
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.AppendAllText(path, line + "\n");
                    return true;
                }
                return false; // END fails
            };
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.asset.createFolder\",\"path\":\"NotAnAssetPath\",\"requestId\":\"m-3\"}");
            // The real operation result (INVALID_PATH from PathGuard) must be reported, not AUDIT_UNAVAILABLE,
            // and the END failure must be reported as auditWarning without changing the real result.
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.INVALID_PATH, response);
            StringAssert.DoesNotContain(ResponseCodes.AUDIT_UNAVAILABLE, response);
            StringAssert.Contains("\"auditWarning\"", response);
            StringAssert.Contains("\"requestId\":\"m-3\"", response);
            Assert.AreEqual(2, calls);
            string log = File.ReadAllText(logPath);
            StringAssert.Contains("\"phase\":\"BEGIN\"", log);
        }

        [Test]
        public void MutatingOp_SuccessfulExecution_WritesBeginAndEndRecords()
        {
            // ai.asset.createMaterialExclusive is avoided here on purpose (it touches AssetDatabase).
            // Use ai.scene.saveTarget on a non-loaded path: mutating op, deterministic NOT_LOADED refusal.
            var a = WriteProfile();
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.scene.saveTarget\",\"path\":\"Assets/Scenes/NotLoaded.unity\",\"requestId\":\"m-4\"}");
            StringAssert.Contains(ResponseCodes.NOT_LOADED, response);
            string log = File.ReadAllText(a.LogFile);
            int begin = log.Split(new[] { "\"phase\":\"BEGIN\"" }, StringSplitOptions.None).Length - 1;
            int end = log.Split(new[] { "\"phase\":\"END\"" }, StringSplitOptions.None).Length - 1;
            Assert.AreEqual(1, begin);
            Assert.AreEqual(1, end);
            StringAssert.Contains("\"requestId\":\"m-4\"", log);
        }

        [Test]
        public void PendingState_InterruptedOperation_IsReconciledAsInterruptedEndWithoutReexecution()
        {
            var a = WriteProfile();
            string pending = AuditRecovery.PendingPathFor(a.LogFile);
            string err;
            Assert.IsTrue(AuditRecovery.TryWritePending(pending,
                "m-interrupted", "ai.test.cleanup", "{\"path\":\"\"}", "{\"active\":\"\"}", out err));
            Assert.IsTrue(File.Exists(pending));

            string sentinel = Path.Combine(_root, "Assets", "AI_Test_ShouldNotBeDeleted.unity");
            Directory.CreateDirectory(Path.GetDirectoryName(sentinel));
            File.WriteAllText(sentinel, "sentinel");

            bool reconciled = AuditRecovery.Reconcile(a);
            Assert.IsTrue(reconciled);
            Assert.IsFalse(File.Exists(pending), "pending state must be cleared after reconciliation");
            Assert.IsTrue(File.Exists(sentinel), "recovery must never re-run the destructive operation");

            string log = File.ReadAllText(a.LogFile);
            StringAssert.Contains("\"requestId\":\"m-interrupted\"", log);
            StringAssert.Contains("\"op\":\"ai.test.cleanup\"", log);
            StringAssert.Contains("\"code\":\"INTERRUPTED\"", log);
            StringAssert.Contains("\"phase\":\"END\"", log);
            StringAssert.Contains("UNKNOWN", log);
            StringAssert.DoesNotContain("\"ok\":true", log.Split('\n')[0]);
        }

        [Test]
        public void PendingState_CorruptFile_IsReportedHonestlyAsUnknown()
        {
            var a = WriteProfile();
            string pending = AuditRecovery.PendingPathFor(a.LogFile);
            Directory.CreateDirectory(Path.GetDirectoryName(pending));
            File.WriteAllText(pending, "this is not valid json", new UTF8Encoding(false));

            bool reconciled = AuditRecovery.Reconcile(a);
            Assert.IsTrue(reconciled);
            Assert.IsFalse(File.Exists(pending));
            string log = File.ReadAllText(a.LogFile);
            StringAssert.Contains("\"code\":\"INTERRUPTED\"", log);
            StringAssert.Contains("\"auditStatus\":\"UNKNOWN\"", log);
        }

        [Test]
        public void PendingState_WithExistingEndRecord_IsNotReconciledAgain()
        {
            var a = WriteProfile();
            string pending = AuditRecovery.PendingPathFor(a.LogFile);
            string err;
            Assert.IsTrue(AuditRecovery.TryWritePending(pending,
                "m-done", "ai.asset.createFolder", "{}", "{}", out err));
            Directory.CreateDirectory(Path.GetDirectoryName(a.LogFile));
            File.AppendAllText(a.LogFile,
                "{\"requestId\":\"m-done\",\"op\":\"ai.asset.createFolder\",\"phase\":\"END\",\"ok\":true}\n");

            bool reconciled = AuditRecovery.Reconcile(a);
            Assert.IsFalse(reconciled);
            Assert.IsFalse(File.Exists(pending), "stale pending must be cleared when END already exists");
            string log = File.ReadAllText(a.LogFile);
            StringAssert.DoesNotContain("INTERRUPTED", log);
        }

        [Test]
        public void PendingState_WithoutValidProfile_IsNotTouchedOrLogged()
        {
            var a = new JsonProjectProfileAdapter(_root, _root);
            // No profile file -> no safe log path -> reconcile must not write anything.
            Assert.IsFalse(AuditRecovery.Reconcile(a));
        }

        [Test]
        public void PendingState_DuplicateReconcile_IsIdempotent()
        {
            var a = WriteProfile();
            string pending = AuditRecovery.PendingPathFor(a.LogFile);
            string err;
            Assert.IsTrue(AuditRecovery.TryWritePending(pending,
                "m-idem", "ai.asset.refresh", "{}", "{}", out err));
            Assert.IsTrue(AuditRecovery.Reconcile(a));
            Assert.IsFalse(AuditRecovery.Reconcile(a));
            string log = File.ReadAllText(a.LogFile);
            Assert.AreEqual(1, log.Split(new[] { "INTERRUPTED" }, StringSplitOptions.None).Length - 1);
        }
    }
}
