using System;
using System.Text;
using MRS.Core.Save;

namespace MRS.Core.Dialogue
{
    /// <summary>
    /// 主角占位符运行时替换引擎（TG-DEV-07 / WP-C）。
    ///
    /// 设计上游：docs/10-核心设计/05-主角自定义与开局流程.md §5：
    ///   {PLY_NAME} / {PLY_PRONOUN} / {PLY_PRONOUN_O} / {PLY_POSSESSIVE}
    /// 三条硬规则：本地化原文只写占位符；替换结果不进存档；speaker 不写玩家姓名。
    ///
    /// 【本轮边界】只提供替换能力与显示层接线。正式第一章剧情资产中没有任何 PLY 占位符，
    /// 因此「替换能力已实现」不等于「实际剧情内容已接入」；向冻结正典写入占位符需单独裁决。
    /// </summary>
    public static class PlayerDialogueTextResolver
    {
        public const string NameToken = "{PLY_NAME}";
        public const string PronounToken = "{PLY_PRONOUN}";
        public const string PronounObjectiveToken = "{PLY_PRONOUN_O}";
        public const string PossessiveToken = "{PLY_POSSESSIVE}";

        private static readonly string[] ZhNominative = { "TA", "她", "他" };
        private static readonly string[] ZhObjective = { "TA", "她", "他" };
        private static readonly string[] ZhPossessive = { "TA 的", "她的", "他的" };
        private static readonly string[] EnNominative = { "they", "she", "he" };
        private static readonly string[] EnObjective = { "them", "her", "him" };
        private static readonly string[] EnPossessive = { "their", "her", "his" };

        /// <summary>默认本地化适配：只从 L.Get 取译文，未命中回退中文。</summary>
        private static string DefaultLocalize(string key, string fallback) => L.Get(key, fallback);

        public static string Resolve(string text, SaveData save, string locale = "zh-CN") =>
            Resolve(text, save?.playerName, save?.playerPronoun, locale);

        public static string Resolve(
            string text, SaveData save, string locale, Func<string, string, string> localize) =>
            Resolve(text, save?.playerName, save?.playerPronoun, locale, localize);

        public static string Resolve(
            string text, string playerName, string pronoun,
            string locale = "zh-CN", Func<string, string, string> localize = null)
        {
            if (text == null) return "";
            if (text.Length == 0) return text;

            var get = localize ?? DefaultLocalize;
            int index = PlayerCustomizationCatalog.PronounKeyIndex(pronoun);
            bool en = PlayerNameRules.IsEnglishLocale(locale);

            string name = string.IsNullOrWhiteSpace(playerName)
                ? get("PLY_NAME_FALLBACK", PlayerCustomizationCatalog.FallbackName)
                : playerName;
            string nom = get("PLY_PRONOUN_" + index,
                en ? EnNominative[index] : ZhNominative[index]);
            string obj = get("PLY_PRONOUN_O_" + index,
                en ? EnObjective[index] : ZhObjective[index]);
            string poss = get("PLY_POSSESSIVE_" + index,
                en ? EnPossessive[index] : ZhPossessive[index]);

            var sb = new StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];

                // 转义：{{ 与 }} 输出一个字面花括号，且内部内容不再参与替换。
                // 因此 {{PLY_NAME}} 的显示结果是原文 {PLY_NAME}。
                if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
                {
                    sb.Append('{');
                    i += 2;
                    continue;
                }
                if (c == '}' && i + 1 < text.Length && text[i + 1] == '}')
                {
                    sb.Append('}');
                    i += 2;
                    continue;
                }

                if (c == '{')
                {
                    int close = text.IndexOf('}', i + 1);
                    if (close > i + 1)
                    {
                        string token = text.Substring(i, close - i + 1);
                        string replacement = ReplaceToken(token, name, nom, obj, poss);
                        if (replacement != null)
                        {
                            // 替换值整段追加，绝不重新扫描：玩家姓名里的 { } 不会被二次展开。
                            sb.Append(replacement);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static string ReplaceToken(string token, string name, string nom, string obj, string poss)
        {
            switch (token)
            {
                case NameToken: return name;
                case PronounToken: return nom;
                case PronounObjectiveToken: return obj;
                case PossessiveToken: return poss;
                default: return null; // 未知标记整段原样保留，绝不造成文本丢失
            }
        }
    }
}
