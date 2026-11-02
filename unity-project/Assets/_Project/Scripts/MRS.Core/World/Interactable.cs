using System;
using UnityEngine;
using UnityEngine.InputSystem;
using MRS.Core.Controls;

namespace MRS.Core.World
{
    /// <summary>
    /// 可交互物体基类（灰盒阶段 P0）。
    ///
    /// 【为什么用「距离判定」而不是触发体】
    /// 触发体要求每个交互物都配好 Collider2D、玩家刚体不睡着、图层矩阵没被改过 ——
    /// 三样里少一样就是「按 E 没反应」，且报错信息极难懂。
    /// 距离判定只需要玩家存在，任何场景拼出来立刻能跑，也便于在 Inspector 上调半径。
    /// 代价是 O(n) 距离计算：一个场景几十个交互物完全无感，真到几百个再换空间划分。
    ///
    /// 【为什么要有一个全局 Focus】
    /// 若每个物体各自判断「我在范围内就响应按键」，玩家站在两个 NPC 中间按一次 E
    /// 会同时触发两段对话 —— 这种 bug 只在特定站位出现，极难复现。
    /// 全局唯一焦点 = 最近的那个，从机制上消灭了它。
    ///
    /// 【提示为什么是程序生成的图形，不是文字】
    /// 工程没有 TextMeshPro，UGUI 世界空间文本要额外接 Canvas 与字体资产。
    /// 灰盒阶段用一个程序生成的菱形描边标记就够了：它有形状、有颜色、会轻轻浮动，
    /// 且零资产依赖。等 UI 方案定下来，换成气泡文字只是替换这一段。
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        /// <summary>当前唯一焦点。玩家按交互键时只有它响应。</summary>
        public static Interactable Focus { get; private set; }

        private static float s_FocusDistance = float.MaxValue;
        private static Sprite s_MarkerSprite;

        [Header("触发")]
        [Tooltip("玩家进入这个半径就可交互（世界单位）")]
        [SerializeField, Min(0.2f)] private float interactRadius = 2.2f;

        [SerializeField] private Key primaryKey = Key.E;

        [Tooltip("空格作为备选键。对话推进也用空格，但对话期间输入是锁的，不会串")]
        [SerializeField] private bool enableAlternateKey = true;
        [SerializeField] private Key alternateKey = Key.Space;

        [Tooltip("交互一次后自毁（一次性道具/一次性事件）。可反复对话的 NPC 保持 false")]
        [SerializeField] private bool consumeAfterUse = false;

        [Header("提示")]
        [SerializeField] private bool showMarker = true;
        [SerializeField] private Color markerColor = new Color(1f, 0.92f, 0.63f, 1f);
        [SerializeField] private float markerHeight = 1.4f;

        [Tooltip("靠近时头顶气泡显示的按键提示。留空则该物体不显示气泡（例如纯装饰）。默认值经 GameInput.InteractHint 收口，未来接多语言时全局生效，不要再手写\"按 E 交谈\"。")]
        [SerializeField] private string hintText = GameInput.InteractHint;

        /// <summary>按键提示文字。由 InteractPromptUI 读取。</summary>
        public string HintText => hintText;

        /// <summary>
        /// 按键提示在世界中的悬挂位置（菱形标记上方一点）。
        ///
        /// 放在这里而不是 UI 侧计算：标记高度是各物体可调的，
        /// UI 不该知道每个物体把标记挂多高。
        /// </summary>
        public Vector3 HintWorldPosition =>
            transform.position + new Vector3(0f, markerHeight + 0.45f, 0f);

        /// <summary>玩家是否在触发半径内（未必是焦点）。</summary>
        public bool InRange { get; private set; }

        /// <summary>是否是当前焦点。</summary>
        public bool IsFocused { get; private set; }

        /// <summary>焦点变化。参数为自身，便于外部订阅做气泡提示。</summary>
        public event Action<Interactable> OnFocusChanged;

        private SpriteRenderer _marker;
        private float _markerBaseY;

        protected virtual void Update()
        {
            if (showMarker && _marker == null) EnsureMarker();

            float distance = DistanceToPlayer();
            bool inRange = distance >= 0f && distance <= interactRadius;

            UpdateFocus(inRange, distance);
            UpdateMarker();

            if (!IsFocused) return;
            // 对话/过渡期间按 E 不该再开一段对话
            if (InputLock.IsLocked) return;
            if (!CanInteract()) return;
            if (!WasInteractPressed()) return;

            DoInteract();
        }

        /// <summary>实际的交互内容。子类实现。</summary>
        protected abstract void OnInteract();

        /// <summary>额外的可用性条件（例如需要某个心结已解开）。默认恒可交互。</summary>
        protected virtual bool CanInteract() => true;

        /// <summary>供过场/脚本强制触发，绕过按键与距离。</summary>
        public void TriggerFromCode()
        {
            DoInteract();
        }

