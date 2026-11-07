using UnityEngine;
using MRS.Core.Dialogue;

namespace MRS.Core.World
{
    /// <summary>
    /// 场景物品调查点：靠近按交互键查看一段描述，并可选解锁一条图鉴。
    ///
    /// 【灰盒阶段的诚实说明】
    /// 调查文本目前只打到 Console —— 还没有调查面板（那是 UI 阶段的活）。
    /// 但「走到这里、按 E、触发了什么、图鉴写进存档」这条链路是完整可验证的，
    /// 这正是 P0 的目的：先让闭环存在，再把它变好看。
    ///
    /// 【2026-11-01 补：对话触发】
    /// 新增可选对话触发：在 Inspector 的 <see cref="startNodeId"/> 填入节点 id，
    /// 调查时不再只打文字，而是启动一段对话（节点在支线图、主线场景图还是跨章图里，
    /// 由 <see cref="graphAddress"/> 决定，该字段留空则回落 DialogueRunner 默认图）。
    /// <see cref="startNodeId"/> 留空则保持原有「只显示调查文本」行为，向后兼容。
    /// </summary>
    public class PropInteractable : Interactable
    {
        [Header("调查")]
        [SerializeField] private string propName = "";

        [TextArea(2, 4)]
        [SerializeField] private string description = "";

        [Tooltip("可选。调查时写入存档的图鉴条目 id（T-02），留空则只是看看")]
        [SerializeField] private string unlockCodexId = "";

        [Header("对话触发（可选）")]
        [Tooltip("调查后要启动的对话节点 id（例：br_shelf_01 / ch2_a01）。" +
                 "留空 = 只显示上面的调查文本（原行为）；填了 = 改为启动一段对话。" +
                 "节点必须存在于下方 Graph Address 指定的那张图里；Graph Address 留空时" +
                 "回落 DialogueRunner 默认图，节点就得在那张默认图里。")]
        [SerializeField] private string startNodeId = "";

        [Tooltip("要启动的对话图 address（90-技术规范/04，例：game/dialogue/ch1_branch）。" +
                 "支线图按本字段独立寻址（br_xxx 自 3b-2-lite 起住在 game/dialogue/ch1_branch，" +
                 "不再与主图共用一张图）；留空 = 回落 DialogueRunner 默认图。" +
                 "跨章触发时填目标图地址（如 game/dialogue/ch2_test）。")]
        [SerializeField] private string graphAddress = "";

        [Tooltip("留空则自动在场景里找 DialogueRunner（只用于写图鉴 / 启动对话）")]
        [SerializeField] private DialogueRunner runner;

        [SerializeField] private bool autoFindRunner = true;

        protected override void OnInteract()
        {
            string label = string.IsNullOrEmpty(propName) ? name : propName;

            // 优先走对话触发：指定了入口节点就启动对话图（而不是只打文本到 Console）。
            if (!string.IsNullOrWhiteSpace(startNodeId))
            {
                var target = ResolveRunner();
                if (target == null)
                {
                    // 红线 II：内容配置缺 Runner 不该卡死玩家，回退为文字提示并告警。
                    Debug.LogWarning(
                        $"[调查] {label} 想启动对话节点「{startNodeId}」，但场景里没有 DialogueRunner。" +
                        "已回退为文字提示。");
                    Debug.Log($"[调查] {label}：{description}");
                }
                else
                {
                    string addrNote = string.IsNullOrWhiteSpace(graphAddress)
                        ? "（默认图）" : $"（图 {graphAddress}）";
                    Debug.Log($"[调查] {label}：启动对话节点 {startNodeId}{addrNote}");
                    target.StartDialogueAt(
                        string.IsNullOrWhiteSpace(graphAddress) ? null : graphAddress,
                        startNodeId);
                }
            }
            else
            {
                // 原行为：把调查文本打到 Console（调查面板做好后换成推给 UI）。
                string body = string.IsNullOrEmpty(description) ? "（还没有写调查文本）" : description;
                Debug.Log($"[调查] {label}：{body}");
            }

            // 图鉴解锁：无论走对话还是文字路径，都可并行发生（沿用原逻辑，幂等）。
            if (!string.IsNullOrWhiteSpace(unlockCodexId))
            {
                var target = ResolveRunner();
                if (target == null)
                {
                    Debug.LogWarning(
                        $"[调查] {label} 想解锁图鉴「{unlockCodexId}」，但场景里没有 DialogueRunner。");
                    return;
                }
                target.UnlockCodex(unlockCodexId);
            }
        }

        private DialogueRunner ResolveRunner()
        {
            if (runner != null) return runner;
            if (!autoFindRunner) return null;
            runner = Object.FindFirstObjectByType<DialogueRunner>();
            return runner;
        }
    }
}
