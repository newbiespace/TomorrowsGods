using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;
using MRS.Core.Audio;
using MRS.Core.Controls;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 存档菜单。按 Esc 呼出，暂停游戏并锁输入。
    ///
    /// 【为什么暂停用 timeScale + InputLock 双管，而不是只用一个】
    /// timeScale = 0 停的是物理与依赖 deltaTime 的动画；
    /// InputLock 停的是玩家操作。两者停的东西不一样：
    /// 只停 timeScale，玩家的按键依旧会驱动用 unscaledDeltaTime 的系统；
    /// 只锁 InputLock，视差与计时器照跑。存档菜单要求「世界彻底静止」，所以两个都要。
    ///
    /// 【为什么关闭时可能不解锁】
    /// 若菜单是在对话进行中被打开的，InputLock 当时已被对话锁住。
    /// 关闭菜单时若无条件解锁，玩家就能在对话中途走开 —— 对话状态机却还停在原节点。
    /// 所以只解「自己上的那把锁」。
    ///
    /// 【配色】
    /// 深邃半透明底 + 米白字。刻意避开纯黑纯白：纯白字在深色底上会产生光晕，
    /// 长时间阅读（读存档列表）会疲劳。
    /// </summary>
    public class SaveMenuUI : MonoBehaviour
    {
        [Header("面板")]
        [Tooltip("留空则从场景里已有 UIDocument 借用 PanelSettings")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("呼出")]
        // 完全限定：UnityEngine.UIElements 与 InputSystem 里同名的类型不少，
        // 写裸 Key 一旦撞上就是 CS0104，而这类错误在别的文件里出现过一次。
        [Tooltip("呼出/隐藏菜单的按键")]
        [SerializeField] private UnityEngine.InputSystem.Key toggleKey =
            UnityEngine.InputSystem.Key.Escape;

        [Tooltip("是否允许在对话进行中打开。关闭可避免「对话中途存个档」这类意外状态")]
        [SerializeField] private bool allowDuringDialogue = true;

        [Header("章节显示")]
        [Tooltip("槽位为空时显示的占位文本")]
        [SerializeField] private string emptySlotText = "空";

        // —— 配色：深邃半透明底 + 米白字 ——
        private static readonly Color Scrim = new Color(0.06f, 0.07f, 0.09f, 0.72f);
        private static readonly Color PanelBg = new Color(0.13f, 0.14f, 0.18f, 0.97f);
        private static readonly Color RowBg = new Color(0.18f, 0.19f, 0.24f, 0.95f);
        private static readonly Color RowBgHover = new Color(0.23f, 0.25f, 0.31f, 0.95f);
        private static readonly Color Ink = new Color(0.94f, 0.92f, 0.87f, 1f);
        private static readonly Color InkMuted = new Color(0.68f, 0.66f, 0.62f, 1f);
        private static readonly Color Accent = new Color(0.56f, 0.65f, 0.75f, 1f);
        private static readonly Color Danger = new Color(0.74f, 0.45f, 0.43f, 1f);

        private UIDocument _doc;
        private VisualElement _overlay;
        private VisualElement _slotContainer;
        private Label _hintLabel;

        private readonly System.Collections.Generic.List<SlotRow> _rows =
            new System.Collections.Generic.List<SlotRow>();

        private bool _built;
        private bool _open;
        private bool _lockedByMenu;
        private float _prevTimeScale = 1f;
        private int _expandedSlot = -1;

        // —— 手柄 / 键盘导航状态 ——
        private int _selectedIndex;
        private int _actionIndex;
        private InputScheme _hintScheme;

        /// <summary>
        /// 菜单是否打开。对话 UI / 共鸣对决用它判断"输入该归我还是归菜单"——
        /// 本菜单允许在对话中打开（allowDuringDialogue），若不互斥，
        /// 手柄 B 会同时"关菜单 + 推进一句"（一次按压被两处消费）。
        /// </summary>
        public static bool IsOpen { get; private set; }

        // ============ 生命周期 ============

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

            if (_doc.panelSettings == null)
            {
                _doc.panelSettings = fallbackPanelSettings;
                if (_doc.panelSettings == null)
                {
                    var any = FindFirstObjectByType<UIDocument>();
                    if (any != null && !ReferenceEquals(any, _doc))
                        _doc.panelSettings = any.panelSettings;
                }
            }

            Build();
            EnsureToast();
        }

        private void OnEnable()
        {
            // 延迟订阅：SaveSystem 是 DontDestroyOnLoad 单例，Awake 顺序未定义，
            // 这里很可能还没就绪。
            _subscribed = false;
        }

        private bool _subscribed;

        private void OnDisable()
        {
            // 组件被禁用时若菜单还开着，必须把时间与输入还回去 ——
            // 否则「关掉物体结果游戏永远停在暂停」这种失败完全没有表象可查。
            if (_open) Close();
            UnsubscribeSave();
        }

        private void OnDestroy()
        {
            if (_open)
            {
                Time.timeScale = _prevTimeScale;
                if (_lockedByMenu) InputLock.Unlock(InputLockSource.Cutscene);
                _open = false;
                IsOpen = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // 关闭 Domain Reload 时静态量跨局残留：菜单物体已随场景销毁，残留的 true 会把对话输入永久屏蔽
            IsOpen = false;
        }

        private void Update()
        {
            // 用命名方法订阅而非 lambda：lambda 无法退订，反复启用会累积多个订阅，
            // 表现为「删一次档刷新好几遍」。
            if (!_subscribed) TrySubscribeSave();

            // 手账开着时，Esc / B / Y 都归手账。
            // 两个暂停界面同时消费一个键是本任务要消灭的「一次按压两个去处」。
            if (CodexUI.IsOpen) return;

            var kb = Keyboard.current;

            bool togglePressed = false;
            if (kb != null)
            {
                KeyControl key = kb[toggleKey];
                togglePressed = key != null && key.wasPressedThisFrame;
            }
            if (!togglePressed) togglePressed = GameInput.MenuPressed; // Start = Esc 的等价物

            if (togglePressed)
            {
                if (_open) Close();
                else Open();
                return;
            }

            if (!_open) return;

            // —— 键盘方向键 + 手柄十字键/摇杆：统一导航（含边沿检测，见 GameInput） ——
            int v = GameInput.VerticalNavDelta;
            if (v != 0) MoveSelection(v);

            int h = GameInput.HorizontalNavDelta;
            if (h != 0) MoveActionFocus(h);

            // 确认：手柄 A / 键盘 Enter
            bool confirm = GameInput.ConfirmPressed;
            if (!confirm && kb != null && kb.enterKey.wasPressedThisFrame) confirm = true;
            if (confirm) HandleConfirm();

            // B：先收起展开的槽位；没有展开的才关菜单（一层一层退，不会一按就全丢）
            if (GameInput.BackPressed)
            {
                if (_expandedSlot >= 0) CollapseAll();
                else Close();
            }

            // 提示文案随输入方案切换（键鼠「Esc 关闭」/ 手柄「A 展开」）
            if (_hintScheme != GameInput.Current)
            {
                _hintScheme = GameInput.Current;
                UpdateHintText();
            }
        }

        private void TrySubscribeSave()
        {
            var save = SaveSystem.Instance;
            if (save == null) return;

            save.OnSlotDeleted += OnSlotDeleted;
            _subscribed = true;
        }

        private void UnsubscribeSave()
        {
            var save = SaveSystem.Instance;
            if (save == null || !_subscribed) return;

            save.OnSlotDeleted -= OnSlotDeleted;
            _subscribed = false;
        }

        private void OnSlotDeleted(int slot) => Refresh();

        // ============ 构建 ============

        private void Build()
        {
            if (_doc == null || _doc.rootVisualElement == null) return;

            var root = _doc.rootVisualElement;
            root.style.flexGrow = 1f;

            // 移动端预留：把屏幕安全区（刘海 / 底部小白条）作为根内边距推开，
            // 全屏幕布与居中面板不会顶到 notch / home 指示条。PC 上 safeArea == 全屏，零副作用。
            SafeAreaInset.Apply(root);

            _overlay = new VisualElement();
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = 0f;
            _overlay.style.right = 0f;
            _overlay.style.top = 0f;
            _overlay.style.bottom = 0f;
            _overlay.style.justifyContent = Justify.Center;
            _overlay.style.alignItems = Align.Center;
            _overlay.style.backgroundColor = Scrim;
            _overlay.style.display = DisplayStyle.None;

            var panel = new VisualElement();
            // 宽度改为百分比 + 像素上限：窄屏自动收缩，不溢出。
            panel.style.width = Length.Percent(92f);
            panel.style.maxWidth = 620f;
            panel.style.maxHeight = Length.Percent(88f);
            panel.style.paddingLeft = 26f;
            panel.style.paddingRight = 26f;
            panel.style.paddingTop = 22f;
            panel.style.paddingBottom = 22f;
            panel.style.borderTopLeftRadius = 10f;
            panel.style.borderTopRightRadius = 10f;
            panel.style.borderBottomLeftRadius = 10f;
            panel.style.borderBottomRightRadius = 10f;
            panel.style.backgroundColor = PanelBg;

            var title = new Label("存档");
            title.style.fontSize = 30f;
            title.style.color = Ink;
            title.style.marginBottom = 6f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            panel.Add(title);

            _slotContainer = new VisualElement();
            panel.Add(_slotContainer);

            _hintLabel = new Label("Esc 关闭 · 点击槽位展开操作");
            _hintLabel.style.marginTop = 14f;
            _hintLabel.style.fontSize = 14f;
            _hintLabel.style.color = InkMuted;
            panel.Add(_hintLabel);

            var closeBtn = MakeButton("关闭", Accent, Close);
            closeBtn.style.marginTop = 12f;
            closeBtn.style.height = 38f;
            panel.Add(closeBtn);

            _overlay.Add(panel);
            root.Add(_overlay);

            _built = true;
        }

        /// <summary>
        /// 保证场景里有一个 Toast：提示是本菜单唯一的即时反馈通道，
        /// 缺了它玩家点完「保存」得不到任何确认。
        /// </summary>
        private void EnsureToast()
        {
            if (ToastUI.Instance != null) return;

            var go = new GameObject("Toast");
            go.transform.SetParent(transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = _doc != null ? _doc.panelSettings : fallbackPanelSettings;
            go.AddComponent<ToastUI>();
        }

        // ============ 开关 ============

        public void Open()
        {
            if (_open || !_built) return;

            if (!allowDuringDialogue && InputLock.IsLocked)
            {
                Debug.Log("[存档] 当前有系统占用输入（对话/过渡），暂不打开菜单。");
                return;
            }

            _open = true;
            IsOpen = true;
            _prevTimeScale = Time.timeScale;
            Time.timeScale = 0f;

            // 只记「这把锁是不是我上的」，避免关闭时解掉别人的锁
            _lockedByMenu = !InputLock.IsLocked;
            if (_lockedByMenu) InputLock.Lock(InputLockSource.Cutscene);

            Refresh();
            _overlay.style.display = DisplayStyle.Flex;
        }

        public void Close()
        {
            if (!_open) return;

            _open = false;
            IsOpen = false;
            _overlay.style.display = DisplayStyle.None;
            CollapseAll();

            Time.timeScale = _prevTimeScale;
            if (_lockedByMenu) InputLock.Unlock(InputLockSource.Cutscene);
            _lockedByMenu = false;
        }

        // ============ 槽位 ============

        private void Refresh()
        {
            if (!_built) return;

            var save = SaveSystem.Instance;
            if (save == null)
            {
                _hintLabel.text = "场景里没有 SaveSystem，存档不可用。";
                _hintLabel.style.color = Danger;
                return;
            }

            UpdateHintText();
            _hintScheme = GameInput.Current;

            _slotContainer.Clear();
            _rows.Clear();

            for (int i = 0; i < save.MaxSlots; i++)
                _slotContainer.Add(BuildRow(save, i, false, "槽位 " + (i + 1)));

            int auto = save.AutoSlotIndex;
            _slotContainer.Add(BuildRow(save, auto, true, "自动存档"));

            _selectedIndex = Mathf.Clamp(_selectedIndex, 0, Mathf.Max(0, _rows.Count - 1));
            _actionIndex = 0;
            RefreshNavVisuals();
        }

        /// <summary>底部提示按当前输入方案换词：键鼠讲 Esc，手柄讲 A/B。</summary>
        private void UpdateHintText()
        {
            if (_hintLabel == null) return;
            _hintLabel.text = GameInput.Current == InputScheme.Gamepad
                ? "十字键 / 摇杆 选择 · A 展开 / 确认 · B 收起 / 关闭"
                : "Esc 关闭 · 点击槽位展开操作";
            _hintLabel.style.color = InkMuted;
        }

        private VisualElement BuildRow(SaveSystem save, int slot, bool isAuto, string title)
        {
            var row = new SlotRow { Slot = slot, IsAuto = isAuto };

            var box = new VisualElement();
            box.style.marginTop = 8f;
            box.style.paddingLeft = 14f;
            box.style.paddingRight = 14f;
            box.style.paddingTop = 10f;
            box.style.paddingBottom = 10f;
            box.style.borderTopLeftRadius = 6f;
            box.style.borderTopRightRadius = 6f;
            box.style.borderBottomLeftRadius = 6f;
            box.style.borderBottomRightRadius = 6f;
            box.style.backgroundColor = RowBg;

            // 描边常驻 2px（默认透明）：选中态只换颜色不换宽度，布局不会跳。
            // 手柄玩家看不见鼠标光标，选中必须有视觉表达 —— 描边 + 略亮的双通道。
            box.style.borderTopWidth = 2f;
            box.style.borderBottomWidth = 2f;
            box.style.borderLeftWidth = 2f;
            box.style.borderRightWidth = 2f;
            box.style.borderTopColor = Color.clear;
            box.style.borderBottomColor = Color.clear;
            box.style.borderLeftColor = Color.clear;
            box.style.borderRightColor = Color.clear;

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;

            row.Title = new Label(title);
            row.Title.style.fontSize = 20f;
            row.Title.style.color = Ink;
            header.Add(row.Title);

            row.Info = new Label(emptySlotText);
            row.Info.style.fontSize = 15f;
            row.Info.style.color = InkMuted;
            row.Info.style.unityTextAlign = TextAnchor.MiddleRight;
            header.Add(row.Info);

            // 整行可点：只让标题区可点会让「点击槽位」的落点变得很窄
            header.RegisterCallback<MouseEnterEvent>(_ =>
            {
                box.style.backgroundColor = RowBgHover;
                // 鼠标与手柄导航共用一个选中态：玩家放下手柄拿鼠标（或反过来）不丢焦点
                _selectedIndex = Mathf.Max(0, _rows.IndexOf(row));
                RefreshNavVisuals();
            });
            header.RegisterCallback<MouseLeaveEvent>(_ =>
                box.style.backgroundColor = _selectedIndex == _rows.IndexOf(row) ? RowBgHover : RowBg);
            header.RegisterCallback<ClickEvent>(_ =>
            {
                _selectedIndex = Mathf.Max(0, _rows.IndexOf(row));
                ToggleRow(row);
            });

            box.Add(header);

            row.Actions = new VisualElement();
            row.Actions.style.flexDirection = FlexDirection.Row;
            row.Actions.style.justifyContent = Justify.FlexEnd;
            row.Actions.style.marginTop = 10f;
            row.Actions.style.display = DisplayStyle.None;

            // 操作按钮同时记下 (按钮, 行为)：手柄 A 的「确认」要能程序化触发同一份逻辑，
            // 而不是给每个按钮再写一条 if —— 两份逻辑迟早走岔。
            if (!isAuto)
            {
                row.SaveBtn = MakeButton("保存", Accent, () => DoSave(slot));
                row.Actions.Add(row.SaveBtn);
                row.Ops.Add((row.SaveBtn, () => DoSave(slot)));
            }

            row.LoadBtn = MakeButton("读取", Accent, () => DoLoad(slot));
            row.Actions.Add(row.LoadBtn);
            row.Ops.Add((row.LoadBtn, () => DoLoad(slot)));

            row.DeleteBtn = MakeButton("删除", Danger, () => DoDelete(row));
            row.Actions.Add(row.DeleteBtn);
            row.Ops.Add((row.DeleteBtn, () => DoDelete(row)));

            row.CancelBtn = MakeButton("取消", InkMuted, () => CollapseAll());
            row.Actions.Add(row.CancelBtn);
            row.Ops.Add((row.CancelBtn, () => CollapseAll()));

            box.Add(row.Actions);

            var data = save.Peek(slot);
            row.Info.text = data == null ? emptySlotText : FormatSummary(data);

            row.Root = box;
            _rows.Add(row);
            return box;
        }

        // ============ 手柄 / 键盘导航 ============

        private SlotRow SelectedRow =>
            _rows.Count == 0
                ? null
                : _rows[Mathf.Clamp(_selectedIndex, 0, _rows.Count - 1)];

        private void MoveSelection(int delta)
        {
            if (_rows.Count == 0) return;
            int next = Mathf.Clamp(_selectedIndex + delta, 0, _rows.Count - 1);
            if (next == _selectedIndex) return;

            _selectedIndex = next;
            _actionIndex = 0;
            AudioManager.Sfx("ui.move", 0.6f);
            RefreshNavVisuals();
        }

        private void MoveActionFocus(int delta)
        {
            var row = SelectedRow;
            if (row == null || _expandedSlot != row.Slot || row.Ops.Count == 0) return;

            int next = Mathf.Clamp(_actionIndex + delta, 0, row.Ops.Count - 1);
            if (next == _actionIndex) return;

            _actionIndex = next;
            AudioManager.Sfx("ui.move", 0.6f);
            RefreshNavVisuals();
        }

        private void HandleConfirm()
        {
            var row = SelectedRow;
            if (row == null) return;

            // 折叠 → 展开并聚焦第一个操作；展开 → 执行聚焦的操作
            if (_expandedSlot != row.Slot)
            {
                _actionIndex = 0;
                AudioManager.Sfx("ui.confirm", 0.7f);
                ToggleRow(row);
                return;
            }

            if (row.Ops.Count == 0) return;
            int i = Mathf.Clamp(_actionIndex, 0, row.Ops.Count - 1);
            AudioManager.Sfx("ui.confirm", 0.7f);
            row.Ops[i].run();
        }

        /// <summary>刷新导航焦点视觉：选中行描边 + 展开行的聚焦按钮提亮。行与按钮都常驻，直接遍历即可。</summary>
        private void RefreshNavVisuals()
        {
            var selected = SelectedRow;

            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                bool isSel = ReferenceEquals(r, selected);
                Color border = isSel ? Accent : Color.clear;
                r.Root.style.borderTopColor = border;
                r.Root.style.borderBottomColor = border;
                r.Root.style.borderLeftColor = border;
                r.Root.style.borderRightColor = border;
                r.Root.style.backgroundColor = isSel ? RowBgHover : RowBg;

                bool expanded = _expandedSlot == r.Slot && r.Ops.Count > 0;
                for (int j = 0; j < r.Ops.Count; j++)
                {
                    bool focused = isSel && expanded && j == _actionIndex;
                    r.Ops[j].btn.style.backgroundColor = focused
                        ? new Color(0.30f, 0.34f, 0.42f, 0.98f)
                        : new Color(0.20f, 0.22f, 0.27f, 0.9f);
                }
            }
        }

        private void ToggleRow(SlotRow row)
        {
            if (_expandedSlot == row.Slot)
            {
                CollapseAll();
                return;
            }

            CollapseAll();
            row.Actions.style.display = DisplayStyle.Flex;
            _expandedSlot = row.Slot;
            _actionIndex = 0;
            RefreshNavVisuals();
        }

        private void CollapseAll()
        {
            foreach (var r in _rows)
            {
                if (r.Actions == null) continue;
                r.Actions.style.display = DisplayStyle.None;
                if (r.DeleteArmed && r.DeleteBtn != null)
                {
                    r.DeleteArmed = false;
                    r.DeleteBtn.text = "删除";
                }
            }
            _expandedSlot = -1;
            _actionIndex = 0;
            RefreshNavVisuals();
        }

        // ============ 操作 ============

        private void DoSave(int slot)
        {
            var save = SaveSystem.Instance;
            if (save == null) return;

            save.Save(slot);
            Refresh();
        }

        private void DoLoad(int slot)
        {
            var save = SaveSystem.Instance;
            if (save == null) return;

            // 先关菜单再读档：读档会触发传送与切层，
            // 菜单还开着会把 timeScale=0 带进读档后的世界。
            Close();
            save.Load(slot);
        }

        /// <summary>
        /// 删除两步确认。第一次点击把按钮变成「确认删除？」，第二次才真删。
        ///
        /// 【为什么不做弹窗】
        /// 模态弹窗要额外一套层级与焦点管理，而这个菜单本身是暂停态的简单列表。
        /// 两步确认用一行状态就能达到「不会误删」的目的，成本低得多。
        /// </summary>
        private void DoDelete(SlotRow row)
        {
            if (!row.DeleteArmed)
            {
                row.DeleteArmed = true;
                row.DeleteBtn.text = "确认删除？";
                return;
            }

            var save = SaveSystem.Instance;
            if (save == null) return;

            save.Delete(row.Slot);
            Refresh();
        }

        // ============ 格式化 ============

        private static string FormatSummary(SaveData data)
        {
            string chapter = FormatChapter(data.chapterId);
            string day = "第 " + Mathf.Max(1, data.gameDay) + " 天";
            string time = FormatTime(data.savedAtUnix);
            return $"{chapter} · {day} · {time}";
        }

        /// <summary>把 <c>ch1</c> 这类 id 显示成「第一章」。认不出来就原样输出，不猜。</summary>
        private static string FormatChapter(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "未知章节";

            string digits = id.StartsWith("ch", StringComparison.OrdinalIgnoreCase)
                ? id.Substring(2)
                : id;

            if (!int.TryParse(digits, out int n) || n <= 0) return id;

            const string numerals = "零一二三四五六七八九";
            if (n < 10) return "第" + numerals[n] + "章";
            if (n == 10) return "第十章";
            if (n < 20) return "第十" + numerals[n - 10] + "章";
            return "第" + n + "章";
        }

        private static string FormatTime(long unix)
        {
            if (unix <= 0) return "未知时间";
            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(unix)
                    .ToLocalTime().ToString("MM-dd HH:mm");
            }
            catch (Exception)
            {
                return "未知时间";
            }
        }

        // ============ 小工具 ============

        private static Button MakeButton(string text, Color color, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.color = color;
            btn.style.fontSize = 16f;
            btn.style.height = 34f;
            btn.style.marginLeft = 8f;
            btn.style.paddingLeft = 14f;
            btn.style.paddingRight = 14f;
            btn.style.backgroundColor = new Color(0.20f, 0.22f, 0.27f, 0.9f);
            btn.style.borderTopLeftRadius = 4f;
            btn.style.borderTopRightRadius = 4f;
            btn.style.borderBottomLeftRadius = 4f;
            btn.style.borderBottomRightRadius = 4f;
            return btn;
        }

        private sealed class SlotRow
        {
            public int Slot;
            public bool IsAuto;
            public VisualElement Root;
            public VisualElement Actions;
            public Label Title;
            public Label Info;
            public Button SaveBtn;
            public Button LoadBtn;
            public Button DeleteBtn;
            public Button CancelBtn;
            public bool DeleteArmed;

            /// <summary>(按钮, 程序化触发同一行为的委托)。手柄 A 确认与鼠标点击共用一份逻辑。</summary>
            public readonly System.Collections.Generic.List<(Button btn, Action run)> Ops =
                new System.Collections.Generic.List<(Button, Action)>();
        }
    }
}
