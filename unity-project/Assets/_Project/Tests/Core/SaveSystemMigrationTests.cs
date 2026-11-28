using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using MRS.Core.Save;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 存档系统单测（EditMode）。
    ///
    /// 护城河目标：未来改 SaveData 字段 / 加版本时，下面这些不变量能在 CI 或本地跑测试时立刻报警：
    ///  1) v1→v2 迁移必须补全所有 null 字段（string→""、List/Dictionary→非空）、dust 归零，否则读档成功却随后空引用或继承错误值。
    ///  2) v2→v3 与当前版本迁移不得改写已有 dust 值。
    ///  3) 损坏 / 非法的 JSON 进入 Load 时，必须安全降级（返回 false、绝不抛异常、不动 Current）。
    ///
    /// 迁移逻辑通过抽出的纯静态类 <see cref="SaveMigrations"/> 驱动，无需构造 MonoBehaviour。
    /// 损坏 JSON 通过真实文件 + SaveSystem.Load 的公共路径验证 —— 但文件位于
    /// SlotRootOverrideForTests 指向的隔离临时目录，绝不备份/覆盖/还原真实玩家存档（C-14-R2）。
    /// </summary>
    [TestFixture]
    public class SaveSystemMigrationTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(),
                "TG_C14R2_MIG_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;
        }

        [TearDown]
        public void TearDown()
        {
            SaveSystem.SlotRootOverrideForTests = null;
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 临时目录清理失败不影响用例结果 */ }
            _tempRoot = null;
        }

        // =========================================================
        //  不变量 1：v1 → v2 迁移补全 null 字段
        // =========================================================
        [Test]
        public void V1ToV2_FillsAllNullFields()
        {
            // 模拟一份「JSON 里完全没有 v2 字段」的老存档反序列化结果：
            // string 字段为 null、集合为 null、新增标量取类型默认。
            var data = new SaveData
            {
                schemaVersion = 1,
                chapterId = "ch1",
                playerName = null,
                playerPronoun = null,
                avatarId = null,
                fragmentId = null,
                fragmentEntryAnchor = null,
                dust = 99,
                unlockedCodex = null,
                resolvedKnots = null,
                diary = null,
                relations = null,
            };

            var migrators = new Dictionary<int, Action<SaveData>>();
            SaveMigrations.RegisterBuiltins(migrators);
            SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION);

            // 版本推进到位
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, data.schemaVersion, "迁移后版本应=当前版本");

            // 字符串字段：必须是 ""（可被任何字符串操作安全使用），而非 null
            Assert.AreEqual("", data.playerName, "playerName 应补全为 \"\" 而非 null");
            Assert.AreEqual("", data.playerPronoun);
            Assert.AreEqual("", data.avatarId);
            Assert.AreEqual("", data.fragmentId);
            Assert.AreEqual("", data.fragmentEntryAnchor);
            Assert.AreEqual("ch1", data.chapterId, "原有非空字段也不得被迁移改写/清空");

            // 标量默认值：v1 不存在 dust，即使输入对象残留错误值也必须归零。
            Assert.AreEqual(0, data.dust, "v1 老档迁移后 dust 必须为默认值 0");
            Assert.IsFalse(data.isInsideFragment);

            // 集合字段：必须非空，否则后续写入会空引用
            Assert.IsNotNull(data.unlockedCodex, "unlockedCodex 不得为 null");
            Assert.IsNotNull(data.resolvedKnots, "resolvedKnots 不得为 null");
            Assert.IsNotNull(data.diary, "diary 不得为 null");
            Assert.IsNotNull(data.relations, "relations(Dictionary) 不得为 null");
        }

        [Test]
        public void V1ToV2_PreservesExistingNonNullFields()
        {
            // 迁移只补缺失字段，绝不动已有数据
            var data = new SaveData
            {
                schemaVersion = 1,
                chapterId = "ch1",
                playerName = "小明",
                courage = 30,
                unlockedCodex = new List<string> { "codex_a" },
                relations = new Dictionary<string, int> { ["npc_xiaoman"] = 2 },
            };

            var migrators = new Dictionary<int, Action<SaveData>>();
            SaveMigrations.RegisterBuiltins(migrators);
            SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION);

            Assert.AreEqual("小明", data.playerName, "已有 playerName 必须保留");
            Assert.AreEqual(30, data.courage, "五维等已有数值必须保留");
            Assert.AreEqual(1, data.unlockedCodex.Count, "已有列表内容必须保留");
            Assert.IsTrue(data.relations.ContainsKey("npc_xiaoman"), "已有关系字典内容必须保留");
        }

        [Test]
        public void V2ToV3_PreservesDust()
        {
            var data = new SaveData
            {
                schemaVersion = 2,
                chapterId = "ch1",
                chapterStepId = null,
                dust = 17,
            };

            var migrators = new Dictionary<int, Action<SaveData>>();
            SaveMigrations.RegisterBuiltins(migrators);
            SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION);

            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, data.schemaVersion);
            Assert.AreEqual(17, data.dust, "v2 升级到 v3 不得丢失已有心尘");
            Assert.AreEqual("", data.chapterStepId, "v2 缺步骤字段时应补空串");
        }

        [Test]
        public void AlreadyCurrentVersion_NoOp()
        {
            // 当前版本存档再跑一次迁移，必须是空操作（不改写、不丢字段）
            var data = new SaveData
            {
                schemaVersion = SaveData.CURRENT_SCHEMA_VERSION,
                playerName = "阿萤",
                dust = 13,
            };

            var migrators = new Dictionary<int, Action<SaveData>>();
            SaveMigrations.RegisterBuiltins(migrators);
            SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION);

            Assert.AreEqual("阿萤", data.playerName, "当前版本迁移不应改写既有字段");
            Assert.AreEqual(13, data.dust, "当前 v3 迁移空操作应保留心尘");
        }

        [Test]
        public void MissingMigrator_DegradesGracefully_NotThrows()
        {
            // 中间版本漏登迁移器时，最坏是字段没补全，但不许崩溃 / 不许抛异常
            var data = new SaveData { schemaVersion = 1, playerName = null };

            // 故意只给一个不存在的起始版本，跳过 v1 的迁移器
            var migrators = new Dictionary<int, Action<SaveData>>();
            Assert.DoesNotThrow(() => SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION));
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, data.schemaVersion, "即便缺迁移器，版本号仍应推进到目标");
        }

        // =========================================================
        //  不变量 2：损坏 JSON 安全降级（隔离临时目录）
        // =========================================================

        private string SlotPath(int slot)
            => Path.Combine(_tempRoot, slot == 0 ? "save_0.json" : $"save_{slot}.json");

        [Test]
        public void Load_CorruptedJson_ReturnsFalse_NoThrow_KeepsCurrent()
        {
            int slot = 0;
            string path = SlotPath(slot);

            GameObject go = null;
            try
            {
                // 写入一段彻底非法的 JSON 到隔离目录（真实玩家存档不受影响）
                File.WriteAllText(path, "{ this is : not valid json ,,, ");

                go = new GameObject("TestSaveSystem");
                var ss = go.AddComponent<SaveSystem>();

                // Load 在损坏输入下会按设计记录一条 Error 日志（这是"安全降级"的一部分），
                // 用 LogAssert 显式认领，避免被 NUnit 的"意外日志"检查判失败。
                LogAssert.Expect(LogType.Error, new Regex("\\[Save\\] 读档失败"));

                bool result = false;
                Assert.DoesNotThrow(() => { result = ss.Load(slot); },
                    "损坏 JSON 进入 Load 绝不应抛出任何异常");
                Assert.IsFalse(result, "损坏 JSON 应被安全降级为加载失败（返回 false）");

                // 加载失败时 Current 不应被替换 / 弄脏
                Assert.IsNotNull(ss.Current, "加载失败后 Current 仍应可用");
                Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, ss.Current.schemaVersion,
                    "加载失败不应篡改 Current 的 schemaVersion");
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Load_EmptyFile_ReturnsFalse_NoThrow()
        {
            int slot = 0;
            string path = SlotPath(slot);

            GameObject go = null;
            try
            {
                File.WriteAllText(path, ""); // 空文件（隔离目录）
                go = new GameObject("TestSaveSystem2");
                var ss = go.AddComponent<SaveSystem>();

                bool result = false;
                Assert.DoesNotThrow(() => { result = ss.Load(slot); });
                Assert.IsFalse(result, "空文件应被安全降级为加载失败");
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
