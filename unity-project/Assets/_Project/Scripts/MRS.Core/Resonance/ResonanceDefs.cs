using System;

namespace MRS.Core.Resonance
{
    /// <summary>
    /// 共鸣对决 —— 玩家行动（心意技能）。
    /// 顺序与设计文档 §5.3 一致。共 7 种，对应 UI 的 7 个行动按钮。
    /// </summary>
    public enum PlayerAction
    {
        Listen = 0,    // 倾听：0 专注，恢复专注 + 获情报
        Empathize = 1, // 共情：1 专注，削心墙，温柔匹配则大幅削
        Speak = 2,     // 直说：2 专注，大幅削心墙，维度不足则激怒（Surge+）
        Evidence = 3,  // 举证：2 专注，破除"偏见/谣言"类
        Guard = 4,     // 守护：2 专注，减免本回合情绪伤害，护同伴
        Imagine = 5,   // 想象：1 专注，改变场景，大幅降 Surge
        Silence = 6,   // 沉默：1 专注，对"谣言/网暴"唯一正解（不回应）
    }

    /// <summary>
    /// 心结体分类（设计文档 §5.4）。共 8 种，每种有自己的机制与正解。
    /// </summary>
    public enum KnotType
    {
        Fear = 0,         // 恐惧：制造幻象降专注；正解 直说+靠近
        Jealousy = 1,     // 嫉妒：复制玩家上回合行动；正解 共情（不比较）
        Prejudice = 2,    // 偏见：只接受旧信息；正解 举证（事实）
        Rumor = 3,        // 谣言：被回应就分裂；正解 沉默
        Despair = 4,      // 绝望：每回合降专注上限；正解 温柔+陪伴+在场NPC好感
        Obsession = 5,    // 执念：每回合修复心墙；正解 守护+归还记忆
        NetViolence = 6,  // 网络暴力（喷子）：不回应才停止增殖；正解 沉默+举证(NPC出面)
        Forgetfulness = 7,// 遗忘：限时说出它的名字；正解 图鉴中的名字
    }

    /// <summary>
    /// 五种心灵维度（设计文档 §6.1）。
    /// ⚠️ 键名红线：英文键固定为 courage/tenderness/knowledge/protection/childlike，index 0–4，
    /// 与 SaveData 一致。禁止 warmth/guardian/gentle 等历史错键。
    /// </summary>
    public enum Dimension
    {
        Courage = 0,     // courage   勇气
        Tenderness = 1,  // tenderness 温柔
        Knowledge = 2,   // knowledge  知识
        Protection = 3,  // protection 守护
        Childlike = 4,   // childlike  童心
    }

    /// <summary>战斗结局。无死亡：Collapsed 表示"梦境崩塌、醒来"，次日可再来（设计文档 §5.5）。</summary>
    public enum BattleStatus
    {
        Ongoing = 0,
        Resonated = 1,   // 共鸣达成（胜利）
        Collapsed = 2,   // 梦境崩塌（失败，非死亡）
    }

    /// <summary>心墙可见词语（设计文档 §5.2：厚 / 裂了 / 松动 / 敞开）。</summary>
    public enum WallState
    {
        Thick,    // 厚
        Cracked,  // 裂了
        Loose,    // 松动
        Open,     // 敞开（将解）
    }

    /// <summary>
    /// 玩家心灵维度（纯逻辑副本，刻意不耦合 SaveData，便于单元测试）。
    /// 后续可加一个从 SaveData 同步的桥接方法。
    /// </summary>
    public struct MindDimensions
    {
        public int Courage;
        public int Tenderness;
        public int Knowledge;
        public int Protection;
        public int Childlike;

        public int this[Dimension dim]
        {
            get
            {
                switch (dim)
                {
                    case Dimension.Courage: return Courage;
                    case Dimension.Tenderness: return Tenderness;
                    case Dimension.Knowledge: return Knowledge;
                    case Dimension.Protection: return Protection;
                    default: return Childlike;
                }
            }
            set
            {
                switch (dim)
                {
                    case Dimension.Courage: Courage = value; break;
                    case Dimension.Tenderness: Tenderness = value; break;
                    case Dimension.Knowledge: Knowledge = value; break;
                    case Dimension.Protection: Protection = value; break;
                    default: Childlike = value; break;
                }
            }
        }
    }

