using System.Collections.Generic;
using System.Text.RegularExpressions;
using MRS.Core.Assets;
using UnityEngine;

namespace MRS.Core.Dialogue
{
    /// <summary>
    /// 对话图数据容器。作为 ScriptableObject 资产，策划可在 Inspector 编辑，
    /// 也可由 CSV 导入工具批量生成。
    ///
    /// 【为什么用 ScriptableObject 而不是纯 JSON】
    /// 1. 在 Unity 内可直接拖拽引用，改起来快。
    /// 2. 可以用 Editor 工具做可视化节点图。
    /// 3. 版本控制下是文本格式，Git 可 diff。
    ///
    /// 存档里只存 nodeId 字符串，不存本资产引用 —— 改对话不会弄坏老存档。
    /// </summary>
    [CreateAssetMenu(fileName = "DialogueGraph", menuName = "MRS/Dialogue Graph")]
    public class DialogueGraph : ScriptableObject, IAddressableAsset
    {
        [TextArea(2, 4)]
        [Tooltip("剧情备注。给自己看的，不进游戏。")]
        public string authorNote;

        /// <summary>
        /// 本图的稳定地址（address）。跨文件跳转用它寻址，**不依赖资产路径或 Unity GUID**。
        /// 命名规范见 90-技术规范/04 §2：主工程 game/…，Mod 为 mod.&lt;作者&gt;/…。
        /// 例：game/dialogue/ch1_intro
        /// 留空时退回用资产名（name）兜底 —— 老资产不改也能跑，但建议 CSV 导入管线补齐此字段。
        /// </summary>
        [Tooltip("规范格式：game/dialogue/<id>。留空则用资产名兜底。")]
        public string graphAddress;

        /// <summary>
        /// 跨文件跳转**未指定目标节点**时的默认入口节点 id。
        /// 留空则取 nodes 里第一个有 id 的节点。
        /// </summary>
        [Tooltip("被别的图跳进来、且没指定节点时，从这里开始。")]
        public string defaultStartNodeId;

        /// <summary>
        /// address 命名正则（90-技术规范/04 §4.1）：game/… 或 mod.&lt;小写作者名&gt;/…
        /// </summary>
        private static readonly Regex AddressPattern =
            new Regex(@"^(game|mod\.[a-z0-9_]+)/", RegexOptions.Compiled);

        public List<DialogueNode> nodes = new List<DialogueNode>();

        private Dictionary<string, DialogueNode> _lookup;

        /// <summary>按 id 查找节点。首次调用时建立索引。</summary>
        public DialogueNode GetNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            EnsureLookup();
            return _lookup.TryGetValue(nodeId, out var node) ? node : null;
        }

        /// <summary>
        /// 取本图用于寻址的 address。未填 graphAddress 时用资产名兜底（老资产零改动兼容）。
        /// </summary>
        public string GetAddress()
        {
            if (!string.IsNullOrWhiteSpace(graphAddress)) return graphAddress.Trim();
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary><see cref="IAddressableAsset"/> 桥接：供 <see cref="AssetProvider"/> 按地址索引本图。</summary>
        public string AssetAddress => GetAddress();

        /// <summary>
        /// 跨文件跳转**未指定目标节点**时的入口 id。
        /// 未配置 defaultStartNodeId 则取第一个有效节点的 id。
        /// </summary>
        public string GetDefaultStartNodeId()
        {
            if (!string.IsNullOrWhiteSpace(defaultStartNodeId)) return defaultStartNodeId.Trim();
            if (nodes == null) return null;
            foreach (var n in nodes)
                if (n != null && !string.IsNullOrEmpty(n.nodeId)) return n.nodeId;
            return null;
        }

        /// <summary>address 是否符合 90-技术规范/04 §2 的命名规范（game/… 或 mod.&lt;作者&gt;/…）。</summary>
        public static bool IsValidAddress(string address)
        {
            return !string.IsNullOrWhiteSpace(address) && AddressPattern.IsMatch(address.Trim());
        }

        private void EnsureLookup()
        {
            if (_lookup != null && _lookup.Count == nodes.Count) return;
            _lookup = new Dictionary<string, DialogueNode>();
            foreach (var n in nodes)
            {
                if (n?.nodeId == null) continue;
                if (_lookup.ContainsKey(n.nodeId))
                {
                    Debug.LogWarning(
                        $"[DialogueGraph] 节点 id 重复：{n.nodeId}（{name}）");
                    continue;
                }
                _lookup[n.nodeId] = n;
            }
        }

        private void OnValidate()
        {
            _lookup = null;
            Validate();
        }

        /// <summary>
        /// 内容完整性检查。
        /// 重点检查「跳转目标是否存在」—— 断链是叙事内容最常见的错误。
        /// </summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();

            foreach (var n in nodes)
            {
                if (n == null) continue;
                if (string.IsNullOrWhiteSpace(n.nodeId))
                {
                    errors.Add($"{name}: 存在没有 nodeId 的节点");
                    continue;
                }
                if (!ids.Add(n.nodeId))
                    errors.Add($"{name}: 节点 id 重复 —— {n.nodeId}");
            }

            foreach (var n in nodes)
            {
                if (n?.choices == null) continue;
                foreach (var c in n.choices)
                {
                    if (string.IsNullOrEmpty(c.nextNodeId)) continue;
                    if (!ids.Contains(c.nextNodeId))
                        errors.Add(
                            $"{name}: 节点「{n.nodeId}」的选项跳转到不存在的节点 " +
                            $"「{c.nextNodeId}」（断链）");
                }
            }

            // 节点级线性续接（nextNodeId）：无选项节点的自动续接、长段旁白的流动都依赖它。
            // 指向不存在的节点同样是断链，必须一并查出（与选项断链同等级别）。
            foreach (var n in nodes)
            {
                if (n == null || string.IsNullOrWhiteSpace(n.nodeId)) continue;
                if (string.IsNullOrWhiteSpace(n.nextNodeId)) continue;
                if (!ids.Contains(n.nextNodeId))
                    errors.Add(
                        $"{name}: 节点「{n.nodeId}」的线性续接（nextNodeId）跳转到不存在的节点 " +
                        $"「{n.nextNodeId}」（断链）");
            }

            // 跨文件跳转地址（T-03）。这里**只校验命名规范**：
            // 目标图是否真的存在属于「图库级」校验，单张图无法自证，
            // 交给 DialogueRunner 在装配期查。规范 §4.1 明确：不匹配只警告，不阻断。
            foreach (var n in nodes)
            {
                if (n == null || string.IsNullOrWhiteSpace(n.nodeId)) continue;

                if (!string.IsNullOrWhiteSpace(n.jumpToGraphAddress)
                    && !IsValidAddress(n.jumpToGraphAddress))
                    errors.Add(
                        $"{name}: 节点「{n.nodeId}」的跨文件跳转地址「{n.jumpToGraphAddress}」" +
                        "不符合命名规范（应为 game/… 或 mod.<作者>/…）");

                if (n.choices == null) continue;
                foreach (var c in n.choices)
                {
                    if (c == null) continue;
                    if (!string.IsNullOrWhiteSpace(c.jumpToGraphAddress)
                        && !IsValidAddress(c.jumpToGraphAddress))
                        errors.Add(
                            $"{name}: 节点「{n.nodeId}」某选项的跨文件跳转地址" +
                            $"「{c.jumpToGraphAddress}」不符合命名规范");
                }
            }

            foreach (var e in errors) Debug.LogWarning($"[DialogueGraph] {e}");
            return errors;
        }
    }
}
