using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using MRS.Core.Diary;
using MRS.Core.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MRS.Tests.Core
{
    /// <summary>
    /// TG-DEV-05 WP-A1：存档覆盖路径与导出路径安全。
    ///
    /// 全部夹具位于系统临时目录、使用虚构数据；不进入 Play Mode，
    /// 不读取/扫描/哈希/修改真实玩家存档，只把 Application.persistentDataPath 当作字符串边界比较。
    /// </summary>
    [TestFixture]
    public class SaveSafetyTests
    {
        private string _tempRoot;
        private readonly List<string> _created = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(),
                "TG_DEV05_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            _created.Add(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = null;
        }

        [TearDown]
        public void TearDown()
        {
            SaveSystem.SlotRootOverrideForTests = null;
            ClearAuthority();
            foreach (string path in _created)
            {
                try { if (Directory.Exists(path)) Directory.Delete(path, true); }
                catch { /* 清理失败不污染断言 */ }
            }
            _created.Clear();
        }

        private string NewTempSubdir()
        {
            string dir = Path.Combine(_tempRoot, "sub_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            _created.Add(dir);
            return dir;
        }

        private static SaveSystem NewAuthority(GameObject go)
        {
            var save = go.AddComponent<SaveSystem>();
            var p = typeof(SaveSystem).GetProperty("Instance");
            p?.GetSetMethod(true)?.Invoke(null, new object[] { save });
            return save;
        }

        private static void ClearAuthority()
        {
            var p = typeof(SaveSystem).GetProperty("Instance");
            p?.GetSetMethod(true)?.Invoke(null, new object[] { null });
        }

        // ============ 路径策略：合法/非法输入 ============

        [Test]
        public void IsolationRoot_LegalTempSubdir_Accepted()
        {
            string dir = NewTempSubdir();
            bool ok = SavePathPolicy.TryValidateIsolationRoot(dir, out string normalized, out string reason);
            Assert.That(ok, Is.True, reason);
            Assert.That(normalized, Is.EqualTo(Path.GetFullPath(dir)));
            Assert.That(SavePathPolicy.HasReparsePointInChain(dir), Is.False);
        }

        [Test]
        public void IsolationRoot_ProjectSourceAndRealSaveRoot_Rejected()
        {
            // 只读地把路径当字符串边界比较，不读取任何真实存档内容。
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Path.GetDirectoryName(Application.dataPath), out _, out _), Is.False,
                "项目源码目录不得作为覆盖根");
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Application.dataPath, out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Application.persistentDataPath, out _, out _), Is.False,
                "真实玩家存档目录不得作为覆盖根");
        }

        [Test]
        public void IsolationRoot_MalformedAndMissing_Rejected()
        {
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(null, out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot("", out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot("   ", out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot("relative/path", out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Path.Combine(_tempRoot, "missing"), out _, out _), Is.False);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                _tempRoot + "\0tail", out _, out _), Is.False);
        }

        [Test]
        public void IsolationRoot_JunctionChain_Rejected()
        {
            string token = Guid.NewGuid().ToString("N");
            string target = Path.Combine(_tempRoot, "target_" + token);
            string junction = Path.Combine(_tempRoot, "link_" + token);
            Directory.CreateDirectory(target);
            _created.Add(target);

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
                if (process.ExitCode != 0) Assert.Ignore("当前环境无法创建 junction 夹具");
            }

            try
            {
                Assert.That(SavePathPolicy.HasReparsePointInChain(junction), Is.True);
                Assert.That(SavePathPolicy.TryValidateIsolationRoot(junction, out _, out _), Is.False);
            }
            finally
            {
                // 非递归删除，避免递归删除跟随 junction 误伤目标目录。
                try { if (Directory.Exists(junction)) Directory.Delete(junction, false); }
                catch { }
            }
        }

        // ============ override setter：生命周期与 fail-closed ============

        [Test]
        public void OverrideSetter_LegalValue_RoundTrips()
        {
            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.EqualTo(Path.GetFullPath(dir)));

            SaveSystem.SlotRootOverrideForTests = null;
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.Null);
        }

        [Test]
        public void OverrideSetter_IllegalValues_FailClosed()
        {
            LogAssert.Expect(LogType.Error, new Regex("^\\[Save\\] 拒绝测试存档覆盖路径"));
            Assert.Throws<ArgumentException>(() =>
                SaveSystem.SlotRootOverrideForTests = Application.persistentDataPath);
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.Null,
                "非法赋值必须保持原值，绝不静默回退真实存档");

            LogAssert.Expect(LogType.Error, new Regex("^\\[Save\\] 拒绝测试存档覆盖路径"));
            Assert.Throws<ArgumentException>(() =>
                SaveSystem.SlotRootOverrideForTests = Path.GetDirectoryName(Application.dataPath));
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.Null);

            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            LogAssert.Expect(LogType.Error, new Regex("^\\[Save\\] 拒绝测试存档覆盖路径"));
            Assert.Throws<ArgumentException>(() => SaveSystem.SlotRootOverrideForTests = "relative/path");
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.EqualTo(Path.GetFullPath(dir)),
                "非法赋值不得覆盖既有合法隔离根");
        }

        // ============ 写盘前最终校验与 Schema v3 兼容 ============

        [Test]
        public void Save_LegalOverride_WritesAndLoadsSchemaV3()
        {
            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            var go = new GameObject("SaveSafetyAuthority");
            try
            {
                var save = NewAuthority(go);
                save.Current.gameDay = 7;
                save.Current.playerName = "虚构测试名";

                Assert.That(save.Save(0), Is.True, "合法覆盖根应正常写入");
                string path = Path.Combine(dir, "save_0.json");
                Assert.That(File.Exists(path), Is.True);

                save.Current.gameDay = -1;
                Assert.That(save.Load(0), Is.True, "Schema v3 存档应能往返读取");
                Assert.That(save.Current.gameDay, Is.EqualTo(7));
                Assert.That(save.Current.playerName, Is.EqualTo("虚构测试名"));
                Assert.That(save.Current.schemaVersion, Is.EqualTo(SaveData.CURRENT_SCHEMA_VERSION));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                ClearAuthority();
            }
        }

        [Test]
        public void Save_TamperedOverrideRoot_RejectsWriteWithoutFallback()
        {
            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            var go = new GameObject("SaveSafetyTamperedAuthority");
            try
            {
                var save = NewAuthority(go);
                Directory.Delete(dir, true); // 模拟隔离目录被移除/替换

                LogAssert.Expect(LogType.Error, new Regex("^\\[Save\\] 存档覆盖根安全校验失败"));
                LogAssert.Expect(LogType.Error, new Regex("^\\[Save\\] 槽位 0 目标路径安全校验失败"));
                Assert.That(save.Save(0), Is.False,
                    "覆盖根失效时必须拒绝写盘，绝不回退到真实存档目录");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                ClearAuthority();
            }
        }

        // ============ 导出隔离 ============

        [Test]
        public void ExportToFile_WithOverride_WritesOnlyToIsolatedRoot()
        {
            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            var save = new SaveData();
            save.diary.Add(new SaveData.DiaryEntry { day = 1, text = "虚构日记文本", mood = "calm" });

            string path = LifeSummaryGenerator.ExportToFile(save);
            Assert.That(path, Is.EqualTo(Path.Combine(dir, "life_summary.txt")),
                "隔离会话中的导出不得写真实玩家存档目录");
            Assert.That(File.Exists(path), Is.True);
            Assert.That(File.ReadAllText(path), Does.Contain("虚构日记文本"));
        }

        [Test]
        public void ExportToFile_TamperedOverrideRoot_Rejects()
        {
            string dir = NewTempSubdir();
            SaveSystem.SlotRootOverrideForTests = dir;
            Directory.Delete(dir, true);

            string path = LifeSummaryGenerator.ExportToFile(new SaveData());
            Assert.That(path, Is.Empty, "覆盖根校验失败时导出必须拒绝");
        }

        // ============ 门禁写盘前复核的静态契约 ============

        [Test]
        public void GateSource_AutoSavePrechecksIsolationState()
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath,
                "_Project/Scripts/MRS.EditorTools/Editor/TGArt19SaveIsolationGate.cs"));
            Assert.That(source, Does.Contain("受控保存前目录状态复核失败"),
                "普通受控保存路径须在 AutoSave 前复核目录物理状态");
            Assert.That(source, Does.Contain("受控保存前隔离目录状态复核失败"),
                "动态视觉保存路径须在 AutoSave 前复核目录物理状态");
            Assert.That(source, Does.Contain(
                "if (!PreEntryCancellationRuntimeVerified || !_strictGuardLogicSelfTestsPassed)"),
                "Play Mode 硬阻断不得被本轮加固移除");
        }
    }
}
