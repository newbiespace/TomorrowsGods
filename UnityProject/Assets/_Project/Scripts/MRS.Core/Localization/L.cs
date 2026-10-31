namespace MRS.Core
{
    /// <summary>
    /// 本地化壳子（任务 J · 多语言预留）。
    ///
    /// 所有面向玩家的文案都从 <see cref="Get"/> 取，不要再在业务代码里硬编码中文字符串——
    /// 这样未来接 Unity Localization 包时，只需在内部把"直接返回 fallback"换成"查翻译表"，
    /// 所有调用点零改动。
    ///
    /// 【当前为占位实现】未接入任何翻译表，<see cref="Get"/> 直接返回 fallback（即当前的中文原文）。
    /// 因此现在写代码不会报错，也不会改变任何现有表现；真正的多语言表是未来的事。
    /// </summary>
    public static class L
    {
        /// <summary>
        /// 取 key 的本地化文本。
        /// 当前实现：直接返回 fallback（未配置翻译表）。
        /// 未来实现：命中翻译表则返回译文，未命中返回 fallback。
        /// </summary>
        /// <param name="key">文案键，全工程唯一，建议用模块前缀，如 "hint_interact" / "ui_save_title"。</param>
        /// <param name="fallback">缺省文案（通常是中文原文）。</param>
        public static string Get(string key, string fallback)
        {
            // TODO（接入多语言时）：查 Localization 表，命中返回译文，未命中返回 fallback。
            return fallback;
        }
    }
}
