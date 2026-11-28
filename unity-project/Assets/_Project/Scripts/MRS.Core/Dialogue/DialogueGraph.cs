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

            // 全灰选项静态校验：确定死锁进阻断清单；运行时条件风险只作非阻断提示。
            var choiceWarnings = new List<string>();
            ValidateChoiceExits(errors, choiceWarnings);
            foreach (var w in choiceWarnings) Debug.LogWarning($"[DialogueGraph][WARNING] {w}");

            foreach (var e in errors) Debug.LogWarning($"[DialogueGraph] {e}");
            return errors;
        }

        /// <summary>
        /// 选项条件在静态可判定层面的结论。仅用于编辑期校验，
        /// 不改变 DialogueRunner.CheckCondition / DialogueUI.EvaluateCondition 的运行时判定。
        /// </summary>
        public enum ChoiceStaticState
        {
            /// <summary>运行时必然放行：无条件、解析失败（运行时宽容策略）或值域内恒真。</summary>
            Selectable,
            /// <summary>合法条件但结果依赖运行时心尘状态，静态无法确定。</summary>
            RuntimeDependent,
            /// <summary>合法条件且在心尘值域 [0,100] 内恒不成立，静态确认不可选。</summary>
            Unselectable,
        }

        private static readonly string[] HeartKeys =
            { "courage", "tenderness", "knowledge", "protection", "childlike" };

        /// <summary>
        /// 静态判定单个选项条件。判据完全取自现有模型，不引入新规则：
        /// · 维度表与 CheckCondition / DialogueUI.DimKeys 一致（五键唯一正确）；
        /// · 值域 [0,100] 取自 SaveData.AddHeartDimension 的 clamp 不变量；
        /// · 空条件与一切解析失败一律按运行时「宽容放行」处理，绝不判灰。
        /// </summary>
        public static ChoiceStaticState ClassifyChoice(string condition)
        {
            if (string.IsNullOrWhiteSpace(condition)) return ChoiceStaticState.Selectable;

            var parts = condition.Split(':');
            if (parts.Length != 3) return ChoiceStaticState.Selectable;

            // 三处条件解析（DialogueRunner.CheckCondition / DialogueUI.TryParseCondition / 本方法）
            // 统一约定：不做显式 Trim。维度/符号位必须精确匹配；数值位沿用 int.TryParse
            // 对空白的既有宽容。维度或符号带空格一律按未知条件处理并放行；
            // 静态校验绝不能把它误判成恒假。宁可漏报，不可误报。
            if (System.Array.IndexOf(HeartKeys, parts[0]) < 0)
                return ChoiceStaticState.Selectable;

            string op = parts[1];
            if (op != "ge" && op != "gt" && op != "le"
                && op != "lt" && op != "eq" && op != "ne")
                return ChoiceStaticState.Selectable;
            if (!int.TryParse(parts[2], out int target))
                return ChoiceStaticState.Selectable;

            switch (op)
            {
                case "ge":
                    if (target <= 0) return ChoiceStaticState.Selectable;
                    if (target > 100) return ChoiceStaticState.Unselectable;
                    break;
                case "gt":
                    if (target < 0) return ChoiceStaticState.Selectable;
                    if (target >= 100) return ChoiceStaticState.Unselectable;
                    break;
                case "le":
                    if (target >= 100) return ChoiceStaticState.Selectable;
                    if (target < 0) return ChoiceStaticState.Unselectable;
                    break;
                case "lt":
                    if (target > 100) return ChoiceStaticState.Selectable;
                    if (target <= 0) return ChoiceStaticState.Unselectable;
                    break;
                case "eq":
                    if (target < 0 || target > 100) return ChoiceStaticState.Unselectable;
                    break;
                case "ne":
                    if (target < 0 || target > 100) return ChoiceStaticState.Selectable;
                    break;
            }
            return ChoiceStaticState.RuntimeDependent;
        }

        /// <summary>
        /// 全灰选项静态校验。以 DialogueRunner 的真实执行路径为准：
        /// Advance() 在「有选项」节点第一行即 return（不读 nextNodeId、也不执行 IsJumpNode 的跨图跳转），
        /// IsTransparentJump 也要求无选项。因此有选项节点不存在自动出口，
        /// 唯一出路是被选中的某个选项；全部恒假即必然卡死。
        /// 无选项节点（线性续接 / 跨图跳转 / 结束）不属于本检查范围。
        /// null 选项是非法数据，单独报 ERROR；UI 层同步做安全降级，避免异常资产直接崩溃。
        /// </summary>
        /// <param name="errors">确定死锁（ERROR），进入 QA 阻断清单。</param>
        /// <param name="warnings">具体可述的风险（WARNING），仅提示、不改判定；可传 null。</param>
        public void ValidateChoiceExits(List<string> errors, List<string> warnings)
        {
            if (errors == null) return;

            foreach (var n in nodes)
            {
                if (n == null) continue;

                // 无选项节点靠 nextNodeId / jumpToGraph 续接，或直接是结束节点。
                // 这些是真实可执行的合法出口，不因「选项列表为空」误报全灰。
                if (n.choices == null || n.choices.Count == 0) continue;

                // 关键修正：不再因为 n.nextNodeId / n.jumpToGraphAddress 非空就跳过。
                // 有选项时 Advance() 先 return，这两个字段运行时根本不会被读取；
                // 跨图目标是否可达同样不影响结论 —— 它一样走不到。

                string nodeLabel = $"{name}: 节点「{n.nodeId}」";
                int selectable = 0, runtimeDependent = 0, unselectable = 0;
                bool hasNullChoice = false;
                foreach (var c in n.choices)
                {
                    // null 选项是非法数据：DialogueUI.BuildChoices 无法读取其 condition，
                    // 静态校验必须明确报错，不能把它当成「无条件可选」而放过。
                    if (c == null)
                    {
                        hasNullChoice = true;
                        errors.Add($"{nodeLabel}存在 null 选项；DialogueUI.BuildChoices 无法读取其 condition，属于非法对话图数据");
                        continue;
                    }

                    switch (ClassifyChoice(c.condition))
                    {
                        case ChoiceStaticState.Selectable: selectable++; break;
                        case ChoiceStaticState.RuntimeDependent: runtimeDependent++; break;
                        default: unselectable++; break;
                    }
                }

                // 已明确报出非法数据，不再叠加「全灰死锁」这类推断性结论。
                if (hasNullChoice) continue;
                if (selectable > 0) continue; // 至少一个确定可选 → 合法出路

                if (runtimeDependent == 0)
                {
                    // 心尘值域 [0,100] 内全部恒不成立，且无自动出口 → 确定死锁。
                    errors.Add(
                        $"{nodeLabel}的 {unselectable} 个选项条件在心尘值域 [0,100] 内均恒不成立；" +
                        "本节点有选项，运行时 Advance() 不执行 nextNodeId/跨图跳转，" +
                        "无任何可执行出口（全灰死锁）");
                }
                else if (unselectable > 0 && warnings != null)
                {
                    // 只在确实存在「已证明恒假的选项」时才提示：风险具体可述、数量可控。
                    // 全部是正常动态条件的节点属于常规内容，不产生无意义 WARNING。
                    warnings.Add(
                        $"{nodeLabel}存在 {unselectable} 个恒不成立选项，" +
                        $"剩余 {runtimeDependent} 个选项依赖运行时心尘状态；" +
                        "若运行时均不满足将全灰卡死，请确认至少一条可达");
                }
            }
        }
    }
}
