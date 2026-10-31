namespace MRS.Core.Controls
{
    /// <summary>
    /// 统一的输入提示文案管理：把"按 E / 按 A / 轻触"这类按键名按当前方案解析出来，
    /// 让所有 UI（气泡、Toast、菜单）只问它要字，不自己硬编码设备名。
    ///
    /// 【为什么单独抽出来】
    /// 之前 GameInput.ConfirmLabel 之类只覆盖键鼠/手柄两种，移动端无文案，
    /// 一旦要加触屏提示就得回每个调用点改。现在全部收口到这一个出口：
    /// 新增方案（触屏）只改这里，UI 一处不动。
    ///
    /// 【命名空间 Controls】同 GameInput 的规矩：最后一段不与任何被引用类型同名，避免 CS0104。
    /// </summary>
    public static class InputPromptManager
    {
        public static string Confirm(InputScheme s) => Pick(s, "E", "A", "轻触");
        public static string Back(InputScheme s) => Pick(s, "空格", "B", "轻触返回");
        public static string Menu(InputScheme s) => Pick(s, "Esc", "Start", "菜单键");
        public static string Codex(InputScheme s) => Pick(s, "Tab", "Y", "手账键");
        public static string LayerSwitch(InputScheme s) => Pick(s, "T", "X", "切换层");

        /// <summary>通用"点一下"提示，供自定义提示文本复用。</summary>
        public static string TapHint => "轻触";

        private static string Pick(InputScheme s, string keyboardMouse, string gamepad, string touch)
            => s == InputScheme.Gamepad ? gamepad
             : s == InputScheme.Touch ? touch
             : keyboardMouse;

        /// <summary>
        /// 把提示文本里的按键名替换成当前方案的按键名。
        /// 键鼠：原样；手柄：「按 E」→「按 A」、「按 T」→「按 X」；
        /// 触屏：「按 E」→「轻触」（移动端没有"按键"，用点按表达）。
        /// </summary>
        public static string Localize(string text, InputScheme scheme)
        {
            if (string.IsNullOrEmpty(text)) return text;

            if (scheme == InputScheme.Gamepad)
                return text.Replace("按 E", "按 A").Replace("按 T", "按 X");

            if (scheme == InputScheme.Touch)
                return text.Replace("按 E", "轻触").Replace("按 T", "切换层");

            return text;
        }
    }
}
