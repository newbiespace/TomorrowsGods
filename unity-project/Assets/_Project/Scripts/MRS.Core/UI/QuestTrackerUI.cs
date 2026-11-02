using UnityEngine;
using UnityEngine.UIElements;

namespace MRS.Core.UI
{
    /// <summary>
    /// 任务追踪器（屏幕左上角，极简）。【P5 体验打磨】
    ///
    /// 【为什么只有一行字】
    /// Demo 只有 15-20 分钟，玩家不该看任务列表，只需要知道"我现在要干嘛"。
    /// 一行目标 + 一个可见的落点，比一叠清单更能把人往前推。
    /// 真正需要清单的规模（多线并行、可放弃支线）时再扩展，那是另一套 UI。
    ///
    /// 【为什么目标文字存在静态字段里】
    /// 本类每个场景各一个实例（不常驻）。而章节目标必须跨场景连续：
    /// 进入碎片世界后依然要显示"面对执念"。静态字段与 ChapterDirector 的
    /// 进度字段是同一套思路 —— 跨场景保留，只在 SubsystemRegistration 复位。
    /// 好处是新场景的实例一起来就自动显示当前目标，不需要谁再去"通知"它。
    ///
    /// 【画面红线】UI 规范 §0/§10：低饱和暖色、半透明底、无纯黑纯白对比。
    /// </summary>
    public class QuestTrackerUI : MonoBehaviour
    {
        /// <summary>当前生效的追踪器实例。</summary>
        public static QuestTrackerUI Instance { get; private set; }

        private static string s_objective = string.Empty;

        [Header("依赖")]
        [Tooltip("UIDocument 未指定 PanelSettings 时的兜底资产。")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("版式")]
        [SerializeField, Min(0f)] private float marginLeft = 26f;
        [SerializeField, Min(0f)] private float marginTop = 22f;
        [SerializeField, Range(12f, 40f)] private float fontSize = 20f;

        private VisualElement _panel;
        private Label _label;
        private bool _built;

        /// <summary>设置当前目标。传空字符串或 null 即隐藏追踪条。</summary>
        public static void SetObjective(string text)
        {
            s_objective = text ?? string.Empty;
            if (Instance != null) Instance.Apply();
        }

        /// <summary>清除目标（章节结束、纯自由探索时用）。</summary>
        public static void Clear() => SetObjective(string.Empty);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            s_objective = string.Empty;
        }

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
            Instance = this;
            EnsureBuilt();
            Apply();
        }

        private void Start()
        {
            // 兜一次：Awake/OnEnable 时 rootVisualElement 可能尚未就绪（面板尚未创建），
            // 此时建树会静默失败 —— 表现是"代码全绿，屏幕上一个字没有"。
            EnsureBuilt();
            Apply();
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureBuilt()
        {
            if (_built) return;

            var doc = GetComponent<UIDocument>();
            if (doc == null) return;

            var root = doc.rootVisualElement;
            if (root == null) return;

            _panel = new VisualElement();
            _panel.style.position = Position.Absolute;
            _panel.style.left = marginLeft;
            _panel.style.top = marginTop;
            _panel.style.paddingLeft = 14f;
            _panel.style.paddingRight = 16f;
            _panel.style.paddingTop = 8f;
            _panel.style.paddingBottom = 9f;
            _panel.style.borderTopLeftRadius = 10f;
            _panel.style.borderTopRightRadius = 10f;
            _panel.style.borderBottomLeftRadius = 10f;
            _panel.style.borderBottomRightRadius = 10f;
            // 半透明暖黑底：既要压得住背后的画面，又不能是纯黑（UI 规范禁高对比）
            _panel.style.backgroundColor = new Color(0.07f, 0.07f, 0.09f, 0.62f);
            _panel.style.borderLeftWidth = 1f;
            _panel.style.borderRightWidth = 1f;
            _panel.style.borderTopWidth = 1f;
            _panel.style.borderBottomWidth = 1f;
            _panel.style.borderLeftColor = new Color(0.80f, 0.72f, 0.50f, 0.55f);
            _panel.style.borderRightColor = new Color(0.80f, 0.72f, 0.50f, 0.55f);
            _panel.style.borderTopColor = new Color(0.80f, 0.72f, 0.50f, 0.55f);
            _panel.style.borderBottomColor = new Color(0.80f, 0.72f, 0.50f, 0.55f);
            // 追踪条不该吃掉鼠标：手账、存档菜单都要能点
            _panel.pickingMode = PickingMode.Ignore;

            _label = new Label(string.Empty);
            _label.style.fontSize = fontSize;
            _label.style.color = new Color(0.95f, 0.92f, 0.84f, 1f);
            _label.style.whiteSpace = WhiteSpace.Normal;
            _label.pickingMode = PickingMode.Ignore;
            _panel.Add(_label);

            root.Add(_panel);
            _built = true;
        }

        private void Apply()
        {
            if (_panel == null || _label == null) return;

            bool has = !string.IsNullOrEmpty(s_objective);
            _panel.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
            if (has) _label.text = s_objective;
        }
    }
}
