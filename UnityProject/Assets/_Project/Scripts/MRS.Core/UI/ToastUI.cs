using System;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Save;

namespace MRS.Core.UI
{
    /// <summary>
    /// 右上角即时提示（保存成功 / 自动存档中… / 读取成功）。
    ///
    /// 【为什么单独一个 UIDocument，而不是塞进对话 UI 那个】
    /// 两个面板叠在同一份 PanelSettings 上会争抢排序与拾取；分成两份，
    /// 提示永远在最上层，且对话 UI 出问题时提示照样能亮 —— 出问题时恰恰最需要它。
    ///
    /// 【为什么用 unscaledDeltaTime 计时】
    /// 暂停菜单打开时 timeScale = 0，若用 deltaTime，提示会永远停在屏幕上不消失。
    /// </summary>
    public class ToastUI : MonoBehaviour
    {
        public static ToastUI Instance { get; private set; }

        [Header("面板")]
        [Tooltip("留空则在 Awake 里自动创建，并从场景中已有 UIDocument 借用 PanelSettings")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("样式")]
        [SerializeField] private float fontSize = 20f;
        [SerializeField] private float padding = 14f;

        /// <summary>低饱和深色底 + 米白字。不用纯黑纯白：纯白在深色背景上会刺眼。</summary>
        private static readonly Color Backdrop = new Color(0.10f, 0.11f, 0.14f, 0.88f);
        private static readonly Color TextColor = new Color(0.94f, 0.92f, 0.87f, 1f);

        private UIDocument _doc;
        private Label _label;
        private VisualElement _box;
        private float _remaining;
        private bool _built;
        private bool _subscribed;

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

            // 借用场景里已有的 PanelSettings：新建一份没有主题样式表的，
            // 结果是「能跑、一个字都不显示」——那类失败最难查。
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

        private void OnEnable()
        {
            Instance = this;
            _subscribed = false;
        }

        private void OnDisable()
        {
            if (ReferenceEquals(Instance, this)) Instance = null;
            UnsubscribeSave();
        }

        private void Build()
        {
            if (_doc.rootVisualElement == null) return;

            var root = _doc.rootVisualElement;
            root.style.flexGrow = 1f;

            _box = new VisualElement();
            _box.style.position = Position.Absolute;
            _box.style.right = 28f;
            _box.style.top = 24f;
            _box.style.paddingLeft = padding;
            _box.style.paddingRight = padding;
            _box.style.paddingTop = padding * 0.6f;
            _box.style.paddingBottom = padding * 0.6f;
            _box.style.borderTopLeftRadius = 6f;
            _box.style.borderTopRightRadius = 6f;
            _box.style.borderBottomLeftRadius = 6f;
            _box.style.borderBottomRightRadius = 6f;
            _box.style.backgroundColor = Backdrop;
            // 不吞点击：提示飘在右上角时，玩家仍该能点到下面的东西
            _box.pickingMode = PickingMode.Ignore;

            _label = new Label(string.Empty);
            _label.style.color = TextColor;
            _label.style.fontSize = fontSize;
            _label.style.unityTextAlign = TextAnchor.MiddleRight;
            _label.pickingMode = PickingMode.Ignore;

            _box.Add(_label);
            _box.style.display = DisplayStyle.None;
            root.Add(_box);

            _built = true;
        }

        private void Update()
        {
            if (!_subscribed) TrySubscribeSave();
            if (!_built || _remaining <= 0f) return;

            _remaining -= Time.unscaledDeltaTime;
            if (_remaining <= 0f) _box.style.display = DisplayStyle.None;
        }

        // ===== 存档反馈 =====

        private void TrySubscribeSave()
        {
            var save = SaveSystem.Instance;
            if (save == null) return;

            save.OnAutoSaveStarting += OnAutoSaveStarting;
            save.OnSaved += OnSaved;
            save.OnLoaded += OnLoaded;
            save.OnSlotDeleted += OnSlotDeleted;
            _subscribed = true;
        }

        private void UnsubscribeSave()
        {
            var save = SaveSystem.Instance;
            if (save == null || !_subscribed) return;

            save.OnAutoSaveStarting -= OnAutoSaveStarting;
            save.OnSaved -= OnSaved;
            save.OnLoaded -= OnLoaded;
            save.OnSlotDeleted -= OnSlotDeleted;
            _subscribed = false;
        }

        /// <summary>
        /// 自动存档在写盘<b>之前</b>就亮起。
        /// 若等写完了才提示，一次耗时较长的写盘会让玩家以为卡住了。
        /// </summary>
        private void OnAutoSaveStarting() => Show("自动存档中…", 2.5f);

        private void OnSaved(int slot, bool ok)
        {
            // 自动槽位写完后把「自动存档中…」替换成结果；手动槽位同样给一句确认
            Show(ok ? "保存成功" : "保存失败，详见 Console", ok ? 1.6f : 3f);
        }

        private void OnLoaded(int slot, bool ok)
            => Show(ok ? "读取成功" : "读取失败，详见 Console", ok ? 1.6f : 3f);

        private void OnSlotDeleted(int slot) => Show("已删除存档", 1.4f);

        // ===== 对外接口 =====

        /// <summary>显示一条提示。没有本组件时静默失败 —— 提示不该反过来影响游戏逻辑。</summary>
        public static void Show(string text, float duration = 1.6f)
        {
            if (Instance == null || !Instance._built) return;

            Instance._label.text = text ?? string.Empty;
            Instance._box.style.display =
                string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            Instance._remaining = Mathf.Max(0.1f, duration);
        }
    }
}
