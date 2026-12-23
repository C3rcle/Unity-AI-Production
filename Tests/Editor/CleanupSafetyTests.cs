using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 3 regression tests: protected-scene priority for Build Settings and
    /// cleanup, cleanup scope guard, and final-target resolution checks.
    /// Pure logic only (no AssetDatabase scene flows).
    /// </summary>
    public class CleanupSafetyTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionCleanupTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        private JsonProjectProfileAdapter WriteProfile(string json)
        {
            string dir = Path.Combine(_root, "ProjectSettings", "AIProduction");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ProjectProfile.json"), json, new UTF8Encoding(false));
            return new JsonProjectProfileAdapter(_root, _root);
        }

        private const string RulesProfile =
            "{\"projectId\":\"p\"," +
            "\"protectedScenes\":[\"Assets/Scenes/Main.unity\",\"Assets/Scenes/AI_Test_Keep.unity\"]," +
            "\"testScenePrefix\":\"Assets/Scenes/AI_Test_\"," +
            "\"testAssetRoot\":\"Assets/AI_Production_Test\"," +
            "\"probeScriptPath\":\"Assets/Scripts/AI_Test_CompileProbe.cs\"," +
            "\"cleanupFallbackScenes\":[\"Assets/Scenes/Main.unity\"]," +
            "\"allowedDiscardPrefixes\":[\"Assets/Scenes/AI_Test_\"]," +
            "\"allowedBuildSettingsRemovePrefixes\":[\"Assets/Scenes/AI_Test_\"]}";

        [Test]
        public void BuildSettingsAppend_ProtectedScene_IsRefusedWithProtectedPath()
        {
            var a = WriteProfile(RulesProfile);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.buildsettings.append\",\"path\":\"Assets/Scenes/Main.unity\",\"requestId\":\"bs-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROTECTED_PATH, response);
            StringAssert.Contains("\"path\":\"Assets/Scenes/Main.unity\"", response);
        }

        [Test]
        public void BuildSettingsAppend_ProtectedSceneInsideTestPrefix_IsStillRefused()
        {
            var a = WriteProfile(RulesProfile);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.buildsettings.append\",\"path\":\"Assets/Scenes/AI_Test_Keep.unity\",\"requestId\":\"bs-2\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROTECTED_PATH, response);
        }

        [Test]
        public void BuildSettingsAppend_NonProtectedMissingScene_ReportsNotFound()
        {
            var a = WriteProfile(RulesProfile);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.buildsettings.append\",\"path\":\"Assets/Scenes/AI_Test_New.unity\",\"requestId\":\"bs-3\"}");
            StringAssert.Contains(ResponseCodes.NOT_FOUND, response);
            StringAssert.DoesNotContain(ResponseCodes.PROTECTED_PATH, response);
        }

        [Test]
        public void BuildSettingsRemove_ProtectedSceneInsideTestPrefix_IsRefused()
        {
            var a = WriteProfile(RulesProfile);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.buildsettings.removeTestPath\",\"path\":\"Assets/Scenes/AI_Test_Keep.unity\",\"requestId\":\"bs-4\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.REMOVE_NOT_ALLOWED, response);
        }

        [Test]
        public void CleanupTarget_ProtectedSceneInsideTestPrefix_IsNotAllowed()
        {
            var a = WriteProfile(RulesProfile);
            Assert.IsTrue(a.IsTestScenePath("Assets/Scenes/AI_Test_Other.unity"));
            Assert.IsFalse(TestCleanupModule.IsCleanupTargetAllowed(a, "Assets/Scenes/AI_Test_Keep.unity"));
            Assert.IsTrue(TestCleanupModule.IsCleanupTargetAllowed(a, "Assets/Scenes/AI_Test_Other.unity"));
            Assert.IsFalse(TestCleanupModule.IsCleanupTargetAllowed(a, "Assets/Scenes/Main.unity"));
            Assert.IsFalse(TestCleanupModule.IsCleanupTargetAllowed(a, null));
        }

        [Test]
        public void CleanupScope_ValidProfile_IsSafe()
        {
            var a = WriteProfile(RulesProfile);
            string reason;
            Assert.IsTrue(TestCleanupModule.IsCleanupScopeSafe(a, out reason), reason);
        }

        [Test]
        public void CleanupScope_TooBroadRoot_IsRefused()
        {
            string reason;
            Assert.IsFalse(TestCleanupModule.IsCleanupScopeSafe(
                new FakeAdapter(_root) { root = "Assets" }, out reason));
            StringAssert.Contains("too broad", reason);

            Assert.IsFalse(TestCleanupModule.IsCleanupScopeSafe(
                new FakeAdapter(_root) { root = "Assets/Scenes" }, out reason));
            Assert.IsFalse(TestCleanupModule.IsCleanupScopeSafe(
                new FakeAdapter(_root) { root = "Assets/Scripts" }, out reason));
        }

        [Test]
        public void CleanupScope_ProtectedRootOrProbe_IsRefused()
        {
            string reason;
            var protectedRoot = new FakeAdapter(_root)
            {
                root = "Assets/Scenes/Main.unity",
                protectedScenes = new[] { "Assets/Scenes/Main.unity" }
            };
            Assert.IsFalse(TestCleanupModule.IsCleanupScopeSafe(protectedRoot, out reason));
            StringAssert.Contains("protected", reason);

            var protectedProbe = new FakeAdapter(_root)
            {
                root = "Assets/AI_Production_Test",
                probe = "Assets/Scenes/Main.unity",
                protectedScenes = new[] { "Assets/Scenes/Main.unity" }
            };
            Assert.IsFalse(TestCleanupModule.IsCleanupScopeSafe(protectedProbe, out reason));
            StringAssert.Contains("probeScriptPath", reason);
        }

        [Test]
        public void Cleanup_UnsafeScope_IsRefusedAtRuntimeBeforeAnyDeletion()
        {
            string sentinel = Path.Combine(_root, "Assets", "AI_Production_Test", "keep.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(sentinel));
            File.WriteAllText(sentinel, "must survive");

            // Adapter reports a "valid" profile, but the runtime scope guard must refuse
            // a broad root before any destructive call.
            var adapter = new FakeAdapter(_root) { root = "Assets", profileOk = true };
            Assert.Throws<AiOpException>(() =>
                TestCleanupModule.Cleanup(adapter, new AiRequestData()));
            Assert.IsTrue(File.Exists(sentinel), "unsafe cleanup must not delete anything");
        }

        /// <summary>Minimal custom adapter to exercise defense-in-depth guards.</summary>
        private class FakeAdapter : IProjectAdapter
        {
            public string root = "";
            public string probe = "";
            public string[] protectedScenes = new string[0];
            public bool profileOk = true;
            private readonly string _projectRoot;

            public FakeAdapter(string projectRoot) { _projectRoot = projectRoot; }

            public string ProjectRoot { get { return _projectRoot; } }
            public string WorkspaceRoot { get { return _projectRoot; } }

            public ProfileLoadResult LoadProfile()
            {
                if (!profileOk)
                    return new ProfileLoadResult { ok = false, code = ResponseCodes.PROFILE_INVALID, message = "invalid" };
                return new ProfileLoadResult
                {
                    ok = true,
                    code = ResponseCodes.OK,
                    profile = new ProjectProfile { projectId = "p", testScenePrefix = "Assets/Scenes/AI_Test_" }
                };
            }

            public bool IsProtectedScene(string path)
            {
                foreach (string s in protectedScenes)
                    if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            public bool IsAllowedDiscardScene(string path) { return false; }
            public bool IsAllowedBuildSettingsRemove(string path) { return false; }
            public bool IsTestScenePath(string path)
            {
                return !string.IsNullOrEmpty(path) &&
                       path.StartsWith("Assets/Scenes/AI_Test_", StringComparison.OrdinalIgnoreCase) &&
                       !IsProtectedScene(path);
            }

            public string TestScenePrefix { get { return "Assets/Scenes/AI_Test_"; } }
            public string TestAssetRoot { get { return root; } }
            public string ProbeScriptPath { get { return probe; } }
            public string[] CleanupFallbackScenes { get { return new string[0]; } }
            public string WorkDir { get { return Path.Combine(_projectRoot, ".ai-work"); } }
            public string LogDir { get { return Path.Combine(_projectRoot, ".ai-logs"); } }
            public string RequestFile { get { return Path.Combine(WorkDir, "ai_request.json"); } }
            public string ResponseFile { get { return Path.Combine(WorkDir, "ai_response.json"); } }
            public string LogFile { get { return Path.Combine(LogDir, "operations.jsonl"); } }
            public string SessionStatePrefix { get { return "AIProduction.p."; } }
        }
    }
}