    /// <summary>心结体行为谓词（写死的规则集中地，便于单测与复用）。</summary>
    public static class ResonanceKnots
    {
        /// <summary>
        /// 谣言 / 网络暴力：被"回应"就分裂 / 增殖；沉默使其停止复制。
        /// 这是设计文档 §5.4 明确写死的特性，正解=沉默。
        /// </summary>
        public static bool ReplicatesOnResponse(KnotType k)
            => k == KnotType.Rumor || k == KnotType.NetViolence;

        /// <summary>需要"说出名字"限时机制的心结（遗忘）。</summary>
        public static bool HasNameTimer(KnotType k) => k == KnotType.Forgetfulness;
    }

    /// <summary>中文词映射，供 UI 与日记使用。</summary>
    public static class ResonanceWords
    {
        public static string Wall(WallState s) => s switch
        {
            WallState.Thick => "厚",
            WallState.Cracked => "裂了",
            WallState.Loose => "松动",
            WallState.Open => "敞开",
            _ => "?",
        };

        /// <summary>Surge（情绪强度）的可见词语，按烈度分档。</summary>
        public static string Surge(int surge) => surge <= 1 ? "平静"
            : surge <= 3 ? "起伏"
            : surge <= 5 ? "汹涌"
            : "失控";

        public static string Action(PlayerAction a) => a switch
        {
            PlayerAction.Listen => "倾听",
            PlayerAction.Empathize => "共情",
            PlayerAction.Speak => "直说",
            PlayerAction.Evidence => "举证",
            PlayerAction.Guard => "守护",
            PlayerAction.Imagine => "想象",
            PlayerAction.Silence => "沉默",
            _ => "?",
        };

        public static string Knot(KnotType k) => k switch
        {
            KnotType.Fear => "恐惧",
            KnotType.Jealousy => "嫉妒",
            KnotType.Prejudice => "偏见",
            KnotType.Rumor => "谣言",
            KnotType.Despair => "绝望",
            KnotType.Obsession => "执念",
            KnotType.NetViolence => "网络暴力",
            KnotType.Forgetfulness => "遗忘",
            _ => "?",
        };

        /// <summary>
        /// 心结的稳定存档 id（写进 SaveData.resolvedKnots）。
        /// 命名遵循数据字典 §"心结体 knot_{type}"（如 knot_obsession），
        /// 与美术 id / 图鉴 id 同一套约定，便于将来跨系统引用。
        /// 用枚举名小写而非中文显示名：显示名会随本地化变动，存档 id 必须稳定。
        /// </summary>
        public static string KnotId(KnotType k) => "knot_" + k.ToString().ToLowerInvariant();

        /// <summary>
        /// 开局时告诉玩家"它到底是什么机制"。
        ///
        /// 【为什么必须有这一句】
        /// 非暴力对决的全部乐趣在于"看懂它，然后选择正确的方式"。
        /// 不给规律，玩家只能乱按；而执念的规律（每回合自我修复）看不见的话，
        /// 玩家会得出"这战斗坏掉了"的结论 —— 实际上是他一直在做无效的事。
        /// </summary>
        public static string KnotHint(KnotType k) => k switch
        {
            KnotType.Obsession =>
                "它每回合都会把心墙重新缠紧。护住它想缠的东西，再把记忆还给它。",
            KnotType.Rumor =>
                "你越回应它，它分裂得越多。不接话，它才会散。",
            KnotType.NetViolence =>
                "它靠你的回应增殖。沉默，等能出面的人来。",
            KnotType.Prejudice =>
                "它只认旧信息，共情没用。拿出事实。",
            KnotType.Despair =>
                "它每回合让你的专注上限更低。温柔地陪着它，别硬碰。",
            KnotType.Forgetfulness =>
                "它正在被遗忘。在它消失前，说出它的名字。",
            KnotType.Jealousy =>
                "它在学你的上一回合。不与它比较，它就失去燃料。",
            KnotType.Fear =>
                "它用幻象消耗你的专注。直说真话，靠近它。",
            _ => string.Empty,
        };

        /// <summary>
        /// 僵持提示：连续几回合心墙都没降时给的一句引导。
        ///
        /// 【为什么需要】
        /// 用错方法时，执念不会杀死你，也不会让你赢——它只会僵在那里。
        /// 玩家看不出自己在做无效功，会以为程序卡死。这句话是唯一的出口。
        /// </summary>
        public static string StallHint(KnotType k) => k switch
        {
            KnotType.Obsession =>
                "藤蔓又缠回去了——硬碰没有用。试着用「守护」护住它所缠之物，或用「举证」把记忆还给它。",
            KnotType.Rumor =>
                "黑雾还在变多。别再回应它了。",
            _ => "心墙没有松动。换个方式试试。",
        };
    }

