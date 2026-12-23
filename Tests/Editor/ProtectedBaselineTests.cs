using System.IO;
using System.Text;
using NUnit.Framework;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Phase 4 regression tests for protected-asset baseline verification and
    /// explicit baseline creation. Pure filesystem/temp-dir tests.
    /// </summary>
    public class ProtectedBaselineTests
    {
        private string _root;
        private string _baselinePath;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionBaselineTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
            Directory.CreateDirectory(Path.Combine(_root, "ProjectSettings", "AIProduction"));
            _baselinePath = ProtectedBaselineModule.BaselinePathFor(_root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        private string WriteProtectedScene(string name, string content)
        {
            string path = Path.Combine(_root, "Assets", "Scenes", name);
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return "Assets/Scenes/" + name;
        }

        private JsonProjectProfileAdapter WriteProfile(string protectedJson)
        {
            File.WriteAllText(Path.Combine(_root, "ProjectSettings", "AIProduction", "ProjectProfile.json"),
                "{\"projectId\":\"p\",\"protectedScenes\":[" + protectedJson + "]}",
                new UTF8Encoding(false));
            return new JsonProjectProfileAdapter(_root, _root);
        }

        private void WriteBaseline(string[] protectedScenes)
        {
            string json = ProtectedBaselineModule.CreateBaselineJson("p", protectedScenes, _root);
            File.WriteAllText(_baselinePath, json, new UTF8Encoding(false));
        }

        [Test]
        public void Verify_WithoutBaseline_ReturnsBaselineMissing()
        {
            WriteProtectedScene("Main.unity", "scene");
            var a = WriteProfile("\"Assets/Scenes/Main.unity\"");
            string response = AiProductionCore.Execute(a,
                "{\"op\":\"ai.protectedBaseline.verify\",\"requestId\":\"bl-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.BASELINE_MISSING, response);
            StringAssert.Contains("\"baselinePath\"", response);
        }

        [Test]
        public void Verify_UnmodifiedScene_ReportsOk()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            WriteBaseline(new[] { p });
            var a = WriteProfile("\"" + p + "\"");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.protectedBaseline.verify\"}");
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"status\":\"OK\"", response);
            StringAssert.Contains("\"modified\":0", response);
        }

        [Test]
        public void Verify_ModifiedScene_ReportsModifiedWithHashes()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            WriteBaseline(new[] { p });
            File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.unity"), "scene-v2-wrong");

            var a = WriteProfile("\"" + p + "\"");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.protectedBaseline.verify\"}");
            StringAssert.Contains("\"status\":\"MODIFIED\"", response);
            StringAssert.Contains("\"expectedSha256\"", response);
            StringAssert.Contains("\"actualSha256\"", response);
            StringAssert.Contains("\"modified\":1", response);
            // Verification must be read-only: baseline is untouched.
            string baselineBefore = ProtectedBaselineModule.CreateBaselineJson("p", new[] { p }, _root);
            Assert.IsFalse(File.ReadAllText(_baselinePath) == baselineBefore);
        }

        [Test]
        public void Verify_MissingScene_ReportsMissing()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            WriteBaseline(new[] { p });
            File.Delete(Path.Combine(_root, "Assets", "Scenes", "Main.unity"));
            var a = WriteProfile("\"" + p + "\"");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.protectedBaseline.verify\"}");
            StringAssert.Contains("\"status\":\"MISSING\"", response);
            StringAssert.Contains("\"missing\":1", response);
        }

        [Test]
        public void Verify_CorruptBaseline_IsReportedHonestly()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            File.WriteAllText(_baselinePath, "{ broken json", new UTF8Encoding(false));
            var a = WriteProfile("\"" + p + "\"");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.protectedBaseline.verify\"}");
            StringAssert.Contains("\"baselineCorrupt\":true", response);
        }

        [Test]
        public void Verify_NewlyProtectedScene_ReportsNotInBaseline()
        {
            string p1 = WriteProtectedScene("Main.unity", "scene-v1");
            string p2 = WriteProtectedScene("Extra.unity", "scene-extra");
            WriteBaseline(new[] { p1 });
            var a = WriteProfile("\"" + p1 + "\",\"" + p2 + "\"");
            string response = AiProductionCore.Execute(a, "{\"op\":\"ai.protectedBaseline.verify\"}");
            StringAssert.Contains("\"status\":\"NOT_IN_BASELINE\"", response);
            StringAssert.Contains(p2, response);
        }

        [Test]
        public void BaselineCreation_RecordsHashSizeAndChangeLog()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            string json = ProtectedBaselineModule.CreateBaselineJson("p", new[] { p }, _root);
            StringAssert.Contains("\"projectId\": \"p\"", json);
            StringAssert.Contains("\"path\": \"" + p + "\"", json);
            StringAssert.Contains("\"sha256\"", json);
            StringAssert.Contains("\"size\"", json);

            string error;
            Assert.IsTrue(ProtectedBaselineModule.TryWriteBaseline(_root, json, out error), error);
            ProtectedBaselineModule.AppendChangeRecord(_baselinePath, "p", 1, "test update");
            string changeLog = ProtectedBaselineModule.ChangeLogPathFor(_baselinePath);
            Assert.IsTrue(File.Exists(changeLog));
            StringAssert.Contains("test update", File.ReadAllText(changeLog));
        }

        [Test]
        public void Verify_IsReadOnly_DoesNotCreateOrModifyFiles()
        {
            string p = WriteProtectedScene("Main.unity", "scene-v1");
            WriteBaseline(new[] { p });
            string changeLog = ProtectedBaselineModule.ChangeLogPathFor(_baselinePath);
            if (File.Exists(changeLog)) File.Delete(changeLog);
            string baselineContent = File.ReadAllText(_baselinePath);

            string[] beforeFiles = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);

            // Direct verify: must not write anything.
            ProtectedBaselineModule.Verify(_root, _baselinePath, new[] { p });

            string[] afterFiles = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
            Assert.AreEqual(beforeFiles.Length, afterFiles.Length,
                "baseline verify must not create any files");
            Assert.AreEqual(baselineContent, File.ReadAllText(_baselinePath));
            Assert.IsFalse(File.Exists(changeLog), "verify must not write a change record");
        }
    }
}
