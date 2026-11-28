using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using MRS.Core.Chapter;
using MRS.Core.Resonance;
using MRS.Core.Save;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 存档持久化专项（TG-DEV-C-14）。
    ///
    /// 全部 Save/Load 都重定向到 <see cref="SaveSystem.SlotRootOverrideForTests"/> 指向的
    /// 临时目录，绝不触碰真实玩家存档（C-12-R3 的 save_0/1/auto 保持原样）。
    ///
    /// 覆盖 T1~T12：
    ///  T1 重复 SaveSystem：只有权威实例执行有效自动保存；
    ///  T2 章节步骤保存与恢复：推进到非初始步骤，重建静态状态后读档恢复；
    ///  T3 共鸣胜利保存与恢复：合法写入 resolvedKnots、去重、往返恢复；
    ///  T4 自动存档完整性：自动槽含章节/日期/区域/层/位置/心尘字段；
    ///  T5 旧档兼容：v2 样本安全迁移，step 回填空串不误重置；
    ///  T6 手动存档不退化；
    ///  T7 章节终态：finale 后保存恢复不回退到 surface_chat；
    ///  T8~T12 心尘 JSON/存档往返、v1/v2 迁移、v3 保持及有效边界。
    /// </summary>
    [TestFixture]
    public class SavePersistenceTests
    {
        private string _tempRoot;
        private readonly List<GameObject> _spawned = new List<GameObject>();

        // 反射句柄：这些是引擎内部重置点，仅测试驱动用，不新增生产 API。
        private static readonly BindingFlags StaticNonPublic =
            BindingFlags.Static | BindingFlags.NonPublic;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "TG_C14_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            // 把静态单例 / 章节步骤归零，保证用例之间互不污染。
            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _spawned.Clear();

            SaveSystem.SlotRootOverrideForTests = null;
            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));

            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 临时目录清理失败不影响用例结果 */ }
        }

        private static void InvokeReset(Type t)
        {
            var m = t.GetMethod("ResetStatics", StaticNonPublic);
            m?.Invoke(null, null);
        }

        /// <summary>Current 是 private set，用反射模拟"重建一份干净运行时状态"。</summary>
        private static void ResetCurrent(SaveSystem save)
        {
            var p = typeof(SaveSystem).GetProperty("Current");
            p?.GetSetMethod(true)?.Invoke(save, new object[] { new SaveData() });
        }

        /// <summary>
        /// 驱动 SaveStateBridge.Apply：真实链路是 SaveSystem.Load → OnAfterLoad → Apply → RestoreStep。
        /// EditMode 下桥接组件靠 Update 延迟订阅、不会自动跑，这里显式触发同一入口，
        /// 验证"桥接读档恢复步骤"的真实代码路径，而非测试自造逻辑。
        /// </summary>
        private static void ApplyBridge(SaveData data)
        {
            var go = new GameObject("BridgeProbe_ShouldBeDestroyedByCaller");
            try
            {
                var bridge = go.AddComponent<MRS.Core.Save.SaveStateBridge>();
                var m = typeof(MRS.Core.Save.SaveStateBridge).GetMethod(
                    "Apply", BindingFlags.Instance | BindingFlags.NonPublic);
                m?.Invoke(bridge, new object[] { data });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// EditMode 测试域下 AddComponent 不触发 Awake（静态 Instance 保持 null）。
        /// 用反射设置 private set 的 Instance，模拟 Awake 完成单例注册后的状态。
        /// 不调用 Awake 本身：它里面的 DontDestroyOnLoad 在纯 EditMode 反射调用下非法。
        /// </summary>
        private static void SetInstance(SaveSystem save)
        {
            var p = typeof(SaveSystem).GetProperty("Instance");
            p?.GetSetMethod(true)?.Invoke(null, new object[] { save });
        }

        private SaveSystem NewAuthority()
        {
            var go = new GameObject("AuthoritySave");
            _spawned.Add(go);
            var save = go.AddComponent<SaveSystem>();
            SetInstance(save);

            // EditMode 下 AddComponent 不触发 Awake；显式登记真实内置迁移链，
            // 使 Legacy v1/v2 用例覆盖生产迁移代码，而不是只靠类型默认值碰巧通过。
            var register = typeof(SaveSystem).GetMethod(
                "RegisterBuiltinMigrators", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(register, "SaveSystem 应保留内置迁移链注册入口");
            register.Invoke(save, null);
            return save;
        }

        private static string SlotPath(int slot)
            => Path.Combine(SaveSystem.SlotRootOverrideForTests,
                slot == 3 ? "save_auto.json" : $"save_{slot}.json");

        // ============ T1：重复 SaveSystem ============
        [Test]
        public void T1_DuplicateSaveSystem_OnlyAuthorityAutoSaves()
        {
            var authority = NewAuthority();
            Assert.AreSame(authority, SaveSystem.Instance, "首个实例应成为权威单例");

            var dupGo = new GameObject("DuplicateSave");
            _spawned.Add(dupGo);
            var dup = dupGo.AddComponent<SaveSystem>();

            Assert.AreNotSame(authority, dup);

            // ① 权威守卫：非权威实例即使被外部直接调用 AutoSave，也必须被拦住。
            //    这是关键行为断言：C-13 根因正是重复实例写出空字段 save_auto.json。
            //    在触发 Awake 销毁之前调用，避免访问已销毁对象。
            dup.AutoSave();
            Assert.IsFalse(File.Exists(SlotPath(3)), "非权威实例不得写出 save_auto.json");

            // ② 权威单例未被重复实例顶替（生产 Awake 的 Instance 守卫语义）。
            Assert.AreSame(authority, SaveSystem.Instance, "重复实例不得顶替权威单例");

            // ③ 权威实例的自动存档正常工作。
            authority.AutoSave();
            Assert.IsTrue(File.Exists(SlotPath(3)), "权威实例应能写出 save_auto.json");
        }

        // ============ T2：章节步骤保存与恢复 ============
        [Test]
        public void T2_ChapterStep_SaveAndRestore()
        {
            var save = NewAuthority();

            // 模拟"推进到非初始步骤"：通过权威公开接口设置（s_instance 为 null 时不触发场景重放）。
            Chapter1Director.RestoreStep("reflectia");
            Assert.AreEqual("reflectia", Chapter1Director.CurrentStepId);

            save.Current.chapterId = "ch1";
            save.Current.chapterStepId = Chapter1Director.CurrentStepId;
            Assert.IsTrue(save.Save(1));

            // 模拟重新初始化：清空静态步骤 + 换一份空 Current，再读档。
            InvokeReset(typeof(Chapter1Director));
            Assert.IsNull(Chapter1Director.CurrentStepId, "重建后静态步骤应为空");
            ResetCurrent(save);

            Assert.IsTrue(save.Load(1));
            Assert.AreEqual("ch1", save.Current.chapterId);
            Assert.AreEqual("reflectia", save.Current.chapterStepId);

            // 模拟桥接层 OnAfterLoad 回调，驱动真实的 RestoreStep 路径。
            ApplyBridge(save.Current);
            Assert.AreEqual("reflectia", Chapter1Director.CurrentStepId,
                "读档后章节步骤应恢复到存档记录的位置");
        }

        // ============ T3：共鸣胜利保存与恢复 ============
        [Test]
        public void T3_ResolvedKnots_SaveRestoreAndDedup()
        {
            var save = NewAuthority();

            string knotId = ResonanceWords.KnotId(KnotType.Obsession);
            Assert.AreEqual("knot_obsession", knotId, "心结 id 应稳定且符合数据字典命名");

            Chapter1Director.MarkKnotResolved(knotId);
            Chapter1Director.MarkKnotResolved(knotId); // 重复事件不应产生重复记录
            Assert.AreEqual(1, save.Current.resolvedKnots.Count, "重复事件必须去重");

            Assert.IsTrue(save.Save(2));
            ResetCurrent(save);
            Assert.IsTrue(save.Load(2));

            Assert.AreEqual(1, save.Current.resolvedKnots.Count);
            Assert.AreEqual(knotId, save.Current.resolvedKnots[0], "已解决心结应随存档恢复");
        }

        // ============ T4：自动存档完整性 ============
        [Test]
        public void T4_AutoSave_ContainsRequiredFields()
        {
            var save = NewAuthority();
            Chapter1Director.RestoreStep("fragment_c_dialogue");

            save.Current.chapterId = "ch1";
            save.Current.chapterStepId = Chapter1Director.CurrentStepId;
            save.Current.gameDay = 3;
            save.Current.areaId = "LayerSandbox";
            save.Current.currentLayer = 1;
            save.Current.playerX = 4.25f;
            save.Current.playerY = -0.9f;
            save.Current.dust = 9;

            save.AutoSave();
            Assert.IsTrue(File.Exists(SlotPath(3)));

            ResetCurrent(save);
            Assert.IsTrue(save.Load(3));

            Assert.AreEqual("ch1", save.Current.chapterId, "自动档应含章节");
            Assert.AreEqual("fragment_c_dialogue", save.Current.chapterStepId, "自动档应含步骤");
            Assert.AreEqual(3, save.Current.gameDay, "自动档应含天数");
            Assert.AreEqual("LayerSandbox", save.Current.areaId, "自动档应含区域");
            Assert.AreEqual(1, save.Current.currentLayer, "自动档应含世界层");
            Assert.AreEqual(4.25f, save.Current.playerX, 0.0001f, "自动档应含玩家位置");
            Assert.AreEqual(-0.9f, save.Current.playerY, 0.0001f);
            Assert.AreEqual(9, save.Current.dust, "自动档应含心尘");
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion);
        }

        // ============ T5：旧存档兼容 ============
        [Test]
        public void T5_LegacyV2Save_MigratesSafely()
        {
            // 构造一份 schemaVersion=2 的老存档（无 chapterStepId），不碰真实文件。
            string legacy = @"{
  ""schemaVersion"": 2,
  ""chapterId"": ""ch1"",
  ""gameDay"": 3,
  ""areaId"": ""LayerSandbox"",
  ""courage"": 5,
  ""diary"": [ { ""day"": 2, ""text"": ""老档日记"", ""mood"": ""calm"" } ],
  ""resolvedKnots"": []
}";
            File.WriteAllText(SlotPath(1), legacy);

            var save = NewAuthority();
            Assert.IsTrue(save.Load(1));

            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion,
                "老档应迁移到当前版本");
            Assert.AreEqual("", save.Current.chapterStepId,
                "v2 老档无步骤字段，回填空串而非猜测具体步骤");
            Assert.AreEqual("ch1", save.Current.chapterId, "老档章节不得丢失");
            Assert.AreEqual(3, save.Current.gameDay, "老档天数不得丢失");
            Assert.AreEqual(1, save.Current.diary.Count, "老档日记不得丢失");
            Assert.AreEqual("老档日记", save.Current.diary[0].text);
            Assert.AreEqual(5, save.Current.courage, "老档五维不得丢失");
            Assert.IsNotNull(save.Current.resolvedKnots, "迁移后集合字段必须非空");

            // 新档写回后再次读取应完整。
            Assert.IsTrue(save.Save(1));
            ResetCurrent(save);
            Assert.IsTrue(save.Load(1));
            Assert.AreEqual("老档日记", save.Current.diary[0].text, "迁移后写回再读不应丢数据");
        }

        // ============ T6：手动存档不退化 ============
        [Test]
        public void T6_ManualSaveLoad_RoundTrip()
        {
            var save = NewAuthority();
            save.Current.chapterId = "ch1";
            save.Current.gameDay = 2;
            save.Current.tenderness = 7;
            save.Current.resolvedKnots.Add("knot_fear");

            Assert.IsTrue(save.Save(0));
            Assert.IsTrue(File.Exists(SlotPath(0)));

            ResetCurrent(save);
            Assert.IsTrue(save.Load(0));

            Assert.AreEqual("ch1", save.Current.chapterId);
            Assert.AreEqual(2, save.Current.gameDay);
            Assert.AreEqual(7, save.Current.tenderness);
            Assert.AreEqual(1, save.Current.resolvedKnots.Count);
            Assert.AreEqual("knot_fear", save.Current.resolvedKnots[0]);
        }

        // ============ T7：章节终态 ============
        [Test]
        public void T7_FinaleStep_RoundTripDoesNotResetToSurfaceChat()
        {
            var save = NewAuthority();

            Chapter1Director.RestoreStep("finale");
            Assert.AreEqual("finale", Chapter1Director.CurrentStepId);
            save.Current.chapterStepId = Chapter1Director.CurrentStepId;
            Assert.IsTrue(save.Save(0));

            // 模拟重开进程：静态步骤清空。
            InvokeReset(typeof(Chapter1Director));
            Assert.IsNull(Chapter1Director.CurrentStepId);

            Assert.IsTrue(save.Load(0));
            ApplyBridge(save.Current);
            Assert.AreEqual("finale", Chapter1Director.CurrentStepId,
                "finale 存档恢复后不得错误回退到 surface_chat");
            Assert.AreNotEqual("surface_chat", Chapter1Director.CurrentStepId);
        }

        // ============ T8：心尘 JSON 序列化往返 ============
        [Test]
        public void T8_Dust_JsonRoundTrip_PreservesValue()
        {
            var data = new SaveData
            {
                schemaVersion = SaveData.CURRENT_SCHEMA_VERSION,
                dust = 13,
            };

            string json = JsonUtility.ToJson(data);
            var restored = JsonUtility.FromJson<SaveData>(json);

            Assert.IsNotNull(restored);
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, restored.schemaVersion);
            Assert.AreEqual(13, restored.dust, "JsonUtility 往返不得丢失心尘字段");
        }

        // ============ T9：当前 v3 非默认心尘保存/恢复 ============
        [Test]
        public void T9_CurrentV3Dust_NonDefaultValueSurvivesSaveLoad()
        {
            var save = NewAuthority();
            save.Current.schemaVersion = SaveData.CURRENT_SCHEMA_VERSION;
            save.Current.dust = 13;

            Assert.IsTrue(save.Save(0));
            string json = File.ReadAllText(SlotPath(0));
            Assert.That(json, Does.Contain("\"dust\": 13"),
                "v3 存档 JSON 应显式包含非默认心尘值");

            ResetCurrent(save);
            Assert.IsTrue(save.Load(0));
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion);
            Assert.AreEqual(13, save.Current.dust, "v3 读档后非默认心尘应保持一致");
        }

        // ============ T10：v1 老档迁移后心尘默认值 ============
        [Test]
        public void T10_LegacyV1Save_DustDefaultsToZeroAfterLoad()
        {
            string legacy = @"{
  ""schemaVersion"": 1,
  ""chapterId"": ""ch1"",
  ""gameDay"": 2,
  ""resolvedKnots"": []
}";
            File.WriteAllText(SlotPath(0), legacy);

            var save = NewAuthority();
            Assert.IsTrue(save.Load(0));
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion);
            Assert.AreEqual(0, save.Current.dust, "v1 老档没有心尘字段，迁移后必须为 0");
        }

        // ============ T11：v2 老档升级时保留心尘 ============
        [Test]
        public void T11_LegacyV2Save_DustPreservedWhenMigratingToV3()
        {
            string legacy = @"{
  ""schemaVersion"": 2,
  ""chapterId"": ""ch1"",
  ""gameDay"": 3,
  ""dust"": 16,
  ""resolvedKnots"": []
}";
            File.WriteAllText(SlotPath(0), legacy);

            var save = NewAuthority();
            Assert.IsTrue(save.Load(0));
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion);
            Assert.AreEqual(16, save.Current.dust, "v2 升级到 v3 不得丢失已有心尘");
            Assert.AreEqual("", save.Current.chapterStepId, "v2 缺步骤字段时应补空串");
        }

        // ============ T12：心尘有效边界往返 ============
        [TestCase(0)]
        [TestCase(20)]
        public void T12_Dust_ValidBoundaries_SurviveSaveLoad(int dust)
        {
            // 0 是清空边界；20 是 DustSystem 默认 dustMax（见 DustSystem.cs）。
            var save = NewAuthority();
            save.Current.schemaVersion = SaveData.CURRENT_SCHEMA_VERSION;
            save.Current.dust = dust;

            Assert.IsTrue(save.Save(0));
            ResetCurrent(save);
            Assert.IsTrue(save.Load(0));
            Assert.AreEqual(dust, save.Current.dust, "有效边界心尘值应在存档往返中保持");
        }
    }
}
