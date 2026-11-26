using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;
using MRS.Core.Audio;
using MRS.Core.Controls;
using MRS.Core.Resonance;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 共鸣对决（核心战斗）界面。【P4 · 第二步】
    ///
    /// 纯 C# UI Toolkit 构建（工程无 UXML/USS，全部用 VisualElement 树）。
    ///
    /// 【设计红线（UI 规范 + 02-玩法系统设计 §5）】
    ///  · 无血条：心墙只用大号文字「厚 / 裂了 / 松动 / 敞开」描述（设计 §5.2 四档）。
    ///  · 无惩罚性失败：结局只有「共鸣达成」与「梦境崩塌（醒来）」，不弹死亡框、不 Game Over。
    ///  · 五维心灵属性不显示数字（UI 规范 §2）：行动按钮的维度门槛只显示「达标 / 不足」的明度区分，
    ///    不暴露具体数值。
    ///  · 水彩暗色调：深靛紫底 + 米白字 + 暖琥珀高光；禁止纯黑描边、霓虹、红绿强对比。
    ///
    /// 【操作】
    ///  · 7 个行动按钮；鼠标悬停时下方信息条显示该行动的「专注消耗 / 维度门槛 / 你的达标情况 / 说明」。
    ///  · 键盘 1–7 也可触发对应行动；Esc 中止对决。
    ///  · 正确行动（削墙 / 使副本消散 / 平复）全屏暖光一闪；错误行动（激怒、喂食谣言）屏幕轻抖。
    ///
    /// 【暂停】
    /// 对决期间锁输入（InputLock），让世界静止、玩家不可走动；不强制 timeScale=0，避免与演出计时耦合。
    /// </summary>
    public class ResonanceUI : MonoBehaviour
    {
        [Header("面板")]
        [Tooltip("留空则从场景里已有 UIDocument 借用 PanelSettings")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        // —— 配色：深靛紫 + 米白 + 暖琥珀；刻意避开纯黑纯白与红绿强对比 ——
        private static readonly Color Scrim = new Color(0.07f, 0.06f, 0.10f, 0.90f);   // 暗紫幕
        private static readonly Color PanelBg = new Color(0.13f, 0.12f, 0.17f, 0.98f);
        private static readonly Color SectionBg = new Color(0.17f, 0.16f, 0.22f, 0.95f);
        private static readonly Color CardBg = new Color(0.20f, 0.18f, 0.26f, 0.95f);
        private static readonly Color Ink = new Color(0.95f, 0.93f, 0.88f, 1f);
        private static readonly Color InkMuted = new Color(0.66f, 0.63f, 0.60f, 1f);
        private static readonly Color Warm = new Color(0.93f, 0.72f, 0.42f, 1f);       // 暖琥珀高光
        private static readonly Color Cool = new Color(0.55f, 0.66f, 0.80f, 1f);        // 冷调（敌方/厚）
        private static readonly Color LitFlame = new Color(0.96f, 0.78f, 0.45f, 1f);    // 烛火亮
        private static readonly Color DimFlame = new Color(0.30f, 0.28f, 0.34f, 0.9f);  // 烛火灭
        private static readonly Color Wisp = new Color(0.45f, 0.40f, 0.62f, 1f);        // 敌方黑雾
        private static readonly Color Danger = new Color(0.74f, 0.50f, 0.46f, 1f);

        private UIDocument _doc;
        private VisualElement _overlay;
        private VisualElement _battlePanel;   // 抖动作用于此（幕布不抖）
        private VisualElement _flash;         // 暖光全屏闪
        private Label _knotLabel;
        private Label _wallLabel;             // 大号心墙词
        private Label _focusText;
        private VisualElement _focusMeter;
        private Label _surgeText;
        private VisualElement _surgeMeter;
        private VisualElement _actionRow;
        private Label _detailLabel;
        private ScrollView _logScroll;
        private VisualElement _logContent;
        private VisualElement _endPanel;
        private Label _endLabel;
        private VisualElement _endButtonRow;
        private Button _closeBtn;

        private readonly List<(PlayerAction action, string name, string dim, string hint)> _actions =
            new List<(PlayerAction, string, string, string)>
        {
            (PlayerAction.Listen,  "倾听", "—",   "恢复专注，获取情报。无消耗。"),
            (PlayerAction.Empathize,"共情", "温柔", "温柔达标时大幅削心墙；对偏见无效。"),
            (PlayerAction.Speak,   "直说", "勇气", "勇气达标时破墙；不足则激怒心结。"),
            (PlayerAction.Evidence,"举证", "知识", "对偏见 / 谣言的谎言之墙最强；对执念＝归还记忆。"),
            (PlayerAction.Guard,   "守护", "—",   "挡在它与所爱之间。对执念：削心墙并阻止它修复。"),
            (PlayerAction.Imagine, "想象", "童心", "大幅平复心结情绪。"),
            (PlayerAction.Silence, "沉默", "—",   "不回应。谣言 / 网暴的唯一正解。"),
        };

        private readonly List<Button> _actionButtons = new List<Button>();

        // —— 手柄 / 键盘导航：行动选择与结局面板焦点 ——
        private int _selectedAction;
        private bool _endShown;
        private int _endFocus;                       // 0 = 再来一次，1 = 结束
        private Button _endRetryBtn;
        private Button _endQuitBtn;
        private Action _endRetryRun;
        private Action _endQuitRun;

        private ResonanceManager _mgr = new ResonanceManager();
        private MindDimensions _dims;
        private bool _active;
        private bool _lockedByMe;
        private bool _built;

        /// <summary>连续"心墙没有下降"的回合数，用于僵持提示。</summary>
        private int _stallTurns;

        /// <summary>
        /// 一场对决结束事件。参数为是否"共鸣达成"（true=胜利，false=梦境崩塌 / 中止）。
        /// 章节导演订阅它：胜利后才解开碎片世界的退出之门。
        /// 注意：场景被销毁导致 OnDisable 调 EndBattle(false) 时也会触发，订阅方按 resonated 自行过滤。
        /// </summary>
        public event System.Action<bool> OnResolved;

        /// <summary>
        /// 当前（或最近一场）对决的心结存档 id，供 Chapter1Director 在胜利时写入 resolvedKnots。
        /// 未开过对决时返回空串；用mgr.Context 而非本类缓存，保证与胜负判定用的是同一场对决。
        /// </summary>
        public string CurrentKnotId => _mgr != null && _built
            ? ResonanceWords.KnotId(_mgr.Context.Knot)
            : string.Empty;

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
            if (_active) EndBattle(false);
        }

        private void OnDestroy()
        {
            if (_active) EndBattle(false);
        }

        private void Update()
        {
            // 对决结束后结局面板还在屏上（_endShown），此时仍要吃导航输入；
            // 两个都为假才是真正的"界面已收起"。
            if (!_active && !_endShown) return;

            // 存档菜单允许在对决中打开（allowDuringDialogue）：开着时这里不吃输入，
            // 否则 B 会同时"关菜单 + 中止对决"、数字键会在菜单背后偷放行动。
            if (SaveMenuUI.IsOpen || CodexUI.IsOpen) return;

            var kb = Keyboard.current;

            // 统一导航：键盘方向键 + 手柄十字键 / 摇杆（见 GameInput）
            int h = GameInput.HorizontalNavDelta;
            int v = GameInput.VerticalNavDelta;

            // 确认：手柄 A / 键盘 Enter
            bool confirm = GameInput.ConfirmPressed;
            if (!confirm && kb != null && kb.enterKey.wasPressedThisFrame) confirm = true;

            if (_endShown)
            {
                // 结局面板：左右在「再来一次 / 结束」之间移动，A 确认
                if (h != 0)
                {
                    _endFocus = 1 - _endFocus;
                    RefreshEndFocus();
                }
                if (confirm) ConfirmEndButton();
                return;
            }

            if (!_active) return;

            // 数字键 1–7 触发行动（快捷通道，与导航选择互不影响）
            if (kb != null)
            {
                for (int i = 0; i < _actions.Count && i < 9; i++)
                {
                    var n = kb[(Key)((int)Key.Digit1 + i)];
                    if (n != null && n.wasPressedThisFrame)
                    {
                        TryAction(_actions[i].action);
                        return;
                    }
                }

                var esc = kb[Key.Escape];
                if (esc != null && esc.wasPressedThisFrame)
                {
                    EndBattle(false);
                    return;
                }
            }

            if (h != 0) SetActionSelection(_selectedAction + h);
            else if (v != 0) SetActionSelection(_selectedAction + v);

            if (confirm && _selectedAction >= 0 && _selectedAction < _actions.Count)
            {
                TryAction(_actions[_selectedAction].action);
                return;
            }

            // B 中止对决（与 Esc 等价）。EndBattle 对未激活状态是幂等的
            if (GameInput.BackPressed) EndBattle(false);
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

            // —— 全屏暗色幕布 ——
            _overlay = new VisualElement();
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = 0f; _overlay.style.right = 0f;
            _overlay.style.top = 0f; _overlay.style.bottom = 0f;
            _overlay.style.justifyContent = Justify.Center;
            _overlay.style.alignItems = Align.Center;
            _overlay.style.backgroundColor = Scrim;
            _overlay.style.display = DisplayStyle.None;

            _battlePanel = new VisualElement();
            // 宽度改为百分比 + 像素上限：窄屏自动收缩，不溢出。
            _battlePanel.style.width = Length.Percent(94f);
            _battlePanel.style.maxWidth = 920f;
            _battlePanel.style.maxHeight = Length.Percent(90f);
            _battlePanel.style.paddingLeft = 28f;
            _battlePanel.style.paddingRight = 28f;
            _battlePanel.style.paddingTop = 22f;
            _battlePanel.style.paddingBottom = 22f;
            _battlePanel.style.backgroundColor = PanelBg;
            _battlePanel.style.borderTopLeftRadius = 12f;
            _battlePanel.style.borderTopRightRadius = 12f;
            _battlePanel.style.borderBottomLeftRadius = 12f;
            _battlePanel.style.borderBottomRightRadius = 12f;
            _battlePanel.style.flexDirection = FlexDirection.Column;

            // —— 顶部：心结名 + 关闭 ——
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;

            _knotLabel = new Label();
            _knotLabel.style.fontSize = 26f;
            _knotLabel.style.color = Warm;
            _knotLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.Add(_knotLabel);

            _closeBtn = MakeButton("中止 (Esc)", InkMuted, () => EndBattle(false));
            _closeBtn.style.height = 34f;
            header.Add(_closeBtn);
            _battlePanel.Add(header);

            // —— 心墙大号文字（无血条）——
            _wallLabel = new Label();
            _wallLabel.style.fontSize = 110f;
            _wallLabel.style.color = Cool;
            _wallLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _wallLabel.style.marginTop = 6f;
            _wallLabel.style.marginBottom = 6f;
            _wallLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _battlePanel.Add(_wallLabel);

            var wallSub = new Label("心墙的状态");
            wallSub.style.fontSize = 15f;
            wallSub.style.color = InkMuted;
            wallSub.style.unityTextAlign = TextAnchor.MiddleCenter;
            wallSub.style.marginBottom = 12f;
            _battlePanel.Add(wallSub);

            // —— 敌我状态条：我方专注（烛火）+ 敌方情绪（黑雾）——
            var stats = new VisualElement();
            stats.style.flexDirection = FlexDirection.Row;
            stats.style.justifyContent = Justify.SpaceBetween;
            stats.style.marginBottom = 14f;

            var mine = new VisualElement();
            var mineHead = new Label("你的专注");
            mineHead.style.fontSize = 15f; mineHead.style.color = Ink;
            _focusText = new Label();
            _focusText.style.fontSize = 14f; _focusText.style.color = InkMuted;
            _focusMeter = new VisualElement();
            StyleMeterRow(_focusMeter);
            mine.Add(mineHead); mine.Add(_focusText); mine.Add(_focusMeter);
            stats.Add(mine);

            var theirs = new VisualElement();
            var theirsHead = new Label("心结情绪");
            theirsHead.style.fontSize = 15f; theirsHead.style.color = Cool;
            _surgeText = new Label();
            _surgeText.style.fontSize = 14f; _surgeText.style.color = InkMuted;
            _surgeMeter = new VisualElement();
            StyleMeterRow(_surgeMeter);
            theirs.Add(theirsHead); theirs.Add(_surgeText); theirs.Add(_surgeMeter);
            stats.Add(theirs);

            _battlePanel.Add(stats);

            // —— 行动按钮行 ——
            _actionRow = new VisualElement();
            _actionRow.style.flexDirection = FlexDirection.Row;
            _actionRow.style.flexWrap = Wrap.Wrap;
            _actionRow.style.justifyContent = Justify.Center;
            _actionRow.style.marginBottom = 6f;
            _battlePanel.Add(_actionRow);

            // —— 悬停信息条 ——
            _detailLabel = new Label("悬停或用十字键 / 摇杆选中行动，查看消耗与维度门槛。");
            _detailLabel.style.fontSize = 15f;
            _detailLabel.style.color = InkMuted;
            _detailLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _detailLabel.style.minHeight = 44f;
            _detailLabel.style.marginBottom = 12f;
            _detailLabel.style.whiteSpace = WhiteSpace.Normal;
            _battlePanel.Add(_detailLabel);

            // —— 战斗日志（滚动区）——
            _logScroll = new ScrollView();
            _logScroll.style.height = 150f;
            _logScroll.style.backgroundColor = SectionBg;
            _logScroll.style.borderTopLeftRadius = 6f;
            _logScroll.style.borderTopRightRadius = 6f;
            _logScroll.style.borderBottomLeftRadius = 6f;
            _logScroll.style.borderBottomRightRadius = 6f;
            _logScroll.style.paddingLeft = 12f;
            _logScroll.style.paddingRight = 12f;
            _logScroll.style.paddingTop = 8f;
            _logScroll.style.paddingBottom = 8f;
            _logContent = _logScroll;
            _battlePanel.Add(_logScroll);

            // —— 结局遮罩 ——
            _endPanel = new VisualElement();
            _endPanel.style.position = Position.Absolute;
            _endPanel.style.left = 0f; _endPanel.style.right = 0f;
            _endPanel.style.top = 0f; _endPanel.style.bottom = 0f;
            _endPanel.style.justifyContent = Justify.Center;
            _endPanel.style.alignItems = Align.Center;
            _endPanel.style.backgroundColor = Scrim;
            _endPanel.style.display = DisplayStyle.None;
            _endLabel = new Label();
            _endLabel.style.fontSize = 32f;
            _endLabel.style.color = Ink;
            _endLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _endLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _endLabel.style.whiteSpace = WhiteSpace.Normal;
            _endPanel.Add(_endLabel);
            _battlePanel.Add(_endPanel);

            _overlay.Add(_battlePanel);
            root.Add(_overlay);

            // —— 暖光全屏闪（不吞点击）——
            _flash = new VisualElement();
            _flash.style.position = Position.Absolute;
            _flash.style.left = 0f; _flash.style.right = 0f;
            _flash.style.top = 0f; _flash.style.bottom = 0f;
            _flash.style.backgroundColor = new Color(0.98f, 0.80f, 0.48f, 1f);
            _flash.style.opacity = 0f;
            _flash.pickingMode = PickingMode.Ignore;
            root.Add(_flash);

            _built = true;
        }

        private static void StyleMeterRow(VisualElement row)
        {
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginTop = 6f;
        }

        // ============ 公开：开始一场对决 ============

        /// <summary>开始一场共鸣对决并展示界面。dimensions 为玩家当前心灵维度。</summary>
        public void BeginBattle(KnotType knot, MindDimensions dimensions, ResonanceConfig? config = null)
        {
            if (!_built) Build();
            if (!_built)
            {
                Debug.LogWarning("[ResonanceUI] 面板未就绪（rootVisualElement 为空），无法开始对决。");
                return;
            }
            _dims = dimensions;
            _mgr.Start(knot, dimensions, config);

            _knotLabel.text = "心结 · " + ResonanceWords.Knot(knot);
            _logContent.Clear();
            _endPanel.style.display = DisplayStyle.None;
            AddLog("你踏入它的梦境。");

            // 开局就把机制摊开：非暴力对决的乐趣在于"看懂它，再选对方式"，
            // 而不是让玩家在一排按钮里试错。
            string hint = ResonanceWords.KnotHint(knot);
            if (!string.IsNullOrEmpty(hint)) AddLog("【它的规律】" + hint);

            _stallTurns = 0;

            BuildActionButtons();
            RefreshStats();
            _endShown = false;

            _active = true;
            _lockedByMe = !InputLock.IsLocked;
            if (_lockedByMe) InputLock.Lock(InputLockSource.Cutscene);

            // 听觉前台让给心结反应：音乐退后，音效上前（快照 Battle）。
            AudioManager.Mood(AudioMood.Battle);

            _overlay.style.display = DisplayStyle.Flex;
        }

        // ============ 行动 ============

        private void BuildActionButtons()
        {
            _actionRow.Clear();
            _actionButtons.Clear();
            _selectedAction = -1;   // 让下面的开局定位不算"移动"，不响导航音

            for (int i = 0; i < _actions.Count; i++)
            {
                var a = _actions[i];
                int cost = ResonanceManager.FocusCost(a.action);
                var btn = new Button(() => TryAction(a.action))
                {
                    text = a.name + "\n专注 " + cost,
                };
                btn.style.color = Ink;
                btn.style.fontSize = 15f;
                btn.style.unityFontStyleAndWeight = FontStyle.Bold;
                btn.style.width = 116f;
                btn.style.height = 56f;
                btn.style.marginLeft = 6f;
                btn.style.marginRight = 6f;
                btn.style.marginBottom = 6f;
                btn.style.backgroundColor = CardBg;
                btn.style.borderTopLeftRadius = 6f;
                btn.style.borderTopRightRadius = 6f;
                btn.style.borderBottomLeftRadius = 6f;
                btn.style.borderBottomRightRadius = 6f;
                btn.style.whiteSpace = WhiteSpace.Normal;
                btn.style.unityTextAlign = TextAnchor.MiddleCenter;

                // 悬停：信息条更新 + 选择态同步（鼠标与手柄导航共用一个焦点）
                btn.RegisterCallback<MouseEnterEvent>(_ =>
                {
                    SetActionSelection(i);
                });
                btn.RegisterCallback<MouseLeaveEvent>(_ => RefreshActionHighlight());

                _actionButtons.Add(btn);
                _actionRow.Add(btn);
            }

            SetActionSelection(0);
        }

        // ============ 行动选择（手柄 / 键盘导航） ============

        /// <summary>移动行动选择（循环），并同步信息条与高亮。</summary>
        private void SetActionSelection(int index)
        {
            if (_actionButtons.Count == 0) return;

            int next = index;
            if (next < 0) next = _actionButtons.Count - 1;
            if (next >= _actionButtons.Count) next = 0;

            bool moved = next != _selectedAction;
            _selectedAction = next;

            RefreshActionHighlight();
            _detailLabel.text = DetailText(_actions[_selectedAction]);

            // 只有"移动"才响导航音；开局定位 / 鼠标同步不响，避免噪音
            if (moved) AudioManager.Sfx("ui.move", 0.6f);
        }

        private void RefreshActionHighlight()
        {
            for (int i = 0; i < _actionButtons.Count; i++)
            {
                _actionButtons[i].style.backgroundColor = i == _selectedAction
                    ? new Color(0.27f, 0.25f, 0.33f, 0.95f)
                    : CardBg;
            }
        }

        private string DetailText((PlayerAction action, string name, string dim, string hint) a)
        {
            string dimPart = a.dim == "—"
                ? "维度：无"
                : $"维度：{a.dim}（你：{(DimMet(a.dim) ? "达标" : "不足")}）";
            return $"{a.name} · 专注消耗 {ResonanceManager.FocusCost(a.action)} · {dimPart}\n{a.hint}";
        }

        private bool DimMet(string dim) => dim switch
        {
            "温柔" => _dims.Tenderness >= ResonanceTuning.DimensionMatchThreshold,
            "勇气" => _dims.Courage >= ResonanceTuning.DimensionMatchThreshold,
            "知识" => _dims.Knowledge >= ResonanceTuning.DimensionMatchThreshold,
            "守护" => _dims.Protection >= ResonanceTuning.DimensionMatchThreshold,
            "童心" => _dims.Childlike >= ResonanceTuning.DimensionMatchThreshold,
            _ => true,
        };

        private void TryAction(PlayerAction action)
        {
            if (!_active) return;

            int cost = ResonanceManager.FocusCost(action);
            if (_mgr.Context.Focus < cost)
            {
                ToastUI.Show("专注不足，无法行动", 1.2f);
                PlayBadShake();
                return;
            }

            var result = _mgr.ResolveTurn(action);
            if (!result.Valid) return;

            HandleTurn(result);
        }

        // ============ 回合反馈 ============

        private void HandleTurn(TurnResult result)
        {
            if (!string.IsNullOrEmpty(result.Log))
                AddLog(result.Log);

            RefreshStats();

            // 反馈启发式（UI 层，不影响核心逻辑中立性）：
            //  · 喂食谣言 / 激怒（分裂或情绪上升）一律判「错误」→ 抖动；
            //  · 否则，凡削墙或使副本消散（沉默消散）判「正确」→ 暖光。
            bool bad = result.Split || result.SurgeDelta > 0;
            bool good = !bad && (result.WallDelta < 0 || result.CopiesDelta < 0);

            if (bad) PlayBadShake();
            else if (good) PlayGoodFlash();

            // 僵持提示：连续几回合心墙都没降，说明玩家在做无效功。
            // 执念不会杀死你、也不会让你赢——它只会僵在那里。
            // 不给出口，玩家会以为程序卡死。
            if (!ResonanceKnots.ReplicatesOnResponse(_mgr.Context.Knot))
            {
                if (result.WallDelta >= 0) _stallTurns++;
                else _stallTurns = 0;

                if (_stallTurns > 0 && _stallTurns % 3 == 0)
                    AddLog("【提示】" + ResonanceWords.StallHint(_mgr.Context.Knot));
            }

            if (result.StatusAfter == BattleStatus.Resonated) EndBattle(true);
            else if (result.StatusAfter == BattleStatus.Collapsed) EndBattle(false);
        }

        private void RefreshStats()
        {
            var ctx = _mgr.Context;

            // 心墙大号词 + 颜色（用明度 / 冷暖区分，不只用红绿）
            var ws = ctx.WallWord();
            _wallLabel.text = ResonanceWords.Wall(ws);
            _wallLabel.style.color = WallColor(ws);

            // 我方专注（烛火 Meter）
            _focusText.text = $"{ctx.Focus} / {ctx.FocusMax}";
            RenderMeter(_focusMeter, ctx.Focus, ctx.FocusMax, LitFlame, DimFlame);

            // 敌方情绪（黑雾 Meter）—— 无上限，按烈度映射成最多 8 段
            _surgeText.text = ResonanceWords.Surge(ctx.Surge);
            int surgeSegs = Mathf.Clamp(ctx.Surge, 0, 8);
            RenderMeter(_surgeMeter, surgeSegs, 8, Wisp, DimFlame);

            // 行动按钮的「买不起」灰显（仍可见、仍可点击以触发抖动反馈）
            foreach (var (a, _, _, _) in _actions)
            {
                int i = _actions.FindIndex(x => x.action == a);
                if (i < 0 || i >= _actionButtons.Count) continue;
                bool afford = ctx.Focus >= ResonanceManager.FocusCost(a);
                _actionButtons[i].style.opacity = afford ? 1f : 0.45f;
            }
        }

        private static Color WallColor(WallState s) => s switch
        {
            WallState.Thick => new Color(0.55f, 0.66f, 0.80f, 1f),   // 冷调：厚
            WallState.Cracked => new Color(0.82f, 0.74f, 0.55f, 1f),  // 暖灰：裂了
            WallState.Loose => new Color(0.93f, 0.72f, 0.42f, 1f),    // 琥珀：松动
            WallState.Open => new Color(0.97f, 0.86f, 0.62f, 1f),     // 亮金：敞开
            _ => new Color(0.55f, 0.66f, 0.80f, 1f),
        };

        private static void RenderMeter(VisualElement row, int lit, int total, Color litColor, Color dimColor)
        {
            row.Clear();
            for (int i = 0; i < total; i++)
            {
                var seg = new VisualElement();
                seg.style.width = 14f;
                seg.style.height = 18f;
                seg.style.marginRight = 3f;
                seg.style.borderTopLeftRadius = 3f;
                seg.style.borderTopRightRadius = 3f;
                seg.style.borderBottomLeftRadius = 3f;
                seg.style.borderBottomRightRadius = 3f;
                seg.style.backgroundColor = i < lit ? litColor : dimColor;
                row.Add(seg);
            }
        }

        private void AddLog(string line)
        {
            var l = new Label(line);
            l.style.fontSize = 15f;
            l.style.color = Ink;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginBottom = 4f;
            _logContent.Add(l);
            _logScroll.ScrollTo(l);
        }

        // ============ 视觉反馈 ============

        private void PlayGoodFlash() => StartCoroutine(GoodFlash());

        private IEnumerator GoodFlash()
        {
            _flash.style.opacity = 0f;
            float up = 0f;
            while (up < 0.18f)
            {
                up += Time.unscaledDeltaTime;
                _flash.style.opacity = Mathf.Lerp(0f, 0.5f, Mathf.Clamp01(up / 0.18f));
                yield return null;
            }
            float down = 0f;
            while (down < 0.34f)
            {
                down += Time.unscaledDeltaTime;
                _flash.style.opacity = Mathf.Lerp(0.5f, 0f, Mathf.Clamp01(down / 0.34f));
                yield return null;
            }
            _flash.style.opacity = 0f;
        }

        private void PlayBadShake() => StartCoroutine(BadShake());

        private IEnumerator BadShake()
        {
            float dur = 0.32f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - t / dur;
                float x = Mathf.Sin(t * 62f) * 9f * k;
                _battlePanel.style.translate = new Translate(x, 0f, 0f);
                yield return null;
            }
            _battlePanel.style.translate = new Translate(0f, 0f, 0f);
        }

        // ============ 结局（无惩罚性失败）============

        private void EndBattle(bool resonated)
        {
            if (!_active) return;
            _active = false;

            if (_lockedByMe)
            {
                InputLock.Unlock(InputLockSource.Cutscene);
                _lockedByMe = false;
            }

            // 退出战斗快照。回到「当前世界层该有的听觉」而不是写死映界 ——
            // 万一将来在现实层也能触发对决，这里不会把玩家留在错误的听感里。
            var wd = WorldStateDirector.Instance;
            AudioManager.Mood(wd != null && wd.CurrentLayer == WorldLayer.Reflectia
                ? AudioMood.Reflectia
                : AudioMood.Surface);

            _endLabel.text = resonated
                ? "共鸣达成。\n你听见了它真正想说的那句话。"
                : "梦境崩塌。\n你醒了过来 —— 明天还能再来。";

            // 复用按钮行：先移除旧行，避免「再来一次」后堆叠出两份按钮
            if (_endButtonRow != null) _endButtonRow.RemoveFromHierarchy();

            Action retryRun = () =>
            {
                _endPanel.style.display = DisplayStyle.None;
                BeginBattle(_mgr.Context.Knot, _dims);
            };
            Action quitRun = () =>
            {
                _overlay.style.display = DisplayStyle.None;
                _endShown = false;   // 界面彻底收起，Update 恢复短路
            };

            var retry = MakeButton(resonated ? "再来一次" : "再试一次", Warm, retryRun);
            retry.style.height = 40f;
            retry.style.marginTop = 18f;

            var quit = MakeButton("结束", InkMuted, quitRun);
            quit.style.height = 40f;
            quit.style.marginLeft = 12f;
            quit.style.marginTop = 18f;

            // 手柄导航：结局面板两个按钮可被 A 确认（引用与行为都存下来，A 走同一份逻辑）
            _endRetryBtn = retry;
            _endQuitBtn = quit;
            _endRetryRun = retryRun;
            _endQuitRun = quitRun;
            _endFocus = 0;

            _endButtonRow = new VisualElement();
            _endButtonRow.style.flexDirection = FlexDirection.Row;
            _endButtonRow.style.justifyContent = Justify.Center;
            _endButtonRow.style.marginTop = 16f;
            _endButtonRow.Add(retry);
            _endButtonRow.Add(quit);

            _endLabel.Add(_endButtonRow);
            _endPanel.style.display = DisplayStyle.Flex;
            _endShown = true;
            RefreshEndFocus();

            OnResolved?.Invoke(resonated);
        }

        /// <summary>结局面板焦点高亮：左右移动在「再来一次 / 结束」之间切换。</summary>
        private void RefreshEndFocus()
        {
            if (_endRetryBtn != null)
                _endRetryBtn.style.backgroundColor = _endFocus == 0
                    ? new Color(0.30f, 0.26f, 0.22f, 0.98f)
                    : new Color(0.20f, 0.18f, 0.26f, 0.9f);
            if (_endQuitBtn != null)
                _endQuitBtn.style.backgroundColor = _endFocus == 1
                    ? new Color(0.28f, 0.30f, 0.34f, 0.98f)
                    : new Color(0.20f, 0.18f, 0.26f, 0.9f);
        }

        /// <summary>A 确认结局面板当前焦点按钮（与鼠标点击共用同一份委托）。</summary>
        private void ConfirmEndButton()
        {
            AudioManager.Sfx("ui.confirm", 0.7f);
            if (_endFocus == 0) _endRetryRun?.Invoke();
            else _endQuitRun?.Invoke();
        }

        // ============ 小工具 ============

        private static Button MakeButton(string text, Color color, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.color = color;
            btn.style.fontSize = 16f;
            btn.style.paddingLeft = 14f;
            btn.style.paddingRight = 14f;
            btn.style.backgroundColor = new Color(0.20f, 0.18f, 0.26f, 0.9f);
            btn.style.borderTopLeftRadius = 4f;
            btn.style.borderTopRightRadius = 4f;
            btn.style.borderBottomLeftRadius = 4f;
            btn.style.borderBottomRightRadius = 4f;
            return btn;
        }
    }
}
