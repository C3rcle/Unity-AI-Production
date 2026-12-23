using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// EditMode tests for the framework's safety invariants: JSON escaping,
    /// path guarding, fail-closed profile loading, protected-scene precedence,
    /// response shaping and the fail-closed execution core.
    /// Pure logic only — no AssetDatabase scene flows.
    /// </summary>
    public class SafetyInvariantTests
    {
        private string _root;
        private JsonProjectProfileAdapter _adapter;

        private const string MinimalProfile = "{\"projectId\":\"testproj\"}";

        private const string RulesProfile =
            "{\"projectId\":\"testproj\"," +
            "\"protectedScenes\":[\"Assets/Scenes/AI_Test_Keep.unity\"]," +
            "\"testScenePrefix\":\"Assets/Scenes/AI_Test_\"," +
            "\"allowedDiscardPrefixes\":[\"Assets/Scenes/AI_Test_\"]," +
            "\"allowedBuildSettingsRemovePrefixes\":[\"Assets/Scenes/AI_Test_\"]}";

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _adapter = new JsonProjectProfileAdapter(_root, _root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        private static void WriteProfile(string root, string json)
        {
            string dir = Path.Combine(root, "ProjectSettings", "AIProduction");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ProjectProfile.json"), json, new UTF8Encoding(false));
        }

        private static AiOpException AssertOpException(TestDelegate action, string expectedCode)
        {
            AiOpException ex = Assert.Throws<AiOpException>(action);
            Assert.AreEqual(expectedCode, ex.Code);
            return ex;
        }

        // ---------- JsonText ----------

        [Test]
        public void Escape_HandlesQuotesBackslashesAndNewlines()
        {
            Assert.AreEqual("a\\\"b\\\\c", JsonText.Escape("a\"b\\c"));
            Assert.AreEqual("line\\nbreak\\r\\ttab", JsonText.Escape("line\nbreak\r\ttab"));
        }

        [Test]
        public void Escape_EmitsUnicodeForControlChars()
        {
            Assert.AreEqual("\\u0001", JsonText.Escape("\u0001"));
            Assert.AreEqual("\\u001f", JsonText.Escape("\u001f"));
            Assert.AreEqual("", JsonText.Escape(null));
        }

        [Test]
        public void Q_WrapsEscapedContentInQuotes()
        {
            Assert.AreEqual("\"hi\"", JsonText.Q("hi"));
            Assert.AreEqual("\"a\\\"b\"", JsonText.Q("a\"b"));
        }

        [Test]
        public void AppendStringArray_FormatsLists()
        {
            var sb = new StringBuilder();
            JsonText.AppendStringArray(sb, new string[0]);
            Assert.AreEqual("[]", sb.ToString());

            var sb2 = new StringBuilder();
            JsonText.AppendStringArray(sb2, new List<string> { "a", "b\"c" });
            Assert.AreEqual("[\"a\",\"b\\\"c\"]", sb2.ToString());
        }

        // ---------- PathGuard ----------

        [Test]
        public void NormalizeAssetPath_RequiresANonEmptyPath()
        {
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, null, ".unity"),
                ResponseCodes.PATH_REQUIRED);
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "   ", ".unity"),
                ResponseCodes.PATH_REQUIRED);
        }

        [Test]
        public void NormalizeAssetPath_NormalizesSlashesAndCollapsesDuplicates()
        {
            Assert.AreEqual("Assets/Foo/Bar.unity",
                PathGuard.NormalizeAssetPath(_adapter, "Assets\\Foo\\Bar.unity", null));
            Assert.AreEqual("Assets/Foo/Bar.unity",
                PathGuard.NormalizeAssetPath(_adapter, "Assets//Foo//Bar.unity", null));
        }

        [Test]
        public void NormalizeAssetPath_RejectsPathsOutsideAssets()
        {
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "Custom/x.unity", null),
                ResponseCodes.INVALID_PATH);
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "C:/x.unity", null),
                ResponseCodes.INVALID_PATH);
        }

        [Test]
        public void NormalizeAssetPath_RejectsTraversalAndColons()
        {
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "Assets/../evil.unity", null),
                ResponseCodes.INVALID_PATH);
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "Assets/a:b.unity", null),
                ResponseCodes.INVALID_PATH);
        }

        [Test]
        public void NormalizeAssetPath_EnforcesRequiredExtension()
        {
            AssertOpException(() => PathGuard.NormalizeAssetPath(_adapter, "Assets/x.mat", ".unity"),
                ResponseCodes.INVALID_PATH);
            Assert.AreEqual("Assets/x.unity",
                PathGuard.NormalizeAssetPath(_adapter, "Assets/x.unity", ".unity"));
        }

        // ---------- Profile loading (fail-closed) ----------

        [Test]
        public void MissingProfile_IsRefusedWithProfileMissing()
        {
            var r = _adapter.LoadProfile();
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.PROFILE_MISSING, r.code);
        }

        [Test]
        public void InvalidProfile_IsRefusedWithProfileInvalid()
        {
            WriteProfile(_root, "{ not valid json");
            var r = new JsonProjectProfileAdapter(_root, _root).LoadProfile();
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.PROFILE_INVALID, r.code);
        }

        [Test]
        public void ProfileWithoutProjectId_IsRefused()
        {
            WriteProfile(_root, "{\"protectedScenes\":[]}");
            var r = new JsonProjectProfileAdapter(_root, _root).LoadProfile();
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.PROFILE_INVALID, r.code);
        }

        [Test]
        public void MinimalProfile_ResolvesDefaultLocations()
        {
            WriteProfile(_root, MinimalProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);
            var r = a.LoadProfile();
            Assert.IsTrue(r.ok);

            Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, ".ai-work")), a.WorkDir);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, ".ai-logs")), a.LogDir);
            Assert.AreEqual(Path.Combine(a.WorkDir, "ai_request.json"), a.RequestFile);
            Assert.AreEqual(Path.Combine(a.WorkDir, "ai_response.json"), a.ResponseFile);
            Assert.AreEqual(Path.Combine(a.LogDir, "operations.jsonl"), a.LogFile);
            Assert.AreEqual("AIProduction.testproj.", a.SessionStatePrefix);
            Assert.AreEqual("", a.TestScenePrefix);
        }

        // ---------- Safety rules (protected scenes win over prefixes) ----------

        [Test]
        public void ProtectedScene_IsNeverMatchedByTestOrDiscardPrefixes()
        {
            WriteProfile(_root, RulesProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);

            string protectedScene = "Assets/Scenes/AI_Test_Keep.unity";
            Assert.IsTrue(a.IsProtectedScene(protectedScene));
            Assert.IsFalse(a.IsTestScenePath(protectedScene));
            Assert.IsFalse(a.IsAllowedDiscardScene(protectedScene));
            Assert.IsFalse(a.IsAllowedBuildSettingsRemove(protectedScene));
        }

        [Test]
        public void ProtectedScene_MatchingIsCaseInsensitive()
        {
            WriteProfile(_root, RulesProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);
            Assert.IsTrue(a.IsProtectedScene("assets/scenes/ai_test_keep.unity"));
        }

        [Test]
        public void TestScenePrefix_RequiresUnityExtensionAndExactPrefix()
        {
            WriteProfile(_root, RulesProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);

            Assert.IsTrue(a.IsTestScenePath("Assets/Scenes/AI_Test_Foo.unity"));
            Assert.IsFalse(a.IsTestScenePath("Assets/Scenes/AI_Test_Foo"));
            Assert.IsFalse(a.IsTestScenePath("Assets/Scenes/Other.unity"));
            Assert.IsFalse(a.IsTestScenePath(null));
        }

        [Test]
        public void DiscardAndRemoveRules_FollowConfiguredPrefixes()
        {
            WriteProfile(_root, RulesProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);

            Assert.IsTrue(a.IsAllowedDiscardScene("Assets/Scenes/AI_Test_Foo.unity"));
            Assert.IsFalse(a.IsAllowedDiscardScene("Assets/Scenes/Other.unity"));
            Assert.IsFalse(a.IsAllowedDiscardScene(null));
            Assert.IsTrue(a.IsAllowedBuildSettingsRemove("Assets/Scenes/AI_Test_Foo.unity"));
            Assert.IsFalse(a.IsAllowedBuildSettingsRemove("Assets/Scenes/Other.unity"));
        }

        // ---------- Response shaping ----------

        [Test]
        public void BuildResponse_ShapesEnvelopeAndOmitsEmptyRequestId()
        {
            string ok = AiProductionCore.BuildResponse(true, "op1", ResponseCodes.OK, "OK",
                "{\"x\":1}", "r-1");
            StringAssert.Contains("\"ok\":true", ok);
            StringAssert.Contains("\"op\":\"op1\"", ok);
            StringAssert.Contains("\"code\":\"OK\"", ok);
            StringAssert.Contains("\"requestId\":\"r-1\"", ok);
            StringAssert.Contains("\"data\":{\"x\":1}", ok);

            string minimal = AiProductionCore.BuildResponse(false, "", ResponseCodes.BAD_REQUEST,
                "bad", null);
            StringAssert.Contains("\"ok\":false", minimal);
            StringAssert.DoesNotContain("\"requestId\"", minimal);
            StringAssert.Contains("\"data\":null", minimal);
        }

        [Test]
        public void ParseRequest_ReadsKnownFieldsAndIgnoresUnknownOnes()
        {
            var req = Json.ParseRequest(
                "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"r-1\",\"enabled\":true,\"unknownField\":\"x\"}");
            Assert.IsNotNull(req);
            Assert.AreEqual("ai.scene.dirtyStatus", req.op);
            Assert.AreEqual("r-1", req.requestId);
            Assert.IsTrue(req.enabled);
        }

        // ---------- Execution core (fail-closed end to end) ----------

        [Test]
        public void Execute_WithoutProfile_IsRefused()
        {
            string response = AiProductionCore.Execute(_adapter,
                "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"r-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROFILE_MISSING, response);
        }

        [Test]
        public void Execute_WithInvalidRequestJson_ReturnsBadRequest()
        {
            string response = AiProductionCore.Execute(_adapter, "this is not json");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.BAD_REQUEST, response);
        }

        [Test]
        public void Execute_WithValidProfile_ReportsUnknownOp()
        {
            WriteProfile(_root, MinimalProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.unknown\",\"requestId\":\"r-9\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.UNKNOWN_OP, response);
            StringAssert.Contains("\"requestId\":\"r-9\"", response);
        }

        [Test]
        public void Execute_WritesAuditLogEntry()
        {
            WriteProfile(_root, MinimalProfile);
            var a = new JsonProjectProfileAdapter(_root, _root);
            AiProductionCore.Execute(a, "{\"op\":\"ai.unknown\"}");

            Assert.IsTrue(File.Exists(a.LogFile));
            string log = File.ReadAllText(a.LogFile);
            StringAssert.Contains("\"op\":\"ai.unknown\"", log);
            StringAssert.Contains("\"ok\":false", log);
            StringAssert.Contains("stateBefore", log);
        }
    }
}
