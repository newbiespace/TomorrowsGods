using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 对话输入层测试（PlayMode · 真实注入）。
    ///
    /// 【为什么要这一层】
    /// 2026-11-03 的两例阻断缺陷都是「反射取证全绿、玩家却什么都做不了」：
    ///  · 缺陷一：DialogueTest 场景没有 EventSystem → UI Toolkit 收不到指针事件 → 点不动；
    ///  · 缺陷二：NpcInteractable 为「对话期间不许走动」上的锁，被 DialogueUI 当成
    ///    「玩家什么都不该操作」→ 空格 / ↑↓ / 长按全被对话自己刚上的锁吃掉。
    /// 反射只能证明画面装配对了，证明不了「玩家点得动、按得动」。这里改用
    /// InputTestFixture 往输入队列里写真事件，走 DialogueUI 自己的 Update 路径，
    /// 断言的也都是玩家眼睛看得到的输出（屏幕上第几句、哪一项带 ▸、提示条有没有出现）。
    ///
    /// 【只用公开 API】
    /// 不读 DialogueUI 的私有字段（_typing / _selectedIndex 等）：句子进度问 DialogueRunner，
    /// 选中项与提示条从 UI 元素树（公开 rootVisualElement）读。重构 UI 内部实现时不必改测试。
    /// </summary>
    [TestFixture]
    public class DialogueInputPlayModeTests : InputTestFixture
    {
        /// <summary>一键搭建出来的对话场景。按名加载是运行时路径，所以它必须在 Build Settings 里。</summary>
        private const string SceneName = "DialogueTest";

        /// <summary>选中项的字符标记，与 DialogueUI.SelectedMarker 一致（不只靠颜色表达选中）。</summary>
        private const string SelectedMarker = "▸ ";

        /// <summary>正文 Label 的结构特征：DialogueUI.BuildDialogueArea 给它设了 fontSize=18（全树唯一）。</summary>
        private const float ContentFontSize = 18f;

        private const float WaitTimeoutSeconds = 6f;

        private Keyboard _keyboard;
        private Mouse _mouse;

        private DialogueUI _ui;
        private DialogueRunner _runner;
        private UIDocument _doc;

        /// <summary>上一次 ClickAndWatchShake 期间元素有没有出现过非零位移（DialogueUI 的抖动是 ±6px、约 0.12s）。</summary>
        private bool _lastClickShook;

        // ============ 生命周期 ============

        public override void Setup()
        {
            base.Setup();

            // 跑测试时编辑器/播放器可能不在前台焦点上，丢焦点会把设备置为禁用，
            // 注入的状态事件就不再有更新 —— 表现为「按了没反应」，正是要测的那种失败形态，
            // 不能让它由焦点状态决定。
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;

            // InputTestFixture 的 Setup 会把输入系统清成「零设备」，键鼠必须自己加回来：
            // DialogueUI 读的正是 Keyboard.current，本版本也没有 VirtualKeyboard 可用。
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
        }

        public override void TearDown()
        {
            // 输入锁是静态量，一次 PlayMode 跑批只重载一次域；不复位，后一个用例会继承前一个的锁态。
            InputLock.Unlock();
            InputSystem.settings.backgroundBehavior = default;
            base.TearDown();
        }

        // ============ 指针路由完好（缺陷一的回归闸门） ============

        [UnityTest]
        public IEnumerator PointerRouting_IsWiredUp_EventSystemAndUiInputModuleExist()
        {
            yield return OpenDialogueScene();

            Assert.That(DialogueUI.IsReady, Is.True,
                "对话 UI 没建成，指针事件无从谈起（多半是 UIDocument 没挂 PanelSettings）");
            Assert.That(EventSystem.current, Is.Not.Null,
                "场景里没有 EventSystem —— UI Toolkit 的指针事件整条断掉，玩家点不动对话框（2026-11-03 缺陷一）");

            yield return null;   // 让 EventSystem 跑过一帧，currentInputModule 才落定
            Assert.That(EventSystem.current.currentInputModule, Is.InstanceOf<InputSystemUIInputModule>(),
                "EventSystem 上挂的不是 InputSystemUIInputModule；本工程只启用新输入系统，旧的 StandaloneInputModule 读不到指针");
        }

        // ============ 空格 / 回车 ============

        [UnityTest]
        public IEnumerator Space_FirstCompletesTheLine_ThenAdvances()
        {
            yield return OpenDialogueScene();
            RestartAt("a01");

            // 打字未完成：这一下空格只该把整句补全，不该跳句（UI-01 §2.1）
            yield return Tap(_keyboard.spaceKey);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a01"), "第一次按空格不该推进到下一句");
            Assert.That(ContentText(), Is.EqualTo("今天来得早啊。"), "第一次按空格该把整句立刻显示完");

            // 句子已经显示完：换回车键，该推进到下一句（两个键同义）
            yield return Tap(_keyboard.enterKey);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a02"), "回车与空格同义，都该推进到第二句");
        }

        [UnityTest]
        public IEnumerator DialogueLock_LeavesDialogueKeysAlive_UnderTheSameLock()
        {
            yield return OpenDialogueScene();
            yield return ShowLineFully("a01");

            // 复刻 NPC 对话的现场：NpcInteractable 开对话时上的正是 Dialogue 来源的锁，
            // 它唯一的职责是「不许走动」，不该顺手关掉对话自己的键盘推进。
            InputLock.Lock(InputLockSource.Dialogue);
            Assert.That(InputLock.IsLocked, Is.True, "前置条件：此刻确实处于锁定态（走动应当被冻住）");

            yield return Tap(_keyboard.spaceKey);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a02"),
                "对话锁只该冻住走动，空格推进不该被自己刚上的锁吃掉（2026-11-03 缺陷二）");

            yield return ShowLineFully("a02");

            // 再叠一层过场锁：这时对话才真的该停止吃输入 —— 给锁分来源时必须保住的原意。
            InputLock.Lock(InputLockSource.Cutscene);
            yield return Tap(_keyboard.spaceKey);
            yield return Tap(_keyboard.spaceKey);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a02"), "过场锁期间对话必须完全不吃输入");

            InputLock.Unlock(InputLockSource.Cutscene);
            yield return Tap(_keyboard.spaceKey);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a03"),
                "只解过场那一层，对话锁还在 —— 空格该立刻恢复响应");
        }

        // ============ ↑↓ 选择（含两端回绕） ============

        [UnityTest]
        public IEnumerator ArrowKeys_MoveTheHighlight_AndWrapAroundAtBothEnds()
        {
            yield return OpenDialogueScene();
            yield return ShowChoiceNodeFully("a03");

            Assert.That(SelectedIndex(), Is.EqualTo(0), "默认高亮第一个可选项");

            yield return Tap(_keyboard.downArrowKey);
            Assert.That(SelectedIndex(), Is.EqualTo(1), "↓ 该把 ▸ 移到第二项");

            yield return Tap(_keyboard.downArrowKey);
            yield return Tap(_keyboard.downArrowKey);
            Assert.That(SelectedIndex(), Is.EqualTo(0), "最后一项再按 ↓ 该绕回第一项");

            yield return Tap(_keyboard.upArrowKey);
            Assert.That(SelectedIndex(), Is.EqualTo(2), "第一项按 ↑ 该绕到最后一项");
        }

        [UnityTest]
        public IEnumerator ConfirmKey_PicksTheHighlightedChoice()
        {
            yield return OpenDialogueScene();
            yield return ShowChoiceNodeFully("a03");
            Assert.That(SelectedIndex(), Is.EqualTo(0), "默认高亮第一项");

            yield return Tap(_keyboard.downArrowKey);   // 高亮第二项「睡不着。」
            Assert.That(SelectedIndex(), Is.EqualTo(1), "确认之前，↓ 必须真的把 ▸ 挪到第二项");

            yield return Tap(_keyboard.spaceKey);       // 空格 = 确认当前高亮项

            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a04b"),
                "纯键盘流程必须玩得下去：↑↓ 选 + 空格确认，等价于鼠标点那一项（a03 的第二项就是 a04b）");
        }

        // ============ 长按快进（DialogueUI.HoldSkipDelay = 0.4s） ============

        [UnityTest]
        public IEnumerator HoldingSpace_FastForwards_AndStopsAtTheFirstChoice()
        {
            yield return OpenDialogueScene();
            RestartAt("a01");

            // 一次「按住不放」：补全当前句 → 越过已读 → 撞到需要玩家选择的节点为止
            Press(_keyboard.spaceKey);
            yield return new WaitForSecondsRealtime(0.9f);
            Release(_keyboard.spaceKey);
            yield return null;

            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a03"),
                "长按该把 a01/a02 一路快进掉（阈值 0.4s）");

            // 撞上选项节点就该停住：等它排上来再判「没越过」，否则读到的只是打字机还没走完的中间态
            yield return WaitUntil(
                () => ChoiceButtons().Count == 3 && ChoiceButtons().All(b => b.worldBound.width > 1f),
                "快进不许越过选项节点 —— 那里的空格是「确认」，不是「跳过」，必须停在 a03 等玩家自己选");
        }

        // ============ 真实点击（缺陷一里玩家第一个做不到的动作） ============

        [UnityTest]
        public IEnumerator Click_OnDialoguePanel_AdvancesTheLine()
        {
            yield return OpenDialogueScene();
            yield return ShowLineFully("a01");

            Label content = ContentLabel();
            yield return PointAt(content);
            yield return ClickAndWatchShake(content);

            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("a02"),
                "点击对话框 = 按空格推进；EventSystem 一断，这条路径整条失效（DialogueUI 挂在 _panel 上的 ClickEvent）");
        }

        [UnityTest]
        public IEnumerator Click_OnLockedChoice_ShakesExplainsAndDoesNotAdvance()
        {
            yield return OpenDialogueScene();
            yield return ShowChoiceNodeFully("f04");

            // 第三项条件 courage:ge:1，而勇气在进场景时已被归零 → 应当灰显
            var locked = ChoiceButtons()[2];
            Assert.That(SelectedIndex(), Is.EqualTo(0), "灰显项不该抢走默认高亮");

            yield return PointAt(locked);
            // 灰显项按设计永远不许长出 ▸（DialogueUI.ApplyRowStyle 对不可选项走 StripMarker 分支），
            // 而 PointerEnter 会把内部高亮挪到悬停的那一项。于是「指针真的落在灰显项上」的证据是：
            // 原本亮着的第 0 项的 ▸ 消失了，且灰显项自己没有变成选中样式。
            Assert.That(SelectedIndex(), Is.EqualTo(-1),
                "悬停灰显项后第 0 项的 ▸ 没消失 —— 要么坐标换算错了，要么 EventSystem 到面板的拾取断了");
            Assert.That(((Label)locked.ElementAt(0)).text, Does.Not.StartWith(SelectedMarker),
                "灰显项不许看起来像被选中（UI-01 §2.2）");

            yield return ClickAndWatchShake(locked);

            Assert.That(_lastClickShook, Is.True, "点击灰显项该有轻微抖动（UI-01 §2.2）");
            Label tip = FindLabel("勇气还不足够");
            Assert.That(tip, Is.Not.Null, "灰显项该说明原因，而不是静默无效");
            Assert.That(tip.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "原因提示条该真的显示出来");
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo("f04"), "灰显项不许被选中，也不该顺手推进对话");
        }

        // ============ f13 整句显示（原 S10-A 长行闸门，L10N-04 后改挂定稿正典） ============

        /// <summary>
        /// f13 科普台词以 L10N-04 批准的定稿剧本短文为准（DLG_CH1_AYING_002 / CanonLine=309），
        /// 必须在对话框里整句显示、不被打字机截断、不溢出面板/屏幕。
        /// 这里量的是玩家真正看到的 Label 元素树（worldBound），不是读 CSV 或 .asset。
        /// 原 S10-A 扩写长文已按 CONTENT_CONFLICTS.md §1 归入 UI_CODEX_NOTE_SWINE_SENSE_*；
        /// 长行压力覆盖待另择节点补测，本例只守 f13 当前正典整句。
        /// </summary>
        [UnityTest]
        public IEnumerator F13LongLine_DisplaysFully_WithoutClippingOrOverflow()
        {
            const string expected =
                "它闻不出味道。它能靠鼻子找到食物，也靠鼻子认出同类。";

            yield return OpenDialogueScene();
            yield return ShowLineFully("f13");

            // 1) 文本本身：图节点与玩家可见 Label 都必须是定稿正典整句（防「只改 CSV 没重导」的静默不生效）
            Assert.That(_runner.CurrentNode.text, Is.EqualTo(expected),
                "f13 图节点文本未更新：CSV 改了但 .asset 没重导，运行时读的是旧图");
            Label label = ContentLabel();
            Assert.That(label.text, Is.EqualTo(expected),
                "f13 正文 Label 未显示定稿正典整句（打字机截断/补全分支异常）");

            // 2) 布局：Label 已排版，且没有横向/纵向溢出屏幕，也没被父容器裁切
            Rect root = Root().worldBound;
            Rect bound = label.worldBound;
            Assert.That(bound.width > 1f && bound.height > 1f,
                $"f13 正文没有排版（{bound}）—— 玩家看不到文字");
            Assert.That(bound.x >= root.x - 1f && bound.xMax <= root.xMax + 1f,
                $"f13 正文横向溢出面板：label={bound}, root={root}");
            Assert.That(bound.y >= root.y - 1f,
                $"f13 正文把面板顶出屏幕顶部（长文本纵向溢出）：label={bound}, root={root}");

            VisualElement textColumn = label.parent;
            Rect parent = textColumn.worldBound;
            Assert.That(bound.height <= parent.height + 1f,
                $"f13 正文高度超过文本列，可能被裁切：label={bound.height}, parent={parent.height}");
        }

        // ============ 独立长文本显示压力测试（L10N-12 恢复，与 f13 正典短文本测试互不替代） ============

        /// <summary>
        /// 合成中文长文本压力场景：用只在内存里存在的临时图注入 Runner，
        /// 不修改第一章定稿剧本、不修改正式 CSV / DialogueGraph 资产、不改 UI 布局。
        /// 覆盖连续中文、中文标点、显式换行、自动折行、打字机逐字显示、
        /// 面板/屏幕边界与整句完整显示。上面 f13 用例只守正典短文本，不能替代本例。
        /// </summary>
        [UnityTest]
        public IEnumerator SyntheticLongText_DisplaysFully_WithoutClippingOrOverflow()
        {
            const string stressNodeId = "L10N12_STRESS";
            const string synthetic =
                "夜里的巷子很长，风从墙缝里挤进来，带着潮气和旧木头的味道。" +
                "小满把外套裹紧了一些，低头看着脚下的影子——它一会儿被路灯拉长，" +
                "一会儿又缩回鞋边，像一只不肯跟得太近的小动物。\n" +
                "她想起爷爷说过的话：「有些东西你追着它跑，它反而跑得更快；" +
                "你停下来，把它放在手心里，它才肯告诉你名字。」" +
                "于是她真的停了下来，数了数自己的呼吸：一、二、三……";

            yield return OpenDialogueScene();

            var syntheticGraph = ScriptableObject.CreateInstance<DialogueGraph>();
            syntheticGraph.graphAddress = "game/dialogue/l10n12_stress";
            syntheticGraph.nodes = new List<DialogueNode>
            {
                new DialogueNode { nodeId = stressNodeId, speaker = "", text = synthetic, locKey = "" }
            };
            _runner.SetGraphProvider(new SyntheticGraphProvider(syntheticGraph));
            _runner.StartDialogueAt(syntheticGraph.graphAddress, stressNodeId);

            Assert.That(_runner.CurrentNode, Is.Not.Null, "合成图节点没能启动");
            Assert.That(_runner.CurrentNode.text, Is.EqualTo(synthetic), "Runner 读到的不是合成文本");

            // 打字机：中途至少观察到一帧「已显示部分字符、但还不是全文」。
            bool sawPartial = false;
            double partialDeadline = Time.realtimeSinceStartupAsDouble + WaitTimeoutSeconds;
            while (Time.realtimeSinceStartupAsDouble < partialDeadline)
            {
                string shown = ContentText();
                if (shown.Length > 0 && shown.Length < synthetic.Length) { sawPartial = true; break; }
                yield return null;
            }
            Assert.That(sawPartial, Is.True, "没有观察到打字机逐字显示（瞬间全文或直接截断）");

            // 长文本约 150 字 × 0.035s/字，放宽等待窗口；只等自然打完，不按空格补全。
            Label label = ContentLabel();
            yield return WaitUntil(() => label.text == synthetic && Root().resolvedStyle.width > 1f,
                "合成长文本显示完整并排版", 15f);

            int stable = 0;
            double stableDeadline = Time.realtimeSinceStartupAsDouble + 5f;
            while (stable < 2)
            {
                yield return null;
                if (Time.realtimeSinceStartupAsDouble > stableDeadline)
                    Assert.That(stable, Is.AtLeast(2), "长文本显示完整后仍在抖动");
                stable = label.text == synthetic ? stable + 1 : 0;
            }

            // 完整文本、保留换行、自动折行、面板/屏幕边界、父容器不裁切。
            Assert.That(label.text, Is.EqualTo(synthetic), "长文本被截断或补全异常");
            Assert.That(label.text.Contains("\n"), Is.True, "合成文本里的换行没有保留");
            Rect root = Root().worldBound;
            Rect bound = label.worldBound;
            Assert.That(bound.width > 1f && bound.height > label.resolvedStyle.fontSize * 2f,
                $"长文本没有自动折行：label={bound}, fontSize={label.resolvedStyle.fontSize}");
            Assert.That(bound.x >= root.x - 1f && bound.xMax <= root.xMax + 1f,
                $"长文本横向溢出面板：label={bound}, root={root}");
            Assert.That(bound.y >= root.y - 1f && bound.yMax <= root.yMax + 1f,
                $"长文本纵向溢出面板：label={bound}, root={root}");
            Rect parent = label.parent.worldBound;
            Assert.That(bound.height <= parent.height + 1f,
                $"长文本高度超过文本列，可能被裁切：label={bound.height}, parent={parent.height}");
        }

        /// <summary>仅供长文本压力用例使用的内存图寻址器；不读盘、不写盘、不进正式图库。</summary>
        private sealed class SyntheticGraphProvider : IDialogueGraphProvider
        {
            private readonly DialogueGraph _graph;
            public SyntheticGraphProvider(DialogueGraph graph) { _graph = graph; }
            public DialogueGraph Resolve(string address) =>
                string.Equals(address, _graph.graphAddress, StringComparison.Ordinal) ? _graph : null;
        }

        // ============ 场景与输入驱动 ============

        /// <summary>
        /// 载入对话场景并做三件事：抓引用、掐掉自动存档、清掉上一用例残留的输入锁。
        /// 每个用例各加载一次，拿到干净的 DialogueUI（已读集合是实例字段，随场景重建归零）。
        /// </summary>
        private IEnumerator OpenDialogueScene()
        {
            AsyncOperation operation = PlayModeTestSceneLoader.LoadTestScene(SceneName, LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null,
                $"加载场景「{SceneName}」失败：它必须在 Build Settings 里（菜单 MRS/工程配置/创建对话测试场景）");
            yield return operation;

            _ui = UnityEngine.Object.FindFirstObjectByType<DialogueUI>();
            _runner = UnityEngine.Object.FindFirstObjectByType<DialogueRunner>();
            _doc = UnityEngine.Object.FindFirstObjectByType<UIDocument>();
            Assert.That(_ui, Is.Not.Null, "场景里没有 DialogueUI");
            Assert.That(_runner, Is.Not.Null, "场景里没有 DialogueRunner");
            Assert.That(_doc, Is.Not.Null, "场景里没有 UIDocument");

            IsolateSaveSystem();
            InputLock.Unlock();

            yield return null;   // 让 Start() 跑完（autoStart 的开场白在这里起）
            yield return WaitUntil(() => _runner.CurrentNode != null, "开场白没自动出现（autoStart / startNodeId）");

            // 指针必须先归位：设备跨用例复用，上一个用例 warp 到的位置会在新场景里立刻补发
            // PointerEnter —— 实测把选项节点的默认高亮从第 0 项挪到上一用例点过的那一项，
            // 于是纯键盘用例的起点就是脏的。玩家用键盘时鼠标不会悬在选项上，这里同样先把它挪开。
            yield return ParkPointer();
        }

        /// <summary>
        /// 把指针移到屏幕上没有可点东西的角落（左上角）。面板贴底排版，选项区在下方，
        /// 顶边这条带子只剩背景 —— 悬停回调不会因此落到任何交互元素上。
        /// </summary>
        private IEnumerator ParkPointer()
        {
            Assert.That(Screen.width > 0 && Screen.height > 0,
                $"读不到屏幕尺寸（{Screen.width}x{Screen.height}）");

            Move(_mouse.position, new Vector2(4f, Screen.height - 4f));
            yield return null;
            yield return null;   // 位置要被一帧输入更新处理，悬停状态才落得下来
        }

        /// <summary>
        /// 存档隔离。DialogueTest 里的 SaveSystem 每 120 秒自动存档（SaveSystem.cs:160），
        /// 而它是 DontDestroyOnLoad —— 跑批时间一长就会覆盖开发者真实的 save_auto.json。
        /// 只关 GameObject（停掉 Update 计时），不销毁组件：DialogueUI 仍要读 Save.Current 判门槛。
        /// 顺带把勇气归零：读进来的可能是开发机上的真存档，灰显判定必须有确定的起点。
        /// </summary>
        private void IsolateSaveSystem()
        {
            // 每次加载场景都会多出一个 SaveSystem（上一个已经是 DontDestroyOnLoad 的持久实例），全量关一遍
            foreach (SaveSystem save in UnityEngine.Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                save.gameObject.SetActive(false);

            if (SaveSystem.Instance != null)
                SaveSystem.Instance.Current.SetHeartDimension(0, 0);
        }

        /// <summary>重新起一句。先清空已读，免得「已读瞬显」把打字机整条跳过，让各用例走各自该走的分支。</summary>
        private void RestartAt(string nodeId)
        {
            _ui.ClearReadHistory();
            _ui.Play(nodeId);
        }

        /// <summary>
        /// 把某一句显示到完整（等打字机自己打完，不靠空格补全），避免和补全分支抢时序。
        /// 末尾多让一帧：Typewriter 打完最后一个字的那一帧里 _typing 还没清，
        /// 那一帧按键会先撞上「补全整句」分支，用例读到的就成了假稳定态。
        /// 【为什么轮询而不是只等一帧】末字写进 Label 与 _typing 清零之间固定差一帧，
        /// 而 WaitUntil 被满足的那一帧可能正好在这条缝里 —— 只补一帧就成了掷硬币：
        /// 实测同一句（15 字 × 0.035s ≈ 0.53s）在补全分支上时好时坏。
        /// 所以这里一路轮询到「打完之后至少再稳两帧」，判据仍带「已排版」：
        /// 面板没布局时元素树已经建好，只等文字会读到没排过的树。
        /// </summary>
        private IEnumerator ShowLineFully(string nodeId)
        {
            RestartAt(nodeId);
            Assert.That(_runner.CurrentNode.nodeId, Is.EqualTo(nodeId), $"从「{nodeId}」起对话却没落在这句上");
            string full = _runner.CurrentNode.text ?? "";

            yield return WaitUntil(
                () => ContentText() == full && Root().resolvedStyle.width > 1f,
                $"等打字机把「{nodeId}」显示完整并排版");

            int stable = 0;
            double deadline = Time.realtimeSinceStartupAsDouble + WaitTimeoutSeconds;
            while (stable < 2)
            {
                yield return null;
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    Assert.That(stable, Is.AtLeast(2),
                        $"「{nodeId}」显示完整后连续两帧稳定态没等到：打字机在末字之后还在改文本");
                stable = ContentText() == full && Root().resolvedStyle.width > 1f ? stable + 1 : 0;
            }
        }

        /// <summary>
        /// 走到一个「有选项、等玩家自己选」的节点的稳定态。
        /// 【为什么选项节点必须单独等】选项是在 BuildChoices 里跟着正文一起建进元素树的，
        /// 而正文由 Typewriter 一个字一个字往外吐 —— 只等「选项出现」等于抢在打字机打完之前按键，
        /// 那一下空格会先撞进「补全整句」分支（DialogueUI.cs:1015），玩家看到的则是
        /// 「按了确认却什么都没选」。这里等到正文出全、且选项真的排版上屏为止。
        /// </summary>
        private IEnumerator ShowChoiceNodeFully(string nodeId, int choiceCount = 3)
        {
            yield return ShowLineFully(nodeId);
            yield return WaitUntil(
                () => ChoiceButtons().Count == choiceCount
                      && ChoiceButtons().All(b => b.worldBound.width > 1f),
                $"节点「{nodeId}」的 {choiceCount} 个选项没出现在屏幕上");
            // 排版完到能安全接键之间还差一帧（同 ShowLineFully），悬停高亮也得等布局落地才认
            yield return null;
            yield return null;
        }

        /// <summary>
        /// 一次「按下 → 松开」。注入进去的是状态事件，要等下一帧的玩家循环才被处理，
        /// 所以按下之后必须让出帧，DialogueUI.Update 才可能读到 wasPressedThisFrame。
        /// 按住两帧（约 33ms）远不到 0.4s 的长按阈值，不会被误判成快进。
        /// </summary>
        private IEnumerator Tap(KeyControl key)
        {
            Press(key);
            yield return null;
            yield return null;
            Release(key);
            yield return null;
        }

        /// <summary>
        /// 把真实指针移到某个元素的中心。之后可以观察悬停回调的副作用（选项高亮）来确认
        /// 指针真的落到了它身上，再决定按不按这一下。
        /// </summary>
        private IEnumerator PointAt(VisualElement target)
        {
            Move(_mouse.position, ScreenPointFor(target));
            yield return null;
            yield return null;   // 指针位置要被一帧输入更新处理，悬停回调才落得下来
        }

        /// <summary>
        /// 在当前指针位置按一下左键：按下与松开分处不同帧（真点击就是这么两个事件），
        /// 松手之后的若干帧里顺手采样抖动。全程走 EventSystem → 面板拾取 → ClickEvent，
        /// 也就是玩家那一条链路，不去绕过它。
        /// </summary>
        private IEnumerator ClickAndWatchShake(VisualElement target)
        {
            _lastClickShook = false;

            Press(_mouse.leftButton);
            yield return null;
            yield return null;
            Release(_mouse.leftButton);

            // 抖动协程总长约 0.12s；采 14 帧（约 0.23s）必定覆盖到它
            for (int i = 0; i < 14; i++)
            {
                yield return null;
                StyleTranslate translate = target.resolvedStyle.translate;
                if (translate.value.x != 0f || translate.value.y != 0f) _lastClickShook = true;
            }
        }

        /// <summary>
        /// 面板坐标 → 屏幕像素。PanelSettings 开了缩放时这两套坐标不是 1:1
        /// （实测屏幕 998x535 对应面板根 1966x1054），而且 UI Toolkit 的 y 自上而下、
        /// Input System 的 y 自下而上，必须翻一次。缩放比用「面板根 / 屏幕」现算，不去猜 scaleFactor。
        /// </summary>
        private Vector2 ScreenPointFor(VisualElement target)
        {
            Rect root = Root().worldBound;
            Assert.That(root.width > 1f && root.height > 1f,
                $"面板没有排版（面板根 {root}）—— 指针无处可点");
            Assert.That(Screen.width > 0 && Screen.height > 0,
                $"读不到屏幕尺寸（{Screen.width}x{Screen.height}）");

            Vector2 center = target.worldBound.center;
            var point = new Vector2(
                center.x / (root.width / Screen.width),
                Screen.height - center.y / (root.height / Screen.height));

            Assert.That(point.x >= 0f && point.x <= Screen.width && point.y >= 0f && point.y <= Screen.height,
                $"换算出的指针 {point} 落在屏幕 {Screen.width}x{Screen.height} 之外" +
                $"（面板坐标 {center}，面板根 {root}）—— 坐标系换算失配");
            return point;
        }

        private IEnumerator WaitUntil(Func<bool> condition, string what, double timeoutSeconds = WaitTimeoutSeconds)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(condition(), Is.True, $"等待超时（{timeoutSeconds}s）：{what}");
        }

        // ============ 从元素树读「玩家看到的东西」 ============

        private VisualElement Root()
        {
            Assert.That(_doc, Is.Not.Null, "还没载入场景就来读 UI");
            Assert.That(_doc.rootVisualElement, Is.Not.Null,
                "UIDocument 没有面板 —— 屏幕上一个字都不会有（PanelSettings 缺失）");
            return _doc.rootVisualElement;
        }

        private Label ContentLabel()
        {
            Label label = Root().Query<Label>().ToList().FirstOrDefault(l => l.style.fontSize.value == ContentFontSize);
            Assert.That(label, Is.Not.Null, $"元素树里找不到正文 Label（fontSize={ContentFontSize}）");
            return label;
        }

        private string ContentText() => ContentLabel().text;

        /// <summary>选项按钮，顺序与 CSV 的 choiceIndex 一致。</summary>
        private List<Button> ChoiceButtons() => Root().Query<Button>().ToList();

        /// <summary>当前带 ▸ 标记的是第几项，没有则 -1。用文字标记而不是颜色判定：色觉友好，也便于断言。</summary>
        private int SelectedIndex()
        {
            List<Button> buttons = ChoiceButtons();
            for (int i = 0; i < buttons.Count; i++)
            {
                // 选项文字 Label 恒为按钮的第一个子元素（见 DialogueUI.BuildChoices）
                if (buttons[i].ElementAt(0) is Label label && label.text.StartsWith(SelectedMarker)) return i;
            }
            return -1;
        }

        private Label FindLabel(string text) =>
            Root().Query<Label>().ToList().FirstOrDefault(l => l.text == text);
    }
}