    /// <summary>
    /// 战斗起始配置。不同心结给出不同初始数值（倾向取自设计文档 §5.2 / §5.4）。
    /// 全部可覆写，便于策划调参；纯数据，不影响规则。
    /// </summary>
    public struct ResonanceConfig
    {
        public int Wall;
        public int Surge;
        public int Focus;
        public int FocusMax;
        public int Copies;

        public static ResonanceConfig For(KnotType knot)
        {
            var c = new ResonanceConfig
            {
                Wall = 10,
                Surge = 2,
                Focus = 6,
                FocusMax = 10,
                Copies = ResonanceKnots.ReplicatesOnResponse(knot) ? 3 : 1,
            };

            switch (knot)
            {
                case KnotType.Obsession:     c.Wall = 12; c.Surge = 2; break;
                case KnotType.Despair:       c.Wall = 8;  c.Surge = 1; break;
                case KnotType.Rumor:         c.Wall = 6;  c.Surge = 3; c.Copies = 3; break;
                case KnotType.NetViolence:   c.Wall = 6;  c.Surge = 3; c.Copies = 3; break;
                case KnotType.Forgetfulness: c.Wall = 6;  c.Surge = 1; break;
            }
            return c;
        }
    }

    /// <summary>
    /// 共鸣对决可调参数（设计文档 §5.2 / §5.3 的数值意图的具象化）。
    /// 集中为常量，便于单测断言与策划调优。
    /// </summary>
    public static class ResonanceTuning
    {
        // —— 专注（我方资源）——
        public const int ListenFocusGain = 2;       // 倾听恢复专注
        public const int FocusRegenPerTurn = 1;     // 每回合基础恢复

        // —— 共情 ——
        public const int EmpathizeCost = 1;
        public const int EmpathizeBaseReduce = 2;       // 不匹配时削心墙（>=1 才有"我在推进"的手感）
        public const int EmpathizeMatchedReduce = 3;    // 温柔匹配时大幅削

        // —— 直说 ——
        public const int SpeakCost = 2;
        public const int SpeakMatchedReduce = 4;        // 维度足够时大幅削
        public const int SpeakSurgePenalty = 3;         // 维度不足激怒（Surge+）

        // —— 举证 ——
        public const int EvidenceCost = 2;
        public const int EvidenceGeneralReduce = 1;     // 对一般心结弱
        public const int EvidenceVsFalsehoodReduce = 5; // 对偏见/谣言类强（破除）

        // —— 守护 ——
        public const int GuardCost = 2;
        public const int GuardDamageReduction = 3;          // 减免本回合情绪伤害（基础）
        public const int GuardDamageReductionMatched = 4;   // 守护维度达标时的伤害减免（R2 加成）
        // 注：对执念的削墙量 ObsessionGuardReduce 固定，不随维度加成（正解不设门槛）。

        // —— 想象 ——
        public const int ImagineCost = 1;
        public const int ImagineSurgeReduce = 4;            // 大幅降 Surge（基础）
        public const int ImagineSurgeReduceMatched = 5;     // 童心维度达标时的 Surge 降幅（R2 加成）

        // —— 沉默 ——
        public const int SilenceCost = 1;

        // —— 维度匹配阈值 ——
        public const int DimensionMatchThreshold = 2;   // 维度达到此值算"匹配"

        // —— 敌人被动（按 Surge 烈度缩放）——
        public const int FearFocusDrainBase = 1;        // 恐惧：降专注
        // —— 执念（正解 = 守护 + 归还记忆）——
        public const int ObsessionRepairBase = 1;       // 执念：修复心墙
        public const int ObsessionGuardReduce = 3;      // 守护：护住它所缠之物 → 削墙（不设维度门槛）
        public const int MemoryReturnReduce = 4;        // 归还记忆：对执念的举证 → 大幅削墙
        public const int StallTurnsPerWeaken = 3;       // 每僵持这么多回合，执念的修复 -1（藤蔓也会累）
        public const int DespairFocusMaxDrainBase = 1;  // 绝望：降专注上限
        public const int EnemyBaseSurgeDamage = 1;      // 通用情绪伤害（专注）

        // —— 谣言 / 网暴 ——
        public const int RumorSplitCap = 64;            // 副本上限，防溢出
        public const int RumorDissipateOnSilence = 1;   // 沉默时副本 -1

        // —— 遗忘 ——
        public const int ForgetfulnessDefaultTurns = 4; // 说出名字的限时回合
        public const int ForgetfulnessNameReduce = 6;   // 说出名字直接击碎心墙
    }
}
