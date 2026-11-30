using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Controls;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.World;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MRS.Core.UI
{
    /// <summary>
    /// 运行时对话 UI —— T-04 原型（Vertical Slice 用）。
    ///
    /// 【职责边界】
    /// 只做「把 DialogueRunner 的当前节点呈现出来 + 把玩家意图回传给 Runner」。
    /// 不解释剧情、不推进分支逻辑、不写存档 —— 那些都在 DialogueRunner / SaveSystem 里。
    ///
    /// 【实现方式：纯 C# 动态构建，不依赖 UXML/USS】
    /// 理由：一个人开发 + AI 辅助，改 C# 比改 UXML/USS 的反馈回路短。
    /// 代价：样式无法用美术直接调，最终版必须迁移到 UXML/USS 并接入 UI-01 的水彩纸纹。
    /// 因此本类被明确标注为「原型」，不承诺长期可维护性。
    ///
    /// 【对照 UI-01（docs/80-体验设计/01-UI与交互规范.md）的落地情况】
    /// - §2.1 底部对话框（名在左、正文在下）+ 打字机 30–45ms/字 …… 已实现
    /// - §2.1 选项竖排、最多 3 项、首项高亮 ……………………………… 已实现（↑↓ / 十字键切换高亮）
    /// - §2.1 维度门槛徽标 ui_codex_{键}，达标亮/不达标灰，**不显示数字** … 已实现（无美术资源时文字兜底）
    /// - §2.1 长按跳过已读 ………………………………………………… 已实现（键盘/手柄长按 0.4s）
    /// - §2.2 自动推进 1.5s（开关） ………………………………………… 已实现
    /// - §2.2 条件不满足仍可见但置灰、点击无效并轻微抖动 ……………… 已实现
    /// - §2.2 映界中对话界面顶部显示心尘条 …………………………… 已实现（数值源见 SetHeartDust 注释）
    /// - 1280x720 / 1280x800 多分辨率边距与选项点击区域 …… 已实现（flex + 百分比边距，不改共享 PanelSettings）
    /// - 多语言（JP 0.85x / EN 膨胀回归） ……………………………… 未实现，等 Localization 接入
    ///
    /// 【纪律：输入必须走 Input System】
    /// 本工程 activeInputHandler = 1（Player Settings 只勾了 Input System Package）。
    /// 这种设置下调用旧版 UnityEngine.Input.GetKeyDown 会在运行时抛
    /// InvalidOperationException（不是静默失效），所以键盘读取一律用
    /// UnityEngine.InputSystem.Keyboard.current，并保留 ENABLE_INPUT_SYSTEM
    /// 条件编译以便回切旧输入时仍能编译。
    ///
    /// 【纪律：五维英文键以代码为准】
    /// courage / tenderness / knowledge / protection / childlike（索引 0..4）。
    /// 严禁使用 warmth / guardian / gentle 等旧键名 —— 那些键会让条件判定静默通过。
    ///
    /// 【纪律：不出现纯黑纯白】
    /// 全部颜色为暖米白 / 深紫灰 / 琥珀，避免 UI-01 与五支柱红线里的高对比纯黑白。
    /// </summary>
    [AddComponentMenu("MRS/UI/Dialogue UI")]
    [DisallowMultipleComponent]
    public class DialogueUI : MonoBehaviour
    {
        // ============ 打字音（占位接口） ============

        /// <summary>
        /// 打字音挂载点（占位，未接入真实音效）。
        ///
        /// 打字机每打出一个字触发一次。将来有素材时，在外部订阅并在此播放即可，
        /// DialogueUI 其余逻辑无需改动：
        /// <code>
        ///   DialogueUI.OnTypeBlip += () => AudioManager.Sfx("ui.type");
        /// </code>
        /// 订阅方务必自行节流 / 限频（例如每 N 个字响一次），避免每个字都打一声造成噪音。
        /// 当前不订阅、不发声，仅作为替换素材时的唯一接入点。
        /// </summary>
        public static event Action OnTypeBlip;

        /// <summary>
        /// 立绘解析接口（占位，未接入真实立绘）。
        ///
        /// 将来有角色立绘时，外部订阅此委托即可让对话框自动显示对应立绘：
        /// <code>
        ///   DialogueUI.PortraitResolver = speaker => PortraitBook.Get(speaker);
        /// </code>
        /// 返回 null / 不订阅 → 立绘槽位隐藏，对话框保持纯文本布局（零排挤）。
        /// 解析方务必自带容错（找不到角色返回 null 即可），异常会被本类捕获并告警，
        /// 不会把对话卡死。这是「先留位置、出图即插」的预留接口，UI 其余逻辑无需改动。
        /// </summary>
        public static Func<string, Sprite> PortraitResolver { get; set; }

        /// <summary>
        /// NPC 显示名解析委托（TG-WB-NPC-07，可选注入）。
        /// 入参 (speaker, portraitId)，返回非空字符串时覆盖名字栏；返回 null / 空则沿用 speaker 原文。
        /// 注入方通常为 MRS.Data.NpcDialogueResolver.TryGetDisplayName 适配：仅当 speaker 是 npc id
        /// 时才替换为 NpcRecord.displayName，已是中文显示名（如「小满」）时返回 null，
        /// 因此不会覆盖现有正确显示文本，也不影响正文的本地化（L.Get 只作用于正文）。
        /// 未注入时行为与接入前逐字一致。
        /// </summary>
        public static Func<string, string, string> NpcNameResolver { get; set; }

        /// <summary>
        /// NPC 头像标识解析委托（TG-WB-NPC-07，可选注入）。
        /// 入参 (speaker, portraitId)，返回非空字符串时作为头像标识交给
        /// <see cref="PortraitResolver"/>；返回 null / 空则沿用旧行为（直接传 speaker）。
        /// 注入方通常返回 NpcRecord.portraitId（短名），不假定它与 npc id 相同。
        /// 未注入时行为与接入前逐字一致。
        /// </summary>
        public static Func<string, string, string> NpcPortraitKeyResolver { get; set; }

        /// <summary>
        /// 对白正文/选项文本的显示层后处理器（TG-DEV-07 / WP-C）。
        ///
        /// 默认由 <see cref="PlayerDialogueTextResolver"/> 从当前存档替换 {PLY_*} 占位符；
        /// 测试可注入标记函数验证「DialogueUI 确实在显示前调用」。
        /// 注入点只影响显示，不改写 DialogueGraph 原文、条件或跳转。
        /// </summary>
        public static Func<string, string> TextPostProcessor { get; set; }

        /// <summary>
        /// 解析名字栏文本。供委托注入方与 EditMode 测试复用；未注入 NpcNameResolver 时
        /// 直接返回 speaker 原文，与接入前一致。
        /// </summary>
        public static string ResolveDisplayName(string speaker, string portraitId)
        {
            if (NpcNameResolver != null)
            {
                try
                {
                    string resolved = NpcNameResolver(speaker, portraitId);
                    if (!string.IsNullOrWhiteSpace(resolved)) return resolved;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[DialogueUI] NpcNameResolver 抛异常（speaker={speaker}）：{e.Message}");
                }
            }
            return speaker ?? "";
        }

        /// <summary>
        /// 解析头像标识。未注入 NpcPortraitKeyResolver 时返回 speaker，与接入前一致。
        /// </summary>
        public static string ResolvePortraitKey(string speaker, string portraitId)
        {
            if (NpcPortraitKeyResolver != null)
            {
                try
                {
                    string resolved = NpcPortraitKeyResolver(speaker, portraitId);
                    if (!string.IsNullOrWhiteSpace(resolved)) return resolved;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[DialogueUI] NpcPortraitKeyResolver 抛异常（speaker={speaker}）：{e.Message}");
                }
            }
            return speaker ?? "";
        }

        /// <summary>打字音素材占位（当前未接入；将来接入时由 OnTypeBlip 订阅方消费，或直接在此播放）。</summary>
        [Header("打字音（占位，未接入）")]
        [Tooltip("预留：将来用真实打字音 clip 替换程序化占位音。当前不会发声。")]
        [SerializeField] private AudioClip typeBlip;

        // ============ 常量 ============

        /// <summary>长按多少秒后开始「跳过已读」。0.4s 约等于一次不刻意的按压。</summary>
        private const float HoldSkipDelay = 0.4f;

        /// <summary>五维英文键，顺序与 SaveData / DialogueRunner 完全一致（索引 0..4）。</summary>
        private static readonly string[] DimKeys =
            { "courage", "tenderness", "knowledge", "protection", "childlike" };

        /// <summary>维度中文名（徽标兜底文字与提示文案用）。</summary>
        private static readonly string[] DimNames = { "勇气", "温柔", "知识", "守护", "童心" };

        /// <summary>首项高亮的字符标记。不只靠颜色表达选中（色觉友好）。</summary>
        private const string SelectedMarker = "▸ ";

        // 色板：全部避开纯黑纯白（红线：不出现纯黑纯白高对比画面）
        private static readonly Color ColText = new Color(0.96f, 0.94f, 0.89f);           // 米白正文
        private static readonly Color ColTextDim = new Color(0.72f, 0.70f, 0.68f);        // 灰显文字
        private static readonly Color ColPanelBg = new Color(0.12f, 0.11f, 0.16f, 0.86f); // 深紫灰对话框
        private static readonly Color ColChoiceBg = new Color(0.26f, 0.22f, 0.33f, 0.95f);
        private static readonly Color ColChoiceBgIdle = new Color(0.21f, 0.19f, 0.26f, 0.92f);
        private static readonly Color ColChoiceBorderIdle = new Color(0.38f, 0.35f, 0.44f);
        private static readonly Color ColChoiceBgDim = new Color(0.17f, 0.16f, 0.19f, 0.85f);
        private static readonly Color ColChoiceBorderDim = new Color(0.28f, 0.27f, 0.31f);
        private static readonly Color ColAccent = new Color(0.95f, 0.63f, 0.23f);         // 琥珀：首项高亮 / 心尘
        private static readonly Color ColTrackBg = new Color(0.18f, 0.17f, 0.21f, 0.92f);

        // ============ Inspector ============

        [Header("驱动")]
        [Tooltip("场景里的 DialogueRunner。留空则运行时查找并告警。")]
        [SerializeField] private DialogueRunner runner;
        [SerializeField] private SaveSystem saveSystem;

        [Tooltip("自动播放的起始节点 id。留空则不自动开始，等外部调用 Play()。")]
        [SerializeField] private string startNodeId = "a01";
        [SerializeField] private bool autoStart = true;

        [Header("容错")]
        [Tooltip(
            "运行时兜底。UIDocument 的 PanelSettings 引用没落盘时用它自救 —— " +
            "「能编译、能运行、一个字都不显示」是本项目已知最难查的失败，且已出现过两次。")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("表现")]
        [Tooltip("单字间隔（秒）。UI-01：30-45ms 可调。")]
        [Range(0f, 0.2f)]
        [SerializeField] private float typeSpeed = 0.035f;
        [Tooltip("UI-01 §2.1：选项最多 3 项。超出部分不显示并告警。")]
        [Range(1, 3)]
        [SerializeField] private int maxChoiceCount = 3;

        [Header("推进")]
        [Tooltip("UI-01 §2.2：自动推进开关。关闭时需玩家按键/点击。")]
        [SerializeField] private bool autoAdvance = false;
        [Tooltip("自动推进的停留时长（秒）。UI-01 §2.2：1.5s。")]
        [Range(0.2f, 5f)]
        [SerializeField] private float autoAdvanceDelay = 1.5f;
        [Tooltip("重读已读过的节点时跳过打字机直接显示全文（长按跳过是第二层保险）。")]
        [SerializeField] private bool skipTypingOnReplay = true;

        [Header("五维徽标（可留空，留空则用文字兜底）")]
        [Tooltip("按 courage/tenderness/knowledge/protection/childlike 顺序放 5 张 ui_codex_* 图标。")]
        [SerializeField] private Texture2D[] dimensionIcons = new Texture2D[5];

        [Header("心尘（映界）")]
        [Tooltip("心尘上限。玩法系统 §3.3 定为 20。")]
        [SerializeField] private int dustMax = 20;

        // ============ 运行时状态 ============

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _container;
        private VisualElement _choices;
        private VisualElement _panel;
        private Label _nameLabel;
        private Label _contentLabel;
        private Label _continueHint;
        private Label _tooltip;

        private VisualElement _portraitSlot;   // 立绘槽位（左），无图时隐藏
        private VisualElement _panelText;       // 文本列（名 + 正文 + 继续提示）

        private VisualElement _dustPanel;
        private VisualElement _dustFill;
        private Label _dustWarn;

        private DialogueNode _current;
        private string _fullText = "";
        private bool _typing;
        private Coroutine _typeCoroutine;
        private Coroutine _autoCoroutine;
        private readonly StringBuilder _sb = new StringBuilder(128);

        private sealed class ChoiceRow
        {
            public Button Button;
            public Label Label;
            public bool Available;
            public string Reason;
        }

        private readonly List<ChoiceRow> _rows = new List<ChoiceRow>();
        private int _selectedIndex;

        /// <summary>
        /// 本次会话内已读完的节点 id（跳过已读 / 重读瞬显用）。
        /// 【未落盘】跨存档的已读记录需要 SaveData 追加字段（Schema v2），
        /// 那是独立的一次结构变更，不该由 UI 顺手改。
        /// </summary>
        private readonly HashSet<string> _readNodes = new HashSet<string>();

        private float _holdTime;
        private bool _holding;
        private int _dust;
        private bool _built;

        // ============ 生命周期 ============

        private void Awake()
        {
            if (saveSystem == null) saveSystem = SaveSystem.Instance;
            if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                Debug.LogError("[DialogueUI] 场景里找不到 DialogueRunner，对话 UI 无法工作。");
                enabled = false;
                return;
            }
            BuildUI();
        }

        private void OnEnable()
        {
            if (runner != null)
            {
                runner.OnNodeChanged += Render;
                runner.OnDialogueEnded += OnDialogueEnded;
            }
            WorldStateDirector.OnLayerChanged += OnWorldLayerChanged;

            // 心尘数值源接入（v2 字段落地后补齐）：
            // 本条与 HUD 的 DustMeterUI 显示同一份数值 —— 对话中也能看到映界状态。
            DustSystem.OnDustChanged += OnDustChanged;
            var dust = DustSystem.Instance;
            if (dust != null) OnDustChanged(dust.Value, dust.Max);
        }

        private void OnDisable()
        {
            IsReady = false;
            if (runner != null)
            {
                runner.OnNodeChanged -= Render;
                runner.OnDialogueEnded -= OnDialogueEnded;
            }
            WorldStateDirector.OnLayerChanged -= OnWorldLayerChanged;
            DustSystem.OnDustChanged -= OnDustChanged;
            StopTyping();
            StopAutoAdvance();
        }

        private void Start()
        {
            RefreshDustVisibility();
            if (autoStart && !string.IsNullOrWhiteSpace(startNodeId) && runner != null)
            {
                runner.StartDialogue(startNodeId);
            }
        }

        /// <summary>
        /// 存档兜底访问器：Awake 在不同 GameObject 间的执行顺序未定义，
        /// 若 SaveSystem 的 Awake 晚于本组件，Awake 里缓存到的是 null，
        /// 会导致「所有带 condition 的选项都被判为可选」。使用点必须再兜一次。
        /// </summary>
        private SaveSystem Save =>
            saveSystem != null ? saveSystem : (saveSystem = SaveSystem.Instance);

        private void Update()
        {
            if (!_built || _current == null) return;

            // 输入锁定时不处理推进输入：层间过渡 / 开发者控制台开启 / 过场期间，玩家不该还能推进对话。
            // InputLock 是本工程"输入被锁"的单一事实源（PlayerController / DustSystem 都读它），
            // 对话此前漏了这层，导致控制台（或过渡）期间敲空格会把背后那句对话推走。
            // 补上后"锁输入"在对话进行中也真正生效。
            //
            // 【唯一的例外：对话自己上的锁】
            // NpcInteractable 为了"对话期间不许走动"会在开对话时 Lock(Dialogue) —— 那正是对话
            // 正在进行的原因。若这里连它一起挡，每一段 NPC 对话的空格推进、↑↓ 选项、长按快进
            // 都会被自己刚上的锁吃掉，表现是"点得动、按不动"，且 Console 一声不响。
            if (InputLock.IsLockedByAnythingExcept(InputLockSource.Dialogue)) return;

            // 存档菜单允许在对话中打开（allowDuringDialogue）。
            // 菜单开着时对话不该再吃输入：手柄 B 会同时"关菜单 + 推进一句"，
            // 十字键会同时挪菜单光标和选项高亮 —— 一次按压必须只有一个去处。
            if (SaveMenuUI.IsOpen || CodexUI.IsOpen) return;

            // 长按：读完的节点连续快进（UI-01 §2.1「长按跳过已读」）
            if (IsAdvanceHeld())
            {
                _holdTime += Time.unscaledDeltaTime;
                if (_holdTime >= HoldSkipDelay) _holding = true;
            }
            else
            {
                _holdTime = 0f;
                _holding = false;
            }

            if (IsAdvancePressed())
            {
                _holdTime = 0f;
                OnAdvancePressed();
            }
            else if (_holding)
            {
                if (_typing) CompleteTypingInstantly();
                else if (!HasChoices(_current) && IsRead(_current.nodeId)) runner.Advance();
            }

            if (HasChoices(_current))
            {
                int delta = ReadNavigationDelta();
                if (delta != 0) MoveSelection(delta);
            }
        }

        // ============ UI 构建 ============

        private void BuildUI()
        {
            // 不自动创建 UIDocument：运行时新建的 PanelSettings 没有主题样式表，
            // 建出来是「能编译、能运行、但一个字都不显示」的空面板 —— 那种失败最难查。
            // 所以这里宁可直接报错并指向一键搭建菜单。
            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = FindFirstObjectByType<UIDocument>();
            if (_doc == null)
            {
                Debug.LogError(
                    "[DialogueUI] 场景里没有 UIDocument。请执行菜单 " +
                    "MRS/工程配置/创建对话测试场景，或手动添加 UIDocument 并指定 PanelSettings。");
                enabled = false;
                return;
            }
            // 自愈：引用没落盘时，用组件上那份兜底引用补上。
            // 宁可打一条警告继续跑，也不要让玩家面对一个空白画面还不知道为什么。
            if (_doc.panelSettings == null && fallbackPanelSettings != null)
            {
                _doc.panelSettings = fallbackPanelSettings;
                Debug.LogWarning(
                    "[DialogueUI] UIDocument 未指定 PanelSettings，已用组件上的兜底引用恢复。" +
                    "建议重新执行一次场景生成菜单，让引用正式落盘。");
            }

            if (_doc.panelSettings == null)
            {
                Debug.LogError(
                    "[DialogueUI] UIDocument 没有指定 PanelSettings，UI 不会渲染。" +
                    "请执行菜单 MRS/工程配置/创建对话测试场景。");
                enabled = false;
                return;
            }

            _root = _doc.rootVisualElement;
            if (_root == null)
            {
                Debug.LogError("[DialogueUI] UIDocument.rootVisualElement 为空，无法构建 UI。");
                enabled = false;
                return;
            }

            _root.style.flexGrow = 1;
            _root.style.flexDirection = FlexDirection.Column;

            // 移动端预留：把屏幕安全区（刘海 / 底部小白条）作为内边距推开，
            // 顶部心尘条与对话框不会顶到 notch。PC 上 safeArea == 全屏，零副作用。
            SafeAreaInset.Apply(_root);

            BuildDustBar();
            BuildDialogueArea();
            BuildTooltip();

            _built = true;

            // 只有真正建成了才算「可用」。交互体在开对话前会查这个开关：
            // UI 没建成却照常锁输入，就是「按 E 之后人动不了、屏幕上什么也没有」——
            // 那是本项目出现过一次、且最容易被误判为「卡死」的失败形态。
            IsReady = true;
        }

        /// <summary>
        /// 场景里是否存在一份<b>已建成</b>的对话 UI。
        ///
        /// 【为什么需要这个开关】
        /// 交互体（NPC）与 UI 是两个独立组件：UI 建不起来时 <c>Awake</c> 会把自己禁用，
        /// 而 Awake 里的 <c>enabled = false</c> 会让 <c>OnEnable</c> 根本不执行 ——
        /// 于是事件一行都没订阅。此时 NPC 照常锁输入、照常把对话跑起来，
        /// 玩家看到的是「移动锁死了，但一个字都没有」，而 Console 只有一条早先的报错。
        /// 有了这个开关，交互体可以在开对话前就该拒绝，把硬失败变成一条明确的错误日志。
        /// </summary>
        public static bool IsReady { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetReadyFlag()
        {
            // 关闭 Domain Reload 时静态量会跨局残留，不复位会让第二局误判「UI 已就绪」
            IsReady = false;
        }

        private void BuildDustBar()
        {
            _dustPanel = new VisualElement();
            _dustPanel.style.position = Position.Absolute;
            _dustPanel.style.top = 0;
            _dustPanel.style.left = 0;
            _dustPanel.style.right = 0;
            _dustPanel.style.height = Length.Percent(4);
            _dustPanel.style.minHeight = 28;
            _dustPanel.style.flexDirection = FlexDirection.Row;
            _dustPanel.style.alignItems = Align.Center;
            _dustPanel.style.paddingLeft = Length.Percent(1.5f);
            _dustPanel.style.paddingRight = Length.Percent(1.5f);
            _dustPanel.style.backgroundColor = new StyleColor(new Color(0.10f, 0.10f, 0.13f, 0.55f));
            _dustPanel.style.display = DisplayStyle.None;   // 现实层不显示

            var label = new Label("心尘");
            label.style.fontSize = 13;
            label.style.color = new StyleColor(ColTextDim);
            label.style.marginRight = 10;
            _dustPanel.Add(label);

            var track = new VisualElement();
            track.style.flexGrow = 1;
            track.style.height = 8;
            track.style.backgroundColor = new StyleColor(ColTrackBg);
            track.style.borderTopLeftRadius = 4;
            track.style.borderTopRightRadius = 4;
            track.style.borderBottomLeftRadius = 4;
            track.style.borderBottomRightRadius = 4;

            _dustFill = new VisualElement();
            _dustFill.style.height = Length.Percent(100);
            _dustFill.style.width = Length.Percent(0);
            _dustFill.style.backgroundColor = new StyleColor(ColAccent);
            _dustFill.style.borderTopLeftRadius = 4;
            _dustFill.style.borderTopRightRadius = 4;
            _dustFill.style.borderBottomLeftRadius = 4;
            _dustFill.style.borderBottomRightRadius = 4;
            track.Add(_dustFill);
            _dustPanel.Add(track);

            // 满尘提示：只提示「该醒了」，不弹失败框（支柱 II：无惩罚性失败）
            _dustWarn = new Label("该醒了");
            _dustWarn.style.fontSize = 13;
            _dustWarn.style.color = new StyleColor(ColAccent);
            _dustWarn.style.marginLeft = 10;
            _dustWarn.style.display = DisplayStyle.None;
            _dustPanel.Add(_dustWarn);

            _root.Add(_dustPanel);
        }

        private void BuildDialogueArea()
        {
            _container = new VisualElement();
            _container.style.flexGrow = 1;
            _container.style.flexDirection = FlexDirection.Column;
            _container.style.justifyContent = Justify.FlexEnd;   // 贴底
            // 多分辨率：PanelSettings 使用 ScaleWithScreenSize + MatchWidthOrHeight(0.5)。
            // 1280x720 / 1280x800 的虚拟画布约为 1920x1080 / 1822x1138；
            // 用百分比边距 + flex 贴底，避免按单一分辨率写死位置。
            _container.style.paddingLeft = Length.Percent(2f);
            _container.style.paddingRight = Length.Percent(2f);
            _container.style.paddingTop = Length.Percent(5f);    // 顶部给心尘条与长台词上溢留安全区
            _container.style.paddingBottom = Length.Percent(2f);
            _container.style.display = DisplayStyle.None;        // 未开始对话时隐藏
            _root.Add(_container);

            // 选项区在对话框上方
            _choices = new VisualElement();
            _choices.style.flexDirection = FlexDirection.Column;
            _choices.style.flexShrink = 0;                       // 选项不压缩，保持点击区域
            _choices.style.marginBottom = Length.Percent(0.8f);
            _container.Add(_choices);

            _panel = new VisualElement();
            _panel.style.flexDirection = FlexDirection.Row;   // 左立绘 + 右文本，两栏布局
            _panel.style.backgroundColor = new StyleColor(ColPanelBg);
            _panel.style.paddingTop = Length.Percent(1.2f);
            _panel.style.paddingBottom = Length.Percent(1.1f);
            _panel.style.paddingLeft = Length.Percent(1.6f);
            _panel.style.paddingRight = Length.Percent(1.6f);
            _panel.style.flexShrink = 0;                         // 不压缩正文高度，避免文字溢出后与选项重叠
            _panel.style.maxWidth = Length.Percent(100);         // 不允许对话框横向撑出安全区
            _panel.style.borderTopLeftRadius = 12;
            _panel.style.borderTopRightRadius = 12;
            _panel.style.borderBottomLeftRadius = 12;
            _panel.style.borderBottomRightRadius = 12;
            _panel.style.borderTopWidth = 1;
            _panel.style.borderBottomWidth = 1;
            _panel.style.borderLeftWidth = 1;
            _panel.style.borderRightWidth = 1;
            _panel.style.borderTopColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _panel.style.borderBottomColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _panel.style.borderLeftColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _panel.style.borderRightColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));

            // 立绘槽位：固定宽、不伸缩；默认隐藏，文本列占满整宽（无图时排版与改前完全一致）
            _portraitSlot = new VisualElement();
            _portraitSlot.style.width = 110;
            _portraitSlot.style.height = 150;
            _portraitSlot.style.marginRight = 16;
            _portraitSlot.style.flexShrink = 0;
            _portraitSlot.style.alignItems = Align.Center;
            _portraitSlot.style.justifyContent = Justify.Center;
            _portraitSlot.style.borderTopLeftRadius = 8;
            _portraitSlot.style.borderTopRightRadius = 8;
            _portraitSlot.style.borderBottomLeftRadius = 8;
            _portraitSlot.style.borderBottomRightRadius = 8;
            _portraitSlot.style.borderTopWidth = 1;
            _portraitSlot.style.borderBottomWidth = 1;
            _portraitSlot.style.borderLeftWidth = 1;
            _portraitSlot.style.borderRightWidth = 1;
            _portraitSlot.style.borderTopColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _portraitSlot.style.borderBottomColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _portraitSlot.style.borderLeftColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _portraitSlot.style.borderRightColor = new StyleColor(new Color(0.32f, 0.29f, 0.38f));
            _portraitSlot.style.display = DisplayStyle.None;   // 默认隐藏，出图即显示
            _panel.Add(_portraitSlot);

            // 文本列：占据除立绘外的全部宽度；立绘隐藏时它自然占满整宽
            _panelText = new VisualElement();
            _panelText.style.flexDirection = FlexDirection.Column;
            _panelText.style.flexGrow = 1;
            _panelText.style.flexShrink = 1;
            _panelText.style.minWidth = 0;   // 允许长中文按字换行，不把面板撑出屏幕
            _panel.Add(_panelText);

            // 说话人（名在左、正文在下）
            _nameLabel = new Label();
            _nameLabel.style.fontSize = 19;
            _nameLabel.style.color = new StyleColor(ColAccent);
            _nameLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _nameLabel.style.marginBottom = Length.Percent(0.4f);
            _nameLabel.style.flexShrink = 0;
            _nameLabel.style.unityTextAlign = TextAnchor.UpperLeft;
            _panelText.Add(_nameLabel);

            // 正文：自动换行、不用省略号截断（防腐层红线：叙事文本禁止截断）
            _contentLabel = new Label();
            _contentLabel.style.fontSize = 18;
            _contentLabel.style.color = new StyleColor(ColText);
            _contentLabel.style.whiteSpace = WhiteSpace.Normal;
            _contentLabel.style.flexWrap = Wrap.Wrap;
            _contentLabel.style.flexGrow = 1;
            _contentLabel.style.flexShrink = 1;
            _contentLabel.style.minWidth = 0;
            _panelText.Add(_contentLabel);

            // 「继续」提示：只在无选项且打字完成时出现
            _continueHint = new Label("▽");
            _continueHint.style.fontSize = 14;
            _continueHint.style.color = new StyleColor(ColTextDim);
            _continueHint.style.unityTextAlign = TextAnchor.LowerRight;
            _continueHint.style.marginTop = 4;
            _continueHint.style.display = DisplayStyle.None;
            _panelText.Add(_continueHint);

            // 点击对话框 = 跳过打字 / 线性推进（挂在最外层 _panel 上，含立绘区也可点）
            _panel.RegisterCallback<ClickEvent>(_ => OnAdvancePressed());

            _container.Add(_panel);
        }

        private void BuildTooltip()
        {
            _tooltip = new Label();
            _tooltip.style.position = Position.Absolute;
            _tooltip.style.backgroundColor = new StyleColor(new Color(0.16f, 0.14f, 0.20f, 0.96f));
            _tooltip.style.color = new StyleColor(ColText);
            _tooltip.style.fontSize = 13;
            _tooltip.style.whiteSpace = WhiteSpace.Normal;
            _tooltip.style.maxWidth = Length.Percent(42);
            _tooltip.style.paddingTop = 7;
            _tooltip.style.paddingBottom = 7;
            _tooltip.style.paddingLeft = 10;
            _tooltip.style.paddingRight = 10;
            _tooltip.style.borderTopLeftRadius = 6;
            _tooltip.style.borderTopRightRadius = 6;
            _tooltip.style.borderBottomLeftRadius = 6;
            _tooltip.style.borderBottomRightRadius = 6;
            _tooltip.style.borderTopWidth = 1;
            _tooltip.style.borderBottomWidth = 1;
            _tooltip.style.borderLeftWidth = 1;
            _tooltip.style.borderRightWidth = 1;
            _tooltip.style.borderTopColor = new StyleColor(new Color(0.42f, 0.38f, 0.50f));
            _tooltip.style.borderBottomColor = new StyleColor(new Color(0.42f, 0.38f, 0.50f));
            _tooltip.style.borderLeftColor = new StyleColor(new Color(0.42f, 0.38f, 0.50f));
            _tooltip.style.borderRightColor = new StyleColor(new Color(0.42f, 0.38f, 0.50f));
            _tooltip.style.display = DisplayStyle.None;
            _root.Add(_tooltip);
        }

        // ============ 渲染 ============

        private void Render(DialogueNode node)
        {
            StopTyping();
            StopAutoAdvance();

            _current = node;
            if (node == null)
            {
                _container.style.display = DisplayStyle.None;
                HideTooltip();
                return;
            }
            _container.style.display = DisplayStyle.Flex;

            // 名字栏：先走 NPC 数据解析（可选注入），回落仍是 speaker 原文。
            // 正文的本地化（L.Get）在下方独立进行，名字解析不触碰它。
            string displayName = ResolveDisplayName(node.speaker, node.portraitId);
            _nameLabel.text = displayName;
            // 旁白节点没有 speaker：整行收掉，不留一条空白
            _nameLabel.style.display = string.IsNullOrWhiteSpace(displayName)
                ? DisplayStyle.None
                : DisplayStyle.Flex;

            // 立绘槽位：按 NPC 数据解析出的头像标识（可选注入）；无图自动隐藏（排版回退到纯文本）
            RefreshPortrait(ResolvePortraitKey(node.speaker, node.portraitId));

            _continueHint.style.display = DisplayStyle.None;
            BuildChoices(node);

            // 【L10N 试点】locKey 非空时经 L.Get 查表（未命中回退原中文）；为空时行为与旧版完全一致。
            // TG-DEV-07：查表后、打字机前做一次显示层替换；原文资产与存档内容都不被改写。
            string text = ResolveDialogueText(MRS.Core.L.Get(node.locKey, node.text ?? ""));
            bool replay = skipTypingOnReplay && IsRead(node.nodeId) && !HasChoices(node);
            if (replay)
            {
                // 已读节点重看：直接出全文（长按跳过只是第二层保险）
                _typing = false;
                _fullText = text;
                _contentLabel.text = text;
                OnLineFinished();
            }
            else
            {
                _typeCoroutine = StartCoroutine(Typewriter(text));
            }
        }

        /// <summary>
        /// 按当前说话人刷新立绘槽位。
        /// 解析返回 null（或无订阅 / 旁白无角色）→ 隐藏槽位，对话框回到纯文本布局，
        /// 打字机区与宽高完全不受影响；有图则显示，宽度固定 110 不挤压文本列。
        /// </summary>
        private void RefreshPortrait(string speaker)
        {
            Sprite sprite = null;
            if (PortraitResolver != null)
            {
                try { sprite = PortraitResolver(speaker); }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[DialogueUI] PortraitResolver 抛异常（speaker={speaker}）：{e.Message}");
                }
            }

            if (sprite == null)
            {
                _portraitSlot.style.display = DisplayStyle.None;
                return;
            }
            _portraitSlot.style.backgroundImage = new StyleBackground(sprite);
            _portraitSlot.style.display = DisplayStyle.Flex;
        }

        /// <summary>
        /// 打字机。按「累积时间 → 这次该显几个字」推进，而不是每个字 yield 一次 WaitForSeconds：
        /// 前者在低帧率下仍保持正确节奏，后者会因帧间隔抖动而变快/变慢。
        /// 字符串用 StringBuilder 只重建当前前缀，避免每帧 string 拼接产生垃圾。
        /// </summary>
        private IEnumerator Typewriter(string text)
        {
            _typing = true;
            _fullText = text ?? "";
            _sb.Clear();
            _contentLabel.text = "";

            if (_fullText.Length == 0)
            {
                EndTyping();
                yield break;
            }

            int shown = 0;
            float acc = 0f;
            while (shown < _fullText.Length)
            {
                acc += Time.unscaledDeltaTime;
                bool changed = false;

                if (typeSpeed <= 0f)
                {
                    shown = _fullText.Length;
                    changed = true;
                }
                else
                {
                    while (acc >= typeSpeed && shown < _fullText.Length)
                    {
                        acc -= typeSpeed;
                        shown++;
                        changed = true;
                    }
                }

                if (changed)
                {
                    _sb.Clear();
                    _sb.Append(_fullText, 0, shown);
                    _contentLabel.text = _sb.ToString();

                    // 打字音挂载点（占位，未接入真实音效）：每打出一个字触发一次。
                    // 订阅与节流由外部负责（见 OnTypeBlip 注释），此处只负责在正确的时刻发信号。
                    // 用空引用判据避免无订阅时白白构造事件参数。
                    if (OnTypeBlip != null) OnTypeBlip();
                }
                yield return null;
            }

            EndTyping();
        }

        /// <summary>打字机自然结束（协程内部调用）。</summary>
        private void EndTyping()
        {
            _typing = false;
            _typeCoroutine = null;
            _contentLabel.text = _fullText;
            OnLineFinished();
        }

        /// <summary>外部强制补全当前整句（「按一下出整句」）。</summary>
        private void CompleteTypingInstantly()
        {
            if (!_typing) return;
            StopTyping();
            _contentLabel.text = _fullText;
            OnLineFinished();
        }

        /// <summary>一行显示完毕后的收尾：记已读、决定显示「继续」还是启动自动推进。</summary>
        private void OnLineFinished()
        {
            if (_current == null) return;
            _readNodes.Add(_current.nodeId);

            if (HasChoices(_current))
            {
                // 有选项的节点必须玩家自己选，不自动推进
                _continueHint.style.display = DisplayStyle.None;
                RefreshSelectionStyles();
                return;
            }

            if (autoAdvance) _autoCoroutine = StartCoroutine(AutoAdvanceRoutine());
            else _continueHint.style.display = DisplayStyle.Flex;
        }

        private IEnumerator AutoAdvanceRoutine()
        {
            float t = 0f;
            while (t < autoAdvanceDelay)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            _autoCoroutine = null;
            if (_current == null || _typing) yield break;
            if (HasChoices(_current)) yield break;
            runner.Advance();
        }

        private void StopTyping()
        {
            if (_typeCoroutine != null)
            {
                StopCoroutine(_typeCoroutine);
                _typeCoroutine = null;
            }
            _typing = false;
        }

        private void StopAutoAdvance()
        {
            if (_autoCoroutine != null)
            {
                StopCoroutine(_autoCoroutine);
                _autoCoroutine = null;
            }
        }

        // ============ 选项 ============

        private void BuildChoices(DialogueNode node)
        {
            _choices.Clear();
            _rows.Clear();
            _selectedIndex = 0;

            var list = node.choices;
            if (list == null || list.Count == 0) return;

            if (list.Count > maxChoiceCount)
            {
                // 不静默丢选项：被丢掉的那几个玩家永远看不到，属于内容 bug，必须暴露
                Debug.LogWarning(
                    $"[DialogueUI] 节点 {node.nodeId} 有 {list.Count} 个选项，" +
                    $"超过上限 {maxChoiceCount}，其余不显示。请拆节点或调整设计。");
            }

            int count = Mathf.Min(list.Count, maxChoiceCount);
            for (int i = 0; i < count; i++)
            {
                var choice = list[i];
                if (choice == null)
                {
                    // 非法数据不能把对话界面直接打崩；保留一个不可用占位行以维持
                    // _rows 下标与 runner.Choose(index) 的原始 choices 下标对齐。
                    Debug.LogWarning($"[DialogueUI] 节点 {node.nodeId} 的第 {i} 个选项为 null，已降级为不可用项；请修复对话图数据。");
                    var invalidBtn = new Button { text = "" };
                    invalidBtn.SetEnabled(false);
                    var invalidLabel = new Label("（无效选项）");
                    invalidBtn.Add(invalidLabel);
                    var invalidRow = new ChoiceRow
                    {
                        Button = invalidBtn,
                        Label = invalidLabel,
                        Available = false,
                        Reason = "该选项数据无效",
                    };
                    ApplyRowStyle(invalidRow, false);
                    _choices.Add(invalidBtn);
                    _rows.Add(invalidRow);
                    continue;
                }

                bool available = EvaluateCondition(choice.condition, out int dimIndex, out string symbol);
                string reason = available ? "" : BuildUnavailableReason(dimIndex, symbol);

                var btn = new Button { text = "" };   // 文字交给子 Label，便于右侧放维度徽标
                btn.style.flexDirection = FlexDirection.Row;
                btn.style.alignItems = Align.Center;
                btn.style.minHeight = 44;                       // 44 UI 单位：720p≈29px、800p≈31px 物理高度
                btn.style.flexShrink = 0;                       // 选项不被挤压成窄条
                btn.style.paddingTop = 9;
                btn.style.paddingBottom = 9;
                btn.style.paddingLeft = 14;
                btn.style.paddingRight = 12;
                btn.style.marginBottom = Length.Percent(0.6f);  // ~8px @1280 宽
                btn.style.borderTopLeftRadius = 8;
                btn.style.borderTopRightRadius = 8;
                btn.style.borderBottomLeftRadius = 8;
                btn.style.borderBottomRightRadius = 8;
                btn.style.borderTopWidth = 1;
                btn.style.borderBottomWidth = 1;
                btn.style.borderLeftWidth = 1;
                btn.style.borderRightWidth = 1;

                var label = new Label(ResolveDialogueText(choice.text ?? ""));
                label.style.fontSize = 17;
                label.style.flexGrow = 1;
                label.style.flexShrink = 1;
                label.style.minWidth = 0;                       // 长选项先换行，不顶掉右侧徽标
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexWrap = Wrap.Wrap;
                btn.Add(label);

                VisualElement badge = BuildDimensionBadge(dimIndex, available);
                if (badge != null) btn.Add(badge);

                var row = new ChoiceRow { Button = btn, Label = label, Available = available, Reason = reason };
                _rows.Add(row);

                int idx = i;
                btn.clicked += () => OnChoiceClicked(idx);
                btn.RegisterCallback<PointerEnterEvent>(evt =>
                {
                    _selectedIndex = idx;
                    RefreshSelectionStyles();
                    evt.StopPropagation();
                });
                if (!available)
                {
                    btn.RegisterCallback<PointerOverEvent>(evt =>
                    {
                        ShowTooltip(btn, reason);
                        evt.StopPropagation();
                    });
                    btn.RegisterCallback<PointerOutEvent>(_ => HideTooltip());
                }

                ApplyRowStyle(row, false);
                _choices.Add(btn);
            }

            // 默认高亮第一个**可选**项；全都不可选时才落在 0（此时点击只会抖动）
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Available) { _selectedIndex = i; break; }
            }
            RefreshSelectionStyles();
        }

        /// <summary>
        /// 维度徽标：UI-01 §2.1「在选项右侧显示该维度图标 + 是否达标，不显示具体数字」。
        /// 有美术资源用图标；没有就画一个文字徽标（首字），保证美术未到位时功能先跑通。
        /// 达标/不达标用「不透明度 + 描边色」两个通道表达，不只靠颜色（色觉友好）。
        /// 资产命名对齐美术规范：ui_codex_{维度英文键}。
        /// </summary>
        private VisualElement BuildDimensionBadge(int dimIndex, bool met)
        {
            if (dimIndex < 0 || dimIndex >= DimKeys.Length) return null;

            var badge = new VisualElement();
            badge.name = "ui_codex_" + DimKeys[dimIndex];
            badge.style.width = 24;
            badge.style.height = 24;
            badge.style.marginLeft = 10;
            badge.style.flexShrink = 0;
            badge.style.alignItems = Align.Center;
            badge.style.justifyContent = Justify.Center;
            badge.style.opacity = met ? 1f : 0.38f;

            Texture2D icon = dimensionIcons != null && dimIndex < dimensionIcons.Length
                ? dimensionIcons[dimIndex]
                : null;

            if (icon != null)
            {
                badge.style.backgroundImage = new StyleBackground(icon);
            }
            else
            {
                // 兜底：文字徽标
                badge.style.borderTopLeftRadius = 12;
                badge.style.borderTopRightRadius = 12;
                badge.style.borderBottomLeftRadius = 12;
                badge.style.borderBottomRightRadius = 12;
                badge.style.borderTopWidth = 1;
                badge.style.borderBottomWidth = 1;
                badge.style.borderLeftWidth = 1;
                badge.style.borderRightWidth = 1;
                Color line = met ? ColAccent : ColTextDim;
                badge.style.borderTopColor = new StyleColor(line);
                badge.style.borderBottomColor = new StyleColor(line);
                badge.style.borderLeftColor = new StyleColor(line);
                badge.style.borderRightColor = new StyleColor(line);
                badge.style.backgroundColor = new StyleColor(
                    met ? new Color(0.95f, 0.63f, 0.23f, 0.16f) : new Color(0.60f, 0.58f, 0.56f, 0.12f));

                var ch = new Label(DimNames[dimIndex].Substring(0, 1));
                ch.style.fontSize = 12;
                ch.style.color = new StyleColor(met ? ColAccent : ColTextDim);
                ch.style.unityTextAlign = TextAnchor.MiddleCenter;
                badge.Add(ch);
            }

            badge.tooltip = DimNames[dimIndex] + (met ? "（已具备）" : "（尚未具备）");
            return badge;
        }

        private void ApplyRowStyle(ChoiceRow row, bool selected)
        {
            var s = row.Button.style;
            var l = row.Label.style;

            if (!row.Available)
            {
                s.backgroundColor = new StyleColor(ColChoiceBgDim);
                s.borderTopColor = new StyleColor(ColChoiceBorderDim);
                s.borderBottomColor = new StyleColor(ColChoiceBorderDim);
                s.borderLeftColor = new StyleColor(ColChoiceBorderDim);
                s.borderRightColor = new StyleColor(ColChoiceBorderDim);
                l.color = new StyleColor(ColTextDim);
                l.unityFontStyleAndWeight = FontStyle.Normal;
                row.Label.text = StripMarker(row.Label.text);
                return;
            }

            if (selected)
            {
                s.backgroundColor = new StyleColor(ColChoiceBg);
                s.borderTopColor = new StyleColor(ColAccent);
                s.borderBottomColor = new StyleColor(ColAccent);
                s.borderLeftColor = new StyleColor(ColAccent);
                s.borderRightColor = new StyleColor(ColAccent);
                l.color = new StyleColor(ColText);
                l.unityFontStyleAndWeight = FontStyle.Bold;
                if (!row.Label.text.StartsWith(SelectedMarker))
                    row.Label.text = SelectedMarker + row.Label.text;
            }
            else
            {
                s.backgroundColor = new StyleColor(ColChoiceBgIdle);
                s.borderTopColor = new StyleColor(ColChoiceBorderIdle);
                s.borderBottomColor = new StyleColor(ColChoiceBorderIdle);
                s.borderLeftColor = new StyleColor(ColChoiceBorderIdle);
                s.borderRightColor = new StyleColor(ColChoiceBorderIdle);
                l.color = new StyleColor(ColText);
                l.unityFontStyleAndWeight = FontStyle.Normal;
                row.Label.text = StripMarker(row.Label.text);
            }
        }

        private static string StripMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.StartsWith(SelectedMarker) ? text.Substring(SelectedMarker.Length) : text;
        }

        private void RefreshSelectionStyles()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                ApplyRowStyle(_rows[i], i == _selectedIndex);
            }
        }

        private void MoveSelection(int delta)
        {
            if (_rows.Count == 0) return;
            int next = _selectedIndex + delta;
            if (next < 0) next = _rows.Count - 1;
            if (next >= _rows.Count) next = 0;
            _selectedIndex = next;
            RefreshSelectionStyles();
            HideTooltip();
        }

        private void OnChoiceClicked(int index)
        {
            if (index < 0 || index >= _rows.Count) return;
            var row = _rows[index];
            _selectedIndex = index;
            RefreshSelectionStyles();

            if (!row.Available)
            {
                // 灰显点击无效 + 轻微抖动 + 说明原因（UI-01 §2.2）
                Shake(row.Button);
                ShowTooltip(row.Button, row.Reason);
                return;
            }

            HideTooltip();
            runner.Choose(index);
        }

        // ============ 推进输入 ============

        private void OnAdvancePressed()
        {
            if (_current == null) return;

            if (_typing) { CompleteTypingInstantly(); return; }

            if (HasChoices(_current))
            {
                // 有选项时，确认键 = 确认当前高亮项（这样纯键盘 / 手柄也能玩）
                OnChoiceClicked(_selectedIndex);
                return;
            }

            runner.Advance();
        }

        private static bool HasChoices(DialogueNode node)
        {
            return node != null && node.choices != null && node.choices.Count > 0;
        }

        private bool IsRead(string nodeId) => !string.IsNullOrEmpty(nodeId) && _readNodes.Contains(nodeId);

        // 输入层：本工程 activeInputHandler = 1（只启用新输入系统），
        // 此时 UnityEngine.Input 会在运行时抛异常，因此一律走 Input System。
        //
        // 手柄推进用 B（东键）而不是 A，原因见 GameInput 映射表注释：
        // A 是开对话的键，同帧会被两处读到，A 再兼推进就会"开场白被瞬间跳过"。
        private static bool IsAdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame
                               || kb.enterKey.wasPressedThisFrame
                               || kb.numpadEnterKey.wasPressedThisFrame))
                return true;
            return GameInput.BackPressed;
