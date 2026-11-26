using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// NpcInteractable「graphAddress 非空 + startNodeId 留空」组合的 PlayMode 回归闸门。
    ///
    /// 【为什么必须是这一组】路 2 之前，交互体在留空 startNodeId 时一律预解析
    /// target.CurrentGraph（= Runner 当前图，本场景是 ch1_intro / a01），却把 graphAddress
    /// 指向另一张图。于是 a01 被送进 ch1_branch → 找不到节点 → End() → 完成回调解锁 →
    /// 交互体兜底报「启动后立即结束」。目标图默认入口 br_shelf_01 与 a01 不同、且目标图
    /// 根本没有 a01，因此旧实现必红、新实现必绿，是一道真能拦住回归的闸门。
    ///
    /// 【构造方式：零资产 / 零场景 / 零 asmdef 改动】复用 Build Settings 里已登记、且被
    /// 既有 8 例验证过的 DialogueTest 场景（现成 DialogueRunner / DialogueUI / UIDocument）；
    /// 运行期新建 NpcInteractable，用反射写两个 private 序列化字段（只改内存中的组件实例，
    /// 不改源码字段声明、不落盘 .asset/.unity/.prefab），再用公开的 TriggerFromCode()
    /// 绕过按键与距离。目标图用已入库的真实资产，不注入 mock、不伪造 DialogueGraph。
    ///
    /// 【存档安全】与既有 8 例一致：载入后关掉所有 SaveSystem GameObject（停掉自动存档
    /// 计时，避免跑批覆盖开发机真实的 save_auto.json），并摘掉 WorldStateDirector.SaveRequest。
    /// 首节点的 diaryNote 只写内存 SaveData，不会触发 Save()/AutoSave()。
    /// </summary>
    [TestFixture]
    public class NpcInteractablePlayModeTests
    {
        private const string SceneName = "DialogueTest";
        private const string CurrentGraphAddress = "game/dialogue/ch1_intro";
        private const string TargetGraphAddress = "game/dialogue/ch1_branch";
        private const string CurrentDefaultEntry = "a01";
        private const string TargetDefaultEntry = "br_shelf_01";
        private const float WaitTimeoutSeconds = 6f;

        private DialogueRunner _runner;
        private GameObject _npcGo;
        private NpcInteractable _npc;

        private readonly List<string> _errorLogs = new List<string>();
        private Application.LogCallback _logHandler;

        [SetUp]
        public void SetUp()
        {
            // 输入锁是静态量，一次 PlayMode 跑批只重载一次域；不复位会继承上一个用例的锁态。
            InputLock.Unlock();
            _errorLogs.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            StopWatchingErrors();
            if (_npcGo != null) UnityEngine.Object.DestroyImmediate(_npcGo);
            _npcGo = null;
            _npc = null;
            InputLock.Unlock();
            WorldStateDirector.SaveRequest = null;
        }

        [UnityTest]
        public IEnumerator Interact_WithGraphAddressAndBlankStartNode_StartsAtTargetGraphDefaultEntry()
        {
            var operation = PlayModeTestSceneLoader.LoadTestScene(SceneName, LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null,
                $"加载场景「{SceneName}」失败：它必须在 Build Settings 里");
            yield return operation;

            _runner = UnityEngine.Object.FindFirstObjectByType<DialogueRunner>();
            Assert.That(_runner, Is.Not.Null, "DialogueTest 场景里没有 DialogueRunner");
            IsolateSaveSystem();
            InputLock.Unlock();

            yield return null;   // 让 Start() 的 autoStart 开场白落定
            yield return WaitUntil(() => _runner.CurrentNode != null,
                "开场白没自动出现（autoStart / startNodeId）");
            Assert.That(DialogueUI.IsReady, Is.True,
                "对话 UI 未就绪：NpcInteractable 会在上锁前主动放弃交互，用例将测不到起播路径");

            // ===== 前置取证：确认这是一道「旧实现必红」的有效闸门 =====
            Assert.That(_runner.CurrentGraph, Is.Not.Null);
            Assert.That(_runner.CurrentGraph.GetAddress(), Is.EqualTo(CurrentGraphAddress),
                "夹具前提：Runner 当前图应是场景默认图 ch1_intro");
            Assert.That(_runner.CurrentGraph.GetDefaultStartNodeId(), Is.EqualTo(CurrentDefaultEntry),
                "夹具前提：当前图默认入口应是 a01");

            var target = _runner.ResolveGraph(TargetGraphAddress);
            Assert.That(target, Is.Not.Null,
                $"目标图「{TargetGraphAddress}」解析不到：Resources 索引 / graphLibrary 有变，先修夹具再谈断言");
            Assert.That(target.GetDefaultStartNodeId(), Is.EqualTo(TargetDefaultEntry),
                "夹具前提：目标图默认入口应是 br_shelf_01");
            Assert.That(target.GetNode(CurrentDefaultEntry), Is.Null,
                "目标图不应含 a01 —— 旧实现正是把当前图的 a01 送进目标图才导致 End()");

            // ===== 构造被测组合：运行期新建 NPC + 反射写两个 private 序列化字段 =====
            _npcGo = new GameObject("NpcInteractablePlayModeProbe");
            _npc = _npcGo.AddComponent<NpcInteractable>();
            // 不跑 Update：不生成菱形标记、不争抢全局 Focus。TriggerFromCode 是普通公开方法，
            // 不依赖 enabled；它绕过按键与距离，正是过场/脚本强制触发的官方入口。
            _npc.enabled = false;
            SetPrivateString(_npc, "startNodeId", "");
            SetPrivateString(_npc, "graphAddress", TargetGraphAddress);

            // ===== 触发并取证 =====
            StartWatchingErrors();
            _npc.TriggerFromCode();
            yield return null;   // 让 OnNodeChanged / 打字机跑过一帧，确认没有异步终止
            StopWatchingErrors();

            string allErrors = string.Join("\n", _errorLogs);
            Assert.That(allErrors, Does.Not.Contain("启动后立即结束"),
                "不该报「启动后立即结束」：说明空 startNodeId 又被用当前图的入口预解析，" +
                "或目标图没解析到 —— 路 2 的典型失败形态");
            Assert.That(_errorLogs, Is.Empty,
                "交互期间出现了 Error/Exception/Assert 级日志，说明起播路径抛错或主动报了错");

            Assert.That(_runner.CurrentGraph, Is.SameAs(target),
                "交互后 Runner 应切到 graphAddress 指定的目标图");
            Assert.That(_runner.CurrentNode, Is.Not.Null,
                "对话启动后应立即停在某个节点上；null 表示 StartDialogueAt 已经 End()");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(TargetDefaultEntry),
                "应从目标图的默认入口 br_shelf_01 起播，而不是当前图的 a01");
            Assert.That(InputLock.IsLocked, Is.True,
                "对话正常起播时 Dialogue 来源的锁应仍在；被提前解开说明完成回调（End）已经跑过");
        }

        /// <summary>载入后掐掉自动存档的两条触发路径，避免跑批覆盖开发机真实存档。</summary>
        private static void IsolateSaveSystem()
        {
            foreach (var save in UnityEngine.Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                save.gameObject.SetActive(false);

            // Awake 把 AutoSave 挂在这个静态委托上；实例禁用后仍留着它，
            // 之后任何 SaveRequest 都会打到被禁用的对象上。
            WorldStateDirector.SaveRequest = null;
        }

        /// <summary>
        /// private 序列化字段没有公开 setter，用反射只改运行期内存中的组件实例。
        /// 字段改名就**失败**而不是跳过：静默跳过会留下一例「看着绿、什么都没测到」的假用例。
        /// </summary>
        private static void SetPrivateString(object instance, string fieldName, string value)
        {
            var field = instance.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null,
                $"NpcInteractable.{fieldName} 改名或消失了：无法构造「graphAddress 非空 + " +
                "startNodeId 留空」组合，先修测试再继续");
            field.SetValue(instance, value);
        }

        private void StartWatchingErrors()
        {
            _errorLogs.Clear();
            _logHandler = (condition, stackTrace, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    _errorLogs.Add($"[{type}] {condition}");
            };
            Application.logMessageReceived += _logHandler;
        }

        private void StopWatchingErrors()
        {
            if (_logHandler == null) return;
            Application.logMessageReceived -= _logHandler;
            _logHandler = null;
        }

        private IEnumerator WaitUntil(System.Func<bool> condition, string what)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + WaitTimeoutSeconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(condition(), Is.True, $"等待超时（{WaitTimeoutSeconds}s）：{what}");
        }
    }
}
