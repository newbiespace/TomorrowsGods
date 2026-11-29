using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MRS.Core.Save
{
    /// <summary>
    /// 主角自定义的数据契约（TG-DEV-07 / WP-C）。
    ///
    /// 设计上游：docs/10-核心设计/05-主角自定义与开局流程.md（CHAR-01 v1.0，执行基准）。
    /// 本类只实现该文档已经明确的规则；未裁决项（代词字符串编码、脏词库、形象资源、
    /// 开局入口）以显式常量/空集合/待接入标记保留，不自行扩写正典。
    ///
    /// 【持久化事实】三个字段早已存在于 SaveData v2，schemaVersion 仍为 3：
    ///   playerName / playerPronoun / avatarId，均为 string，默认 ""。
    /// 本轮不新增 SaveData 字段、不升级 schema、不改迁移链。
    /// </summary>
    public static class PlayerCustomizationCatalog
    {
        /// <summary>持久化空串 = 玩家未设置。UI 回退值不得自动写回存档。</summary>
        public const string UnsetValue = "";

        /// <summary>姓名未设置时的界面回退显示（CHAR-01 §2.1）。</summary>
        public const string FallbackName = "阿禾";

        /// <summary>代词未设置时的界面回退显示（CHAR-01 §2.2）。</summary>
        public const string FallbackPronounDisplay = "TA";

        /// <summary>外观未设置时的界面回退标识（CHAR-01 §2.3）。</summary>
        public const string FallbackAvatarId = "chr_player_a";

        /// <summary>4 套预设外观 id（CHAR-01 §2.3）。资源当前尚未落盘，只登记数据契约。</summary>
        public static readonly string[] AvatarIds =
        {
            "chr_player_a",
            "chr_player_b",
            "chr_player_c",
            "chr_player_d",
        };

        /// <summary>代词规范值。空串是「不说」的持久化值，不写入 she/he。</summary>
        public static readonly string[] PronounValues = { UnsetValue, "she", "he" };

        /// <summary>代词值 → 本地化 Key 后缀（CHAR-01 §5.2 的 0/1/2）。</summary>
        public static int PronounKeyIndex(string value)
        {
            string normalized;
            bool ok = PlayerPronounCodes.TryNormalize(value, out normalized);
            if (!ok) return 0;
            if (normalized == "she") return 1;
            return normalized == "he" ? 2 : 0;
        }

        public static bool IsValidAvatarId(string avatarId, bool allowUnset = true)
        {
            if (string.IsNullOrWhiteSpace(avatarId)) return allowUnset;
            string id = avatarId.Trim().ToLowerInvariant();
            for (int i = 0; i < AvatarIds.Length; i++)
                if (AvatarIds[i] == id) return true;
            return false;
        }

        /// <summary>把外部可能的别名归一到规范 id；无法识别时返回 null。</summary>
        public static string NormalizeAvatarId(string avatarId)
        {
            if (string.IsNullOrWhiteSpace(avatarId)) return UnsetValue;
            string id = avatarId.Trim().ToLowerInvariant();
            for (int i = 0; i < AvatarIds.Length; i++)
                if (AvatarIds[i] == id) return AvatarIds[i];
            return null;
        }

        public static string DisplayName(string persistedName) =>
            string.IsNullOrWhiteSpace(persistedName) ? FallbackName : persistedName;

        public static string DisplayAvatarId(string persistedAvatarId)
        {
            if (string.IsNullOrWhiteSpace(persistedAvatarId)) return FallbackAvatarId;
            return IsValidAvatarId(persistedAvatarId)
                ? NormalizeAvatarId(persistedAvatarId)
                : FallbackAvatarId;
        }
    }

    /// <summary>
    /// 代词持久化值的兼容映射。规范存储值是 <c>""</c> / <c>"she"</c> / <c>"he"</c>；
    /// 同时接受文档中的本地化 Key 后缀与中文字面值，方便旧数据或工具写入时平滑收敛。
    ///
    /// 【待裁决】CHAR-01 §2.2 明确「具体编码待正式裁决」。此处只做最小兼容实现，
    /// 不改变剧情因果、不新增正典台词；正式编码若改为别的值，只需扩展本映射。
    /// </summary>
    public static class PlayerPronounCodes
    {
        public static bool TryNormalize(string value, out string normalized)
        {
            normalized = PlayerCustomizationCatalog.UnsetValue;
            if (string.IsNullOrWhiteSpace(value)) return true;

            string token = value.Trim();
            switch (token)
            {
                case "0":
                case "TA":
                case "ta":
                case "they":
                case "them":
                case "不说":
                    normalized = PlayerCustomizationCatalog.UnsetValue;
                    return true;

                case "1":
                case "she":
                case "her":
                case "PLY_PRONOUN_1":
                case "她":
                    normalized = "she";
                    return true;

                case "2":
                case "he":
                case "him":
                case "PLY_PRONOUN_2":
                case "他":
                    normalized = "he";
                    return true;

                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// 姓名合法性规则（CHAR-01 §2.1）：2–8 个字符（en Locale 放宽到 16），
    /// 中日韩表意文字 / 拉丁字母 / 空格，禁 emoji、控制字符、尖括号与数字标点。
    ///
    /// 【待裁决】「脏字白名单」词库未提供，默认空集合；调用方可注入词库，
    /// 本轮不擅自编写任何屏蔽词内容。
    /// </summary>
    public static class PlayerNameRules
    {
        public const int MinLength = 2;
        public const int MaxLengthZh = 8;
        public const int MaxLengthEn = 16;

        public static bool IsEnglishLocale(string locale) =>
            !string.IsNullOrEmpty(locale)
            && locale.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase);

        public static int MaxLength(string locale) => IsEnglishLocale(locale) ? MaxLengthEn : MaxLengthZh;

        /// <summary>
        /// 归一化并校验。空值始终合法（= 玩家跳过，持久化保持 ""）。
        /// 全角/半角走 Unicode FormKC；计数按文本元素，代理对算一个字符。
        /// </summary>
        public static bool TryNormalize(
            string raw, string locale, ICollection<string> blockedTerms,
            out string normalized, out string error)
        {
            normalized = PlayerCustomizationCatalog.UnsetValue;
            error = null;

            if (raw == null) return true;

            string value;
            try { value = raw.Normalize(NormalizationForm.FormKC); }
            catch (ArgumentException) { value = raw; }
            value = value.Trim();

            if (value.Length == 0) return true;

            int length = TextElementCount(value);
            int max = MaxLength(locale);
            if (length < MinLength)
            {
                error = "姓名至少需要 " + MinLength + " 个字符";
                return false;
            }
            if (length > max)
            {
                error = "姓名最多 " + max + " 个字符";
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == ' ') continue;

                // 代理项（emoji / 扩展平面符号）不接受；CJK 基本区仍是 BMP 字符。
                if (char.IsSurrogate(c)) { error = "姓名只支持汉字、拉丁字母与空格"; return false; }

                UnicodeCategory category = char.GetUnicodeCategory(c);
                bool letter = category == UnicodeCategory.UppercaseLetter
                              || category == UnicodeCategory.LowercaseLetter
                              || category == UnicodeCategory.TitlecaseLetter
                              || category == UnicodeCategory.OtherLetter;
                if (!letter) { error = "姓名只支持汉字、拉丁字母与空格"; return false; }
            }

            if (blockedTerms != null)
            {
                foreach (string term in blockedTerms)
                {
                    if (!string.IsNullOrEmpty(term)
                        && value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        error = "姓名包含不可用字词";
                        return false;
                    }
                }
            }

            normalized = value;
            return true;
        }

        private static int TextElementCount(string value)
        {
            var enumerator = StringInfo.GetTextElementEnumerator(value);
            int count = 0;
            while (enumerator.MoveNext()) count++;
            return count;
        }
    }

    /// <summary>
    /// 玩家自定义的编辑态草稿。UI 只改草稿，确认时才就地写回现有 SaveData；
    /// 取消则回滚到加载时的快照。绝不 new 一个 SaveData / ScriptableObject 冒充「主角配置」。
    /// </summary>
    public sealed class PlayerCustomizationDraft
    {
        private string _savedName = PlayerCustomizationCatalog.UnsetValue;
        private string _savedPronoun = PlayerCustomizationCatalog.UnsetValue;
        private string _savedAvatarId = PlayerCustomizationCatalog.UnsetValue;

        public string Name { get; private set; } = PlayerCustomizationCatalog.UnsetValue;
        public string Pronoun { get; private set; } = PlayerCustomizationCatalog.UnsetValue;
        public string AvatarId { get; private set; } = PlayerCustomizationCatalog.UnsetValue;

        public string Locale { get; set; } = "zh-CN";
        public ICollection<string> BlockedTerms { get; set; }

        public string NameError { get; private set; } = "";
        public string PronounError { get; private set; } = "";
        public string AvatarError { get; private set; } = "";

        public string PreviewName => PlayerCustomizationCatalog.DisplayName(Name);
        public string PreviewPronounKey =>
            "PLY_PRONOUN_" + PlayerCustomizationCatalog.PronounKeyIndex(Pronoun);
        public string PreviewAvatarId => PlayerCustomizationCatalog.DisplayAvatarId(AvatarId);

        /// <summary>是否存在尚未确认的修改（供 UI 显示提示，不影响存档）。</summary>
        public bool IsDirty =>
            Name != _savedName || Pronoun != _savedPronoun || AvatarId != _savedAvatarId;

        public void LoadFrom(SaveData data)
        {
            _savedName = data?.playerName ?? PlayerCustomizationCatalog.UnsetValue;
            _savedPronoun = data?.playerPronoun ?? PlayerCustomizationCatalog.UnsetValue;
            _savedAvatarId = data?.avatarId ?? PlayerCustomizationCatalog.UnsetValue;
            ResetToSaved();
        }

        public void ResetToSaved()
        {
            Name = _savedName;
            Pronoun = _savedPronoun;
            AvatarId = _savedAvatarId;
            ClearErrors();
        }

        public bool TrySetName(string raw, out string error)
        {
            bool ok = PlayerNameRules.TryNormalize(raw, Locale, BlockedTerms, out string normalized, out error);
            if (ok)
            {
                Name = normalized;
                NameError = "";
            }
            else
            {
                NameError = error ?? "姓名不合法";
            }
            return ok;
        }

        public bool TrySetPronoun(string raw, out string error)
        {
            bool ok = PlayerPronounCodes.TryNormalize(raw, out string normalized);
            if (ok)
            {
                Pronoun = normalized;
                PronounError = "";
                error = "";
            }
            else
            {
                PronounError = "未知代词选项";
                error = PronounError;
            }
            return ok;
        }

        public bool TrySetAvatarId(string raw, out string error)
        {
            string normalized = PlayerCustomizationCatalog.NormalizeAvatarId(raw);
            bool ok = normalized != null;
            if (ok)
            {
                AvatarId = normalized;
                AvatarError = "";
                error = "";
            }
            else
            {
                AvatarError = "未知外观标识";
                error = AvatarError;
            }
            return ok;
        }

        /// <summary>
        /// 就地写回目标存档（不创建新 SaveData）。写前再次全量校验，
        /// 任一字段非法时目标对象保持原样。重复确认幂等。
        /// </summary>
        public bool TryApplyTo(SaveData target, out string error)
        {
            if (target == null)
            {
                error = "没有可写入的存档";
                return false;
            }

            if (!PlayerNameRules.TryNormalize(Name, Locale, BlockedTerms, out string name, out error))
                return false;
            if (!PlayerPronounCodes.TryNormalize(Pronoun, out string pronoun))
            {
                error = "未知代词选项";
                return false;
            }
            string avatar = PlayerCustomizationCatalog.NormalizeAvatarId(AvatarId);
            if (avatar == null)
            {
                error = "未知外观标识";
                return false;
            }

            target.playerName = name;
            target.playerPronoun = pronoun;
            target.avatarId = avatar;

            // 确认成功后才更新「已保存」快照，取消语义因此永远指向最后一次确认值。
            _savedName = name;
            _savedPronoun = pronoun;
            _savedAvatarId = avatar;
            Name = name;
            Pronoun = pronoun;
            AvatarId = avatar;
            ClearErrors();
            error = "";
            return true;
        }

        private void ClearErrors()
        {
            NameError = "";
            PronounError = "";
            AvatarError = "";
        }
    }
}