#else
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
#endif
        }

        private static bool IsAdvanceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed)) return true;
            return GameInput.BackHeld;
#else
            return Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.Return);
#endif
        }

        private static int ReadNavigationDelta()
        {
#if ENABLE_INPUT_SYSTEM
            // 统一导航：键盘方向键 + 手柄十字键 + 左摇杆（带滞回边沿检测），语义见 GameInput。
            return GameInput.VerticalNavDelta;
#else
            if (Input.GetKeyDown(KeyCode.DownArrow)) return 1;
            if (Input.GetKeyDown(KeyCode.UpArrow)) return -1;
            return 0;
#endif
        }

        /// <summary>
        /// 显示层文本后处理：先走可注入钩子，未注入时用当前存档驱动占位符替换。
        /// 任何异常都降级为原文，绝不让主角自定义把一个对话节点打崩。
        /// </summary>
        private string ResolveDialogueText(string raw)
        {
            try
            {
                var hook = TextPostProcessor;
                if (hook != null) return hook(raw) ?? "";
                var save = Save;
                return PlayerDialogueTextResolver.Resolve(raw, save != null ? save.Current : null) ?? "";
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[DialogueUI] 文本后处理失败，回退原文：{e.Message}");
                return raw ?? "";
            }
        }

        // ============ 条件判定 ============

        private static bool TryParseCondition(string condition, out int dimIndex, out string symbol, out int target)
        {
            dimIndex = -1;
            symbol = "";
            target = 0;
            if (string.IsNullOrWhiteSpace(condition)) return false;

            var parts = condition.Split(':');
            if (parts.Length != 3) return false;

            // 三处解析统一不做显式 Trim：维度/符号位精确匹配，数值位沿用 int.TryParse 对空白的既有宽容。
            // 维度或符号带空格按未知条件处理，与 Runner 的宽容放行一致。
            dimIndex = Array.IndexOf(DimKeys, parts[0]);
            if (dimIndex < 0) return false;

            symbol = parts[1];
            if (!int.TryParse(parts[2], out target)) return false;

            return symbol == "ge" || symbol == "gt" || symbol == "le"
                   || symbol == "lt" || symbol == "eq" || symbol == "ne";
        }

        /// <summary>
        /// 判定选项是否可选。语义必须与 DialogueRunner.CheckCondition 一致，
        /// 否则会出现「UI 显示可选、点了却没反应」的错位。
        /// 格式异常 / 未知维度 / 无存档 → 放行（与 Runner 的宽容策略一致）。
        /// </summary>
        private bool EvaluateCondition(string condition, out int dimIndex, out string symbol)
        {
            dimIndex = -1;
            symbol = "";
            if (string.IsNullOrWhiteSpace(condition)) return true;
            if (!TryParseCondition(condition, out dimIndex, out symbol, out int target)) return true;
            var save = Save;
            if (save == null) return true;

            int value = save.Current.GetHeartDimension(dimIndex);
            switch (symbol)
            {
                case "ge": return value >= target;
                case "gt": return value > target;
                case "le": return value <= target;
                case "lt": return value < target;
                case "eq": return value == target;
                case "ne": return value != target;
                default: return true;
            }
        }

        /// <summary>
        /// 灰显原因文案。**刻意不含任何数字** —— UI-01 原则 2「文本优先，数值隐形」。
        /// 一显示「需要勇气 2（当前 1）」就把五维变成了数值面板，也把玩家的不足明码标价。
        /// </summary>
        private static string BuildUnavailableReason(int dimIndex, string symbol)
        {
            if (dimIndex < 0 || dimIndex >= DimNames.Length) return "心里的门还关着";
            string name = DimNames[dimIndex];

            if (symbol == "le" || symbol == "lt") return name + "太多了一些";
            if (symbol == "ne") return name + "已经不再是那样了";
            return name + "还不足够";
        }

        // ============ 心尘（映界） ============

        /// <summary>
        /// 心尘数值源推送（<see cref="DustSystem"/>）。与 HUD 的 DustMeterUI 同源同值。
        /// 上限以 DustSystem 为准，避免两处各配一个 20 而将来改一处漏一处。
        /// </summary>
        private void OnDustChanged(int value, int max)
        {
            dustMax = Mathf.Max(1, max);
            SetHeartDust(value);
        }

        private void OnWorldLayerChanged(WorldLayer layer)
        {
            RefreshDustVisibility();
        }

        /// <summary>UI-01 §2.2：心尘条只在映界显示。</summary>
        private void RefreshDustVisibility()
        {
            if (_dustPanel == null) return;
            bool inReflectia = WorldStateDirector.Instance != null
                               && WorldStateDirector.Instance.CurrentLayer == WorldLayer.Reflectia;
            _dustPanel.style.display = inReflectia ? DisplayStyle.Flex : DisplayStyle.None;
            if (inReflectia) RefreshDust();
        }

        private void RefreshDust()
        {
            if (_dustFill == null) return;
            int max = Mathf.Max(1, dustMax);
            float pct = Mathf.Clamp01((float)_dust / max) * 100f;
            _dustFill.style.width = Length.Percent(pct);
            if (_dustWarn != null)
                _dustWarn.style.display = _dust >= max ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// 设置心尘值（0..dustMax）。
        ///
        /// 【为什么由外部驱动、而不是自己读存档】
        /// UI 不拥有玩法状态：心尘怎么累积、什么时候清零、满值触发什么，
        /// 全都是 DustSystem 的职责。UI 只负责把给定数值画出来，
        /// 这样换一套 UI（或加一条 HUD 条）时不会把规则复制第二份。
        /// </summary>
        public void SetHeartDust(int value)
        {
            _dust = Mathf.Clamp(value, 0, Mathf.Max(1, dustMax));
            RefreshDust();
        }

        /// <summary>当前心尘值（只读）。</summary>
        public int HeartDust => _dust;

        // ============ 悬停提示 / 抖动 ============

        private void ShowTooltip(VisualElement anchor, string reason)
        {
            if (_tooltip == null || string.IsNullOrEmpty(reason)) return;
            _tooltip.text = reason;
            var b = anchor.worldBound;
            // worldBound 是 panel 坐标；style.left/top 是相对父元素局部坐标。
            // Tooltip 挂在 _root，显式换算到父元素局部空间，避免混用两套坐标。
            var parent = _tooltip.parent ?? _root;
            var parentBounds = parent != null ? parent.worldBound : default;
            float tipWidth = _tooltip.resolvedStyle.width > 0f ? _tooltip.resolvedStyle.width : 260f;

            // 小屏/窄边距下把提示夹回可视区，避免溢出父元素右边或底边。
            float left = b.xMin - parentBounds.xMin;
            float maxLeft = parentBounds.width - tipWidth - 8f;
            left = Mathf.Clamp(left, 8f, Mathf.Max(8f, maxLeft));

            float top = b.yMax - parentBounds.yMin + 4f;
            float maxTop = parentBounds.height - 48f;
            top = Mathf.Clamp(top, 8f, Mathf.Max(8f, maxTop));

            _tooltip.style.left = left;
            _tooltip.style.top = top;
            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.BringToFront();
        }

        private void HideTooltip()
        {
            if (_tooltip != null) _tooltip.style.display = DisplayStyle.None;
        }

        private void Shake(VisualElement el)
        {
            if (el == null) return;
            StartCoroutine(ShakeRoutine(el));
        }

        private IEnumerator ShakeRoutine(VisualElement el)
        {
            for (int i = 0; i < 3; i++)
            {
                el.style.translate = new StyleTranslate(new Translate(6, 0));
                yield return new WaitForSecondsRealtime(0.04f);
                el.style.translate = new StyleTranslate(new Translate(-6, 0));
                yield return new WaitForSecondsRealtime(0.04f);
            }
            el.style.translate = new StyleTranslate(new Translate(0, 0));
        }

        private void OnDialogueEnded()
        {
            // DialogueRunner.End() 的契约是「先 _onComplete，再 OnDialogueEnded」：
            // ch0 的 startDialogue 步会在 _onComplete 内同步启动下一幕，并已触发
            // OnNodeChanged → Render(p30)。此时若仍按旧对话结束来清 UI，下一幕会
            // 变成“有节点、无输入”的软锁。只有 runner 确实没有当前节点时才收起面板。
            if (runner != null && runner.CurrentNode != null) return;

            _current = null;
            _rows.Clear();
            _choices.Clear();
            _continueHint.style.display = DisplayStyle.None;
            _container.style.display = DisplayStyle.None;
            HideTooltip();
        }

        // ============ 对外 API ============

        /// <summary>手动开始一段对话（autoStart=false 时由外部调用）。</summary>
        public void Play(string nodeId)
        {
            if (runner == null) return;
            runner.StartDialogue(nodeId);
        }

        /// <summary>清空本次会话的「已读」记录（例如切章节时）。</summary>
        public void ClearReadHistory()
        {
            _readNodes.Clear();
        }
    }
}
