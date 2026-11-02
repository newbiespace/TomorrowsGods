using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MRS.Core.Controls
{
    /// <summary>
    /// 当前默认输入提供方：键盘 + 鼠标 + 手柄。逻辑从原 GameInput 静态类抽出，原样保留语义。
    /// GameInput 门面委托给它；将来移动端用 <see cref="TouchInputProvider"/> 整体替换，调用方零改动。
    /// </summary>
    public sealed class LegacyInputProvider : IInputProvider
    {
        // ============ 方案检测 ============

        private InputScheme _scheme = InputScheme.KeyboardMouse;
        private int _schemeFrame = -1;

        /// <summary>输入方案变化（每帧首次访问 Scheme 时可能触发）。</summary>
        public event Action<InputScheme> OnSchemeChanged;

        public InputScheme Scheme
        {
            get
            {
                if (_schemeFrame == Time.frameCount) return _scheme;
                _schemeFrame = Time.frameCount;
                RefreshScheme();
                return _scheme;
            }
        }

        private void RefreshScheme()
        {
            if (KeyboardOrMouseActedThisFrame())
            {
                SetScheme(InputScheme.KeyboardMouse);
                return;
            }

            // 触屏：只要主触点正在动，就归到 Touch 方案（即便同时插着手柄，
            // 触屏才是移动端玩家的真实意图；桌面调试时没人摸屏幕，不会误判）。
            if (TouchActedThisFrame())
            {
                SetScheme(InputScheme.Touch);
                return;
            }

            if (AnyGamepadActedThisFrame())
                SetScheme(InputScheme.Gamepad);
        }

        private void SetScheme(InputScheme scheme)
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

            if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f) return true;
            return mouse.delta.ReadValue().sqrMagnitude > 4f;
        }

        private static bool TouchActedThisFrame()
        {
            var ts = Touchscreen.current;
            if (ts == null) return false;
            // isInProgress 覆盖按下与移动；用 phase 更稳：任一触点处于 Began/Moved 即视为本帧有动作。
            return ts.primaryTouch.isInProgress
                   || (ts.touches.Count > 0 && (ts.touches[0].phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Began
                                                || ts.touches[0].phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved));
        }

        private static bool AnyGamepadActedThisFrame()
        {
            foreach (var pad in Gamepad.all)
            {
                if (pad == null) continue;

                foreach (var control in pad.allControls)
                {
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

        public bool ConfirmPressed => Pressed(p => p.buttonSouth);
        public bool ConfirmHeld => Held(p => p.buttonSouth);
        public bool BackPressed => Pressed(p => p.buttonEast);
        public bool BackHeld => Held(p => p.buttonEast);
        public bool MenuPressed => Pressed(p => p.startButton);
        public bool CodexPressed => Pressed(p => p.buttonNorth);
        public bool LayerSwitchPressed => Pressed(p => p.buttonWest);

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

        // ============ 统一导航 ============

        private const float StickPressThreshold = 0.55f;
        private const float StickReleaseThreshold = 0.35f;
        private const float SchemeStickThreshold = 0.35f;

        private int _navFrame = -1;
        private int _vDelta;
        private int _hDelta;
        private int _tabDelta;

        private bool _stickUp;
        private bool _stickDown;
        private bool _stickLeft;
        private bool _stickRight;

        public int VerticalNavDelta { get { EnsureNavFrame(); return _vDelta; } }
        public int HorizontalNavDelta { get { EnsureNavFrame(); return _hDelta; } }
        public int ShoulderNavDelta { get { EnsureNavFrame(); return _tabDelta; } }

        public bool TapPressed => false; // 键鼠 / 手柄无触屏点按

        private void EnsureNavFrame()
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

            var stick = pad.leftStick.ReadValue();
            bool up = _stickUp ? stick.y > StickReleaseThreshold : stick.y > StickPressThreshold;
            bool down = _stickDown ? stick.y < -StickReleaseThreshold : stick.y < -StickPressThreshold;
            bool left = _stickLeft ? stick.x < -StickReleaseThreshold : stick.x < -StickPressThreshold;
            bool right = _stickRight ? stick.x > StickPressThreshold : stick.x > StickPressThreshold;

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

        /// <summary>域重载复位：GameInput 在 ResetStatics 里重建本实例，这里只需把帧缓存清零。</summary>
        internal void ResetFrameCache()
        {
            _schemeFrame = -1;
            _navFrame = -1;
            _vDelta = _hDelta = _tabDelta = 0;
            _stickUp = _stickDown = _stickLeft = _stickRight = false;
        }
    }
}
