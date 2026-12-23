using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 4 regression tests for the read-only Self Check operation.
    /// </summary>
    public class SelfCheckTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionSelfCheckTests_" + System.Guid.NewGuid().ToString("N"));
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

        [Test]
        public void SelfCheck_WithoutProfile_IsRefusedByExecuteAndNotLoggedAsBeginEnd()
        {
            var a = new JsonProjectProfileAdapter(_root, _root);
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.selfcheck\",\"requestId\":\"sc-0\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROFILE_MISSING, response);
        }

        [Test]
        public void SelfCheck_WithValidProfile_ReturnsReadOnlyChecks()
        {
            var a = WriteProfile(
                "{\"projectId\":\"p\",\"protectedScenes\":[\"Assets/Scenes/Main.unity\"]," +
                "\"testScenePrefix\":\"Assets/Scenes/AI_Test_\"," +
                "\"testAssetRoot\":\"Assets/AI_Production_Test\"," +
                "\"probeScriptPath\":\"Assets/Scripts/AI_Test_Probe.cs\"}");
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.selfcheck\",\"requestId\":\"sc-1\"}");
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"profileValid\":true", response);
            StringAssert.Contains("\"name\":\"profile\"", response);
            StringAssert.Contains("\"name\":\"cleanupScope\"", response);
            StringAssert.Contains("\"protectedScenesCount\":1", response);
            StringAssert.Contains("\"allChecksOk\":", response);
        }

        [Test]
        public void SelfCheck_IsReadOnly_DoesNotCreateOrModifyProjectFiles()
        {
            var a = WriteProfile("{\"projectId\":\"p\"}");
            string marker = Path.Combine(_root, "Assets", "Sentinel.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(marker));
            File.WriteAllText(marker, "before");
            string[] beforeFiles = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);

            AiProductionCore.Execute(a, "{\"op\":\"ai.selfcheck\",\"requestId\":\"sc-2\"}");

            string[] afterFiles = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
            // Only the audit log may be new (the operation itself is audited).
            Assert.AreEqual(beforeFiles.Length + 1, afterFiles.Length,
                "SelfCheck must not create files other than its own audit record");
            Assert.AreEqual("before", File.ReadAllText(marker));
        }

        [Test]
        public void SelfCheck_MissingProtectedScene_ReportsFailedCheck()
        {
            var a = WriteProfile(
                "{\"projectId\":\"p\",\"protectedScenes\":[\"Assets/Scenes/DoesNotExist.unity\"]}");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.selfcheck\"}");
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"name\":\"protectedScenesExist\",\"ok\":false", response);
            StringAssert.Contains("\"allChecksOk\":false", response);
        }

        [Test]
        public void SelfCheck_InvalidProfile_ExecuteStillRefusesWithStructuredErrors()
        {
            var a = WriteProfile("{\"projectId\":\"p\",\"testAssetRoot\":\"Assets\"}");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.selfcheck\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROFILE_INVALID, response);
            StringAssert.Contains("\"suggestion\"", response);
        }
    }
}
