using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 1 regression tests: schemaVersion 1 error contract additions and
    /// ai.log.append text persistence.
    /// </summary>
    public class ErrorContractTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionErrorContractTests_" + System.Guid.NewGuid().ToString("N"));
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
        public void ProfileInvalidResponse_KeepsEnvelopeAndAddsErrors()
        {
            var a = WriteProfile("{\"projectId\":\"p\",\"testAssetRoot\":\"Assets\"}");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"r-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains("\"code\":\"PROFILE_INVALID\"", response);
            StringAssert.Contains("\"requestId\":\"r-1\"", response);
            StringAssert.Contains("\"profilePath\"", response);
            StringAssert.Contains("\"errors\"", response);
            StringAssert.Contains("\"suggestion\"", response);
        }

        [Test]
        public void ProfileMissingResponse_KeepsEnvelope()
        {
            var a = new JsonProjectProfileAdapter(_root, _root);
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains("\"code\":\"PROFILE_MISSING\"", response);
            StringAssert.Contains("\"profilePath\"", response);
        }

        [Test]
        public void ResponseEnvelope_UnchangedShape()
        {
            string response = AiProductionCore.BuildResponse(true, "op", ResponseCodes.OK, "OK", "{}", "r-2");
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"op\":\"op\"", response);
            StringAssert.Contains("\"code\":\"OK\"", response);
            StringAssert.Contains("\"message\":\"OK\"", response);
            StringAssert.Contains("\"requestId\":\"r-2\"", response);
            StringAssert.Contains("\"data\":{}", response);
        }

        [Test]
        public void LogAppend_TextIsPersistedInAuditArgs()
        {
            var a = WriteProfile("{\"projectId\":\"p\"}");
            string note = "Approved note: \"quoted\" & line\nbreak";
            string request = "{\"op\":\"ai.log.append\",\"requestId\":\"log-1\",\"text\":"
                + JsonText.Q(note) + "}";
            string response = AiProductionCore.Execute(a, request);
            StringAssert.Contains("\"ok\":true", response);

            Assert.IsTrue(File.Exists(a.LogFile));
            string log = File.ReadAllText(a.LogFile);
            StringAssert.Contains("\"op\":\"ai.log.append\"", log);
            StringAssert.Contains("\\\"quoted\\\"", log);
            StringAssert.Contains("line\\nbreak", log);
        }

        [Test]
        public void LogAppend_EmptyText_IsHandled()
        {
            var a = WriteProfile("{\"projectId\":\"p\"}");
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.log.append\",\"requestId\":\"log-2\",\"text\":\"\"}");
            StringAssert.Contains("\"ok\":true", response);
            Assert.IsTrue(File.Exists(a.LogFile));
            StringAssert.Contains("\"text\":\"\"", File.ReadAllText(a.LogFile));
        }

        [Test]
        public void LogAppend_LongSpecialText_IsPreservedVerbatim()
        {
            var a = WriteProfile("{\"projectId\":\"p\"}");
            string note = new string('x', 2000) + "\t\"quoted\"\r\n\\slash";
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.log.append\",\"requestId\":\"log-3\",\"text\":" + JsonText.Q(note) + "}");
            StringAssert.Contains("\"ok\":true", response);
            string log = File.ReadAllText(a.LogFile);
            StringAssert.Contains(new string('x', 2000), log);
            StringAssert.Contains("\\t\\\"quoted\\\"\\r\\n\\\\slash", log);
        }

        [Test]
        public void LogAppend_InvalidRequestWithoutOp_ReturnsBadRequest()
        {
            var a = WriteProfile("{\"projectId\":\"p\"}");
            string response = AiProductionCore.Execute(a, "{ not valid");
            StringAssert.Contains(ResponseCodes.BAD_REQUEST, response);
        }

        [Test]
        public void DiscardFailedCode_IsDefined()
        {
            Assert.AreEqual("DISCARD_FAILED", ResponseCodes.DISCARD_FAILED);
        }
    }
}
