using System;
using UnityEngine;

namespace MRS.Core.Controls
{
    /// <summary>当前输入方案。UI 提示文字（轻触 / 按 E / 按 A）按它切换；输入响应本身不区分方案。</summary>
    public enum InputScheme
    {
        /// <summary>键盘 + 鼠标。默认值：没有其它设备活动之前一切提示按键盘写。</summary>
        KeyboardMouse = 0,

        /// <summary>手柄（Xbox 布局）。Steam Deck 走 Proton 时表现为标准 XInput 手柄。</summary>
        Gamepad = 1,

        /// <summary>移动端触屏（【预留位】）。当前由 TouchInputProvider 占位，正式触屏接入后启用。</summary>
        Touch = 2,
    }

    /// <summary>
    /// 输入方案与按键语义的统一门面。【任务 E · Steam Deck 适配】+【跨平台预留】
    ///
    /// 【架构】
    /// 本类是对外唯一的静态入口。内部委托给"当前激活的 <see cref="IInputProvider"/>"：
    ///  · 默认 <see cref="LegacyInputProvider"/> —— 键盘 + 鼠标 + 手柄（原 GameInput 的全部逻辑已迁入此类）。
    ///  · 未来 <see cref="TouchInputProvider"/> —— 移动端触屏（已预留，目前占位）。
    /// 调用方（InteractPromptUI / DialogueUI / CodexUI / ResonanceUI / SaveMenuUI / Interactable …）
    /// 只认本门面的静态属性，永远不碰具体设备；切到触屏只需：GameInput.Provider = new TouchInputProvider()。
    ///
    /// 【手柄映射表（与 UI-01 及 Steam Checklist 对齐）】
    ///  · A（南键）= 交互 / 确认   —— 等价键盘 E
    ///  · B（东键）= 推进对话 / 返回 / 关闭 —— 等价空格与 Esc 的"返回"一半
    ///  · X（西键）= 切层（调试入口 T 的等价物）
    ///  · Y（北键）= 呼出手账      —— 等价 Tab
    ///  · Start    = 存档菜单     —— 等价 Esc 的"呼出菜单"一半
    ///
    /// 【为什么 B 推进对话而不是 A】
    /// A 是"开对话"键。同一次 A 按压 wasPressedThisFrame 对 Interactable 和 DialogueUI 都为真，
    /// 若 A 同时是推进键，开对话的第一句会在同一帧被跳过。一次按压只许一个含义，从机制上消灭这类时序 bug。
    ///
    /// 【提示文案走 InputPromptManager】
    /// ConfirmLabel 等不再自己写"E/A"，改问 InputPromptManager —— 触屏方案（轻触）也由此一处收口。
    ///
    /// 【命名空间为什么是 Controls 而不是 Input】
    /// 工程里有条件编译的旧输入回退（#else 引用 UnityEngine.Input），命名空间末段叫 Input 会与类型二义（CS0104）。
    /// </summary>
    public static class GameInput
    {
        // ============ 当前提供方 ============

        private static IInputProvider _provider = new LegacyInputProvider();
        private static InputScheme _lastReported = InputScheme.KeyboardMouse;

        /// <summary>当前输入提供方。设 null 会回退到 LegacyInputProvider。将来切移动端：GameInput.Provider = new TouchInputProvider()。</summary>
        public static IInputProvider Provider
        {
            get => _provider;
            set
            {
                _provider = value ?? new LegacyInputProvider();
                _lastReported = _provider.Scheme;
            }
        }

        /// <summary>输入方案变化。每帧首次访问 Current 时若方案变了即触发。</summary>
        public static event Action<InputScheme> OnSchemeChanged;

        /// <summary>当前输入方案（每帧首次访问时由提供方刷新，帧内缓存）。</summary>
        public static InputScheme Current
        {
            get
            {
                var s = _provider.Scheme;
                if (s != _lastReported)
                {
                    _lastReported = s;
                    OnSchemeChanged?.Invoke(s);
                }
                return s;
            }
        }

        // ============ 语义按键（全部委托给提供方） ============

        public static bool ConfirmPressed => _provider.ConfirmPressed;
        public static bool ConfirmHeld => _provider.ConfirmHeld;
        public static bool BackPressed => _provider.BackPressed;
        public static bool BackHeld => _provider.BackHeld;
        public static bool MenuPressed => _provider.MenuPressed;
        public static bool CodexPressed => _provider.CodexPressed;
        public static bool LayerSwitchPressed => _provider.LayerSwitchPressed;

        public static int VerticalNavDelta => _provider.VerticalNavDelta;
        public static int HorizontalNavDelta => _provider.HorizontalNavDelta;
        public static int ShoulderNavDelta => _provider.ShoulderNavDelta;

        // ============ 提示文案（统一走 InputPromptManager） ============

        public static string ConfirmLabel => InputPromptManager.Confirm(Current);
        public static string BackLabel => InputPromptManager.Back(Current);
        public static string MenuLabel => InputPromptManager.Menu(Current);
        public static string CodexLabel => InputPromptManager.Codex(Current);
        public static string LayerSwitchLabel => InputPromptManager.LayerSwitch(Current);

        /// <summary>把内容文本里的按键名替换成当前方案的按键名（键鼠原样 / 手柄 E→A / 触屏 按E→轻触）。</summary>
        public static string LocalizeKeyHint(string text) => InputPromptManager.Localize(text, Current);

        /// <summary>
        /// 统一的交互提示文案（默认"按 E 交谈"）。经 <see cref="MRS.Core.L"/> 收口，
        /// 未来接多语言时只改 L 一处、全局生效。所有交互体的默认提示都应引用它，
        /// 不要再硬编码"按 E 交谈"这类字符串。
        /// </summary>
        public static string InteractHint => L.Get("UI_CH1_HINT_INTERACT", "按 E 交谈");

        // ============ 域重载复位 ============

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _provider = new LegacyInputProvider();
            _lastReported = InputScheme.KeyboardMouse;
            OnSchemeChanged = null;
        }
    }
}
