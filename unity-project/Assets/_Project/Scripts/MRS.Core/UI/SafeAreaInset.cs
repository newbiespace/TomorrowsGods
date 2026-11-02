using UnityEngine;
using UnityEngine.UIElements;

namespace MRS.Core.UI
{
    /// <summary>
    /// 把屏幕安全区（刘海 / 底部小白条 / 圆角）作为内边距应用到 UIDocument 根。
    ///
    /// 【移动端预留】PC 上 Screen.safeArea == 全屏，本组件零副作用；
    /// 上手机后自动把 UI 推离刘海与 home 指示条，关键信息（顶部状态、底部按钮）不会被挡。
    ///
    /// 用法二选一：
    ///  1) 直接挂到带 UIDocument 的 GameObject 上，自动每帧校正（旋转 / 横竖屏切换都覆盖）；
    ///  2) 没有挂组件的 UI，在 BuildUI 末尾手动调 SafeAreaInset.Apply(root)。
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class SafeAreaInset : MonoBehaviour
    {
        [Header("跳过某条边（系统已处理时可关）")]
        [SerializeField] private bool skipTop;
        [SerializeField] private bool skipBottom;
        [SerializeField] private bool skipLeft;
        [SerializeField] private bool skipRight;

        private UIDocument _doc;

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            Apply();
        }

        private void Update() => Apply();

        /// <summary>对给定根元素施加安全区内边距（供没有挂组件的 UI 手动调用）。</summary>
        public static void Apply(VisualElement root, bool top = true, bool bottom = true, bool left = true, bool right = true)
        {
            if (root == null) return;

            var sa = Screen.safeArea;
            float w = Screen.width;
            float h = Screen.height;

            // Screen.safeArea 以"左下为原点、y 向上"。UI Toolkit 根以"左上为原点、y 向下"，
            // 因此上方内边距 = h - sa.yMax，下方内边距 = sa.yMin。
            float topPx = top ? Mathf.Max(0f, h - sa.yMax) : 0f;
            float bottomPx = bottom ? Mathf.Max(0f, sa.yMin) : 0f;
            float leftPx = left ? Mathf.Max(0f, sa.xMin) : 0f;
            float rightPx = right ? Mathf.Max(0f, w - sa.xMax) : 0f;

            root.style.paddingTop = topPx;
            root.style.paddingBottom = bottomPx;
            root.style.paddingLeft = leftPx;
            root.style.paddingRight = rightPx;
        }

        private void Apply()
        {
            if (_doc == null) return;
            var root = _doc.rootVisualElement;
            if (root == null) return;
            Apply(root, !skipTop, !skipBottom, !skipLeft, !skipRight);
        }
    }
}
