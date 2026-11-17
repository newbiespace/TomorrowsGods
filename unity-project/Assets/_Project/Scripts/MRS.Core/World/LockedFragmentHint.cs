using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Controls;
using MRS.Core.World;

namespace MRS.Core.World
{
    /// <summary>
    /// 碎片入口「锁定态」浮动提示（方案 B）。
    ///
    /// 【为什么是独立组件，而不是扩 Interactable 加 proximity-hint】
    /// 锁定靠把 FragmentEntryInteractable.enabled 置 false（Chapter1Director 控制）。
    /// MonoBehaviour.enabled=false 时整个 Update 不跑 —— 若把 proximity 逻辑塞进基类，
    /// 要么得把「锁」从 disable 改成「内部 flag」（重写既有锁机制、易错），
    /// 要么 proximity 在锁定态根本不执行。前者会污染所有子类（NPC/Prop/Gate/出口）的焦点仲裁；
    /// 后者则让提示永远不出现。独立组件永远 enabled，只观察兄弟组件的 enabled + 玩家距离，
    /// 对核心交互机制零侵入，改动面最小。
    ///
    /// 【显示条件】目标 FragmentEntryInteractable.enabled == false（锁定）
    ///            且 玩家进入 radius（默认 2.2，与入口交互半径一致）
    ///            且 摄像机存在 且 输入未锁（与 InteractPromptUI 一致，避免对话/过场时飘字）。
    /// 解锁（enabled=true）后由 InteractPromptUI 接管正常 Focus 提示（「按 E 进入碎片世界」），
    /// 本组件条件不满足立即隐藏，二者不会同时出现、不会重复。
    ///
    /// 【按 E 无反应是天然的】本组件不订阅按键、永远不成为 Focus。
    /// 锁定态下 FragmentEntry 已 disabled、不在焦点仲裁里，玩家按 E 自然不会进入碎片世界；
    /// 若当时 Gate 是焦点，按 E 只会切层（Gate 自身行为），与碎片入口无关。
    ///
    /// 【提示文案】「这里有什么东西在发光……」——锁定态玩家不该知道那是储蓄罐，
    /// 模糊但能引起好奇，比「现在还不能进入」更有探索感。
    /// </summary>
    public class LockedFragmentHint : MonoBehaviour
    {
        [Header("目标")]
        [Tooltip("留空则在同 GameObject 上找 FragmentEntryInteractable。")]
        [SerializeField] private FragmentEntryInteractable target;

        [Header("提示")]
        [SerializeField] private float radius = 2.2f;
        [SerializeField, Range(12f, 32f)] private float fontSize = 18f;
        [SerializeField, Min(0f)] private float pixelLift = 10f;
        [SerializeField] private string hintText = "这里有什么东西在发光……";
        [Tooltip("悬挂高度（世界单位）。与碎片入口顶部留空隙；默认对齐 InteractPromptUI 在入口启用时的气泡位置，使锁定→解锁的提示平滑交接。")]
        [SerializeField] private float hintHeight = 1.85f;

        [Header("面板")]
        [Tooltip("留空则从场景里已有 UIDocument 借用 PanelSettings。")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _panel;
        private Label _label;
        private bool _built;
        private bool _visible;

        /// <summary>供 Play 验收读取：提示当前是否在显示。</summary>
        public bool IsHintVisible => _visible;

        private void Awake()
        {
            if (target == null) target = GetComponent<FragmentEntryInteractable>();

            var doc = GetComponent<UIDocument>();
            if (doc == null) doc = gameObject.AddComponent<UIDocument>();

            // 借用场景里已有 UIDocument 的 PanelSettings：新建一份没有主题样式表的，
            // 结果是「能跑、一个字都不显示」——那类失败最难查（DialogueUI/ToastUI 同款兜底）。
            if (doc.panelSettings == null)
            {
                doc.panelSettings = fallbackPanelSettings;
                if (doc.panelSettings == null)
                {
                    var any = FindFirstObjectByType<UIDocument>();
                    if (any != null && !ReferenceEquals(any, doc))
                        doc.panelSettings = any.panelSettings;
                }
            }

            _doc = doc;
            EnsureBuilt();
        }

        private void LateUpdate()
        {
            EnsureBuilt();
            if (_panel == null || target == null) { Hide(); return; }

            bool locked = !target.enabled;
            bool show = locked
                        && !InputLock.IsLocked
                        && Camera.main != null
                        && PlayerInRange();

            if (!show) { Hide(); return; }

            var anchor = transform.position + new Vector3(0f, hintHeight, 0f);
            var screen = Camera.main.WorldToScreenPoint(anchor);
            if (screen.z <= 0f) { Hide(); return; }

            Place(screen);
        }

        private bool PlayerInRange()
        {
            var player = PlayerController.Instance;
            if (player == null) return false;
            return Vector2.Distance(transform.position, player.transform.position) <= radius;
        }

        private bool Place(Vector3 screen)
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

            _panel.style.left = Mathf.Clamp(x - w * 0.5f, 8f, Mathf.Max(8f, rootW - w - 8f));
            _panel.style.top = Mathf.Clamp(y - h - pixelLift, 8f, Mathf.Max(8f, rootH - h - 8f));

            if (!_visible)
            {
                _panel.style.display = DisplayStyle.Flex;
                _visible = true;
            }

            _label.text = hintText;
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
            if (_doc == null) return;

            var root = _doc.rootVisualElement;
            if (root == null) return;

            _root = root;

            _panel = new VisualElement();
            // 与 InteractPromptUI 同款样式，读作同一族提示：深底 + 暖金描边 + 米白字。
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
