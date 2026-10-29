using System.Collections.Generic;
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
    public class DialogueGraph : ScriptableObject
    {
        [TextArea(2, 4)]
        [Tooltip("剧情备注。给自己看的，不进游戏。")]
        public string authorNote;

        public List<DialogueNode> nodes = new List<DialogueNode>();

        private Dictionary<string, DialogueNode> _lookup;

        /// <summary>按 id 查找节点。首次调用时建立索引。</summary>
        public DialogueNode GetNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            EnsureLookup();
            return _lookup.TryGetValue(nodeId, out var node) ? node : null;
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

            foreach (var e in errors) Debug.LogWarning($"[DialogueGraph] {e}");
            return errors;
        }
    }
}
