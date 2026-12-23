using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 1 regression tests: structured profile validation errors and
    /// path-conflict rules. Pure logic only (no AssetDatabase scene flows).
    /// </summary>
    public class ProfileValidationTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionProfileTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        private JsonProjectProfileAdapter AdapterFor(string json)
        {
            string dir = Path.Combine(_root, "ProjectSettings", "AIProduction");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ProjectProfile.json"), json, new UTF8Encoding(false));
            return new JsonProjectProfileAdapter(_root, _root);
        }

        [Test]
        public void InvalidJson_ReportsFieldAndSuggestion()
        {
            var r = AdapterFor("{ not valid json").LoadProfile();
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.PROFILE_INVALID, r.code);
            StringAssert.Contains("\"field\"", r.errorsJson);
            StringAssert.Contains("\"suggestion\"", r.errorsJson);
        }

        [Test]
        public void UnsupportedSchemaVersion_IsLocated()
        {
            var r = AdapterFor("{\"schemaVersion\":2,\"projectId\":\"p\"}").LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("schemaVersion", r.errorsJson);
        }

        [Test]
        public void MissingProjectId_IsLocated()
        {
            var r = AdapterFor("{\"protectedScenes\":[]}").LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("\"field\":\"projectId\"", r.errorsJson);
        }

        [Test]
        public void InvalidProtectedScenePath_IsLocatedWithIndex()
        {
            var r = AdapterFor(
                "{\"projectId\":\"p\",\"protectedScenes\":[\"Assets/Scenes/Good.unity\",\"NotAnAsset.unity\"]}")
                .LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("protectedScenes[1]", r.errorsJson);
        }

        [Test]
        public void TooBroadTestAssetRoot_IsRejected()
        {
            var r = AdapterFor(
                "{\"projectId\":\"p\",\"testAssetRoot\":\"Assets\",\"protectedScenes\":[\"Assets/Scenes/Main.unity\"]}")
                .LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("\"field\":\"testAssetRoot\"", r.errorsJson);
        }

        [Test]
        public void TestAssetRootOverlappingProtectedScene_IsRejected()
        {
            var r = AdapterFor(
                "{\"projectId\":\"p\",\"testAssetRoot\":\"Assets/Scenes\",\"protectedScenes\":[\"Assets/Scenes/Main.unity\"]}")
                .LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("testAssetRoot", r.errorsJson);
        }

        [Test]
        public void ProbeScriptOverlappingProtectedScene_IsRejected()
        {
            var r = AdapterFor(
                "{\"projectId\":\"p\",\"probeScriptPath\":\"Assets/Scenes/Main.unity\",\"protectedScenes\":[\"Assets/Scenes/Main.unity\"]}")
                .LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("probeScriptPath", r.errorsJson);
        }

        [Test]
        public void ProbeScriptWithoutCsExtension_IsRejected()
        {
            var r = AdapterFor(
                "{\"projectId\":\"p\",\"probeScriptPath\":\"Assets/Scripts/Probe.txt\"}")
                .LoadProfile();
            Assert.IsFalse(r.ok);
            StringAssert.Contains("probeScriptPath", r.errorsJson);
        }

        [Test]
        public void ProtectedSceneInsideTestPrefix_RemainsProtectedAndValid()
        {
            var a = AdapterFor(
                "{\"projectId\":\"p\",\"protectedScenes\":[\"Assets/Scenes/AI_Test_Keep.unity\"]," +
                "\"testScenePrefix\":\"Assets/Scenes/AI_Test_\"," +
                "\"allowedDiscardPrefixes\":[\"Assets/Scenes/AI_Test_\"]}");
            var r = a.LoadProfile();
            Assert.IsTrue(r.ok, "overlap between protected scene and test prefix must not invalidate the profile");
            Assert.IsTrue(a.IsProtectedScene("Assets/Scenes/AI_Test_Keep.unity"));
            Assert.IsFalse(a.IsTestScenePath("Assets/Scenes/AI_Test_Keep.unity"));
            Assert.IsFalse(a.IsAllowedDiscardScene("Assets/Scenes/AI_Test_Keep.unity"));
        }

        [Test]
        public void BackslashPaths_AreNormalized()
        {
            var a = AdapterFor(
                "{\"projectId\":\"p\",\"protectedScenes\":[\"Assets\\\\Scenes\\\\Main.unity\"]}");
            var r = a.LoadProfile();
            Assert.IsTrue(r.ok);
            Assert.IsTrue(a.IsProtectedScene("Assets/Scenes/Main.unity"));
        }
    }
}
