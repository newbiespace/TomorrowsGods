using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using MRS.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// CLEAN-07：TG-ART-19/20/21/22 Editor 安全门禁的纯逻辑与静态契约测试。
    /// 不进入 Play Mode，不读取/复制/哈希真实玩家存档，不调用 CaptureBaseline 或 VerifySnapshotOnly。
    /// </summary>
    public class TGArt19SaveIsolationGateEditModeTests
    {
        private const string IsolationPrefix = "TG_ART19_SAVE_ISOLATION_";
        private string _tempRoot;
        private readonly List<string> _createdPaths = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(),
                "TG_ART19_TEST_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _createdPaths)
            {
                TryDelete(path, true);
            }
            _createdPaths.Clear();
            TryDelete(_tempRoot, true);
        }

        private static void TryDelete(string path, bool recursive)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive);
            }
            catch (Exception)
            {
                // 清理失败不污染断言；夹具均位于系统临时目录或隔离 worktree 根目录。
            }
        }

        private static MethodInfo GateMethod(string name)
        {
            MethodInfo method = typeof(TGArt19SaveIsolationGate).GetMethod(
                name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "缺少私有静态方法: " + name);
            return method;
        }

        private static object Invoke(string name, params object[] args)
        {
            return GateMethod(name).Invoke(null, args ?? new object[0]);
        }

        private static bool InvokeBool(string name, params object[] args)
        {
            return (bool)Invoke(name, args);
        }

        private static bool AdmissionAllowed(params object[] args)
        {
            object decision = Invoke("EvaluatePlayAdmission", args);
            FieldInfo allowed = decision.GetType().GetField(
                "Allowed", BindingFlags.Public | BindingFlags.Instance);
            Assert.That(allowed, Is.Not.Null);
            return (bool)allowed.GetValue(decision);
        }

        private static string GateSource()
        {
            string[] guids = AssetDatabase.FindAssets("TGArt19SaveIsolationGate");
            string path = null;
            foreach (string guid in guids)
            {
                string candidate = AssetDatabase.GUIDToAssetPath(guid);
                if (candidate.Replace('\\', '/').EndsWith(
                        "/MRS.EditorTools/Editor/TGArt19SaveIsolationGate.cs",
                        StringComparison.OrdinalIgnoreCase))
                {
                    Assert.That(path, Is.Null, "发现多个门禁源文件");
                    path = candidate;
                }
            }
            Assert.That(path, Is.Not.Null, "未找到 TGArt19SaveIsolationGate.cs");
            return File.ReadAllText(Path.GetFullPath(path));
        }

        private string CreateIsolationDir(string token)
        {
            string dir = Path.Combine(_tempRoot, IsolationPrefix + token);
            Directory.CreateDirectory(dir);
            _createdPaths.Add(dir);
            return dir;
        }

        [Test]
        public void EditorOnlyBoundary_CompilesOnlyInEditorAssembly()
        {
            string asmdefPath = Path.Combine(Application.dataPath,
                "_Project/Scripts/MRS.EditorTools/MRS.EditorTools.asmdef");
            string asmdef = File.ReadAllText(asmdefPath);
            Assert.That(asmdef, Does.Contain("\"Editor\""), "EditorTools 程序集应限定 Editor 平台");
            Assert.That(asmdef, Does.Contain("MRS.Core"));

            string source = GateSource().Trim();
            Assert.That(source.StartsWith("#if UNITY_EDITOR", StringComparison.Ordinal), Is.True);
            Assert.That(source.EndsWith("#endif", StringComparison.Ordinal), Is.True);
        }

        [Test]
        public void TokenValidation_Accepts32HexRejectsMalformed()
        {
            Assert.That(InvokeBool("IsValidSessionToken", "0123456789abcdef0123456789abcdef"), Is.True);
            Assert.That(InvokeBool("IsValidSessionToken", "0123456789abcdef0123456789abcde"), Is.False);
            Assert.That(InvokeBool("IsValidSessionToken", "0123456789abcdef0123456789abcdeg"), Is.False);
            Assert.That(InvokeBool("IsValidSessionToken", ""), Is.False);
            Assert.That(InvokeBool("IsValidSessionToken", new object[] { null }), Is.False);
        }

        [Test]
        public void ValidIsolationDirectory_AcceptedAndIdempotent()
        {
            string token = Guid.NewGuid().ToString("N");
            string dir = CreateIsolationDir(token);
            bool first = InvokeBool("IsValidIsolationDirectory", dir, token);
            bool second = InvokeBool("IsValidIsolationDirectory", dir, token);
            Assert.That(first, Is.True);
            Assert.That(second, Is.True, "重复校验必须幂等且无副作用");
            Assert.That(Directory.Exists(dir), Is.True);
        }

        [Test]
        public void IsolationDirectory_InvalidTokenRejected()
        {
            string token = Guid.NewGuid().ToString("N");
            string dir = CreateIsolationDir(token);
            Assert.That(InvokeBool("IsValidIsolationDirectory", dir, "invalid-token"), Is.False);
            Assert.That(InvokeBool("IsValidIsolationDirectory", dir, token), Is.True);
        }

        [Test]
        public void IsolationDirectory_MissingRejected()
        {
            string token = Guid.NewGuid().ToString("N");
            string missing = Path.Combine(_tempRoot, IsolationPrefix + token);
            Assert.That(Directory.Exists(missing), Is.False);
            Assert.That(InvokeBool("IsValidIsolationDirectory", missing, token), Is.False);
        }

        [Test]
        public void IsolationDirectory_RepoInternalRejected()
        {
            string token = Guid.NewGuid().ToString("N");
            string repoRoot = Path.GetDirectoryName(Application.dataPath);
            string insideRepo = Path.Combine(repoRoot, IsolationPrefix + token);
            Directory.CreateDirectory(insideRepo);
            _createdPaths.Add(insideRepo);
            Assert.That(InvokeBool("IsValidIsolationDirectory", insideRepo, token), Is.False);
        }

        [Test]
        public void IsolationDirectory_JunctionChainRejected()
        {
            string token = Guid.NewGuid().ToString("N");
            string name = IsolationPrefix + token;
            string target = Path.Combine(_tempRoot, "target_" + token);
            string junction = Path.Combine(_tempRoot, name);
            Directory.CreateDirectory(target);

            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                Arguments = "-NoProfile -NonInteractive -Command \"" +
                            "New-Item -ItemType Junction -Path '" + junction + "' -Target '" + target +
                            "' | Out-Null\""
            };
            using (Process process = Process.Start(psi))
            {
                Assert.That(process, Is.Not.Null, "无法启动 junction 夹具进程");
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Assert.Ignore("当前环境无法创建 junction 夹具");
                }
            }

            _createdPaths.Add(junction);
            Assert.That(InvokeBool("HasReparsePointInChain", junction), Is.True);
            Assert.That(InvokeBool("IsValidIsolationDirectory", junction, token), Is.False);
        }

        [Test]
        public void ReparseChain_FailClosedOnUnknownPath()
        {
            string missing = Path.Combine(_tempRoot, "does_not_exist_" + Guid.NewGuid().ToString("N"));
            Assert.That(InvokeBool("HasReparsePointInChain", missing), Is.True);
        }

        [Test]
        public void PlayAdmission_AllFailClosedCases()
        {
            Assert.That(AdmissionAllowed(false, false, false, false, false, false), Is.True);
            Assert.That(AdmissionAllowed(true, false, false, false, false, false), Is.False);
            Assert.That(AdmissionAllowed(true, true, true, false, true, false), Is.False);
            Assert.That(AdmissionAllowed(true, true, true, true, false, false), Is.False);
            Assert.That(AdmissionAllowed(true, true, true, true, true, false), Is.False);
            Assert.That(AdmissionAllowed(false, true, true, false, true, false), Is.False);
            Assert.That(AdmissionAllowed(true, true, true, true, true, true), Is.True);
        }

        [Test]
        public void DisarmGuard_RequiresCleanState()
        {
            Assert.That(InvokeBool("CanDisarmStrictGuard", false, false, false, false, false, false), Is.True);
            Assert.That(InvokeBool("CanDisarmStrictGuard", true, false, false, false, false, false), Is.False);
            Assert.That(InvokeBool("CanDisarmStrictGuard", false, true, false, false, false, false), Is.False);
            Assert.That(InvokeBool("CanDisarmStrictGuard", false, false, true, false, false, false), Is.False);
            Assert.That(InvokeBool("CanDisarmStrictGuard", false, false, false, false, true, false), Is.False);
            Assert.That(InvokeBool("CanDisarmStrictGuard", false, false, false, false, false, true), Is.False);
        }

        [Test]
        public void PlayModePrecondition_EntryCancellationStillRuntimeUnverified()
        {
            FieldInfo field = typeof(TGArt19SaveIsolationGate).GetField(
                "PreEntryCancellationRuntimeVerified", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(field, Is.Not.Null);
            Assert.That((bool)field.GetValue(null), Is.False,
                "未运行时验证前不得允许自动进入 Play Mode");
            Assert.That(GateSource(), Does.Contain(
                "if (!PreEntryCancellationRuntimeVerified || !_strictGuardLogicSelfTestsPassed)"));
        }

        [Test]
        public void StaticCallbacks_UnsubscribeBeforeSubscribe()
        {
            string source = GateSource();
            Assert.That(source, Does.Contain("EditorApplication.playModeStateChanged -="));
            Assert.That(source, Does.Contain("EditorApplication.playModeStateChanged +="));
            Assert.That(source, Does.Contain("EditorApplication.update -="));
            Assert.That(source, Does.Contain("EditorApplication.update +="));
        }

        [Test]
        public void GateSource_HasNoDeleteOperations()
        {
            string source = GateSource();
            Assert.That(source, Does.Not.Contain("Directory.Delete"));
            Assert.That(source, Does.Not.Contain("File.Delete"));
            Assert.That(source, Does.Contain("SessionState.EraseString(SessionDirKey)"));
            Assert.That(source, Does.Contain("SessionState.EraseString(SessionTokenKey)"));
            Assert.That(source, Does.Contain("SessionState.EraseBool(SessionActiveKey)"));
        }

        [Test]
        public void WriteEvidence_WriteFailureIsCapturedWithoutThrowing()
        {
            FieldInfo field = typeof(TGArt19SaveIsolationGate).GetField(
                "_isolationDir", BindingFlags.NonPublic | BindingFlags.Static);
            string original = (string)field.GetValue(null);
            string badDir = Path.Combine(_tempRoot, "missing_evidence_root");
            field.SetValue(null, badDir);
            try
            {
                Assert.DoesNotThrow(() =>
                    GateMethod("WriteEvidence").Invoke(null, new object[] { "probe.txt", "body" }));
            }
            finally
            {
                field.SetValue(null, original);
            }
        }

        [Test]
        public void EvidenceFormat_DoesNotSerializeSaveContent()
        {
            string source = GateSource();
            Assert.That(source, Does.Not.Contain("JsonUtility.ToJson"));
            Assert.That(source, Does.Not.Contain("ToCloudJson"));
            Assert.That(source, Does.Contain("FileSha256"));
            Assert.That(source, Does.Contain("SAFE_FILE="));
        }
    }
}
