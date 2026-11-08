using UnityEngine;
using MRS.Core.Dialogue;
using MRS.Core.UI;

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
    ///
    /// 【路 2：锁的生命周期归 DialogueRunner】
    /// 2026-11-08 A 方案曾在本类补齐调用方各自的 Lock/Unlock；本批把起播上锁与
    /// 结束解锁统一收口到 DialogueRunner.StartDialogueAt / End()（图解析失败分支
    /// 另有兜底解锁），本类不再碰输入锁，只保留 _dialogueRunning 防重入状态位与
    /// DialogueUI.IsReady 入口检查。行为边界不变：
    ///   · 纯调查文本（startNodeId 留空）：仍是原来的「只打一行描述」，不碰锁；
    ///   · 起播对话（startNodeId 非空）：由 Runner 统一上锁 / 解锁。
    /// Interactable.Update:92 的「对话/过渡期间按 E 不该再开一段对话」守卫照旧生效。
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

        /// <summary>防重入状态位：本交互体是否已起播一段仍在进行的对话（输入锁已归 Runner 管）。</summary>
        private bool _dialogueRunning;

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
                else if (!DialogueUI.IsReady)
                {
                    // 与 NpcInteractable 同一道入口检查：UI 建不起来时若照常上锁，
                    // 玩家会看到「按 E 之后人动不了、屏幕上什么也没有」。宁可这次点不动。
                    // 这里刻意不 return：下方图鉴解锁是独立旁路，仍要保持原有的幂等行为。
                    Debug.LogError(
                        $"[调查] {label} 无法开始对话：对话 UI 未就绪（多半是 UIDocument " +
                        "没挂 PanelSettings）。已取消本次交互并放弃锁输入。请检查 Console 里 [DialogueUI] 的报错。");
                    Debug.Log($"[调查] {label}：{description}");
                }
                else if (!_dialogueRunning)
                {
                    // 双保险：真实玩家路径由 Interactable.Update:92 的 InputLock 守卫统一挡住，
                    // 状态位再挡一层，覆盖 TriggerFromCode() 之类绕过 Update 的脚本化触发。
                    // 已在跑时整块跳过（不重复起播），但仍会走到下方图鉴解锁段。
                    string addrNote = string.IsNullOrWhiteSpace(graphAddress)
                        ? "（默认图）" : $"（图 {graphAddress}）";
                    Debug.Log($"[调查] {label}：启动对话节点 {startNodeId}{addrNote}");

                    // 【路 2】锁由 DialogueRunner.StartDialogueAt 统一上；这里只置防重入状态位。
                    _dialogueRunning = true;

                    target.StartDialogueAt(
                        string.IsNullOrWhiteSpace(graphAddress) ? null : graphAddress,
                        startNodeId, OnDialogueFinished);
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

        /// <summary>【路 2】完成回调只复位防重入状态位；输入锁由 DialogueRunner.End() 归还。</summary>
        private void OnDialogueFinished()
        {
            if (!_dialogueRunning) return;
            _dialogueRunning = false;
        }

        private DialogueRunner ResolveRunner()
        {
            if (runner != null) return runner;
            if (!autoFindRunner) return null;
            runner = Object.FindFirstObjectByType<DialogueRunner>();
            return runner;
        }

        protected override void OnDisable()
        {
            // 【路 2】输入锁归 Runner，本类只清防重入状态位。
            // 仍走基类虚方法并显式调 base（Unity 消息分发只保证调用其中一个 OnDisable）。
            if (_dialogueRunning)
            {
                _dialogueRunning = false;
            }

            base.OnDisable();
        }
    }
}
