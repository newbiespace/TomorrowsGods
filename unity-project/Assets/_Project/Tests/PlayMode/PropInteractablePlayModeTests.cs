using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// PropInteractable「进入对话分支」输入锁的 PlayMode 回归闸门（2026-11-08 修复，A 方案）。
    ///
    /// 【为什么必须是这一组】修复前，全库只有 NpcInteractable 会 Lock(Dialogue)；
    /// 窗台这类填了 startNodeId 的 Prop 起播对话时从不上锁，于是 PlayerController 的
    /// ReadInput():115 / FixedUpdate():103 读到空锁 → 对话期间照常走动；Interactable.Update:92
    /// 的「锁定时不再按 E 开一段对话」守卫同样失效 → 再按 E 会重复起播。修复后这一支
    /// 补上 Lock(Dialogue) + 完成回调解锁，两处同时恢复，故本例是一道真能拦住回归的闸门。
    ///
    /// 【构造方式：零资产 / 零场景 / 零 asmdef 改动】复用 Build Settings 里已登记、且被
    /// 既有 8 例验证过的 DialogueTest 场景（现成 DialogueRunner / DialogueUI / SaveSystem，
    /// 且没有 Chapter1Director，End() 不会误推进主线）；运行期新建 PlayerController 与
    /// PropInteractable，用反射只写两个 private 序列化字段（只改内存中的组件实例，不改源码
    /// 字段声明、不落盘 .asset/.unity/.prefab），目标图用已入库的真实资产，不注入 mock。
    /// 触发用公开的 TriggerFromCode()；「再按 E」与「再次触发」则刻意保持组件 enabled=true，
    /// 走 Interactable.Update 的真实按键/焦点链路，不绕过。
    ///
    /// 【反向闸门前置取证】断言「锁后位置不变」之前，先在未锁定态注入 D 键并断言玩家
    /// 确实被推动了 —— 否则键盘注入没生效 / 刚体没工作时，后面那条会变成「看着绿、
    /// 什么都没测到」的假绿。同理，结束后的「再次按 E 能起播」反证了阶段 2 的「不重复
    /// 起播」是被锁拦下的，而不是 E 键注入链路断掉。
    ///
    /// 【存档安全】与既有 8 例一致：载入后关掉所有 SaveSystem GameObject（停掉自动存档
    /// 计时，避免跑批覆盖开发机真实的 save_auto.json），并摘掉 WorldStateDirector.SaveRequest。
    /// </summary>
    [TestFixture]
    public class PropInteractablePlayModeTests : InputTestFixture
    {
        private const string SceneName = "DialogueTest";
        private const string TargetGraphAddress = "game/dialogue/ch1_branch";
        private const string EntryNodeId = "br_shelf_01";
        private const string ChoiceNodeId = "br_shelf_05";
        private const string ChoiceNextNodeId = "br_shelf_06a";
        private const string LastNodeId = "br_shelf_08";
        private const float WaitTimeoutSeconds = 6f;
        private const float MoveEpsilon = 0.0001f;
        private const int MoveFrames = 12;

        private Keyboard _keyboard;
        private DialogueRunner _runner;
        private GameObject _playerGo;
        private PlayerController _player;
        private Rigidbody2D _playerBody;
        private GameObject _propGo;
        private PropInteractable _prop;

        private int _nodeChangedCount;
        private readonly List<string> _errorLogs = new List<string>();
        private Application.LogCallback _logHandler;

        public override void Setup()
        {
            base.Setup();

            // 跑测试时编辑器/播放器可能不在前台焦点上，丢焦点会把设备置为禁用。
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;

            // InputTestFixture.Setup 会把输入系统清成「零设备」，键鼠必须自己加回来。
            _keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();   // EventSystem / UI Toolkit 仍需要一个指针设备
            InputSystem.Update();             // 让新设备在隔离 runtime 里完成 state 分配

            // 输入锁是静态量，一次 PlayMode 跑批只重载一次域；不复位会继承上一个用例的锁态。
            InputLock.Unlock();
            _errorLogs.Clear();
            _nodeChangedCount = 0;
        }

        public override void TearDown()
        {
            StopWatchingErrors();
            if (_runner != null) _runner.OnNodeChanged -= CountNodeChanged;
            if (_propGo != null) UnityEngine.Object.DestroyImmediate(_propGo);
            if (_playerGo != null) UnityEngine.Object.DestroyImmediate(_playerGo);
            _propGo = null;
            _prop = null;
            _playerGo = null;
            _player = null;
            _playerBody = null;
            _runner = null;
            InputLock.Unlock();
            WorldStateDirector.SaveRequest = null;
            InputSystem.settings.backgroundBehavior = default;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator PropDialogue_LocksMovement_BlocksReInteract_AndReturnsLockOnEnd()
        {
            // ===== 场景与夹具 =====
            var operation = PlayModeTestSceneLoader.LoadTestScene(SceneName, LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null,
                $"加载场景「{SceneName}」失败：它必须在 Build Settings 里");
            yield return operation;

            _runner = UnityEngine.Object.FindFirstObjectByType<DialogueRunner>();
            Assert.That(_runner, Is.Not.Null, "DialogueTest 场景里没有 DialogueRunner");
            IsolateSaveSystem();

            yield return null;   // 让 Start() 的 autoStart 开场白落定
            yield return WaitUntil(() => _runner.CurrentNode != null,
                "开场白没自动出现（autoStart / startNodeId）");
            // 【路 2】清场必须挪到 autoStart 起播之后：StartDialogueAt 如今是所有起播入口
            // 的统一上锁点，DialogueUI.Start() 的 autoStart 也会挂上一把 Dialogue 锁。
            // 若在 Start() 之前清，这把开场锁会一直留到用例主体，把 :159 的「未锁定」
            // 反向闸门前置冲成假绿。这里只调清场时点，不改任何断言。
            InputLock.Unlock();
            Assert.That(DialogueUI.IsReady, Is.True,
                "对话 UI 未就绪：修复后的 Prop 会在上锁前主动放弃交互，用例将测不到起播路径");

            var target = _runner.ResolveGraph(TargetGraphAddress);
            Assert.That(target, Is.Not.Null,
                $"目标图「{TargetGraphAddress}」解析不到：Resources 索引 / graphLibrary 有变");
            Assert.That(target.GetDefaultStartNodeId(), Is.EqualTo(EntryNodeId),
                "夹具前提：目标图默认入口应是 br_shelf_01");
            Assert.That(target.GetNode(LastNodeId), Is.Not.Null,
                "夹具前提：末节点 br_shelf_08 应存在");
            _runner.OnNodeChanged += CountNodeChanged;

            // ===== 运行期构造：PlayerController + PropInteractable =====
            _playerGo = new GameObject("PropLockPlayModePlayer");
            // 显式先挂刚体再挂控制器：AddComponent 时 Awake 立即执行，先挂可确保
            // PlayerController.Awake 里的 GetComponent<Rigidbody2D>() 一定拿得到，
            // 不会因为拿不到刚体而把自己 enabled=false（那样位移永远为 0）。
            _playerBody = _playerGo.AddComponent<Rigidbody2D>();
            _player = _playerGo.AddComponent<PlayerController>();
            Assert.That(_player.enabled, Is.True,
                "夹具前提：PlayerController.Awake 必须拿到刚体，否则会自禁用、永远读不到移动");
            _player.Teleport(Vector2.zero);

            _propGo = new GameObject("PropLockPlayModeProbe");
            _propGo.transform.position = Vector3.zero;   // 与玩家同点 → 必在 2.2 交互半径内
            _prop = _propGo.AddComponent<PropInteractable>();
            SetPrivateString(_prop, "startNodeId", EntryNodeId);
            SetPrivateString(_prop, "graphAddress", TargetGraphAddress);
            // 刻意保持 enabled=true：要测的「再按 E」必须走 Interactable.Update 的真实按键链路。

            yield return null;   // 让 Update 跑一帧建立全局 Focus
            Assert.That(PlayerController.Instance, Is.SameAs(_player),
                "夹具前提：运行期玩家应成为 Instance");
            Assert.That(_prop.InRange, Is.True, "夹具前提：Prop 应在玩家交互半径内");
            Assert.That(_prop.IsFocused, Is.True,
                "夹具前提：Prop 应是当前唯一焦点，否则 Update:90 会提前 return，" +
                "后面的「不重复起播」会是假绿");

            // ===== 反向闸门前置取证：未上锁时按 D 必须真的能推动玩家 =====
            Assert.That(InputLock.IsLocked, Is.False,
                "前置：此刻应未锁定（若被锁，ReadInput():115 会直接返回 zero，位移恒为 0）");
            float unlockedStartX = _playerBody.position.x;
            yield return PumpMoveKey();
            Assert.That(_playerBody.position.x, Is.GreaterThan(unlockedStartX + 0.01f),
                "反向闸门前提：未上锁时注入 D 键必须真的推动玩家；" +
                "否则后面「锁后位置不变」是假绿");

            // 清掉惯性并回到原点：Teleport 会同时清 _smoothInput / _rawInput / rb.position
            _player.Teleport(Vector2.zero);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            float lockedBaselineX = _playerBody.position.x;
            Assert.That(InputLock.IsLocked, Is.False, "前置：起播前应处于未锁定态");

            // ===== 触发：填了 startNodeId 的 Prop 起播对话，必须上锁 =====
            StartWatchingErrors();
            int beforeStart = _nodeChangedCount;
            _prop.TriggerFromCode();

            Assert.That(InputLock.IsLocked, Is.True,
                "A 方案核心断言：触发会起对话的 Prop 后必须持有 Dialogue 输入锁（修复前恒 false）");
            Assert.That(_runner.CurrentGraph, Is.SameAs(target),
                "交互后 Runner 应切到 graphAddress 指定的目标图");
            Assert.That(_runner.CurrentNode, Is.Not.Null,
                "对话启动后应立即停在某个节点上；null 表示已经 End()");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(EntryNodeId),
                "应从指定入口 br_shelf_01 起播");
            Assert.That(_nodeChangedCount, Is.EqualTo(beforeStart + 1),
                "起播应恰好产生一次 OnNodeChanged");
            Assert.That(_errorLogs, Is.Empty, "起播期间不应有 Error/Exception/Assert 级日志");

            // ===== 断言 1：对话期间注入移动键，玩家位置不变 =====
            yield return PumpMoveKey();
            Assert.That(_playerBody.position.x, Is.EqualTo(lockedBaselineX).Within(MoveEpsilon),
                "对话期间注入 D 键，玩家位置不应变化（PlayerController.ReadInput:115 读锁）");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(EntryNodeId),
                "移动注入不该推进或终止对话");
            Assert.That(InputLock.IsLocked, Is.True, "对话仍在运行，锁不该提前归还");

            // ===== 断言 2：对话期间再按 E 不重复起播 =====
            int beforeReInteract = _nodeChangedCount;
            yield return TapKey(Key.E);
            Assert.That(_nodeChangedCount, Is.EqualTo(beforeReInteract),
                "对话期间再按 E 不该重复起播（Interactable.Update:92 的 InputLock 守卫应拦下）");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(EntryNodeId),
                "重复 E 不该把对话重启回入口");

            // ===== 断言 3：走到 br_shelf_08 → End() → 完成回调归还锁 =====
            yield return AdvanceTo(ChoiceNodeId);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(ChoiceNodeId),
                "应能线性推进到选项节点 br_shelf_05");
            Assert.That(_runner.CurrentNode.choices, Is.Not.Null,
                "br_shelf_05 应有选项列表");
            Assert.That(_runner.CurrentNode.choices.Count, Is.GreaterThan(0),
                "br_shelf_05 应是选项节点，需 Choose 才能继续");
            _runner.Choose(0);
            Assert.That(_runner.CurrentNode, Is.Not.Null,
                "Choose(0) 应推进到 06a，不该直接结束");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(ChoiceNextNodeId),
                "选项 0 应推进到 br_shelf_06a");

            yield return AdvanceTo(LastNodeId);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(LastNodeId),
                "应能从 06a 推进到末节点 br_shelf_08");
            Assert.That(InputLock.IsLocked, Is.True, "还没走完末节点，锁应仍在");

            _runner.Advance();   // br_shelf_08 无 next / 无选项 → End()
            yield return null;
            Assert.That(_runner.CurrentNode, Is.Null, "End 后 CurrentNode 应为 null");
            Assert.That(InputLock.IsLocked, Is.False,
                "对话结束后 StartDialogueAt 的完成回调应归还 Dialogue 锁");
            Assert.That(_errorLogs, Is.Empty,
                "整段对话推进期间不应有 Error/Exception/Assert 级日志");

            // ===== 断言 4：锁归还后可再次触发（真实 E 键，顺带反证断言 2 不是链路断） =====
            int beforeReTrigger = _nodeChangedCount;
            yield return TapKey(Key.E);
            Assert.That(_nodeChangedCount, Is.GreaterThan(beforeReTrigger),
                "锁归还后再按 E 应能再次起播 —— 这一条同时反证：断言 2 的「不重复」" +
                "是锁拦的，不是 E 键注入没生效");
            Assert.That(_runner.CurrentNode, Is.Not.Null, "再次触发后应停在某个节点上");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(EntryNodeId),
                "再次触发应重新从入口 br_shelf_01 起播");
            Assert.That(InputLock.IsLocked, Is.True, "再次起播应重新上锁");
            yield return null;
            Assert.That(_errorLogs, Is.Empty, "再次触发期间不应有 Error/Exception/Assert 级日志");

            StopWatchingErrors();
        }

        // ============ helpers ============

        private void CountNodeChanged(DialogueNode node) => _nodeChangedCount++;

        /// <summary>
        /// 全程按住 D 跨多个固定物理帧，让 PlayerController.Update 每帧都读到按下、
        /// FixedUpdate 的 MovePosition 有机会累积位移。刻意不逐帧松开：FixedUpdate 跑在
        /// Update 之前，逐帧短按会让 _rawInput 在每个物理帧前就被清成 0（实测 smooth 恒 0）。
        /// 松开用 KeyboardState 全状态事件，不依赖 InputTestFixture 的增量事件。
        /// </summary>
        private IEnumerator PumpMoveKey()
        {
            SetKeyboardState(Key.D);
            Assert.That(Keyboard.current.dKey.isPressed, Is.True,
                "夹具前提：D 键注入必须真的生效，否则位移断言没有意义");

            for (int i = 0; i < MoveFrames; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            SetKeyboardState();   // 全状态 = 全部松开
            yield return new WaitForFixedUpdate();
        }

        /// <summary>
        /// 一次「按下 → 松开」。用 KeyboardState 全状态事件，而不是 InputTestFixture 的
        /// Press/Release：后者靠 DeltaStateEvent 构造增量事件，在本夹具（场景加载 + 多个
        /// 物理帧）下实测会抛 "Control ... does not have an associated state"。
        /// </summary>
        private IEnumerator TapKey(Key key)
        {
            // 只排队、不手动 InputSystem.Update()：让 player loop 的输入更新与
            // Interactable.Update 落在同一帧，wasPressedThisFrame 才不会被提前消费掉。
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        /// <summary>把键盘整体设成「只按下 keys 里这些键」的状态（不传 = 全部松开）。</summary>
        private void SetKeyboardState(params Key[] keys)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        /// <summary>
        /// 用 Runner 的公开 Advance() 线性推进到指定节点，每步让出一帧给 UI 渲染。
        /// 撞上选项节点立即失败（必须显式 Choose），避免静默卡死或死循环。
        /// </summary>
        private IEnumerator AdvanceTo(string nodeId)
        {
            int guard = 0;
            while (_runner.CurrentNode != null
                   && _runner.CurrentNode.nodeId != nodeId
                   && guard++ < 32)
            {
                Assert.That(
                    _runner.CurrentNode.choices == null || _runner.CurrentNode.choices.Count == 0,
                    $"还没到 {nodeId} 就撞上选项节点 {_runner.CurrentNode.nodeId}，需显式 Choose");
                _runner.Advance();
                yield return null;
            }

            Assert.That(_runner.CurrentNode, Is.Not.Null,
                $"推进到 {nodeId} 之前对话已经 End()");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(nodeId),
                $"没能推进到 {nodeId}");
        }

        /// <summary>载入后掐掉自动存档的两条触发路径，避免跑批覆盖开发机真实存档。</summary>
        private static void IsolateSaveSystem()
        {
            foreach (var save in UnityEngine.Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                save.gameObject.SetActive(false);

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
                $"PropInteractable.{fieldName} 改名或消失了：无法构造「起对话的 Prop」，先修测试再继续");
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
