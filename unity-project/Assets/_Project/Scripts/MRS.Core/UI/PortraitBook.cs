using System.Collections.Generic;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 对话立绘寻址器：把 <see cref="DialogueUI.PortraitResolver"/> 这个预留空委托接上真实 Resources 资产。
    ///
    /// 【为什么不改 DialogueUI】
    /// PortraitResolver 是 public static Func&lt;string, Sprite&gt;，其注释已写明
    /// 「外部订阅此委托即可让对话框自动显示对应立绘」。本类只负责赋值，UI 一行不改：
    /// 返回 null 时槽位隐藏、排版回退到纯文本，与接入前逐像素一致（零回归）。
    ///
    /// 【资源命名】Assets/_Project/Data/Resources/Portraits/chr_{character}_{emotion}.png
    /// character: protagonist / xiaoman / xiaodeng / laozhou / mother / boss / aying；emotion: neutral / sad / happy
    ///
    /// 【表情来源（只读取证结论）】
    /// DialogueNode 只有 portraitId，没有 emotion 字段；DialogueUI.RefreshPortrait 传的也只有
    /// node.speaker（中文名），不是 portraitId。因此情绪由剧情侧显式调用
    /// <see cref="SetEmotion"/> 驱动，未设置一律 neutral。将来 CSV 增加 emotion 列时，
    /// 只需在 DialogueRunner 推进节点处调一次 SetEmotion，本类与 UI 都无需改动。
    ///
    /// 【容错】找不到资产返回 null 并告警，绝不抛异常；speaker 为旁白/未知角色同样返回 null。
    /// </summary>
    public static class PortraitBook
    {
        private const string ResourceFolder = "Portraits/";

        public const string EmotionNeutral = "neutral";
        public const string EmotionSad = "sad";
        public const string EmotionHappy = "happy";

        private const string CharProtagonist = "protagonist";
        private const string CharXiaoman = "xiaoman";
        private const string CharXiaodeng = "xiaodeng";
        private const string CharLaozhou = "laozhou";
        private const string CharMother = "mother";
        private const string CharBoss = "boss";
        private const string CharAying = "aying";

        /// <summary>speaker（中文名）与数据里既有 portraitId 口径的并集映射。</summary>
        /// 第一章 CSV 有台词的 9 类 speaker 中：主角/小满/小灯/老周 有立绘；
        /// 旁白、空 speaker 本就无名无脸；小李/执念藤仍列为后续候选。
        /// 小灯、老周于 2026-11-15 补齐三表情（440×600，手绘淡彩绘本风，对齐小满立绘）。
        /// 母亲/老板/阿萤于 2026-11-18 补齐 neutral 立绘（同规格同画风）；阿萤/老板在第一章也有台词，
        /// 同一 speaker 名两章通用。邻座（长途车一次性问话、无设定）不立绘，纯文本回退。
        /// 未知 speaker 返回 null → 槽位隐藏，排版回退纯文本（零回归）。
        private static readonly Dictionary<string, string> SpeakerMap =
            new Dictionary<string, string>(System.StringComparer.Ordinal)
            {
                { "主角", CharProtagonist },
                { "小满", CharXiaoman },
                { "npc_xiaoman", CharXiaoman },
                { "xiaoman", CharXiaoman },     // NpcRecord.portraitId 短名（TG-WB-NPC-07）
                { "小灯", CharXiaodeng },
                { "老周", CharLaozhou },
                { "npc_laoyi", CharLaozhou },   // CSV 里老周行的 portraitId，兼容 ResolvePortrait 显式调用
                { "laoyi", CharLaozhou },       // NpcRecord.portraitId 短名（TG-WB-NPC-07）
                { "母亲", CharMother },
                { "老板", CharBoss },
                { "阿萤", CharAying },
            };

        private static readonly Dictionary<string, string> CurrentEmotion =
            new Dictionary<string, string>(System.StringComparer.Ordinal);

        private static readonly Dictionary<string, Sprite> Cache =
            new Dictionary<string, Sprite>(System.StringComparer.Ordinal);

        /// <summary>把委托接上。幂等，可在测试 / 批处理脚本里重复调用。</summary>
        public static void Install()
        {
            DialogueUI.PortraitResolver = Resolve;
        }

        // 进 PlayMode 时自动注册（BeforeSceneLoad 保证早于 DialogueUI.Awake）。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoInstall()
        {
            Install();
        }

        /// <summary>某角色当前表情，未设置返回 neutral。</summary>
        public static string EmotionOf(string character)
        {
            string e;
            return CurrentEmotion.TryGetValue(character, out e) ? e : EmotionNeutral;
        }

        /// <summary>切换某角色立绘表情。传 null / 未知值回到 neutral。</summary>
        public static void SetEmotion(string character, string emotion)
        {
            if (string.IsNullOrEmpty(character)) return;
            if (emotion != EmotionSad && emotion != EmotionHappy) emotion = EmotionNeutral;
            CurrentEmotion[character] = emotion;
        }

        /// <summary>清空表情覆盖，回到全 neutral（测试 / 场景切换时用）。</summary>
        public static void ResetEmotions()
        {
            CurrentEmotion.Clear();
        }

        /// <summary>按角色 + 表情拼出资源名。</summary>
        public static string ResourceId(string character, string emotion)
        {
            if (string.IsNullOrEmpty(emotion)) emotion = EmotionOf(character);
            return "chr_" + character + "_" + emotion;
        }

        /// <summary>
        /// DialogueUI.PortraitResolver 的实现。入参是 speaker（中文名），不是 portraitId。
        /// 未知 / 旁白返回 null → 立绘槽位隐藏。
        /// </summary>
        public static Sprite Resolve(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return null;
            string character;
            if (!SpeakerMap.TryGetValue(speaker.Trim(), out character)) return null;
            return Load(ResourceId(character, EmotionOf(character)));
        }

        /// <summary>按 portraitId / 完整资源名直接取图，供剧情侧显式指定表情。</summary>
        public static Sprite ResolvePortrait(string portraitId, string emotion = null)
        {
            if (string.IsNullOrEmpty(portraitId)) return null;
            string id = portraitId.Trim();
            if (id.StartsWith("chr_")) return Load(id);
            string character;
            if (!SpeakerMap.TryGetValue(id, out character)) return null;
            return Load(ResourceId(character, emotion));
        }

        private static Sprite Load(string id)
        {
            Sprite s;
            if (Cache.TryGetValue(id, out s)) return s;
            s = Resources.Load<Sprite>(ResourceFolder + id);
            if (s == null)
                Debug.LogWarning("[PortraitBook] 找不到立绘 Resources/" + ResourceFolder + id);
            Cache[id] = s;
            return s;
        }
    }
}
