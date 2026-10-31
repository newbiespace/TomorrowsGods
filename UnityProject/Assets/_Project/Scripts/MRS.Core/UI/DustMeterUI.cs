using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 心尘条（屏幕顶部居中，常驻 HUD）。
    ///
    /// 【为什么要有这个，而不是直接用 DialogueUI 里那条】
    /// DialogueUI 里的心尘条挂在<b>对话面板内部</b> —— 只有对话打开时才可见。
    /// 而心尘是在"探索"时累积的：玩家走在映界里，恰恰是最需要看见它的时候，
    /// 那条 UI 却是关着的。所以它到现在为止一直是个空壳。
    /// 心尘条必须是 HUD 的一部分，独立于对话存在。
    /// （DialogueUI 里那条保留并同步 —— 对话中也能看到映界状态，是合理的。）
    ///
    /// 【画面红线】UI 规范 §0/§10：低饱和暖色、半透明底、无纯黑纯白高对比。
    /// 预警用**变色**而不是闪烁 —— 闪烁既是高对比刺激，也会让玩家误以为是报错。
    /// </summary>
    public class DustMeterUI : MonoBehaviour
    {
        [Header("依赖")]
        [Tooltip("UIDocument 未指定 PanelSettings 时的兜底资产。")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("版式")]
        [SerializeField, Min(0f)] private float marginTop = 20f;
        [SerializeField, Min(80f)] private float barWidth = 230f;
        [SerializeField, Min(3f)] private float barHeight = 7f;
        [SerializeField, Range(10f, 20f)] private float fontSize = 13f;

        // 低饱和暖色系（与 UI 规范 §10 视觉基准一致）
        private static readonly Color ColBg = new Color(0.07f, 0.07f, 0.09f, 0.62f);
        private static readonly Color ColBorder = new Color(0.93f, 0.86f, 0.66f, 0.32f);
        private static readonly Color ColTrack = new Color(0.16f, 0.16f, 0.19f, 0.75f);
        private static readonly Color ColFill = new Color(0.72f, 0.79f, 0.87f, 0.85f);
        private static readonly Color ColWarn = new Color(0.95f, 0.63f, 0.23f, 0.9f);
        private static readonly Color ColText = new Color(0.93f, 0.90f, 0.82f, 0.92f);

        private VisualElement _panel;
        private VisualElement _track;
        private VisualElement _fill;
        private Label _label;
        private bool _built;

        private int _value;
        private int _max = 1;

        // ============================================================
        //  生命周期
        // ============================================================

        private void Awake()
        {
            var doc = GetComponent<UIDocument>();
            if (doc == null) doc = gameObject.AddComponent<UIDocument>();

            if (doc.panelSettings == null && fallbackPanelSettings != null)
                doc.panelSettings = fallbackPanelSettings;

            EnsureBuilt();
        }

        private void OnEnable()
        {
            DustSystem.OnDustChanged += OnDustChanged;
            WorldStateDirector.OnLayerChanged += OnLayerChanged;

            EnsureBuilt();

            // 订阅是"变化才通知"，但本组件可能比 DustSystem 晚起来（场景装配顺序），
            // 所以上来先主动取一次当前值，避免开局显示 0 直到第一次变化。
            var dust = DustSystem.Instance;
            if (dust != null) OnDustChanged(dust.Value, dust.Max);

            RefreshVisibility();
        }

        private void Start()
        {
            // 兜一次：Awake/OnEnable 时 rootVisualElement 可能尚未就绪。
            EnsureBuilt();
            RefreshVisibility();
        }

        private void OnDisable()
        {
            DustSystem.OnDustChanged -= OnDustChanged;
            WorldStateDirector.OnLayerChanged -= OnLayerChanged;
        }

        // ============================================================
        //  构建
        // ============================================================

        private void EnsureBuilt()
        {
            if (_built) return;

            var doc = GetComponent<UIDocument>();
            if (doc == null) return;

            var root = doc.rootVisualElement;
            if (root == null) return;

            _panel = new VisualElement();
            _panel.name = "DustMeter";
            _panel.pickingMode = PickingMode.Ignore; // 不吃鼠标，手账/存档菜单照常可点
            _panel.style.position = Position.Absolute;
            _panel.style.top = marginTop;
            _panel.style.left = 0f;
            _panel.style.right = 0f;
            _panel.style.alignItems = Align.Center;   // left/right 归零 + 居中 = 水平居中
            _panel.style.flexDirection = FlexDirection.Column;

            _label = new Label("心尘");
            _label.style.fontSize = fontSize;
            _label.style.color = ColText;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.marginBottom = 5f;
            _panel.Add(_label);

            _track = new VisualElement();
            _track.style.width = barWidth;
            _track.style.height = barHeight;
            _track.style.backgroundColor = ColTrack;
            _track.style.borderTopLeftRadius = barHeight * 0.5f;
            _track.style.borderTopRightRadius = barHeight * 0.5f;
            _track.style.borderBottomLeftRadius = barHeight * 0.5f;
            _track.style.borderBottomRightRadius = barHeight * 0.5f;
            _track.style.overflow = Overflow.Hidden;
            _track.style.borderLeftWidth = 1f;
            _track.style.borderRightWidth = 1f;
            _track.style.borderTopWidth = 1f;
            _track.style.borderBottomWidth = 1f;
            _track.style.borderLeftColor = ColBorder;
            _track.style.borderRightColor = ColBorder;
            _track.style.borderTopColor = ColBorder;
            _track.style.borderBottomColor = ColBorder;
            _track.AddToClassList("dust-track");

            _fill = new VisualElement();
            _fill.style.height = Length.Percent(100f);
            _fill.style.width = Length.Percent(0f);
            _fill.style.backgroundColor = ColFill;
            _track.Add(_fill);

            _panel.Add(_track);
            root.Add(_panel);

            _built = true;
            Apply();
        }

        // ============================================================
        //  数据与显示
        // ============================================================

        private void OnDustChanged(int value, int max)
        {
            _value = value;
            _max = Mathf.Max(1, max);
            Apply();
        }

        private void OnLayerChanged(WorldLayer layer) => RefreshVisibility();

        private void RefreshVisibility()
        {
            if (_panel == null) return;

            // 只在映界显示。现实层没有心尘这回事 ——
            // 显示一条永远为 0 的条，只会让玩家去猜它是什么。
            bool inReflectia = WorldStateDirector.Instance != null
                               && WorldStateDirector.Instance.CurrentLayer == WorldLayer.Reflectia;

            // 没有 DustSystem 的场景（碎片世界刻意不挂，心尘在那里暂停累积）
            // 就不该出现这条 —— 一条不动的进度条比没有更让人困惑。
            bool hasSource = DustSystem.Instance != null;

            _panel.style.display = (inReflectia && hasSource) ? DisplayStyle.Flex : DisplayStyle.None;
            if (inReflectia && hasSource) Apply();
        }

        private void Apply()
        {
            if (!_built || _fill == null) return;

            float pct = Mathf.Clamp01((float)_value / _max);
            _fill.style.width = Length.Percent(pct * 100f);

            // 预警：变色，不闪烁。
            var dust = DustSystem.Instance;
            bool warn = dust != null ? dust.IsWarning : pct >= 0.75f;

            _fill.style.backgroundColor = warn ? ColWarn : ColFill;
            if (_label != null)
                _label.style.color = warn ? ColWarn : ColText;
        }
    }
}
