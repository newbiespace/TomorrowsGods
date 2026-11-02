using UnityEngine;
using UnityEngine.InputSystem;

namespace MRS.Core.World
{
    /// <summary>
    /// 2D 玩家控制器（灰盒阶段 P0）。
    ///
    /// 【职责边界】
    /// 只做「读取输入 → 位移」。不做战斗、不做数值、不做演出。
    /// 速度、朝向、是否被锁，全部对外只读暴露，交给上层系统消费。
    ///
    /// 【为什么用 MovePosition 而不是给 Rigidbody2D 写速度】
    /// 1. 版本无关：Unity 6 把 Rigidbody2D.velocity 改名为 linearVelocity，
    ///    写死任一名字都会在某个版本上编译不过；MovePosition 各版本一致。
    /// 2. 语义清楚：灰盒阶段不需要物理推力，只需要「按帧走到这里」，
    ///    而 MovePosition 依然走物理插值与碰撞求解，不会穿墙。
    ///
    /// 【为什么锁移动读的是 InputLock 而不是自己记状态】
    /// 对话、层间过渡、过场都会锁输入。若每个系统各自通知控制器，
    /// 解锁顺序一旦错乱就会出现「对话结束了但人还是走不动」。
    /// InputLock 是全局单一事实源，控制器只订阅结果。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : MonoBehaviour
    {
        /// <summary>当前玩家。场景里应当只有一个；交互系统靠它算距离。</summary>
        public static PlayerController Instance { get; private set; }

        [Header("移动")]
        [Tooltip("水平移动速度（世界单位/秒）")]
        [SerializeField, Min(0.1f)] private float moveSpeed = 6f;

        [Tooltip("是否允许纵向移动。灰盒阶段默认关闭：视差只做 X 轴，纵移会让层错位更明显")]
        [SerializeField] private bool allowVerticalMove = false;

        [Tooltip("从静止加速到满速所需秒数。0 = 瞬时响应（手感偏硬、起步发飘）")]
        [SerializeField, Min(0f)] private float accelTime = 0.08f;

        [Header("输入")]
        [SerializeField] private bool enableGamepad = true;

        [Header("表现")]
        [Tooltip("可选。填了就按朝向做水平翻转，灰盒方块也能看出左右")]
        [SerializeField] private SpriteRenderer bodyRenderer;

        private Rigidbody2D _rb;
        private Vector2 _rawInput;
        private Vector2 _smoothInput;
        private int _facing = 1;

        /// <summary>平滑后的移动输入（供动画/音效消费）。</summary>
        public Vector2 MoveInput => _smoothInput;

        /// <summary>朝向：1 面向右，-1 面向左。静止时保持上一次的朝向。</summary>
        public int Facing => _facing;

        public bool IsMoving => _smoothInput.sqrMagnitude > 0.0001f;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            if (_rb == null)
            {
                // RequireComponent 已保证存在，这里只是防御：有人从代码里 AddComponent 又删了刚体
                Debug.LogError($"[Player] {name} 缺少 Rigidbody2D，无法移动。");
                enabled = false;
                return;
            }

            // 灰盒是零重力的横版走动：不睡着，否则 MovePosition 在静止几帧后会被物理跳过
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        private void Update()
        {
            _rawInput = ReadInput();
            UpdateFacing();
        }

        private void FixedUpdate()
        {
            if (_rb == null) return;

            // 锁定时输入本来就是 0，这里再判一次是为了防止锁定瞬间残留的平滑量把人推出去一截
            float maxDelta = accelTime > 0f
                ? (1f / accelTime) * Time.fixedDeltaTime
                : 1f;
            _smoothInput = Vector2.MoveTowards(
                _smoothInput,
                InputLock.IsLocked ? Vector2.zero : _rawInput,
                maxDelta);

            if (!allowVerticalMove) _smoothInput.y = 0f;

            var delta = _smoothInput * moveSpeed * Time.fixedDeltaTime;
            if (delta.sqrMagnitude > 0f) _rb.MovePosition(_rb.position + delta);
        }

        private Vector2 ReadInput()
        {
            // 单一事实源：对话/过渡/过场期间，玩家不该还能走动
            if (InputLock.IsLocked) return Vector2.zero;

            float x = 0f;
            float y = 0f;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (IsDown(kb, Key.A, Key.LeftArrow)) x -= 1f;
                if (IsDown(kb, Key.D, Key.RightArrow)) x += 1f;
                if (IsDown(kb, Key.S, Key.DownArrow)) y -= 1f;
                if (IsDown(kb, Key.W, Key.UpArrow)) y += 1f;
            }

            // 手柄只在键盘没输入时接管：避免两边同时推着走时方向打架
            if (enableGamepad && x == 0f && y == 0f)
            {
                var pad = Gamepad.current;
                if (pad != null)
                {
                    var stick = pad.leftStick.ReadValue();
                    if (stick.sqrMagnitude > 0.04f)
                    {
                        x += stick.x;
                        y += stick.y;
                    }

                    var dpad = pad.dpad.ReadValue();
                    x += dpad.x;
                    y += dpad.y;
                }
            }

            if (!allowVerticalMove) y = 0f;

            var v = new Vector2(x, y);
            // 斜向不该比直线快
            if (v.sqrMagnitude > 1f) v.Normalize();
            return v;
        }

        private static bool IsDown(Keyboard kb, Key primary, Key secondary)
        {
            var a = kb[primary];
            if (a != null && a.isPressed) return true;
            var b = kb[secondary];
            return b != null && b.isPressed;
        }

        private void UpdateFacing()
        {
            if (_rawInput.x > 0.01f) _facing = 1;
            else if (_rawInput.x < -0.01f) _facing = -1;

            if (bodyRenderer != null) bodyRenderer.flipX = _facing < 0;
        }

        /// <summary>读档 / 场景切换后把玩家放到指定位置，并清掉惯性。</summary>
        public void Teleport(Vector2 position)
        {
            _smoothInput = Vector2.zero;
            _rawInput = Vector2.zero;

            if (_rb != null) _rb.position = position;
            else transform.position = new Vector3(position.x, position.y, transform.position.z);
        }
    }
}
