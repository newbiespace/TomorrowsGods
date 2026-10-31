using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MRS.Core.Controls
{
    /// <summary>当前输入方案。UI 提示文字（按 E / 按 A）按它切换；输入响应本身不区分方案。</summary>
    public enum InputScheme
    {
        /// <summary>键盘 + 鼠标。默认值：没有手柄活动之前一切提示按键盘写。</summary>
        KeyboardMouse = 0,

        /// <summary>手柄（Xbox 布局命名：A=南键、B=东键、X=西键、Y=北键）。Steam Deck 走 Proton 时表现为标准 XInput 手柄。</summary>
        Gamepad = 1,
    }

    /// <summary>
    /// 输入方案与手柄按键语义的统一入口。【任务 E · Steam Deck 适配预留】
    ///
    /// 【它解决什么】
    /// 工程的输入全部是「轮询 Keyboard.current / Gamepad.current」的裸读取，
    /// 没有 InputActionAsset（没有 .inputactions 资产、没有 PlayerInput 组件）。
    /// 这带来一个结构性缺口：**没有任何地方知道"玩家现在用的是哪套设备"**，
    /// 于是 UI 无法决定该写「按 E」还是「按 A」；同时每个系统各自枚举手柄按键，
    /// A/B 的语义（确认/返回）没有单一事实源，迟早各写各的。
    /// 本类把这两件事收口：方案检测 + 按键语义常量。
    ///
    /// 【手柄映射表（与 UI-01 及 70-发行与运营/01 Steam Checklist 对齐）】
    ///  · A（南键）= 交互 / 确认   —— 等价键盘 E
    ///  · B（东键）= 推进对话 / 返回 / 关闭 —— 等价空格与 Esc 的"返回"一半
    ///  · X（西键）= 切层（调试入口 T 的等价物）
    ///  · Y（北键）= 呼出手账      —— 等价 Tab（UI-01 §1）
    ///  · Start    = 存档菜单     —— 等价 Esc 的"呼出菜单"一半
    ///  · 左摇杆 / 十字键 = 移动与 UI 导航；LB/RB = 手账内切 Tab
    ///
    /// 【为什么 B 推进对话而不是 A】
    /// A 是"开对话"的键。同一次 A 按压，wasPressedThisFrame 在那一帧对
    /// Interactable 和 DialogueUI **都**为真 —— 若 A 同时也是推进键，
    /// 开对话的第一句会在同一帧被立刻跳过（打字机直接被打断）。
    /// 一次按压只允许有一个含义，这是从机制上消灭这类时序 bug，
    /// 而不是在每个消费方写"开对话后 0.2 秒内忽略推进"这类补丁。
    /// UI-01 §2.1 也写明跳过键 = 手柄 B，这里是规范落地。
    ///
    /// 【为什么方案检测用轮询而不是订阅 InputSystem.onEvent】
    /// 1. 轮询与工程现有输入代码同构，读法一致；
    /// 2. 静态回调在域重载（关闭 Domain Reload 的播放模式）下容易重复订阅或漏退订，
    ///    轮询只需要 ResetStatics 清缓存，天然安全；
    /// 3. 我们只关心"这一帧谁动了"，不关心事件内容 —— 轮询刚好够用。
    /// 判据刻意只用**按压与位移**，不用"设备在线"：
    /// Steam Deck 待机时手柄始终在线，若按在线与否切换，提示会在开机瞬间闪成手柄文案。
    ///
    /// 【将来迁移到 InputActionAsset 时的边界】
    /// 做设置页按键重映射时需要迁移到资产驱动。届时本类的公开 API
    /// （ConfirmPressed / VerticalNavDelta / Current…）一行不改，只换内部实现 ——
    /// 它是调用方与 Input System 之间的防腐层，不是又一套输入抽象。
    ///
    /// 【命名空间为什么是 Controls 而不是 Input】
    /// 工程里有条件编译的旧输入回退（#else 分支引用 UnityEngine.Input 类型），
    /// 若命名空间最后一段叫 Input，那些文件一旦 using 本空间，
    /// 「Input.GetKeyDown」里的 Input 就变成"命名空间与类型二义"（CS0104 同类事故）。
    /// 命名空间最后一段不与任何被引用的类型同名，是本项目已两次踩坑后立下的规矩。
    /// </summary>
    public static class GameInput
    {
        // ============ 方案检测 ============

        private static InputScheme _scheme = InputScheme.KeyboardMouse;
        private static int _schemeFrame = -1;

        /// <summary>输入方案变化。只在有人查询 Current 的那一帧才可能触发 —— 订阅方不要依赖精确时序。</summary>
        public static event Action<InputScheme> OnSchemeChanged;

        /// <summary>
        /// 当前输入方案。每帧首次访问时刷新（帧内缓存）。
        ///
        /// 【为什么是惰性刷新而不是全局驱动】
        /// 不引入常驻 GameObject / MonoBehaviour，任何场景拼出来就能用，
        /// 也避免了"忘了挂驱动组件 → 方案永远不更新"的装配型失败。
        /// 代价是：没有任何代码查询的帧里设备切换不会被察觉 ——
        /// 而所有显示按键文案的地方本来就每帧/每开菜单时查询，这个代价不成立。
        /// </summary>
        public static InputScheme Current
        {
            get
            {
                if (_schemeFrame == Time.frameCount) return _scheme;
                _schemeFrame = Time.frameCount;
                RefreshScheme();
                return _scheme;
            }
        }

        private static void RefreshScheme()
        {
            if (KeyboardOrMouseActedThisFrame())
            {
                SetScheme(InputScheme.KeyboardMouse);
                return;
            }

            if (AnyGamepadActedThisFrame())
                SetScheme(InputScheme.Gamepad);
        }

        private static void SetScheme(InputScheme scheme)
        {
            if (_scheme == scheme) return;
            _scheme = scheme;
            OnSchemeChanged?.Invoke(scheme);
        }

        private static bool KeyboardOrMouseActedThisFrame()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;

            var mouse = Mouse.current;
            if (mouse == null) return false;

            if (mouse.leftButton.wasPressedThisFrame
                || mouse.rightButton.wasPressedThisFrame
                || mouse.middleButton.wasPressedThisFrame)
                return true;

            // 滚轮与位移。位移给一个阈值：光电鼠标的灰尘级抖动不该把提示切回键鼠。
            if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f) return true;
            return mouse.delta.ReadValue().sqrMagnitude > 4f;
        }

        private static bool AnyGamepadActedThisFrame()
        {
            // 遍历 Gamepad.all 而不是只看 current：
            // 多手柄场景下（双人调试、手柄+街机摇杆）current 可能停在没被碰的那只上。
            foreach (var pad in Gamepad.all)
            {
                if (pad == null) continue;

                foreach (var control in pad.allControls)
                {
                    // synthetic 是 Input System 合成的伴随控件（如 anyKey 的镜像），不算玩家动作
                    if (control.synthetic) continue;
                    if (control is ButtonControl b && b.wasPressedThisFrame) return true;
                }

                const float move = SchemeStickThreshold;
                var ls = pad.leftStick.ReadValue();
                if (ls.sqrMagnitude > move * move) return true;
                var rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > move * move) return true;
            }

            return false;
        }

        // ============ 手柄按键语义 ============
        //
        // 【为什么不管当前方案、只要有手柄按压就响应】
        // 键盘玩家把手柄放在桌上碰了一下，A 也应该有反应 ——
        // 输入响应宽容、提示文案严格，是"功能不缺席、文案不误导"的最省事组合。
        // 反过来（响应也按方案过滤）没有任何收益，只会制造"按了没反应"的玄学。

        /// <summary>A（南键）按下：交互 / 菜单确认。等价键盘 E / Enter（Enter 由各菜单自理）。</summary>
        public static bool ConfirmPressed => Pressed(p => p.buttonSouth);

        /// <summary>A（南键）按住。</summary>
        public static bool ConfirmHeld => Held(p => p.buttonSouth);

        /// <summary>B（东键）按下：推进对话 / 返回 / 关闭。</summary>
        public static bool BackPressed => Pressed(p => p.buttonEast);

        /// <summary>B（东键）按住（对话长按跳过已读，UI-01 §2.1）。</summary>
        public static bool BackHeld => Held(p => p.buttonEast);

        /// <summary>Start 按下：呼出/关闭存档菜单。等价 Esc 的"呼出"含义。</summary>
        public static bool MenuPressed => Pressed(p => p.startButton);

        /// <summary>Y（北键）按下：呼出/关闭手账。等价 Tab（UI-01 §1）。</summary>
        public static bool CodexPressed => Pressed(p => p.buttonNorth);

        /// <summary>X（西键）按下：切层（调试入口 T 的等价物）。正式切层入口是界域之门，这里只是给"再沉进去"一个手柄出路。</summary>
        public static bool LayerSwitchPressed => Pressed(p => p.buttonWest);

        private static bool Pressed(Func<Gamepad, ButtonControl> selector)
        {
            var pad = Gamepad.current;
            if (pad == null) return false;
            var button = selector(pad);
            return button != null && button.wasPressedThisFrame;
        }

        private static bool Held(Func<Gamepad, ButtonControl> selector)
        {
            var pad = Gamepad.current;
            if (pad == null) return false;
            var button = selector(pad);
            return button != null && button.isPressed;
        }

        // ============ 统一导航（键盘方向键 + 十字键 + 左摇杆） ============
        //
        // 【为什么收口在这里】
        // 菜单打开时，"上/下移动"的来源有三种（方向键、十字键、摇杆），
        // 让每个菜单自己写一遍三合一，第三个菜单一定抄漏一个。
        // 摇杆不是按钮，没有 wasPressedThisFrame —— 这里做带滞回的边沿检测，
        // 调用方拿到的语义与按键完全一致（-1/0/+1，一次拨动只报一次）。

        /// <summary>摇杆判为"推向某方向"的阈值。0.55 高于常见摇杆漂移与半推误触。</summary>
        private const float StickPressThreshold = 0.55f;

        /// <summary>摇杆判为"回中"的阈值。低于按下阈值形成滞回带，避免在临界位来回抖动产生连发。</summary>
        private const float StickReleaseThreshold = 0.35f;

        /// <summary>方案检测用的摇杆位移阈值。略低于导航阈值即可。</summary>
        private const float SchemeStickThreshold = 0.35f;

        private static int _navFrame = -1;
        private static int _vDelta;
        private static int _hDelta;
        private static int _tabDelta;

        // 上一帧摇杆是否已占住该方向（滞回状态）。跨帧持久，ResetStatics 清空。
        private static bool _stickUp;
        private static bool _stickDown;
        private static bool _stickLeft;
        private static bool _stickRight;

        /// <summary>纵向导航增量：-1 上 / +1 下 / 0 无。同一帧内多次读取返回同一值。</summary>
        public static int VerticalNavDelta
        {
            get { EnsureNavFrame(); return _vDelta; }
        }

        /// <summary>横向导航增量：-1 左 / +1 右 / 0 无。</summary>
        public static int HorizontalNavDelta
        {
            get { EnsureNavFrame(); return _hDelta; }
        }

        /// <summary>肩键翻页增量：-1 LB / +1 RB / 0 无。手账内切 Tab 用。</summary>
        public static int ShoulderNavDelta
        {
            get { EnsureNavFrame(); return _tabDelta; }
        }

        private static void EnsureNavFrame()
        {
            if (_navFrame == Time.frameCount) return;
            _navFrame = Time.frameCount;

            _vDelta = 0;
            _hDelta = 0;
            _tabDelta = 0;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame) _vDelta = -1;
                else if (kb.downArrowKey.wasPressedThisFrame) _vDelta = 1;

                if (kb.leftArrowKey.wasPressedThisFrame) _hDelta = -1;
                else if (kb.rightArrowKey.wasPressedThisFrame) _hDelta = 1;
            }

            var pad = Gamepad.current;
            if (pad == null) return;

            if (_vDelta == 0)
            {
                if (pad.dpad.up.wasPressedThisFrame) _vDelta = -1;
                else if (pad.dpad.down.wasPressedThisFrame) _vDelta = 1;
            }

            if (_hDelta == 0)
            {
                if (pad.dpad.left.wasPressedThisFrame) _hDelta = -1;
                else if (pad.dpad.right.wasPressedThisFrame) _hDelta = 1;
            }

            if (pad.leftShoulder.wasPressedThisFrame) _tabDelta = -1;
            else if (pad.rightShoulder.wasPressedThisFrame) _tabDelta = 1;

            // 摇杆边沿检测：从"未占住方向"跨过按下阈值才算一次按压；
            // 已占住的方向必须先退回释放阈值以下才能再次触发（滞回）。
            var stick = pad.leftStick.ReadValue();
            bool up = _stickUp ? stick.y > StickReleaseThreshold : stick.y > StickPressThreshold;
            bool down = _stickDown ? stick.y < -StickReleaseThreshold : stick.y < -StickPressThreshold;
            bool left = _stickLeft ? stick.x < -StickReleaseThreshold : stick.x < -StickPressThreshold;
            bool right = _stickRight ? stick.x > StickReleaseThreshold : stick.x > StickPressThreshold;

            if (_vDelta == 0)
            {
                if (up && !_stickUp) _vDelta = -1;
                else if (down && !_stickDown) _vDelta = 1;
            }

            if (_hDelta == 0)
            {
                if (left && !_stickLeft) _hDelta = -1;
                else if (right && !_stickRight) _hDelta = 1;
            }

            _stickUp = up;
            _stickDown = down;
            _stickLeft = left;
            _stickRight = right;
        }

        // ============ 提示文案 ============

        /// <summary>交互键在提示文案里的名字。</summary>
        public static string ConfirmLabel => Current == InputScheme.Gamepad ? "A" : "E";

        /// <summary>对话推进 / 返回键的名字。</summary>
        public static string BackLabel => Current == InputScheme.Gamepad ? "B" : "空格";

        /// <summary>存档菜单呼出键的名字。</summary>
        public static string MenuLabel => Current == InputScheme.Gamepad ? "Start" : "Esc";

        /// <summary>手账呼出键的名字。</summary>
        public static string CodexLabel => Current == InputScheme.Gamepad ? "Y" : "Tab";

        /// <summary>切层调试键的名字。</summary>
        public static string LayerSwitchLabel => Current == InputScheme.Gamepad ? "X" : "T";

        /// <summary>
        /// 把内容文本里的按键名替换成当前方案的按键名。
        /// 手柄：「按 E」→「按 A」、「按 T」→「按 X」；键鼠原样返回。
        ///
        /// 【为什么在显示端替换、而不是改写内容里的占位符】
        /// 世界上所有交互提示（hintText、awakeMessage）都是内容作者手写的自然句，
        /// 已有十几处且散在 Setup 工具与序列化资产里；把它们全部改成「按 {Interact} 交谈」
        /// 这类模板变量是一次纯内容迁移，收益只有"替换更严格"，却要动每一个作者。
        /// 「按 E」「按 T」是既有文案的事实约定，在唯一的显示出口做替换，
        /// 等将来 i18n 接入（任务 D）时连文案带占位符一起迁移，一次做对。
        /// </summary>
        public static string LocalizeKeyHint(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (Current != InputScheme.Gamepad) return text;

            return text
                .Replace("按 E", "按 A")
                .Replace("按 T", "按 X");
        }

        // ============ 域重载复位 ============

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _scheme = InputScheme.KeyboardMouse;
            _schemeFrame = -1;
            OnSchemeChanged = null;

            _navFrame = -1;
            _vDelta = 0;
            _hDelta = 0;
            _tabDelta = 0;
            _stickUp = _stickDown = _stickLeft = _stickRight = false;
        }
    }
}
