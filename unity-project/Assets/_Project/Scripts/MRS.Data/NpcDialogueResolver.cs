using System;
using System.Collections.Generic;

namespace MRS.Data
{
    /// <summary>
    /// NPC 对话数据解析/映射器（TG-WB-NPC-07）。
    ///
    /// 【职责】把第一章对话节点的三种口径 —— speaker（中文显示名 / npc id）、
    /// 对话侧 portraitId（npc id）、NpcRecord.portraitId（短名）—— 统一解析到同一条
    /// <see cref="NpcRecord"/>，并向 UI 提供「显示名」与「头像标识」。
    ///
    /// 【不做的事（边界）】
    /// - 不加载资产：没有 AssetDatabase / Resources.Load / 文件系统路径；
    ///   记录由外部构造时注入，谁注入由宿主决定（场景引用 / Addressables 等）。
    /// - 不是单例，不自动扫描，不缓存全局状态。
    /// - 不读取 / 复制 / 改写 <c>initialHearts</c>，不参与玩家五维、战斗或剧情条件。
    /// - 不修改传入的 NpcRecord。
    ///
    /// 【确定性】同一份注入集合得到同一结果；重复 id 时「先到者胜」并记入
    /// <see cref="DuplicateIds"/>，不静默覆盖、不抛异常。
    ///
    /// 【安全降级】未知 id / 空 speaker / 无效 portraitId 一律返回 false + null，
    /// 由调用方沿用既有显示文本或隐藏头像槽位（零回归）。
    /// </summary>
    public sealed class NpcDialogueResolver
    {
        private readonly Dictionary<string, NpcRecord> _byId =
            new Dictionary<string, NpcRecord>(StringComparer.Ordinal);

        private readonly Dictionary<string, NpcRecord> _bySpeaker =
            new Dictionary<string, NpcRecord>(StringComparer.Ordinal);

        private readonly Dictionary<string, NpcRecord> _byPortraitId =
            new Dictionary<string, NpcRecord>(StringComparer.Ordinal);

        private readonly List<string> _duplicateIds = new List<string>();
        private readonly List<NpcRecord> _records = new List<NpcRecord>();

        /// <summary>成功建立索引的记录数（重复 id 的后来者不计入）。</summary>
        public int Count { get { return _records.Count; } }

        /// <summary>构造时发现重复 id 的列表（按发现顺序，去重）。</summary>
        public IList<string> DuplicateIds { get { return _duplicateIds; } }

        /// <summary>
        /// 用外部注入的 NpcRecord 集合构造解析器。允许 null / 含 null 元素；
        /// 无效元素被跳过，不抛异常。
        /// </summary>
        public NpcDialogueResolver(IEnumerable<NpcRecord> records)
        {
            if (records == null) return;

            foreach (var record in records)
            {
                if (record == null) continue;

                string id = Norm(record.id);
                if (id == null) continue; // 无 id 的记录无法建立确定性映射，跳过

                // 重复 id：先到者胜，记录冲突，后来者完全不进索引。
                if (_byId.ContainsKey(id))
                {
                    if (!_duplicateIds.Contains(id)) _duplicateIds.Add(id);
                    continue;
                }

                _records.Add(record);
                _byId.Add(id, record);

                string speaker = Norm(record.displayName);
                if (speaker != null && !_bySpeaker.ContainsKey(speaker))
                    _bySpeaker.Add(speaker, record);

                string portrait = Norm(record.portraitId);
                if (portrait != null && !_byPortraitId.ContainsKey(portrait))
                    _byPortraitId.Add(portrait, record);
            }
        }

        /// <summary>按完整 npc id 精确解析（如 npc_xiaoman）。</summary>
        public bool TryResolveById(string npcId, out NpcRecord record)
        {
            record = null;
            string key = Norm(npcId);
            if (key == null) return false;
            return _byId.TryGetValue(key, out record) && record != null;
        }

        /// <summary>
        /// 按 speaker 解析：先按 npc id，再按显示名。
        /// 这样 speaker="npc_xiaoman" 与 speaker="小满" 都落到同一条记录。
        /// </summary>
        public bool TryResolveBySpeaker(string speaker, out NpcRecord record)
        {
            record = null;
            string key = Norm(speaker);
            if (key == null) return false;
            if (_byId.TryGetValue(key, out record) && record != null) return true;
            return _bySpeaker.TryGetValue(key, out record) && record != null;
        }

        /// <summary>
        /// 按对话侧 portraitId 解析：对话资产里存的是 npc id（npc_xiaoman），
        /// 也兼容短名（xiaoman）。两条索引分开查，**不假定两者相同**。
        /// </summary>
        public bool TryResolveByPortrait(string portraitRef, out NpcRecord record)
        {
            record = null;
            string key = Norm(portraitRef);
            if (key == null) return false;
            if (_byId.TryGetValue(key, out record) && record != null) return true;
            return _byPortraitId.TryGetValue(key, out record) && record != null;
        }

        /// <summary>
        /// 解析应在名字栏显示的文本。
        ///
        /// 【优先级】只有 speaker 本身是 npc id 时才用 NpcRecord.displayName 替换；
        /// speaker 已经是正确显示名（如「小满」）时返回 false，调用方保留现有文本，
        /// 不覆盖本地化结果。旁白 / 主角 / 未知角色无 NpcRecord，同样返回 false。
        /// </summary>
        public bool TryGetDisplayName(string speaker, string portraitId, out string displayName)
        {
            displayName = null;
            NpcRecord record;
            if (!TryResolveById(speaker, out record)) return false; // 仅 id 口径才换名
            if (string.IsNullOrWhiteSpace(record.displayName)) return false;
            displayName = record.displayName;
            return true;
        }

        /// <summary>
        /// 解析应交给 PortraitBook 的头像标识。
        ///
        /// 【来源】始终取 NpcRecord.portraitId 字段本身（短名，如 xiaoman），
        /// 绝不把 npc id 当头像标识，也不假定两者相等。
        /// 【匹配顺序】对话侧 portraitId → speaker；两者都为空 / 无匹配 / 记录头像标识
        /// 无效时返回 false，调用方沿用旧路径或隐藏头像槽位。
        /// </summary>
        public bool TryGetPortraitKey(string speaker, string portraitId, out string portraitKey)
        {
            portraitKey = null;
            NpcRecord record;
            if (!TryResolveByPortrait(portraitId, out record) &&
                !TryResolveBySpeaker(speaker, out record))
                return false;

            string key = Norm(record.portraitId);
            if (key == null) return false;
            portraitKey = key;
            return true;
        }

        private static string Norm(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }
    }
}
