using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;
using MRS.Core.Audio;
using MRS.Core.Codex;
using MRS.Core.Controls;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 手账（Codex）界面。【P3】
    ///
    /// 展示玩家已收集的图鉴（人的梦想/遗憾/秘密）与科普手账，支持翻页。
    /// 纯 C# UI Toolkit 构建（工程无 UXML/USS，全部用 VisualElement 树），
    /// 配色与 <see cref="SaveMenuUI"/> 一致：深邃半透明底 + 米白字。
    ///
    /// 【暂停型界面的红线（UI 规范 §2）】
    /// 手账是唯一允许「暂停世界」的界面，且对话/演出进行中**不可**呼出 ——
    /// 不能打断演出。实现上：只要有系统占用输入（对话锁、过渡、其它暂停菜单），
    /// <see cref="InputLock.IsLocked"/> 就为真，此时按 Tab 直接拒绝打开。
    /// 这条规则同时天然防止了「手账叠在存档菜单之上」的堆叠问题。
    ///
    /// 【翻页模型】
    /// 每个「分组」占一页：图鉴按 NPC 分组，科普按五大类分组。
    /// 左侧目录栏列出所有分组可直跳，底部上一页/下一页 + 页码 + ←/→ 键翻页，含边界保护。
    /// </summary>
    public class CodexUI : MonoBehaviour
    {
        [Header("面板")]
        [Tooltip("留空则从场景里已有 UIDocument 借用 PanelSettings")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("呼出")]
        [Tooltip("呼出/隐藏手账的按键（UI 规范：Tab / 手柄 Y / 触屏角落按钮）")]
        [SerializeField] private Key toggleKey = Key.Tab;

        // —— 配色：与 SaveMenuUI 一致，深邃半透明底 + 米白字 ——
        private static readonly Color Scrim = new Color(0.06f, 0.07f, 0.09f, 0.72f);
        private static readonly Color PanelBg = new Color(0.13f, 0.14f, 0.18f, 0.97f);
        private static readonly Color SectionBg = new Color(0.16f, 0.17f, 0.22f, 0.95f);
        private static readonly Color CardBg = new Color(0.18f, 0.19f, 0.24f, 0.95f);
        private static readonly Color CardBgHover = new Color(0.23f, 0.25f, 0.31f, 0.95f);
        private static readonly Color Ink = new Color(0.94f, 0.92f, 0.87f, 1f);
        private static readonly Color InkMuted = new Color(0.68f, 0.66f, 0.62f, 1f);
        private static readonly Color Accent = new Color(0.56f, 0.65f, 0.75f, 1f);
        private static readonly Color Locked = new Color(0.42f, 0.43f, 0.47f, 1f);
        private static readonly Color Somber = new Color(0.50f, 0.52f, 0.58f, 1f);

        private UIDocument _doc;
        private VisualElement _overlay;
        private VisualElement _dirRail;
        private VisualElement _pageView;
        private Label _progressLabel;
        private Label _pageLabel;
        private Button _ledgerTab;
        private Button _noteTab;
        private Button _diaryTab;

        /// <summary>日记按天分组：每天一页。</summary>
        private readonly List<DiaryDay> _diaryDays = new List<DiaryDay>();
        private Button _prevBtn;
        private Button _nextBtn;
        private Button _closeBtn;

        private readonly List<CodexSection> _sections = new List<CodexSection>();
        private readonly List<VisualElement> _dirRows = new List<VisualElement>();
        private Tab _tab = Tab.Ledger;
        private int _page;
        private bool _built;
        private bool _open;
        private bool _lockedByMenu;
        private float _prevTimeScale = 1f;
        private bool _dirty = true;

        // —— 手柄 / 键盘导航：目录栏的选中项（≠当前页；A 才跳转） ——
        private int _dirSelection;
        private InputScheme _hintScheme;

        /// <summary>手账是否打开。存档菜单与对话 UI 用它做输入互斥（一次按压只允许一个去处）。</summary>
        public static bool IsOpen { get; private set; }

        private DialogueRunner _runner;
        private bool _subscribedRunner;

        private enum Tab { Ledger, Note, Diary }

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
        }

        private void OnDisable()
        {
            if (_open) Close();
            UnsubscribeRunner();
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
            // 同 SaveMenuUI.ResetStatics：防 Domain Reload 关闭时静态残留
            IsOpen = false;
        }

        private void Update()
        {
            if (!_subscribedRunner) TrySubscribeRunner();

            // 存档菜单开着时，Esc / B / Start 都归它（菜单互斥）
            if (SaveMenuUI.IsOpen) return;

            var kb = Keyboard.current;

            // 呼出：Tab（键盘）/ Y（手柄，UI-01 §1）
            bool toggle = false;
            if (kb != null)
            {
                var t = kb[toggleKey];
                toggle = t != null && t.wasPressedThisFrame;
            }
            if (!toggle) toggle = GameInput.CodexPressed;

            if (toggle)
            {
                if (_open) Close();
                else Open();
            }

            if (!_open) return;

            // —— 键盘方向键 + 手柄十字键/摇杆（统一导航，见 GameInput） ——
            int h = GameInput.HorizontalNavDelta;
            if (h < 0) PrevPage();
            else if (h > 0) NextPage();

            int v = GameInput.VerticalNavDelta;
            if (v != 0) MoveDirSelection(v);

            // 肩键循环切 Tab（图鉴 ↔ 科普 ↔ 日记）
            int tab = GameInput.ShoulderNavDelta;
            if (tab != 0)
                CycleTab(tab > 0 ? 1 : -1);

            // 关闭：Esc（键盘）/ B（手柄）
            bool close = false;
            if (kb != null)
            {
                var esc = kb[Key.Escape];
                close = esc != null && esc.wasPressedThisFrame;
            }
            if (!close) close = GameInput.BackPressed;
            if (close) { Close(); return; }

            // A：跳转到目录选中项
            if (GameInput.ConfirmPressed) SetPage(_dirSelection);

            // 关闭按钮文案随输入方案切换
            if (_hintScheme != GameInput.Current)
            {
                _hintScheme = GameInput.Current;
                UpdateSchemeTexts();
            }
        }

        /// <summary>含按键名的文案按方案换词。只在方案变化时刷新，避免每帧写字符串。</summary>
        private void UpdateSchemeTexts()
        {
            if (_closeBtn != null)
                _closeBtn.text = GameInput.Current == InputScheme.Gamepad ? "关闭 (B)" : "关闭 (Esc)";
        }

        private void TrySubscribeRunner()
        {
            var r = FindFirstObjectByType<DialogueRunner>();
            if (r == null) return;
            r.OnCodexUnlocked += OnCodexUnlocked;
            _runner = r;
            _subscribedRunner = true;
        }

        private void UnsubscribeRunner()
        {
            if (_runner != null && _subscribedRunner)
                _runner.OnCodexUnlocked -= OnCodexUnlocked;
            _subscribedRunner = false;
        }

        /// <summary>图鉴解锁 Toast 文案：仅静态前缀走本地化，name 来自图鉴标题显示值。</summary>
        public static string BuildCodexUnlockToast(string name)
            => L.Get("UI_CH1_TOAST_CODEX_UNLOCK_PREFIX", "解锁新图鉴：") + name;

        /// <summary>图鉴标题显示值：Key 命中走本地化，空 Key / 缺表一律回退资产中文原文。</summary>
        public static string LocalizedTitle(CodexEntry e)
            => e == null ? string.Empty : L.Get(e.titleLocKey, e.title);

        /// <summary>图鉴正文显示值：Key 命中走本地化，空 Key / 缺表一律回退资产中文原文。</summary>
        public static string LocalizedBody(CodexEntry e)
            => e == null ? string.Empty : L.Get(e.bodyLocKey, e.body);

        /// <summary>对话里解锁了图鉴：即便手账关着也弹一句提示，并标记下次打开需刷新。</summary>
        private void OnCodexUnlocked(string id)
        {
            var e = CodexLibrary.Get(id);
            string name = e != null ? LocalizedTitle(e) : id;
            ToastUI.Show(BuildCodexUnlockToast(name), 1.8f);
            _dirty = true;
        }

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
            // 宽度改为百分比 + 像素上限：PC 上行为不变（约 980 封顶），窄屏/长条屏自动收缩不溢出。
            panel.style.width = Length.Percent(94f);
            panel.style.maxWidth = 980f;
            panel.style.maxHeight = Length.Percent(90f);
            panel.style.paddingLeft = 24f;
            panel.style.paddingRight = 24f;
            panel.style.paddingTop = 20f;
            panel.style.paddingBottom = 20f;
            panel.style.borderTopLeftRadius = 10f;
            panel.style.borderTopRightRadius = 10f;
            panel.style.borderBottomLeftRadius = 10f;
            panel.style.borderBottomRightRadius = 10f;
            panel.style.backgroundColor = PanelBg;
            panel.style.flexDirection = FlexDirection.Column;

            // —— 顶部：标题 + 进度 + 关闭 ——
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;

            var title = new Label("手账");
            title.style.fontSize = 30f;
            title.style.color = Ink;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.Add(title);

            _progressLabel = new Label();
            _progressLabel.style.fontSize = 15f;
            _progressLabel.style.color = InkMuted;
            header.Add(_progressLabel);

            var closeBtn = MakeButton("关闭 (Esc)", Accent, Close);
            closeBtn.style.height = 36f;
            _closeBtn = closeBtn;
            header.Add(closeBtn);
            panel.Add(header);

            // —— Tab 行 ——
            var tabRow = new VisualElement();
            tabRow.style.flexDirection = FlexDirection.Row;
            tabRow.style.marginTop = 14f;
            tabRow.style.marginBottom = 12f;
            _ledgerTab = MakeTab("图鉴（人物）", () => SetTab(Tab.Ledger));
            _noteTab = MakeTab("科普手账", () => SetTab(Tab.Note));
            _diaryTab = MakeTab("日记", () => SetTab(Tab.Diary));
            tabRow.Add(_ledgerTab);
            tabRow.Add(_noteTab);
            tabRow.Add(_diaryTab);
            panel.Add(tabRow);

            // —— 主体：左目录 + 右书页 ——
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1f;

            _dirRail = new VisualElement();
            _dirRail.style.width = 210f;
            _dirRail.style.marginRight = 16f;
            _dirRail.style.backgroundColor = SectionBg;
            _dirRail.style.borderTopLeftRadius = 6f;
            _dirRail.style.borderTopRightRadius = 6f;
            _dirRail.style.borderBottomLeftRadius = 6f;
            _dirRail.style.borderBottomRightRadius = 6f;
            _dirRail.style.paddingTop = 10f;
            _dirRail.style.paddingBottom = 10f;
            body.Add(_dirRail);

            // 书页区可滚动：单个 NPC / 单类科普可能有多条，超出高度时滚而不是裁切
            var pageScroll = new ScrollView();
            pageScroll.style.flexGrow = 1f;
            _pageView = pageScroll;
            body.Add(_pageView);
            panel.Add(body);

            // —— 底部：翻页 ——
            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.Center;
            footer.style.alignItems = Align.Center;
            footer.style.marginTop = 14f;

            _prevBtn = MakeButton("‹ 上一页", Accent, PrevPage);
            _prevBtn.style.height = 36f;
            footer.Add(_prevBtn);

            _pageLabel = new Label();
            _pageLabel.style.marginLeft = 18f;
            _pageLabel.style.marginRight = 18f;
            _pageLabel.style.fontSize = 16f;
            _pageLabel.style.color = Ink;
            _pageLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _pageLabel.style.minWidth = 90f;
            footer.Add(_pageLabel);

            _nextBtn = MakeButton("下一页 ›", Accent, NextPage);
            _nextBtn.style.height = 36f;
            footer.Add(_nextBtn);
            panel.Add(footer);

            _overlay.Add(panel);
            root.Add(_overlay);
            _built = true;
        }

        // ============ 开关 ============

        public void Open()
        {
            if (_open || !_built) return;

            // 红线：对话/演出/其它暂停界面占用输入时，不可呼出手账
            if (InputLock.IsLocked)
            {
                ToastUI.Show("对话 / 演出进行中，暂不可查看手账", 1.4f);
                return;
            }

            _open = true;
            IsOpen = true;
            _prevTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _lockedByMenu = !InputLock.IsLocked;
            if (_lockedByMenu) InputLock.Lock(InputLockSource.Cutscene);

            if (_dirty) Refresh();
            _hintScheme = GameInput.Current;
            UpdateSchemeTexts();
            _overlay.style.display = DisplayStyle.Flex;
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            IsOpen = false;
            _overlay.style.display = DisplayStyle.None;
            Time.timeScale = _prevTimeScale;
            if (_lockedByMenu) InputLock.Unlock(InputLockSource.Cutscene);
            _lockedByMenu = false;
        }

        // ============ 刷新 ============

        private void Refresh()
        {
            if (!_built) return;
            _dirty = false;
            CodexLibrary.Reload();
            var save = SaveSystem.Instance?.Current;
            BuildSections(save);
            _page = 0;
            _dirSelection = 0;
            RenderDirectory(save);
            RenderPage(save);
            UpdateProgress(save);
        }

        private void BuildDiaryDays(SaveData save)
        {
            _diaryDays.Clear();
            if (save?.diary == null || save.diary.Count == 0) return;

            // 按天分组，天序升序
            var byDay = new SortedDictionary<int, DiaryDay>();
            foreach (var e in save.diary)
            {
                if (!byDay.TryGetValue(e.day, out var d))
                {
                    d = new DiaryDay { day = e.day };
                    byDay[e.day] = d;
                }
                d.entries.Add(e);
            }
            foreach (var kv in byDay) _diaryDays.Add(kv.Value);
        }

        private void BuildSections(SaveData save)
        {
            if (_tab == Tab.Diary)
            {
                BuildDiaryDays(save);
                return;
            }

            _sections.Clear();
            var all = CodexLibrary.All;

            if (_tab == Tab.Ledger)
            {
                // 按 NPC 分组（含未解锁条目，以呈现「收集进度」）
                var byNpc = new Dictionary<string, CodexSection>();
                foreach (var e in all)
                {
                    if (e == null || e.category != CodexCategory.Ledger) continue;
                    string key = string.IsNullOrEmpty(e.npcId) ? "未归类" : e.npcId;
                    if (!byNpc.TryGetValue(key, out var sec))
                    {
                        sec = new CodexSection
                        {
                            title = string.IsNullOrEmpty(e.npcName) ? key : e.npcName,
                        };
                        byNpc[key] = sec;
                    }
                    sec.entries.Add(e);
                }
                foreach (var sec in byNpc.Values)
                {
                    sec.entries.Sort((a, b) =>
                        Array.IndexOf(CodexEntry.LedgerOrder, a.ledgerKind)
                        - Array.IndexOf(CodexEntry.LedgerOrder, b.ledgerKind));
                    _sections.Add(sec);
                }
            }
            else
            {
                // 按五大类分组
                var byCat = new Dictionary<NoteCategory, CodexSection>();
                foreach (var e in all)
                {
                    if (e == null || e.category != CodexCategory.Note) continue;
                    if (!byCat.TryGetValue(e.noteCategory, out var sec))
                    {
                        sec = new CodexSection { title = CodexEntry.NoteLabel(e.noteCategory) };
                        byCat[e.noteCategory] = sec;
                    }
                    sec.entries.Add(e);
                }
                // 按枚举自然顺序
                foreach (var kv in byCat.OrderBy(k => k.Key))
                    _sections.Add(kv.Value);
            }
        }

        private void RenderDirectory(SaveData save)
        {
            _dirRail.Clear();
            _dirRows.Clear();

            if (_tab == Tab.Diary)
            {
                RenderDiaryDirectory();
                return;
            }

            if (_sections.Count == 0)
            {
                var empty = new Label("（暂无条目）");
                empty.style.color = InkMuted;
                empty.style.fontSize = 14f;
                empty.style.paddingTop = 8f;
                empty.style.paddingLeft = 12f;
                _dirRail.Add(empty);
                return;
            }

            for (int i = 0; i < _sections.Count; i++)
            {
                int index = i;
                var sec = _sections[i];
                int unlocked = CountUnlockedIn(sec, save);

                var row = new VisualElement();
                row.style.paddingLeft = 12f;
                row.style.paddingRight = 12f;
                row.style.paddingTop = 9f;
                row.style.paddingBottom = 9f;
                row.style.marginBottom = 4f;
                row.style.borderTopLeftRadius = 5f;
                row.style.borderTopRightRadius = 5f;
                row.style.borderBottomLeftRadius = 5f;
                row.style.borderBottomRightRadius = 5f;
                row.style.backgroundColor = index == _page ? CardBgHover : CardBg;

                // 选中描边常驻 2px（默认透明）：手柄导航的焦点表达，换色不换宽
                row.style.borderTopWidth = 2f;
                row.style.borderBottomWidth = 2f;
                row.style.borderLeftWidth = 2f;
                row.style.borderRightWidth = 2f;

                var name = new Label(sec.title);
                name.style.fontSize = 16f;
                name.style.color = Ink;
                row.Add(name);

                var sub = new Label($"{unlocked} / {sec.entries.Count} 已解锁");
                sub.style.fontSize = 12f;
                sub.style.color = InkMuted;
                sub.style.marginTop = 2f;
                row.Add(sub);

                row.RegisterCallback<MouseEnterEvent>(_ => { if (index != _page) row.style.backgroundColor = CardBgHover; });
                row.RegisterCallback<MouseLeaveEvent>(_ => { if (index != _page) row.style.backgroundColor = CardBg; });
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    // 鼠标与手柄导航共用选中态
                    _dirSelection = index;
                    SetPage(index);
                });
                _dirRail.Add(row);
                _dirRows.Add(row);
            }

            RefreshDirSelection();
        }

        private void RenderDiaryDirectory()
        {
            if (_diaryDays.Count == 0)
            {
                var empty = new Label("（还没有写下任何日记）");
                empty.style.color = InkMuted;
                empty.style.fontSize = 14f;
                empty.style.paddingTop = 8f;
                empty.style.paddingLeft = 12f;
                _dirRail.Add(empty);
                return;
            }

            for (int i = 0; i < _diaryDays.Count; i++)
            {
                int index = i;
                var d = _diaryDays[i];

                var row = new VisualElement();
                row.style.paddingLeft = 12f;
                row.style.paddingRight = 12f;
                row.style.paddingTop = 9f;
                row.style.paddingBottom = 9f;
                row.style.marginBottom = 4f;
                row.style.borderTopLeftRadius = 5f;
                row.style.borderTopRightRadius = 5f;
                row.style.borderBottomLeftRadius = 5f;
                row.style.borderBottomRightRadius = 5f;
                row.style.backgroundColor = index == _page ? CardBgHover : CardBg;
                row.style.borderTopWidth = 2f;
                row.style.borderBottomWidth = 2f;
                row.style.borderLeftWidth = 2f;
                row.style.borderRightWidth = 2f;

                var name = new Label("第 " + d.day + " 天");
                name.style.fontSize = 16f;
                name.style.color = Ink;
                row.Add(name);

                var sub = new Label(d.entries.Count + " 条");
                sub.style.fontSize = 12f;
                sub.style.color = InkMuted;
                sub.style.marginTop = 2f;
                row.Add(sub);

                row.RegisterCallback<MouseEnterEvent>(_ => { if (index != _page) row.style.backgroundColor = CardBgHover; });
                row.RegisterCallback<MouseLeaveEvent>(_ => { if (index != _page) row.style.backgroundColor = CardBg; });
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    _dirSelection = index;
                    SetPage(index);
                });
                _dirRail.Add(row);
                _dirRows.Add(row);
            }

            RefreshDirSelection();
        }

        // ============ 目录导航（手柄 / 键盘） ============

        /// <summary>上下移动目录选中项。只移动焦点，不翻页 —— 按 A 才跳转，避免摇杆一拨页面乱跳。</summary>
        private void MoveDirSelection(int delta)
        {
            if (_sections.Count == 0) return;
            int next = Mathf.Clamp(_dirSelection + delta, 0, _sections.Count - 1);
            if (next == _dirSelection) return;

            _dirSelection = next;
            AudioManager.Sfx("ui.move", 0.6f);
            RefreshDirSelection();
        }

        /// <summary>目录选中项的描边。与「当前页」的底色高亮是两个通道：页 = 底色，焦点 = 描边。</summary>
        private void RefreshDirSelection()
        {
            _dirSelection = Mathf.Clamp(_dirSelection, 0, Mathf.Max(0, _sections.Count - 1));
            for (int i = 0; i < _dirRows.Count; i++)
            {
                Color border = i == _dirSelection ? Accent : Color.clear;
                var row = _dirRows[i];
                row.style.borderTopColor = border;
                row.style.borderBottomColor = border;
                row.style.borderLeftColor = border;
                row.style.borderRightColor = border;
            }
        }

        private void RenderPage(SaveData save)
        {
            _pageView.Clear();

            if (_tab == Tab.Diary)
            {
                RenderDiaryPage();
                return;
            }

            if (_sections.Count == 0)
            {
                var empty = new Label("这一页还什么都没有。\n去和镇上的人聊聊，或翻开科普手账。");
                empty.style.color = InkMuted;
                empty.style.fontSize = 18f;
                empty.style.whiteSpace = WhiteSpace.Normal;
                _pageView.Add(empty);
                return;
            }

            var sec = _sections[Mathf.Clamp(_page, 0, _sections.Count - 1)];
            foreach (var e in sec.entries)
                _pageView.Add(BuildEntryCard(e, save));
        }

        private void RenderDiaryPage()
        {
            if (_diaryDays.Count == 0)
            {
                var empty = new Label("这一页还什么都没有。\n去和镇上的人聊聊，做出你的选择，日记会自己长出来。");
                empty.style.color = InkMuted;
                empty.style.fontSize = 18f;
                empty.style.whiteSpace = WhiteSpace.Normal;
                _pageView.Add(empty);
                return;
            }

            var d = _diaryDays[Mathf.Clamp(_page, 0, _diaryDays.Count - 1)];

            var dayHeader = new Label("第 " + d.day + " 天");
            dayHeader.style.fontSize = 24f;
            dayHeader.style.color = Ink;
            dayHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            dayHeader.style.marginBottom = 10f;
            _pageView.Add(dayHeader);

            if (d.entries.Count == 0)
            {
                var none = new Label("（这一天没有留下只字片语。）");
                none.style.color = InkMuted;
                none.style.fontSize = 15f;
                _pageView.Add(none);
                return;
            }

            foreach (var e in d.entries)
                _pageView.Add(BuildDiaryEntryCard(e));
        }

        private VisualElement BuildDiaryEntryCard(SaveData.DiaryEntry e)
        {
            var card = new VisualElement();
            card.style.marginBottom = 12f;
            card.style.paddingLeft = 14f;
            card.style.paddingRight = 14f;
            card.style.paddingTop = 10f;
            card.style.paddingBottom = 10f;
            card.style.borderTopLeftRadius = 6f;
            card.style.borderTopRightRadius = 6f;
            card.style.borderBottomLeftRadius = 6f;
            card.style.borderBottomRightRadius = 6f;
            card.style.backgroundColor = CardBg;

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            // 心情图标：彩色圆点 + 文字。字体安全，不依赖 emoji 字体可用性。
            (Color dot, string label) = MoodOf(e.mood);
            var dotEl = new VisualElement();
            dotEl.style.width = 12f;
            dotEl.style.height = 12f;
            dotEl.style.marginRight = 8f;
            dotEl.style.backgroundColor = dot;
            dotEl.style.borderTopLeftRadius = 6f;
            dotEl.style.borderTopRightRadius = 6f;
            dotEl.style.borderBottomLeftRadius = 6f;
            dotEl.style.borderBottomRightRadius = 6f;
            row.Add(dotEl);

            var moodLabel = new Label(label);
            moodLabel.style.fontSize = 13f;
            moodLabel.style.color = InkMuted;
            row.Add(moodLabel);
            card.Add(row);

            var body = new Label(string.IsNullOrWhiteSpace(e.text) ? "（空）" : e.text);
            body.style.fontSize = 16f;
            body.style.color = Ink;
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.marginTop = 6f;
            card.Add(body);

            return card;
        }

        private static (Color, string) MoodOf(string mood) => mood switch
        {
            "brave" => (new Color(0.85f, 0.42f, 0.40f, 1f), "勇敢"),
            "tender" => (new Color(0.90f, 0.62f, 0.72f, 1f), "温柔"),
            "curious" => (new Color(0.45f, 0.78f, 0.82f, 1f), "好奇"),
            "safe" => (new Color(0.55f, 0.78f, 0.55f, 1f), "安心"),
            "playful" => (new Color(0.92f, 0.78f, 0.42f, 1f), "童心"),
            _ => (new Color(0.62f, 0.66f, 0.72f, 1f), "平静"),
        };

        private VisualElement BuildEntryCard(CodexEntry e, SaveData save)
        {
            bool unlocked = e.isUnknown ? true : CodexLibrary.IsUnlocked(save, e.id);

            var card = new VisualElement();
            card.style.marginBottom = 14f;
            card.style.paddingLeft = 16f;
            card.style.paddingRight = 16f;
            card.style.paddingTop = 12f;
            card.style.paddingBottom = 12f;
            card.style.borderTopLeftRadius = 6f;
            card.style.borderTopRightRadius = 6f;
            card.style.borderBottomLeftRadius = 6f;
            card.style.borderBottomRightRadius = 6f;
            card.style.backgroundColor = CardBg;

            var tag = e.category == CodexCategory.Ledger
                ? CodexEntry.KindLabel(e.ledgerKind)
                : CodexEntry.NoteLabel(e.noteCategory) + " · 科普";

            if (unlocked)
            {
                var head = new Label(LocalizedTitle(e));
                head.style.fontSize = 20f;
                head.style.color = Ink;
                head.style.unityFontStyleAndWeight = FontStyle.Bold;
                card.Add(head);

                var kind = new Label(tag);
                kind.style.fontSize = 13f;
                kind.style.color = Accent;
                kind.style.marginTop = 2f;
                kind.style.marginBottom = 6f;
                card.Add(kind);

                var bodyLabel = new Label(LocalizedBody(e));
                bodyLabel.style.fontSize = 16f;
                bodyLabel.style.color = Ink;
                bodyLabel.style.whiteSpace = WhiteSpace.Normal;
                card.Add(bodyLabel);
            }
            else if (e.eternallyAbsent)
            {
                var head = new Label("—");
                head.style.fontSize = 20f;
                head.style.color = Somber;
                head.style.unityFontStyleAndWeight = FontStyle.Bold;
                card.Add(head);

                var bodyLabel = new Label("（此处永远空着。）");
                bodyLabel.style.fontSize = 16f;
                bodyLabel.style.color = Somber;
                bodyLabel.style.whiteSpace = WhiteSpace.Normal;
                card.Add(bodyLabel);
            }
            else
            {
                var head = new Label("？？？");
                head.style.fontSize = 20f;
                head.style.color = Locked;
                head.style.unityFontStyleAndWeight = FontStyle.Bold;
                card.Add(head);

                var kind = new Label(tag + " · 未解锁");
                kind.style.fontSize = 13f;
                kind.style.color = Locked;
                kind.style.marginTop = 2f;
                kind.style.marginBottom = 6f;
                card.Add(kind);

                var hint = new Label(string.IsNullOrEmpty(e.unlockHint)
                    ? "继续推进剧情以揭晓。"
                    : e.unlockHint);
                hint.style.fontSize = 15f;
                hint.style.color = Locked;
                hint.style.whiteSpace = WhiteSpace.Normal;
                card.Add(hint);
            }

            return card;
        }

        // ============ 翻页 ============

        private void SetTab(Tab tab)
        {
            if (_tab == tab && !_dirty) return;
            _tab = tab;
            _page = 0;
            _dirSelection = 0;
            var save = SaveSystem.Instance?.Current;
            BuildSections(save);
            RenderDirectory(save);
            RenderPage(save);
            UpdateProgress(save);
            UpdateTabStyles();
            UpdateFooter();
        }

        /// <summary>循环切换 Tab（图鉴 → 科普 → 日记 → 图鉴…）。dir 为 +1/-1。</summary>
        private void CycleTab(int dir)
        {
            int n = System.Enum.GetValues(typeof(Tab)).Length;
            int next = ((int)_tab + dir) % n;
            if (next < 0) next += n;
            SetTab((Tab)next);
        }

        private int CurrentCount() => _tab == Tab.Diary ? _diaryDays.Count : _sections.Count;

        private void SetPage(int index)
        {
            int count = CurrentCount();
            if (count == 0) return;
            _page = Mathf.Clamp(index, 0, count - 1);
            _dirSelection = _page;   // 跳转后焦点跟着页走，再往上拨不会从旧位置开始
            var save = SaveSystem.Instance?.Current;
            RenderDirectory(save);
            RenderPage(save);
            UpdateFooter();
        }

        private void PrevPage() => SetPage(_page - 1);
        private void NextPage() => SetPage(_page + 1);

        // ============ 小工具 ============

        private void UpdateTabStyles()
        {
            StyleTab(_ledgerTab, _tab == Tab.Ledger);
            StyleTab(_noteTab, _tab == Tab.Note);
            StyleTab(_diaryTab, _tab == Tab.Diary);
        }

        private void UpdateFooter()
        {
            int total = _tab == Tab.Diary ? _diaryDays.Count : _sections.Count;
            _pageLabel.text = total == 0 ? "第 0 / 0 页" : $"第 {_page + 1} / {total} 页";
            _prevBtn.SetEnabled(_page > 0);
            _nextBtn.SetEnabled(_page < total - 1);
        }

        private void UpdateProgress(SaveData save)
        {
            if (_tab == Tab.Diary)
            {
                int diaryTotal = _diaryDays.Sum(d => d.entries.Count);
                _progressLabel.text = $"日记 {diaryTotal} 句 · 共 {_diaryDays.Count} 天";
                UpdateTabStyles();
                UpdateFooter();
                return;
            }

            int unlocked = CodexLibrary.CountUnlocked(save);
            int total = CodexLibrary.TotalCount;
            _progressLabel.text = $"已解锁 {unlocked} / {total}";
            UpdateTabStyles();
            UpdateFooter();
        }

        private static int CountUnlockedIn(CodexSection sec, SaveData save)
        {
            int n = 0;
            foreach (var e in sec.entries)
                if (!e.isUnknown && CodexLibrary.IsUnlocked(save, e.id)) n++;
            return n;
        }

        private static void StyleTab(Button tab, bool active)
        {
            tab.style.backgroundColor = active
                ? new Color(0.23f, 0.25f, 0.31f, 0.95f)
                : new Color(0.16f, 0.17f, 0.22f, 0.95f);
            tab.style.color = active ? Ink : InkMuted;
        }

        private static Button MakeButton(string text, Color color, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.color = color;
            btn.style.fontSize = 16f;
            btn.style.paddingLeft = 14f;
            btn.style.paddingRight = 14f;
            btn.style.backgroundColor = new Color(0.20f, 0.22f, 0.27f, 0.9f);
            btn.style.borderTopLeftRadius = 4f;
            btn.style.borderTopRightRadius = 4f;
            btn.style.borderBottomLeftRadius = 4f;
            btn.style.borderBottomRightRadius = 4f;
            return btn;
        }

        private static Button MakeTab(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.color = InkMuted;
            btn.style.fontSize = 17f;
            btn.style.paddingLeft = 18f;
            btn.style.paddingRight = 18f;
            btn.style.paddingTop = 8f;
            btn.style.paddingBottom = 8f;
            btn.style.marginRight = 8f;
            btn.style.backgroundColor = new Color(0.16f, 0.17f, 0.22f, 0.95f);
            btn.style.borderTopLeftRadius = 5f;
            btn.style.borderTopRightRadius = 5f;
            btn.style.borderBottomLeftRadius = 5f;
            btn.style.borderBottomRightRadius = 5f;
            return btn;
        }

        private sealed class CodexSection
        {
            public string title;
            public readonly List<CodexEntry> entries = new List<CodexEntry>();
        }

        /// <summary>日记按天归组后的一个「页」：某一天的全部日记条目。</summary>
        private sealed class DiaryDay
        {
            public int day;
            public readonly List<SaveData.DiaryEntry> entries = new List<SaveData.DiaryEntry>();
        }
    }
}
