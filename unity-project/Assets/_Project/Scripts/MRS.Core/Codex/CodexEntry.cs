using MRS.Core.Assets;
using UnityEngine;

namespace MRS.Core.Codex
{
    /// <summary>
    /// 图鉴条目分类。
    /// 图鉴（Ledger）= 人的图鉴；科普手账（Note）= 生命/动物/植物/天文/环境 五类。
    /// </summary>
    public enum CodexCategory
    {
        Ledger,
        Note,
    }

    /// <summary>图鉴条目子类（仅 Ledger 用）。顺序即书页内的展示顺序。</summary>
    public enum LedgerKind
    {
        SurfaceDream,
        TrueDream,
        Regret,
        Secret,
        Timeline,
    }

    /// <summary>科普手账五大类（UI 规范 §2）。</summary>
    public enum NoteCategory
    {
        Life,
        Animal,
        Plant,
        Astronomy,
        Environment,
    }

    /// <summary>
    /// 图鉴条目内容定义。作为 ScriptableObject 资产，放在 <c>Resources/Codex</c> 下被
    /// <see cref="CodexLibrary"/> 统一加载。
    ///
    /// 【为什么用 SO 而不是写进对话资产】
    /// 一条图鉴可能被多处引用（对话收集、共鸣对决举证、成就），
    /// 且要被作者逐条在 Inspector 里填标题/正文/分类。SO 是最自然的「可复用内容资产」。
    ///
    /// 【为什么存 npcId/npcName 而不是引用 NpcRecord】
    /// 去耦：图鉴库不依赖 NPC 数据层；作者填两条字符串即可，改名 NPC 也不会让老存档失效。
    /// </summary>
    [CreateAssetMenu(fileName = "CodexEntry", menuName = "MRS/Codex条目")]
    public class CodexEntry : ScriptableObject, IAddressableAsset
    {
        [Header("标识")]
        [Tooltip("稳定 id。对话节点的 collectCodexId 与本条对应。改名会让已解锁记录失效。")]
        public string id;

        /// <summary><see cref="IAddressableAsset"/> 桥接：图鉴 address 即条目 id。</summary>
        public string AssetAddress => id;

        [Tooltip("图鉴 / 科普手账")]
        public CodexCategory category;

        [Header("内容")]
        public string title;

        [Tooltip("标题本地化 Key。留空时 UI 回退到 title 中文原文。")]
        public string titleLocKey = "";

        [TextArea(3, 8)]
        public string body;

        [Tooltip("正文本地化 Key。留空时 UI 回退到 body 中文原文。")]
        public string bodyLocKey = "";

        [Header("图鉴（人物）")]
        [Tooltip("所属 NPC 的稳定 id，用于按人分组")]
        public string npcId;

        [Tooltip("所属 NPC 的显示名（去耦：不引用 NpcRecord）")]
        public string npcName;

        [Tooltip("该条目在人物书页里的子类")]
        public LedgerKind ledgerKind;

        [Header("科普手账")]
        public NoteCategory noteCategory;

        [Header("未解锁 / 占位")]
        [TextArea(1, 2)]
        [Tooltip("条目未解锁时书页上显示的剪影提示（如「完成共鸣对决后揭晓」）")]
        public string unlockHint;

        [Tooltip("永恒空缺：人物已离世，不做假填充（UI 显示肃穆占位，UI 规范 §7.2）")]
        public bool eternallyAbsent;

        /// <summary>运行时由 <see cref="CodexLibrary"/> 标记：该 id 在图鉴库中无定义。</summary>
        [System.NonSerialized] public bool isUnknown;

        public static string KindLabel(LedgerKind kind) => kind switch
        {
            LedgerKind.SurfaceDream => "表层愿望",
            LedgerKind.TrueDream => "真实梦想",
            LedgerKind.Regret => "遗憾",
            LedgerKind.Secret => "秘密",
            LedgerKind.Timeline => "时间线",
            _ => "条目",
        };

        public static string NoteLabel(NoteCategory note) => note switch
        {
            NoteCategory.Life => "生命",
            NoteCategory.Animal => "动物",
            NoteCategory.Plant => "植物",
            NoteCategory.Astronomy => "天文",
            NoteCategory.Environment => "环境",
            _ => "科普",
        };

        /// <summary>书页内图鉴子类展示的固定顺序（表层→真实→遗憾→秘密→时间线）。</summary>
        public static readonly LedgerKind[] LedgerOrder =
        {
            LedgerKind.SurfaceDream,
            LedgerKind.TrueDream,
            LedgerKind.Regret,
            LedgerKind.Secret,
            LedgerKind.Timeline,
        };
    }
}
