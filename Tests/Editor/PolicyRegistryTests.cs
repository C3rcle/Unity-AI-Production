using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Codewhale.AIProduction.Tests
{
    /// <summary>
    /// Policy adapter registry tests: default behavior, trusted-host registration,
    /// invalid registration, domain-reload lifecycle, entry-point consistency,
    /// fail-closed behavior and untrusted-input isolation.
    /// </summary>
    public class PolicyRegistryTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(),
                "AIProductionPolicyTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            PolicyRegistry.ClearAdapter();
            PolicyRegistry.SimulateDomainReloadForTest();
        }

        [TearDown]
        public void TearDown()
        {
            PolicyRegistry.ClearAdapter();
            PolicyRegistry.SimulateDomainReloadForTest();
            try { Directory.Delete(_root, true); } catch { }
        }

        private FakeAdapter NewFake(string id = "fake")
        {
            return new FakeAdapter(_root, id);
        }

        // ---------- Default behavior ----------

        [Test]
        public void Unregistered_ResolvesDefaultJsonAdapter()
        {
            var adapter = PolicyRegistry.ResolveAdapter();
            Assert.IsInstanceOf<JsonProjectProfileAdapter>(adapter);
            var info = PolicyRegistry.Describe();
            Assert.AreEqual(PolicyAdapterStatus.DefaultJson, info.Status);
            Assert.IsTrue(info.IsUsable);
            StringAssert.Contains(JsonProjectProfileAdapter.ProfileRelativePath, info.Source);
        }

        [Test]
        public void ProjectPathsDefault_UsesRegistry()
        {
            Assert.IsInstanceOf<JsonProjectProfileAdapter>(ProjectPaths.Default);

            var fake = NewFake();
            var r = PolicyRegistry.RegisterAdapter(() => fake, "unit-test-host");
            Assert.IsTrue(r.ok, r.message);
            Assert.AreSame(fake, ProjectPaths.Default);
        }

        // ---------- Custom registration ----------

        [Test]
        public void RegisterAdapter_UsesInstanceAndReportsTypeAndSource()
        {
            var fake = NewFake();
            var r = PolicyRegistry.RegisterAdapter(() => fake, "unit-test-host");
            Assert.IsTrue(r.ok);
            Assert.AreEqual(ResponseCodes.OK, r.code);
            Assert.AreSame(fake, PolicyRegistry.ResolveAdapter());

            var info = PolicyRegistry.Describe();
            Assert.AreEqual(PolicyAdapterStatus.CustomRegistered, info.Status);
            Assert.AreEqual(typeof(FakeAdapter).FullName, info.AdapterType);
            Assert.AreEqual("unit-test-host", info.Source);
            Assert.IsTrue(info.IsUsable);
        }

        [Test]
        public void CustomAdapter_ExecutesRequestAndWritesItsOwnLog()
        {
            var fake = NewFake();
            PolicyRegistry.RegisterAdapter(() => fake, "unit-test-host");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.log.append\",\"requestId\":\"reg-1\",\"text\":\"hello\"}");
            StringAssert.Contains("\"ok\":true", response);
            Assert.IsTrue(File.Exists(fake.LogFile), "audit must go to the registered adapter's log path");
            StringAssert.Contains("\"requestId\":\"reg-1\"", File.ReadAllText(fake.LogFile));
        }

        [Test]
        public void RegisterAdapter_Override_UsesNewAdapter()
        {
            var first = NewFake("first");
            var second = NewFake("second");
            PolicyRegistry.RegisterAdapter(() => first, "host-a");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Policy adapter overridden"));
            var r = PolicyRegistry.RegisterAdapter(() => second, "host-b");
            Assert.IsTrue(r.ok);
            Assert.AreSame(second, PolicyRegistry.ResolveAdapter());
            Assert.AreEqual("host-b", PolicyRegistry.Describe().Source);
        }

        [Test]
        public void ClearAdapter_RestoresDefaultJson()
        {
            PolicyRegistry.RegisterAdapter(() => NewFake(), "unit-test-host");
            var r = PolicyRegistry.ClearAdapter();
            Assert.IsTrue(r.ok);
            Assert.IsInstanceOf<JsonProjectProfileAdapter>(PolicyRegistry.ResolveAdapter());
            Assert.AreEqual(PolicyAdapterStatus.DefaultJson, PolicyRegistry.Describe().Status);
        }

        // ---------- Invalid registration ----------

        [Test]
        public void RegisterAdapter_NullFactory_FailsClosed()
        {
            var r = PolicyRegistry.RegisterAdapter(null, "host-null");
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.ADAPTER_INVALID, r.code);

            var adapter = PolicyRegistry.ResolveAdapter();
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(adapter);
            Assert.AreEqual(PolicyAdapterStatus.CustomInitFailed, PolicyRegistry.Describe().Status);
            Assert.IsFalse(PolicyRegistry.Describe().IsUsable);

            string response = AiProductionCore.Execute(adapter, "{\"op\":\"ai.log.append\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_UNAVAILABLE, response);
        }

        [Test]
        public void RegisterAdapter_FactoryThrows_FailsClosedWithoutFallingBackToJson()
        {
            var r = PolicyRegistry.RegisterAdapter(() => { throw new InvalidOperationException("boom"); }, "host-bad");
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.ADAPTER_UNAVAILABLE, r.code);

            var adapter = PolicyRegistry.ResolveAdapter();
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(adapter);
            Assert.AreEqual(PolicyAdapterStatus.CustomInitFailed, PolicyRegistry.Describe().Status);
            Assert.AreEqual("", adapter.RequestFile);
            Assert.AreEqual("", adapter.ResponseFile);
            Assert.AreEqual("", adapter.LogFile);

            string response = AiProductionCore.Execute(adapter, "{\"op\":\"ai.selfcheck\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_UNAVAILABLE, response);
        }

        [Test]
        public void RegisterAdapter_FactoryReturnsNull_FailsClosed()
        {
            var r = PolicyRegistry.RegisterAdapter(() => null, "host-null-result");
            Assert.IsFalse(r.ok);
            Assert.AreEqual(ResponseCodes.ADAPTER_UNAVAILABLE, r.code);
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(PolicyRegistry.ResolveAdapter());
        }

        [Test]
        public void FailedOverride_DoesNotKeepPreviousAdapter()
        {
            PolicyRegistry.RegisterAdapter(() => NewFake(), "host-ok");
            var r = PolicyRegistry.RegisterAdapter(() => { throw new Exception("late failure"); }, "host-bad");
            Assert.IsFalse(r.ok);
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(PolicyRegistry.ResolveAdapter());
        }

        // ---------- Lifecycle ----------

        [Test]
        public void DomainReload_LostCustomAdapter_FailsClosedUntilReRegistered()
        {
            var fake = NewFake();
            PolicyRegistry.RegisterAdapter(() => fake, "host-reload");

            // Simulate domain reload: statics cleared, SessionState survives.
            PolicyRegistry.SimulateDomainReloadForTest();

            var adapter = PolicyRegistry.ResolveAdapter();
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(adapter);
            var info = PolicyRegistry.Describe();
            Assert.AreEqual(PolicyAdapterStatus.CustomLostAfterReload, info.Status);
            Assert.IsFalse(info.IsUsable);
            StringAssert.Contains("host-reload", info.Source);
            Assert.AreEqual(typeof(FakeAdapter).FullName, info.AdapterType);

            string response = AiProductionCore.Execute(adapter,
                "{\"op\":\"ai.log.append\",\"requestId\":\"lost-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_UNAVAILABLE, response);

            // Re-registering restores the custom adapter.
            var fake2 = NewFake("reloaded");
            Assert.IsTrue(PolicyRegistry.RegisterAdapter(() => fake2, "host-reload").ok);
            Assert.AreSame(fake2, PolicyRegistry.ResolveAdapter());
            Assert.AreEqual(PolicyAdapterStatus.CustomRegistered, PolicyRegistry.Describe().Status);
        }

        [Test]
        public void ClearAdapter_AfterDomainReloadFlag_ReturnsToDefaultJson()
        {
            PolicyRegistry.RegisterAdapter(() => NewFake(), "host-x");
            PolicyRegistry.SimulateDomainReloadForTest();
            Assert.AreEqual(PolicyAdapterStatus.CustomLostAfterReload, PolicyRegistry.Describe().Status);
            PolicyRegistry.ClearAdapter();
            Assert.AreEqual(PolicyAdapterStatus.DefaultJson, PolicyRegistry.Describe().Status);
            Assert.IsInstanceOf<JsonProjectProfileAdapter>(PolicyRegistry.ResolveAdapter());
        }

        [Test]
        public void RegisterDuringExecution_IsDenied()
        {
            var fake = NewFake();
            PolicyRegistryRegistrationResultHolder holder = new PolicyRegistryRegistrationResultHolder();
            fake.onLoad = () =>
            {
                holder.Result = PolicyRegistry.RegisterAdapter(() => NewFake("other"), "late-host");
            };
            PolicyRegistry.RegisterAdapter(() => fake, "host-guard");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.log.append\",\"requestId\":\"guard-1\"}");
            StringAssert.Contains("\"ok\":true", response);
            Assert.IsNotNull(holder.Result);
            Assert.IsFalse(holder.Result.ok);
            Assert.AreEqual(ResponseCodes.ADAPTER_SWITCH_DENIED, holder.Result.code);
            Assert.AreSame(fake, PolicyRegistry.ResolveAdapter());
            Assert.AreEqual(0, PolicyRegistry.ExecutionDepthForTest);
        }

        private class PolicyRegistryRegistrationResultHolder
        {
            public PolicyRegistrationResult Result;
        }

        // ---------- Fail-closed custom adapter results ----------

        [Test]
        public void CustomAdapter_LoadProfileThrows_IsAdapterUnavailable()
        {
            var fake = NewFake();
            fake.loadOverride = () => { throw new IOException("disk failure"); };
            PolicyRegistry.RegisterAdapter(() => fake, "host-bad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"bad-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_UNAVAILABLE, response);
        }

        [Test]
        public void CustomAdapter_LoadProfileReturnsNull_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.loadOverride = () => null;
            PolicyRegistry.RegisterAdapter(() => fake, "host-bad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"bad-2\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
        }

        [Test]
        public void CustomAdapter_OkWithoutProfile_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.loadOverride = () => new ProfileLoadResult { ok = true, code = ResponseCodes.OK, message = "OK", profile = null };
            PolicyRegistry.RegisterAdapter(() => fake, "host-bad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
        }

        [Test]
        public void CustomAdapter_ReportsInvalidPolicy_PropagatesRefusal()
        {
            var fake = NewFake();
            fake.loadOverride = () => new ProfileLoadResult
            {
                ok = false, code = ResponseCodes.PROFILE_INVALID, message = "custom invalid"
            };
            PolicyRegistry.RegisterAdapter(() => fake, "host-bad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.PROFILE_INVALID, response);
        }

        // ---------- Consistency validation ----------

        [Test]
        public void CustomAdapter_TestScenePrefixMismatch_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.adapterPrefixOverride = "Assets/OtherPrefix_";
            PolicyRegistry.RegisterAdapter(() => fake, "host-mismatch");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\",\"requestId\":\"cons-1\"}");
            StringAssert.Contains("\"ok\":false", response);
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
            StringAssert.Contains("testScenePrefix", response);
        }

        [Test]
        public void CustomAdapter_TestAssetRootMismatch_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.profile.testAssetRoot = "Assets/AI_Production_Test";
            fake.adapterRootOverride = "Assets/OtherTestRoot";
            PolicyRegistry.RegisterAdapter(() => fake, "host-mismatch");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
            StringAssert.Contains("testAssetRoot", response);
        }

        [Test]
        public void CustomAdapter_ProbeScriptMismatch_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.profile.probeScriptPath = "Assets/Scripts/Probe.cs";
            fake.adapterProbeOverride = "Assets/Scripts/Other.cs";
            PolicyRegistry.RegisterAdapter(() => fake, "host-mismatch");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
            StringAssert.Contains("probeScriptPath", response);
        }

        [Test]
        public void CustomAdapter_ProfileWithBroadRoot_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.profile.testAssetRoot = "Assets";
            PolicyRegistry.RegisterAdapter(() => fake, "host-broad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
        }

        [Test]
        public void CustomAdapter_ClaimsProtectedButClassifiesAsTest_IsAdapterInvalid()
        {
            var fake = NewFake();
            fake.profile.protectedScenes = new[] { "Assets/Scenes/AI_Test_Keep.unity" };
            fake.profile.testScenePrefix = "Assets/Scenes/AI_Test_";
            fake.violateProtectedRule = true;
            PolicyRegistry.RegisterAdapter(() => fake, "host-bad");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.scene.dirtyStatus\"}");
            StringAssert.Contains(ResponseCodes.ADAPTER_INVALID, response);
            StringAssert.Contains("protectedScenes", response);
        }

        // ---------- Entry-point consistency ----------

        [Test]
        public void MenuProcessRequest_UsesRegisteredAdapterPaths()
        {
            var fake = NewFake();
            Directory.CreateDirectory(fake.WorkDir);
            File.WriteAllText(fake.RequestFile,
                "{\"op\":\"ai.log.append\",\"requestId\":\"menu-1\",\"text\":\"via-menu\"}",
                new UTF8Encoding(false));
            PolicyRegistry.RegisterAdapter(() => fake, "host-menu");

            AIProductionMenu.ProcessRequest();

            Assert.IsTrue(File.Exists(fake.ResponseFile), "response must be written to the registered adapter path");
            string response = File.ReadAllText(fake.ResponseFile);
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("menu-1", response);
            Assert.IsTrue(File.Exists(fake.LogFile));
        }

        [Test]
        public void MenuProcessRequest_WhenAdapterUnavailable_DoesNotWriteAnything()
        {
            PolicyRegistry.RegisterAdapter(() => { throw new Exception("init failure"); }, "host-menu-bad");
            // Must not throw and must not write default project paths.
            AIProductionMenu.ProcessRequest();
            Assert.IsInstanceOf<UnavailablePolicyAdapter>(ProjectPaths.Default);
        }

        [Test]
        public void MenuStatusSummary_ReportsPolicyAdapterAndUsesRegisteredAdapter()
        {
            var fake = NewFake();
            Directory.CreateDirectory(fake.WorkDir);
            PolicyRegistry.RegisterAdapter(() => fake, "host-status");

            AIProductionMenu.StatusSummary();

            Assert.IsTrue(File.Exists(fake.ResponseFile));
            string response = File.ReadAllText(fake.ResponseFile);
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"policyAdapter\"", response);
            StringAssert.Contains("CustomRegistered", response);
            StringAssert.Contains("host-status", response);
        }

        [Test]
        public void AuditRecovery_Reconcile_ThroughRegistry_UsesRegisteredAdapterLog()
        {
            var fake = NewFake();
            Directory.CreateDirectory(fake.LogDir);
            string pending = AuditRecovery.PendingPathFor(fake.LogFile);
            string err;
            Assert.IsTrue(AuditRecovery.TryWritePending(pending, "rec-1", "ai.test.cleanup", "{}", "{}", out err));
            PolicyRegistry.RegisterAdapter(() => fake, "host-recovery");

            bool reconciled = AuditRecovery.Reconcile(ProjectPaths.Default);
            Assert.IsTrue(reconciled);
            Assert.IsTrue(File.Exists(fake.LogFile));
            StringAssert.Contains("INTERRUPTED", File.ReadAllText(fake.LogFile));
        }

        [Test]
        public void SelfCheck_ReportsAdapterTypeAndSource()
        {
            var fake = NewFake();
            PolicyRegistry.RegisterAdapter(() => fake, "host-selfcheck");

            string response = AiProductionCore.Execute(ProjectPaths.Default,
                "{\"op\":\"ai.selfcheck\",\"requestId\":\"sc-reg\"}");
            StringAssert.Contains("\"ok\":true", response);
            StringAssert.Contains("\"name\":\"policyAdapter\",\"ok\":true", response);
            StringAssert.Contains(typeof(FakeAdapter).FullName.Replace("\\", "\\\\"), response);
            StringAssert.Contains("host-selfcheck", response);
            StringAssert.Contains("\"status\":\"CustomRegistered\"", response);
        }

        // ---------- Untrusted input isolation ----------

        [Test]
        public void RequestJson_CannotRegisterOrSwitchAdapter()
        {
            string request = "{\"op\":\"ai.log.append\",\"requestId\":\"untrusted-1\"," +
                             "\"adapter\":\"Evil\",\"policy\":{\"protectedScenes\":[]}," +
                             "\"profilePath\":\"C:/evil.json\",\"text\":\"x\"}";
            string response;
            PolicyRegistry.RegisterAdapter(() => NewFake(), "host-trusted");
            var adapterBefore = PolicyRegistry.ResolveAdapter();
            response = AiProductionCore.Execute(adapterBefore, request);
            StringAssert.Contains("\"ok\":true", response);
            Assert.AreSame(adapterBefore, PolicyRegistry.ResolveAdapter());
            Assert.AreEqual("host-trusted", PolicyRegistry.Describe().Source);
        }

        [Test]
        public void DescribeAdapter_ForDirectInstance_ReportsDirectCallerProvided()
        {
            var direct = new FakeAdapter(_root, "direct");
            var info = PolicyRegistry.DescribeAdapter(direct);
            Assert.AreEqual(PolicyAdapterStatus.DirectCallerProvided, info.Status);
            Assert.IsTrue(info.IsUsable);
            Assert.AreEqual(typeof(FakeAdapter).FullName, info.AdapterType);
        }

        // ---------- Fake adapter ----------

        private class FakeAdapter : IProjectAdapter
        {
            private readonly string _root;
            public ProjectProfile profile = new ProjectProfile();
            public Func<ProfileLoadResult> loadOverride;
            public Action onLoad;
            public string adapterPrefixOverride;
            public string adapterRootOverride;
            public string adapterProbeOverride;
            public bool violateProtectedRule;

            public FakeAdapter(string root, string id)
            {
                _root = root;
                profile = new ProjectProfile
                {
                    schemaVersion = 1,
                    projectId = "fake-" + id,
                    protectedScenes = new string[0],
                    testScenePrefix = "Assets/Scenes/AI_Test_",
                    testAssetRoot = "Assets/AI_Production_Test",
                    probeScriptPath = "Assets/Scripts/AI_Test_Probe.cs",
                    cleanupFallbackScenes = new[] { "Assets/Scenes/Main.unity" },
                    allowedDiscardPrefixes = new[] { "Assets/Scenes/AI_Test_" },
                    allowedBuildSettingsRemovePrefixes = new[] { "Assets/Scenes/AI_Test_" },
                    workDir = Path.Combine(root, ".ai-work"),
                    logDir = Path.Combine(root, ".ai-logs"),
                    requestFile = Path.Combine(root, ".ai-work", "ai_request.json"),
                    responseFile = Path.Combine(root, ".ai-work", "ai_response.json"),
                    logFile = Path.Combine(root, ".ai-logs", "operations.jsonl")
                };
            }

            public string ProjectRoot { get { return _root; } }
            public string WorkspaceRoot { get { return _root; } }

            public ProfileLoadResult LoadProfile()
            {
                if (onLoad != null) onLoad();
                if (loadOverride != null) return loadOverride();
                return new ProfileLoadResult
                {
                    ok = true,
                    code = ResponseCodes.OK,
                    message = "OK",
                    profile = profile,
                    profilePath = "fake-profile"
                };
            }

            public bool IsProtectedScene(string path)
            {
                if (profile.protectedScenes != null)
                    foreach (string s in profile.protectedScenes)
                        if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            public bool IsAllowedDiscardScene(string path)
            {
                if (path == null) return false;
                if (IsProtectedScene(path)) return false;
                if (profile.allowedDiscardPrefixes != null)
                    foreach (string p in profile.allowedDiscardPrefixes)
                        if (!string.IsNullOrEmpty(p) && path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            public bool IsAllowedBuildSettingsRemove(string path)
            {
                if (path == null) return false;
                if (IsProtectedScene(path)) return false;
                if (profile.allowedBuildSettingsRemovePrefixes != null)
                    foreach (string p in profile.allowedBuildSettingsRemovePrefixes)
                        if (!string.IsNullOrEmpty(p) && path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            public bool IsTestScenePath(string path)
            {
                if (string.IsNullOrEmpty(path)) return false;
                string prefix = TestScenePrefix;
                if (string.IsNullOrEmpty(prefix)) return false;
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) return false;
                if (!violateProtectedRule && IsProtectedScene(path)) return false;
                return true;
            }

            public string TestScenePrefix { get { return adapterPrefixOverride ?? profile.testScenePrefix; } }
            public string TestAssetRoot { get { return adapterRootOverride ?? profile.testAssetRoot; } }
            public string ProbeScriptPath { get { return adapterProbeOverride ?? profile.probeScriptPath; } }
            public string[] CleanupFallbackScenes { get { return profile.cleanupFallbackScenes ?? new string[0]; } }
            public string WorkDir { get { return profile.workDir; } }
            public string LogDir { get { return profile.logDir; } }
            public string RequestFile { get { return profile.requestFile; } }
            public string ResponseFile { get { return profile.responseFile; } }
            public string LogFile { get { return profile.logFile; } }
            public string SessionStatePrefix { get { return "AIProduction.fake."; } }
        }
    }
}