        private void DoInteract()
        {
            try
            {
                OnInteract();
            }
            catch (Exception e)
            {
                // 红线 II：内容写错了必须暴露在 Console，但不能把玩家卡死在场景里
                Debug.LogException(e);
            }

            if (!consumeAfterUse) return;
            enabled = false;
            if (_marker != null) _marker.enabled = false;
        }

        // ============ 焦点仲裁 ============

        private void UpdateFocus(bool inRange, float distance)
        {
            InRange = inRange;

            if (!inRange)
            {
                if (ReferenceEquals(Focus, this)) ReleaseFocus();
                return;
            }

            if (ReferenceEquals(Focus, this))
            {
                // 玩家在范围内移动：刷新距离，否则「走远让位给别的物体」会因为旧值失效
                s_FocusDistance = distance;
                return;
            }

            // 焦点为空，或我比当前焦点更近 → 抢过来
            if (Focus == null || distance < s_FocusDistance)
            {
                if (Focus != null) Focus.SetFocused(false);
                Focus = this;
                s_FocusDistance = distance;
                SetFocused(true);
            }
        }

        private void ReleaseFocus()
        {
            Focus = null;
            s_FocusDistance = float.MaxValue;
            SetFocused(false);
        }

        private void SetFocused(bool focused)
        {
            if (IsFocused == focused) return;
            IsFocused = focused;
            OnFocusChanged?.Invoke(this);
        }

        /// <summary>
        /// 释放焦点。
        ///
        /// 【为什么是 protected virtual】
        /// 子类（如 NpcInteractable）也要在禁用时收尾。若各写一个私有 OnDisable，
        /// Unity 的消息分发只保证调用其中一个，另一个的清理就静默丢了 ——
        /// 表现是「物体被禁用后输入永久锁死 / 焦点卡住」。改虚方法让子类显式调 base。
        /// </summary>
        protected virtual void OnDisable()
        {
            if (ReferenceEquals(Focus, this)) ReleaseFocus();
            InRange = false;
        }

        private float DistanceToPlayer()
        {
            var player = PlayerController.Instance;
            if (player == null) return -1f;
            return Vector2.Distance(transform.position, player.transform.position);
        }

        // ============ 输入 ============

        private bool WasInteractPressed()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (WasPressed(kb, primaryKey)) return true;
                if (enableAlternateKey && WasPressed(kb, alternateKey)) return true;
            }

            // 手柄 A（南键）= 交互（映射表见 GameInput 类注释）。
            // 刻意只映射 A、不映射 B：B 是「推进对话/返回」，
            // 若 B 也能开对话，玩家用 B 连点跳过时走到 NPC 旁会误开对话。
            return GameInput.ConfirmPressed;
        }

        private static bool WasPressed(Keyboard kb, Key key)
        {
            var control = kb[key];
            return control != null && control.wasPressedThisFrame;
        }

        // ============ 提示标记 ============

        private void EnsureMarker()
        {
            var go = new GameObject("InteractionMarker");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, markerHeight, 0f);

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = GetMarkerSprite();
            renderer.color = markerColor;
            renderer.sortingOrder = 900;

            _marker = renderer;
            _markerBaseY = markerHeight;
            _marker.enabled = IsFocused;
        }

        private void UpdateMarker()
        {
            if (_marker == null) return;
            _marker.enabled = IsFocused;

            // 轻轻浮动：静态标记容易被当成背景的一部分
            float bob = Mathf.Sin(Time.time * 3f) * 0.08f;
            _marker.transform.localPosition =
                new Vector3(0f, _markerBaseY + bob, 0f);
        }

        /// <summary>
        /// 程序生成的菱形描边标记。零资产依赖，工程 clone 下来就能跑。
        /// 静态缓存跨场景复用；域重载时纹理会失效，故在子系统注册阶段清空。
        /// </summary>
        private static Sprite GetMarkerSprite()
        {
            if (s_MarkerSprite != null) return s_MarkerSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var clear = new Color32(0, 0, 0, 0);
            var fill = new Color32(255, 255, 255, 255);
            float center = (size - 1) / 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Abs(x - center) + Mathf.Abs(y - center);
                    bool on = d <= center * 0.62f && d >= center * 0.34f;
                    tex.SetPixel(x, y, on ? fill : clear);
                }
            }

            tex.filterMode = FilterMode.Point;
            tex.Apply(false, true);

            s_MarkerSprite = Sprite.Create(
                tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return s_MarkerSprite;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Focus = null;
            s_FocusDistance = float.MaxValue;
            s_MarkerSprite = null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = IsFocused
                ? new Color(1f, 0.85f, 0.4f, 0.9f)
                : new Color(1f, 1f, 1f, 0.22f);

            const int segments = 32;
            var from = transform.position + new Vector3(interactRadius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                var to = transform.position
                    + new Vector3(Mathf.Cos(a) * interactRadius, Mathf.Sin(a) * interactRadius, 0f);
                Gizmos.DrawLine(from, to);
                from = to;
            }
        }
    }
}
