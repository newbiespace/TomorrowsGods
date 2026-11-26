using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MRS.Core.Chapter;
using MRS.Core.Clock;
using MRS.Core.Resonance;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 存档持久化真实生命周期集成测试（TG-DEV-C-14-R2 阶段 C）。
    ///
    /// 与 EditMode 的 SavePersistenceTests 不同，本夹具在 PlayMode 下运行：
    ///  · AddComponent&lt;SaveSystem&gt;() 真实触发 Awake/Update/Destroy；
    ///  · SaveStateBridge 靠自身 Update 真实订阅 OnBeforeSave/OnAfterLoad；
    ///  · 共鸣胜利由真实 ResonanceUI.EndBattle → OnResolved(true) 广播，
    ///    Chapter1Director 真实订阅后走 MarkKnotResolved；
    ///  · SaveSystem.Load 真实触发 OnAfterLoad → SaveStateBridge.Apply → RestoreStep。
    ///
    /// 不以反射设置 SaveSystem.Instance、也不反射调用 SaveStateBridge.Apply 冒充集成。
    /// 反射仅用于：① 重置静态（模拟新会话）；② 读取私有状态做断言；③ 注入最小章节配置；
    /// ④ 驱动战斗行动（等价玩家按数字键，非伪造结果）。
    ///
    /// 全部存档 I/O 重定向到 SlotRootOverrideForTests 指向的唯一临时目录，绝不触碰真实存档。
    /// </summary>
    [TestFixture]
    public class SaveLifecyclePlayModeTests
    {
        private const BindingFlags StaticNonPublic = BindingFlags.Static | BindingFlags.NonPublic;
        private const BindingFlags InstNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;

        private string _tempRoot;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private Action _saveRequestBefore;

        [SetUp]
        public void SetUp()
        {
            _saveRequestBefore = WorldStateDirector.SaveRequest;

            _tempRoot = Path.Combine(Path.GetTempPath(),
                "TG_C14R2_LIFE_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            // 模拟一个干净的新会话（合法静态重置，不是伪造权威实例）
            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));
            if (InputLock.IsLocked) InputLock.Unlock();
            WorldStateDirector.SaveRequest = null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            _spawned.Clear();

            WorldStateDirector.SaveRequest = _saveRequestBefore;
            if (InputLock.IsLocked) InputLock.Unlock();
            SaveSystem.SlotRootOverrideForTests = null;
            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));

            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 清理失败不影响用例结果 */ }
            _tempRoot = null;
        }

        // ============ 工具 ============

        private GameObject Spawn(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        private SaveSystem NewAuthority(string name = "LifecyleSave")
            => Spawn(name).AddComponent<SaveSystem>();

        private static void InvokeReset(Type t)
            => t.GetMethod("ResetStatics", StaticNonPublic)?.Invoke(null, null);

        private static void SetField(object obj, string name, object value)
            => obj.GetType().GetField(name, InstNonPublic | BindingFlags.Public)?.SetValue(obj, value);

        private static object GetField(object obj, string name)
            => obj.GetType().GetField(name, InstNonPublic | BindingFlags.Public)?.GetValue(obj);

        private static object InvokeMethod(object obj, string name, object[] args)
            => obj.GetType().GetMethod(name, InstNonPublic | BindingFlags.Public)?.Invoke(obj, args);

        private static void ResetCurrent(SaveSystem save)
        {
            var p = typeof(SaveSystem).GetProperty("Current");
            p?.GetSetMethod(true)?.Invoke(save, new object[] { new SaveData() });
        }

        private static string SlotPath(int slot) =>
            Path.Combine(SaveSystem.SlotRootOverrideForTests,
                slot == 3 ? "save_auto.json" : $"save_{slot}.json");

        private SaveStateBridge NewBridge(SaveSystem save)
        {
            // OnEnable 会把 _subscribed 置 false；真实 Update 在下一帧订阅 save 的事件。
            var bridge = Spawn("LifecycleBridge").AddComponent<SaveStateBridge>();
            SetField(bridge, "restorePosition", false); // 空场景无 PlayerController，避免无关传送分支
            SetField(bridge, "restoreLayer", false);
            return bridge;
        }

        // ============ L1：重复 SaveSystem 真实 Awake / Update / Destroy ============

        [UnityTest]
        public IEnumerator L1_DuplicateInstance_RealLifecycle()
        {
            var authority = NewAuthority("L1_Authority");
            Assert.AreSame(authority, SaveSystem.Instance,
                "首个实例应真实 Awake 成为权威单例");

            var dupGo = Spawn("L1_Duplicate");
            var dup = dupGo.AddComponent<SaveSystem>();
            // 重复实例的 Awake 同步禁用自己；PlayMode 下 Destroy 延迟到帧末。
            Assert.IsFalse(dup.enabled, "重复实例应在真实 Awake 中被禁用");
            Assert.AreSame(authority, SaveSystem.Instance, "重复实例不得顶替权威单例");

            // 非权威实例即使被外部直接调用 AutoSave，也必须被守卫拦住。
            dup.AutoSave();
            Assert.IsFalse(File.Exists(SlotPath(3)), "非权威实例不得写出 save_auto.json");

            yield return null; // 让 Destroy(this) 在帧末真正生效

            Assert.IsTrue(dup == null, "重复实例组件应在帧末被真实销毁");
            Assert.AreSame(authority, SaveSystem.Instance, "销毁重复实例后权威单例仍应有效");

            // 真实自动存档请求（Awake 挂到静态委托上的 AutoSave）
            Assert.IsNotNull(WorldStateDirector.SaveRequest,
                "SaveSystem.Awake 应把 AutoSave 注册到 WorldStateDirector.SaveRequest");
            WorldStateDirector.SaveRequest();
            Assert.IsTrue(File.Exists(SlotPath(3)), "权威实例应通过真实 SaveRequest 写出 save_auto.json");
        }

        // ============ L2：真实 Load → OnAfterLoad → SaveStateBridge.Apply → RestoreStep ============

        [UnityTest]
        public IEnumerator L2_RealLoadChain_RestoresChapterStep()
        {
            var save = NewAuthority("L2_Authority");
            NewBridge(save);
            yield return null; // 让 bridge.Update 真实订阅 OnBeforeSave / OnAfterLoad

            // 通过公开权威 API 推进到非初始步骤
            Chapter1Director.RestoreStep("reflectia");
            Assert.AreEqual("reflectia", Chapter1Director.CurrentStepId);
            save.Current.chapterId = "ch1";
            save.Current.gameDay = 2;

            // 真实 Save：OnBeforeSave → bridge.Collect 灌入 chapterStepId 等字段
            Assert.IsTrue(save.Save(1), "真实 Save 应成功");
            string json = File.ReadAllText(SlotPath(1));
            Assert.That(json, Does.Contain("\"chapterStepId\": \"reflectia\""),
                "真实桥接收集应把 CurrentStepId 写入存档");
            Assert.That(json, Does.Contain("\"chapterId\": \"ch1\""), "桥接不应丢章节 id");

            // 模拟重新初始化：清空静态步骤与运行时 Current
            InvokeReset(typeof(Chapter1Director));
            Assert.IsNull(Chapter1Director.CurrentStepId, "重建后静态步骤应为空");
            ResetCurrent(save);

            // 真实 Load：OnAfterLoad → bridge.Apply → RestoreStep
            Assert.IsTrue(save.Load(1), "真实 Load 应成功");
            Assert.AreEqual("reflectia", Chapter1Director.CurrentStepId,
                "真实 Load 事件链应把章节步骤恢复到存档记录的位置");
        }

        // ============ L3：真实共鸣胜利事件 → resolvedKnots 持久化 ============

        [UnityTest]
        public IEnumerator L3_RealResonanceEvent_PersistsAndRestoresKnot()
        {
            var save = NewAuthority("L3_Authority");

            // 真实 ResonanceUI：运行时 PanelSettings + UIDocument（batchmode 已验证可行）
            var uiGo = Spawn("L3_ResonanceUI");
            var doc = uiGo.AddComponent<UIDocument>();
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            doc.panelSettings = panel;
            var ui = uiGo.AddComponent<ResonanceUI>(); // Awake 真实 Build

            // 真实 Chapter1Director：注入一个最小配置，使其进入 ResonanceWon 步骤并订阅 ui.OnResolved
            var dirGo = Spawn("L3_Director");
            var director = dirGo.AddComponent<Chapter1Director>();
            var seq = ScriptableObject.CreateInstance<ChapterSequenceConfig>();
            seq.chapterId = "ch1";
            var probeStep = new ChapterStepConfig
            {
                stepId = "resonance_probe",
                trigger = ChapterTriggerKind.ResonanceWon,
                nextStepId = "",
            };
            seq.steps = new List<ChapterStepConfig> { probeStep };
            // 在 Start 之前注入配置，避免 Start 走真实 ch1 资源或打错误日志
            SetField(director, "_sequence", seq);
            yield return null; // 让 director.Start → ApplyCurrentStep → SubscribeTrigger 真订阅 OnResolved

            Chapter1Director.RestoreStep("resonance_probe");
            yield return null;
            Assert.AreEqual("resonance_probe", Chapter1Director.CurrentStepId);

            // 真实战斗：谣言结三次沉默即可共鸣（底层逻辑已有单元护城河）
            ui.BeginBattle(KnotType.Rumor, new MindDimensions());
            Assert.IsTrue((bool)GetField(ui, "_active"), "BeginBattle 后对决应真实激活");
            Assert.IsTrue((bool)GetField(ui, "_built"), "ResonanceUI 应真实完成构建");

            // 驱动真实行动（等价玩家按 7=沉默）；不是直接调用 MarkKnotResolved
            for (int i = 0; i < 3; i++)
            {
                InvokeMethod(ui, "TryAction", new object[] { PlayerAction.Silence });
                yield return null;
            }

            Assert.That(save.Current.resolvedKnots, Does.Contain("knot_rumor"),
                "真实 OnResolved(true) 事件链应把已解决心结写入 resolvedKnots");

            // 真实保存 → 重建 → 读取，验证已解决状态不丢失、不重复
            Assert.IsTrue(save.Save(0));
            int countBefore = save.Current.resolvedKnots.Count;
            InvokeReset(typeof(Chapter1Director));
            ResetCurrent(save);
            Assert.IsTrue(save.Load(0));
            Assert.That(save.Current.resolvedKnots, Does.Contain("knot_rumor"),
                "读档后已解决心结应恢复");
            Assert.AreEqual(countBefore, save.Current.resolvedKnots.Count,
                "重复读档不应产生重复心结记录");
        }

        // ============ L4：自动存档字段来自真实桥接收集 ============

        [UnityTest]
        public IEnumerator L4_AutoSaveFieldsComeFromRealBridge()
        {
            var save = NewAuthority("L4_Authority");
            var bridge = NewBridge(save);
            yield return null; // 真实订阅

            Chapter1Director.RestoreStep("fragment_c_dialogue");
            save.Current.chapterId = "ch1";
            DayClock.AdvanceDay(2); // 通过唯一入口改天数

            // 真实自动存档请求 → OnBeforeSave → bridge.Collect → 写盘
            WorldStateDirector.SaveRequest();
            Assert.IsTrue(File.Exists(SlotPath(3)));

            ResetCurrent(save);
            Assert.IsTrue(save.Load(3));
            Assert.AreEqual("ch1", save.Current.chapterId, "自动档应含真实桥接收集的章节 id");
            Assert.AreEqual("fragment_c_dialogue", save.Current.chapterStepId,
                "自动档应含真实桥接收集的章节步骤");
            Assert.AreEqual(3, save.Current.gameDay,
                "自动档应含 DayClock 提供的天数（新档按第 1 天 +2 = 3）");
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, save.Current.schemaVersion);
        }

        // ============ L5：v2 → v3 迁移（隔离目录）============

        [UnityTest]
        public IEnumerator L5_LegacyV2Migration_Isolated()
        {
            var save = NewAuthority("L5_Authority");
            string legacy = @"{
  ""schemaVersion"": 2,
  ""chapterId"": ""ch1"",
  ""gameDay"": 3,
  ""courage"": 5,
  ""diary"": [ { ""day"": 2, ""text"": ""老档日记"", ""mood"": ""calm"" } ],
  ""resolvedKnots"": []
}";
            File.WriteAllText(SlotPath(1), legacy);
            Assert.IsTrue(save.Load(1));
            Assert.AreEqual(3, save.Current.schemaVersion, "v2 老档应迁移到 v3");
            Assert.AreEqual("", save.Current.chapterStepId, "v2 老档缺步骤应回填空串");
            Assert.AreEqual("老档日记", save.Current.diary[0].text, "老档日记不得丢失");
            Assert.AreEqual(5, save.Current.courage, "老档五维不得丢失");
            yield break;
        }

        // ============ L6：手动存档不退化 ============

        [UnityTest]
        public IEnumerator L6_ManualSaveLoad_RoundTrip()
        {
            var save = NewAuthority("L6_Authority");
            save.Current.chapterId = "ch1";
            save.Current.tenderness = 7;
            save.Current.resolvedKnots.Add("knot_fear");
            Assert.IsTrue(save.Save(2));
            ResetCurrent(save);
            Assert.IsTrue(save.Load(2));
            Assert.AreEqual(7, save.Current.tenderness);
            Assert.That(save.Current.resolvedKnots, Does.Contain("knot_fear"));
            yield break;
        }

        // ============ L7：finale 真实读取恢复不回退 ============

        [UnityTest]
        public IEnumerator L7_FinaleRealLoad_NoResetToSurfaceChat()
        {
            var save = NewAuthority("L7_Authority");
            NewBridge(save);
            yield return null;

            Chapter1Director.RestoreStep("finale");
            save.Current.chapterStepId = Chapter1Director.CurrentStepId;
            Assert.IsTrue(save.Save(0));

            InvokeReset(typeof(Chapter1Director));
            Assert.IsNull(Chapter1Director.CurrentStepId);
            ResetCurrent(save);

            Assert.IsTrue(save.Load(0), "真实 Load 应走完整事件链");
            Assert.AreEqual("finale", Chapter1Director.CurrentStepId,
                "finale 状态真实读档后不得回退到 surface_chat");
            Assert.AreNotEqual("surface_chat", Chapter1Director.CurrentStepId);
        }
    }
}
