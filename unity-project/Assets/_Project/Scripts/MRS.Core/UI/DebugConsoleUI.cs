using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.World;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MRS.Core.UI
{
    /// <summary>
    /// 开发者控制台（Debug Console）。测试与开发期必备用具。
    ///
    /// 【它解决什么】
    /// 第二章起，每次想验证某段对话都要从第一章点到底 —— 这是纯粹的体力消耗。
    /// 本控制台让你按 ~ 呼出，敲一行指令就能：直接改五维去撞条件门槛、直接跳到某章某节点、
    /// 直接设心尘值。把"验证内容"从"走流程"里解放出来。
    ///
    /// 【为什么是 UIElements 动态构建，而不是 uGUI】
    /// 与 DialogueUI / DustMeterUI / Chapter1Director 的过场同源：本工程所有运行时 UI 都
    /// 直接挂在场景的 UIDocument.rootVisualElement 上，用纯 C# 搭。保持一种写法，少一处风格分歧。
    ///
    /// 【输入纪律：纯 Input System】
    /// 工程 activeInputHandler = 1（只启用 Input System Package）。任何 UnityEngine.Input.GetKeyDown
    /// 在运行时都会抛 InvalidOperationException，所以开关键一律读 Keyboard.current。
    /// 同样保留 ENABLE_INPUT_SYSTEM 条件编译，万一回切旧输入仍能编译。
    ///
    /// 【锁输入的纪律：复用 InputLock，而不是自己写一份】
    /// 呼出时 Time.timeScale = 0（冻动画/物理解算）+ InputLock.Lock(InputLockSource.Cutscene)（冻玩法输入）。
    /// InputLock 是工程里"输入被锁"的单一事实源：PlayerController / DustSystem 都读它，
    /// 对话也该读它 —— 唯一的缺口是 DialogueUI 此前没检查，本文件顺带在 DialogueUI 补了一行守卫，
    /// 让"锁输入"在对话进行中也能真正生效（否则在控制台里敲空格会把背后那句对话推走）。
    /// 该守卫按锁的来源放行：控制台上的锁（默认 Cutscene）照样挡住对话，
    /// 只有 NPC 对话自己为冻住走动上的 Dialogue 锁不挡对话键盘 —— 否则玩家按不动对话框。
    ///
    /// 【画面红线：不出现纯黑纯白高对比】
    /// 底色深紫灰、正文米白、成功用琥珀、错误用柔红（非刺眼正红）。与 UI-01 / 五支柱一致。
    ///
    /// 【指令一览】
    ///   give [维度] [数值]   增加五维（courage/tenderness/knowledge/protection/childlike）；不给数值则只显示当前值
    ///   jump [对话图] [节点]  跳转对话；对话图可写 game/dialogue/ch1_intro，或简写 ch1_intro / ch1（自动补前缀）；节点可省略（用入口节点）
    ///   setdust [0-20]       设置心尘值（达上限会触发"自然醒来"）
    ///   clear                清空输出
    ///   help                 显示帮助
    /// 开关：~ 键（Tab 上方的 ` / ~ 同键位）。Enter 执行，↑/↓ 翻阅历史。
    /// </summary>
    [AddComponentMenu("MRS/UI/Debug Console")]
    [DisallowMultipleComponent]
    public class DebugConsoleUI : MonoBehaviour
    {
        // ============ 配色（避开纯黑纯白）============
        private static readonly Color ColBg = new Color(0.10f, 0.10f, 0.13f, 0.92f);
        private static readonly Color ColBorder = new Color(0.38f, 0.35f, 0.44f);
        private static readonly Color ColFieldBg = new Color(0.16f, 0.15f, 0.20f, 0.96f);
        private static readonly Color ColText = new Color(0.95f, 0.93f, 0.88f);
        private static readonly Color ColTextDim = new Color(0.70f, 0.68f, 0.66f);
        private static readonly Color ColAccent = new Color(0.95f, 0.63f, 0.23f);   // 琥珀：成功/提示
        private static readonly Color ColError = new Color(0.95f, 0.45f, 0.40f);     // 柔红：错误（非刺眼正红）

        // 五维英文键 + 中文名，顺序与 SaveData / DialogueRunner / DialogueUI 完全一致（索引 0..4）。
        // 【纪律】严禁 warmth / gentle 等旧键名 —— 那些键会让条件判定静默通过（见 DialogueUI 注释）。
        private static readonly string[] DimKeys = { "courage", "tenderness", "knowledge", "protection", "childlike" };
        private static readonly string[] DimNames = { "勇气", "温柔", "知识", "守护", "童心" };

        [Header("依赖")]
        [Tooltip("运行时兜底。UIDocument 的 PanelSettings 引用没落盘时用它自救。" +
                 "（与 DialogueUI 同理：能编译、能运行却一个字都不显示，是本项目最难查的失败之一。）")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("外观")]
        [Tooltip("输出区最多保留多少行，超出从顶部丢弃。防止长时间测试把内存堆爆。")]
        [SerializeField, Min(20)] private int maxHistoryLines = 200;

        // ============ 运行时状态 ============
        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _panel;
        private ScrollView _log;
        private TextField _input;

        private bool _isOpen;
        private bool _focusPending;     // 延后一帧聚焦：避免"开控制台的那个 ` 键"被输入框吃掉成乱码
        private float _prevTimeScale = 1f;

        private readonly List<string> _history = new List<string>();
        private int _historyIndex = 0;

        // ============ 生命周期 ============

        private void Awake()
        {
            // 与 DialogueUI 同构：找场景里的 UIDocument，找不到就报错并禁用，不静默失效。
            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = FindFirstObjectByType<UIDocument>();
            if (_doc == null)
            {
                Debug.LogError(
                    "[DebugConsole] 场景里没有 UIDocument，开发者控制台无法挂载。" +
                    "请把它挂到含 UIDocument 的 GameObject 上，或先执行 MRS/工程配置 的场景生成菜单。");
                enabled = false;
                return;
            }
            if (_doc.panelSettings == null && fallbackPanelSettings != null)
            {
                _doc.panelSettings = fallbackPanelSettings;
                Debug.LogWarning("[DebugConsole] UIDocument 未指定 PanelSettings，已用组件上的兜底引用恢复。");
            }
            if (_doc.panelSettings == null)
            {
                Debug.LogError("[DebugConsole] UIDocument 没有指定 PanelSettings，控制台不会渲染。");
                enabled = false;
                return;
            }

            BuildUI();
        }

        private void OnDisable()
        {
            // 组件被关掉时若控制台开着，必须把时间/输入锁还原，否则玩家会卡在"游戏没崩但动不了"。
            if (_isOpen) Close();
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            bool toggle = kb != null && kb.backquoteKey.wasPressedThisFrame;
            // 回车执行：直接走 Input System 轮询（与 ~ 开关同一通道，已验证可达运行中的游戏），
            // 不再依赖 UI Toolkit 的 KeyDownEvent 冒泡——后者在内层 TextInput 处常被吞掉，导致回车不触发。
            bool submit = _isOpen && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
#else
            bool toggle = Input.GetKeyDown(KeyCode.BackQuote);
            bool submit = _isOpen && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter));
#endif
            if (toggle)
            {
                if (_isOpen) Close();
                else Open();
                return;
            }

            // 延后一帧聚焦输入框：开控制台的那个按键本帧不会被输入框吞掉，避免首字符变 `。
            if (_focusPending)
            {
                _focusPending = false;
                if (_input != null) { _input.Focus(); _input.value = ""; }
            }

            if (submit) SubmitCurrent();
        }

        // ============ UI 构建 ============

        private void BuildUI()
        {
            _root = _doc.rootVisualElement;
            if (_root == null)
            {
                Debug.LogError("[DebugConsole] UIDocument.rootVisualElement 为空，无法构建控制台。");
                enabled = false;
                return;
            }

            _panel = new VisualElement();
            _panel.name = "DebugConsole";
            _panel.style.position = Position.Absolute;
            _panel.style.left = 20f;
            _panel.style.right = 20f;
            _panel.style.top = 20f;
            _panel.style.maxHeight = 320f;
            _panel.style.flexDirection = FlexDirection.Column;
            _panel.style.paddingTop = 10f;
            _panel.style.paddingBottom = 10f;
            _panel.style.paddingLeft = 12f;
            _panel.style.paddingRight = 12f;
            _panel.style.backgroundColor = new StyleColor(ColBg);
            _panel.style.borderTopLeftRadius = 10f;
            _panel.style.borderTopRightRadius = 10f;
            _panel.style.borderBottomLeftRadius = 10f;
            _panel.style.borderBottomRightRadius = 10f;
            _panel.style.borderTopWidth = 1f;
            _panel.style.borderBottomWidth = 1f;
            _panel.style.borderLeftWidth = 1f;
            _panel.style.borderRightWidth = 1f;
            _panel.style.borderTopColor = new StyleColor(ColBorder);
            _panel.style.borderBottomColor = new StyleColor(ColBorder);
            _panel.style.borderLeftColor = new StyleColor(ColBorder);
            _panel.style.borderRightColor = new StyleColor(ColBorder);
            _panel.style.display = DisplayStyle.None;   // 默认隐藏，~ 呼出（display:None 时不接收指针事件，无需额外 pickingMode）

            var title = new Label("开发者控制台  ·  Debug Console   （~ 关闭 / Enter 执行 / ↑↓ 历史）");
            title.style.color = new StyleColor(ColAccent);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 12;
            title.style.marginBottom = 6f;
            _panel.Add(title);

            _log = new ScrollView(ScrollViewMode.Vertical);
            _log.style.flexGrow = 1;
            _log.style.minHeight = 120f;
            _log.style.maxHeight = 220f;
            _log.style.marginBottom = 8f;
            _panel.Add(_log);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;

            var prompt = new Label(">");
            prompt.style.color = new StyleColor(ColAccent);
            prompt.style.unityFontStyleAndWeight = FontStyle.Bold;
            prompt.style.fontSize = 14;
            prompt.style.marginRight = 6f;
            row.Add(prompt);

            _input = new TextField();
            _input.style.flexGrow = 1;
            _input.style.backgroundColor = new StyleColor(ColFieldBg);
            _input.style.color = new StyleColor(ColText);
            _input.style.fontSize = 14;
            // 输入框去掉主题默认那条又粗又亮的白边框：改为 1px 的柔和描边（与面板同色系），
            // 既仍是可辨识的输入区，又不刺眼、不违反"无纯黑纯白高对比"红线。
            _input.style.borderTopWidth = 1f;
            _input.style.borderBottomWidth = 1f;
            _input.style.borderLeftWidth = 1f;
            _input.style.borderRightWidth = 1f;
            _input.style.borderTopColor = new StyleColor(ColBorder);
            _input.style.borderBottomColor = new StyleColor(ColBorder);
            _input.style.borderLeftColor = new StyleColor(ColBorder);
            _input.style.borderRightColor = new StyleColor(ColBorder);
            row.Add(_input);

            // TextField 的「内层输入元素 unity-text-field__input」自带一圈又粗又亮的白边框（来自运行时主题），
            // 只设外层 TextField 的边框盖不住它——外层那圈被内层压在下面看不到了。
            // 故在挂到面板后遍历字段内【所有】 VisualElement，把内核边框全部清零、统一背景与文字色；
            // 外层 _input 仍保留 1px 柔和描边（见上），最终只呈现一条细框，不刺眼、不违反配色红线。
            _input.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                _input.Query<VisualElement>().ForEach(ve =>
                {
                    if (ve == _input) return;   // 保留外层 TextField 那一圈 1px 柔和描边，只清内核默认白边
                    ve.style.borderTopWidth = 0;
                    ve.style.borderBottomWidth = 0;
                    ve.style.borderLeftWidth = 0;
                    ve.style.borderRightWidth = 0;
                    ve.style.backgroundColor = new StyleColor(ColFieldBg);
                    if (ve is TextElement te)
                        te.style.color = new StyleColor(ColText);
                });

                // 回车执行：Enter 的 KeyDownEvent 真正的派发目标是内层 TextInput 元素，
                // 有些 Unity 版本里它会在冒泡到外层 TextField 之前就把 Enter 吞掉，导致外层回调收不到。
                // 因此直接挂在内层文本输入元素上，保证 AtTarget 阶段必定收到；拿不到内层时退回外层兜底。
                var inner = _input.Q<VisualElement>(className: "unity-text-field__input");
                if (inner != null) inner.RegisterCallback<KeyDownEvent>(OnInputKeyDown);
                else _input.RegisterCallback<KeyDownEvent>(OnInputKeyDown);
            });

            var run = new Button(SubmitCurrent) { text = "执行" };
            run.style.marginLeft = 6f;
            run.style.backgroundColor = new StyleColor(new Color(0.26f, 0.22f, 0.33f, 1f));
            run.style.color = new StyleColor(ColText);
            row.Add(run);

            _panel.Add(row);
            _root.Add(_panel);
            _panel.BringToFront();
        }

        // ============ 开关 ============

        private void Open()
        {
            if (_isOpen) return;
            _isOpen = true;

            _panel.style.display = DisplayStyle.Flex;
            _panel.BringToFront();

            // 暂停游戏：冻住动画与物理解算（deltaTime 归零），但 UIElements 的输入不受 timeScale 影响，
            // 所以控制台自己照常可输入。先存现场，关闭时原样还原。
            _prevTimeScale = Time.timeScale;
            Time.timeScale = 0f;

            // 锁玩法输入：PlayerController / DustSystem /（补守卫后的）DialogueUI 都读它。
            InputLock.Lock(InputLockSource.Cutscene);

            _focusPending = true;   // 下一帧再聚焦，避免开关键被输入框吞掉
            Log("开发者控制台已开启。输入 help 查看指令。", ColTextDim);
        }

        private void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;

            _panel.style.display = DisplayStyle.None;
            if (_input != null) { _input.value = ""; _input.Blur(); }

            // 还原现场：先恢复时间，再解锁输入（顺序无强依赖，但先时间更稳）。
            Time.timeScale = _prevTimeScale;
            InputLock.Unlock(InputLockSource.Cutscene);
        }

        /// <summary>编辑器/外部切换开关。供 MRS 菜单与编辑器辅助在 Game 视图未聚焦时也能开合控制台。</summary>
        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        // ============ 输入框事件 ============

        private void OnInputKeyDown(KeyDownEvent evt)
        {
            // 注意：回车执行已改走 Update 里的 Input System 轮询（见 Update），这里只接管 ↑/↓ 历史，
            // 用 StopPropagation 阻止光标在输入框内移动；~ 关闭也由 Update 全局轮询处理，避免双触发抖动。
            if (evt.keyCode == KeyCode.UpArrow)
            {
                RecallHistory(-1);
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.DownArrow)
            {
                RecallHistory(1);
                evt.StopPropagation();
            }
        }

        private void SubmitCurrent()
        {
            if (_input == null) return;
            string raw = _input.value ?? "";
            _input.value = "";
            string trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed)) return;

            Log("> " + trimmed, ColTextDim);
            PushHistory(trimmed);
            Execute(trimmed);
        }

        private void PushHistory(string cmd)
        {
            if (_history.Count == 0 || _history[_history.Count - 1] != cmd)
                _history.Add(cmd);
            _historyIndex = _history.Count;   // 下次 ↑ 从最新一条开始
        }

        private void RecallHistory(int dir)
        {
            if (_history.Count == 0 || _input == null) return;
            _historyIndex += dir;
            if (_historyIndex < 0) _historyIndex = 0;
            if (_historyIndex >= _history.Count) { _historyIndex = _history.Count; _input.value = ""; return; }
            _input.value = _history[_historyIndex];
        }

        // ============ 指令分发 ============

        private void Execute(string cmd)
        {
            var parts = cmd.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;

            switch (parts[0].ToLowerInvariant())
            {
                case "give": CmdGive(parts); break;
                case "jump": CmdJump(parts); break;
                case "setdust": CmdSetDust(parts); break;
                case "clear": _log.contentContainer.Clear(); Log("已清空输出。", ColTextDim); break;
                case "help": CmdHelp(); break;
                default: Log($"未知指令：{parts[0]}（输入 help 查看可用指令）", ColError); break;
            }
        }

        // ============ give：五维 ============

        private void CmdGive(string[] parts)
        {
            if (parts.Length < 2)
            {
                Log("用法：give [维度] [数值]。维度为 courage/tenderness/knowledge/protection/childlike；不给数值则只显示当前值。", ColError);
                return;
            }

            int idx = Array.IndexOf(DimKeys, parts[1].ToLowerInvariant());
            if (idx < 0)
            {
                Log($"未知维度：{parts[1]}（应为 courage/tenderness/knowledge/protection/childlike）", ColError);
                return;
            }

            var save = SaveSystem.Instance;
            if (save == null || save.Current == null)
            {
                Log("SaveSystem 未就绪，无法读写五维。", ColError);
                return;
            }

            int cur = save.Current.GetHeartDimension(idx);

            // 只给维度不给数值：显示当前值，方便先看清门槛再决定加多少。
            if (parts.Length < 3)
            {
                Log($"{DimNames[idx]} 当前值：{cur} / 100", ColAccent);
                return;
            }

            if (!int.TryParse(parts[2], out int delta))
            {
                Log($"数值无效：{parts[2]}（应为整数，可为负，例：give courage 30 / give courage -10）", ColError);
                return;
            }

            // 直接复用 SaveData.AddHeartDimension：夹在 [0,100]，与对话选项奖励写入同一套逻辑，语义一致。
            save.Current.AddHeartDimension(idx, delta);
            int now = save.Current.GetHeartDimension(idx);
            Log($"{DimNames[idx]}：{cur} → {now}（变化 {(delta >= 0 ? "+" : "")}{delta}，区间 0–100）", ColAccent);
        }

        // ============ jump：跳转对话 ============

        private void CmdJump(string[] parts)
        {
            if (parts.Length < 2)
            {
                Log("用法：jump [对话图address] [节点ID]。例：jump game/dialogue/ch1_intro a01；节点可省略，用图的入口节点。", ColError);
                return;
            }

            string address = parts[1];
            string nodeId = parts.Length >= 3 ? parts[2] : "";

            var runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                Log("场景里找不到 DialogueRunner，无法跳转对话。", ColError);
                return;
            }

            // 解析对话图：先按字面 address，再试常见前缀，方便用「章节 id」快速跳。
            // 例如 jump ch1_intro a01 / jump ch1 a01 都能命中 game/dialogue/ch1_intro。
            string resolved = address;
            DialogueGraph graph = runner.ResolveGraph(address);
            if (graph == null)
            {
                string pref = "game/dialogue/" + address;
                graph = runner.ResolveGraph(pref);
                if (graph != null) resolved = pref;
            }
            if (graph == null)
            {
                string prefIntro = "game/dialogue/" + address + "_intro";
                graph = runner.ResolveGraph(prefIntro);
                if (graph != null) resolved = prefIntro;
            }

            if (graph == null)
            {
                Log($"找不到对话图：{address}（已尝试 game/dialogue/{address} 与 game/dialogue/{address}_intro）", ColError);
                return;
            }

            // 节点可省略：落到图的默认入口节点（defaultStartNodeId，再退化为第一个有效节点）。
            if (string.IsNullOrWhiteSpace(nodeId))
                nodeId = graph.GetDefaultStartNodeId();
            if (string.IsNullOrWhiteSpace(nodeId) || graph.GetNode(nodeId) == null)
            {
                Log($"对话图「{resolved}」里找不到节点：{nodeId}", ColError);
                return;
            }

            Log($"跳转对话：{resolved} → 节点 {nodeId}", ColAccent);

            // 跳转后关闭控制台、恢复节奏，让对话正常推进（否则 timeScale=0 + 输入锁会让对话卡住）。
            Close();
            runner.StartDialogueAt(resolved, nodeId);
        }

        // ============ setdust：心尘 ============

        private void CmdSetDust(string[] parts)
        {
            var dust = DustSystem.Instance;
            if (parts.Length < 2)
            {
                if (dust != null) Log($"心尘当前值：{dust.Value} / {dust.Max}", ColAccent);
                else Log("用法：setdust [0-20]。当前场景没有 DustSystem（映界探索类场景才会挂）。", ColError);
                return;
            }

            if (!int.TryParse(parts[1], out int target))
            {
                Log($"数值无效：{parts[1]}（应为整数 0–20）", ColError);
                return;
            }

            if (dust == null)
            {
                Log("当前场景没有 DustSystem，无法设置心尘。", ColError);
                return;
            }

            int max = dust.Max;
            if (target < 0 || target > max)
            {
                Log($"超出范围：setdust 接受 0–{max}（当前上限 {max}）", ColError);
                return;
            }

            // DustSystem 只暴露 Add(delta)，用「目标 - 当前」当 delta 即可精确置值。
            dust.Add(target - dust.Value);
            int after = DustSystem.Instance != null ? DustSystem.Instance.Value : target;

            if (after < target)
            {
                // 达到上限会触发"自然醒来"（切回现实 + 清零），这是设计红线 II 的无惩罚行为，不是 bug。
                Log($"心尘已设为 {after}/{max}（达到上限触发了自然醒来，心尘已清零）", ColAccent);
            }
            else
            {
                Log($"心尘已设为 {after}/{max}", ColAccent);
            }
        }

        // ============ help ============

        private void CmdHelp()
        {
            Log("可用指令：", ColAccent);
            Log("  give [维度] [数值]   增加五维（courage/tenderness/knowledge/protection/childlike）；不给数值则显示当前值", ColTextDim);
            Log("  jump [对话图] [节点]  跳转对话；对话图可写 game/dialogue/ch1_intro，或简写 ch1_intro / ch1；节点可省略（用入口节点）", ColTextDim);
            Log("  setdust [0-20]       设置心尘值（达上限会触发自然醒来）", ColTextDim);
            Log("  clear                清空输出", ColTextDim);
            Log("  help                 显示本帮助", ColTextDim);
            Log("开关：~ 键；Enter 执行；↑/↓ 翻阅历史。", ColTextDim);
        }

        // ============ 输出 ============

        private void Log(string text, Color color)
        {
            if (_log == null) return;

            var line = new Label(text);
            line.style.color = new StyleColor(color);
            line.style.fontSize = 13;
            line.style.whiteSpace = WhiteSpace.Normal;
            line.style.flexWrap = Wrap.Wrap;
            line.style.marginTop = 1f;
            line.style.marginBottom = 1f;
            _log.Add(line);

            // 限制输出行数，超出从顶部丢弃，避免长时间测试把内存堆爆。
            var content = _log.contentContainer;
            while (content.childCount > maxHistoryLines)
            {
                var first = content.ElementAt(0);
                if (first == null) break;
                first.RemoveFromHierarchy();
            }

            // 滚动到底部：延后到布局完成后再 ScrollTo。
            // 控制台面板默认 display:None，Open 时切回 Flex 但本帧尚未布局，
            // 此时 ScrollView 内部尚未初始化，立即 ScrollTo 会在 ShouldDeferScrollTo 里 NRE。
            var log = _log;
            log.schedule.Execute(() => { if (log != null) log.ScrollTo(line); });
        }
    }
}
