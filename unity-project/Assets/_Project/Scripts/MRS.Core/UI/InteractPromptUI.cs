using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Controls;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 按键提示气泡：靠近可交互物时，在其头顶显示「按 E 交谈」。【P5 体验打磨】
    ///
    /// 【为什么必须有它】
    /// 灰盒阶段用程序生成的一个菱形标记表示"这里能按 E"。
    /// 那对开发者够用，对第一次拿到 Demo 的朋友不够 —— 菱形不是通用语言，
    /// 很多人会站在 NPC 旁边等半天，然后用鼠标点屏幕。
    /// 一行「按 E 交谈」把"能交互"和"怎么交互"一次说清，成本只有一个 Label。
    ///
    /// 【为什么是屏幕空间 UI 而不是世界空间文字】
    /// 工程没有 TextMeshPro，世界空间文字要额外接 Canvas、字体与排序；
    /// 而屏幕空间只要把世界坐标经 Camera.WorldToScreenPoint 换算一次。
    /// 代价是气泡不随镜头缩放（碎片世界 orthographicSize 3.2 下会显得偏大），
    /// 这里用固定的字号，反而保证了任何缩放下都读得清。
    ///
    /// 【焦点从哪来】
    /// 只读 <see cref="Interactable.Focus"/> —— 全局唯一焦点是既有机制，
    /// 气泡不做第二套距离判定，否则"两个物体中间"会出现两个气泡。
    /// </summary>
    public class InteractPromptUI : MonoBehaviour
    {
        [Header("依赖")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("版式")]
        [SerializeField, Range(12f, 32f)] private float fontSize = 18f;

        [Tooltip("气泡底部与锚点之间的像素间距。")]
        [SerializeField, Min(0f)] private float pixelLift = 10f;

        private VisualElement _root;
        private VisualElement _panel;
        private Label _label;
        private bool _built;
        private bool _visible;

        private void Awake()
        {
            var doc = GetComponent<UIDocument>();
            if (doc == null) doc = gameObject.AddComponent<UIDocument>();

            if (doc.panelSettings == null && fallbackPanelSettings != null)
                doc.panelSettings = fallbackPanelSettings;

            EnsureBuilt();
        }

        private void Start() => EnsureBuilt();

        private void LateUpdate()
        {
            EnsureBuilt();
            if (_panel == null) return;

            var focus = Interactable.Focus;
            var cam = Camera.main;

            // 对话 / 过渡 / 过场期间不提示：那时按 E 本来就不该有反应，
            // 显示提示等于骗玩家。
            bool show = focus != null && cam != null
                        && !InputLock.IsLocked
                        && !string.IsNullOrEmpty(focus.HintText);

            if (!show)
            {
                Hide();
                return;
            }

            var screen = cam.WorldToScreenPoint(focus.HintWorldPosition);
            if (screen.z <= 0f)
            {
                Hide();
                return;
            }

            if (!Place(screen, focus)) Hide();
        }

        private bool Place(Vector3 screen, Interactable focus)
        {
            if (_root == null) return false;

            float rootW = _root.layout.width;
            float rootH = _root.layout.height;
            if (rootW <= 1f || rootH <= 1f) return false;

            // 世界 → 屏幕 → 面板坐标。面板尺寸未必等于像素尺寸（PanelSettings 有缩放），
            // 所以按比例换算，不要直接用像素值。
            float sx = rootW / Screen.width;
            float sy = rootH / Screen.height;
            float x = screen.x * sx;
            float y = (Screen.height - screen.y) * sy;

            float w = _panel.layout.width;
            float h = _panel.layout.height;

            // 首帧还没布局时 w/h 为 0，此时按左上角对齐；下一帧自然纠正，肉眼看不出。
            _panel.style.left = Mathf.Clamp(x - w * 0.5f, 8f, Mathf.Max(8f, rootW - w - 8f));
            _panel.style.top = Mathf.Clamp(y - h - pixelLift, 8f, Mathf.Max(8f, rootH - h - 8f));

            if (!_visible)
            {
                _panel.style.display = DisplayStyle.Flex;
                _visible = true;
            }

            // 按键名按当前输入方案替换（键鼠「按 E」/ 手柄「按 A」）。
            // 每帧赋值：方案切换的下一帧气泡就跟着变，不需要事件订阅。
            _label.text = GameInput.LocalizeKeyHint(focus.HintText);
            return true;
        }

        private void Hide()
        {
            if (!_visible) return;
            _panel.style.display = DisplayStyle.None;
            _visible = false;
        }

        private void EnsureBuilt()
        {
            if (_built) return;

            var doc = GetComponent<UIDocument>();
            if (doc == null) return;

            var root = doc.rootVisualElement;
            if (root == null) return;

            _root = root;

            _panel = new VisualElement();
            _panel.style.position = Position.Absolute;
            _panel.style.paddingLeft = 12f;
            _panel.style.paddingRight = 12f;
            _panel.style.paddingTop = 5f;
            _panel.style.paddingBottom = 6f;
            _panel.style.borderTopLeftRadius = 8f;
            _panel.style.borderTopRightRadius = 8f;
            _panel.style.borderBottomLeftRadius = 8f;
            _panel.style.borderBottomRightRadius = 8f;
            _panel.style.backgroundColor = new Color(0.08f, 0.08f, 0.10f, 0.72f);
            _panel.style.borderLeftWidth = 1f;
            _panel.style.borderRightWidth = 1f;
            _panel.style.borderTopWidth = 1f;
            _panel.style.borderBottomWidth = 1f;
            _panel.style.borderLeftColor = new Color(0.88f, 0.80f, 0.56f, 0.65f);
            _panel.style.borderRightColor = new Color(0.88f, 0.80f, 0.56f, 0.65f);
            _panel.style.borderTopColor = new Color(0.88f, 0.80f, 0.56f, 0.65f);
            _panel.style.borderBottomColor = new Color(0.88f, 0.80f, 0.56f, 0.65f);
            _panel.style.display = DisplayStyle.None;
            _panel.pickingMode = PickingMode.Ignore;

            _label = new Label(string.Empty);
            _label.style.fontSize = fontSize;
            _label.style.color = new Color(0.96f, 0.93f, 0.86f, 1f);
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.whiteSpace = WhiteSpace.NoWrap;
            _label.pickingMode = PickingMode.Ignore;
            _panel.Add(_label);

            root.Add(_panel);
            _built = true;
        }
    }
}
