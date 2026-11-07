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
    /// 【2026-11-08 补：只有「会起对话」的调查才锁输入】
    /// 2026-11-08 Play 验收发现：窗台（填了 startNodeId 的 Prop）起播支线后，玩家在
    /// 对话期间仍能走动。根因是 Dialogue 来源的输入锁一直由**调用方各自挂接**
    /// （全库原本只有 NpcInteractable 一处 Lock），而本类起播对话时从没上锁。
    /// 修复照 NpcInteractable 的锁生命周期补齐，但严格限定在「填了 startNodeId、
    /// 确实会起对话」的分支里：
    ///   · 纯调查文本（startNodeId 留空）：行为完全不变、不上锁 —— 看一行描述还要
    ///     把人钉在原地，不是本类原本的语义；
    ///   · 起播对话：先确认 DialogueUI.IsReady，再 Lock(Dialogue)，把完成回调传给
    ///     StartDialogueAt，起播失败兜底解锁，OnDisable 兜底解锁。
    /// 上锁后 Interactable.Update:92 的「对话/过渡期间按 E 不该再开一段对话」守卫
    /// 会自动恢复拦截，无需改场景里的 Space 备选键配置。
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

        /// <summary>本交互体当前是否持有一把 Dialogue 来源的输入锁（锁的生命周期归属）。</summary>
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

                    // 先锁再开：反过来的话，对话框弹出的那一瞬间玩家还能挪一步。
                    // 来源标明为 Dialogue —— 只冻走动，DialogueUI 的空格/↑↓ 不受它挡。
                    InputLock.Lock(InputLockSource.Dialogue);
                    _dialogueRunning = true;

                    target.StartDialogueAt(
                        string.IsNullOrWhiteSpace(graphAddress) ? null : graphAddress,
                        startNodeId, OnDialogueFinished);

                    // 兜底：起播要么同步进入节点，要么同步结束（此时完成回调已解锁）。
                    // 两条路都走完却仍无当前节点，说明对话根本没跑起来 —— 立刻把输入还回去。
                    if (_dialogueRunning && target.CurrentNode == null)
                    {
                        _dialogueRunning = false;
                        InputLock.Unlock(InputLockSource.Dialogue);
                        Debug.LogError(
                            $"[调查] {label} 的对话启动后立即结束（起始节点「{startNodeId}」" +
                            $"可能不存在于图「{graphAddress}」），已撤销输入锁。");
                    }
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

        /// <summary>
        /// 对话正常结束（End）或起播时目标图解析失败，都会走这个完成回调。
        /// 只挂在回调而不是只监听 OnDialogueEnded：后者在图解析失败时不会触发，
        /// 只监听事件会让一次 address 拼错把玩家永久锁死（见 NpcInteractable 类注释）。
        /// </summary>
        private void OnDialogueFinished()
        {
            if (!_dialogueRunning) return;
            _dialogueRunning = false;
            InputLock.Unlock(InputLockSource.Dialogue);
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
            // 对话进行中物体被禁用（切场景/剧情移除）：必须把输入还给玩家。
            // Unity 消息分发只保证调用其中一个 OnDisable，故走基类虚方法并显式调 base。
            if (_dialogueRunning)
            {
                _dialogueRunning = false;
                InputLock.Unlock(InputLockSource.Dialogue);
            }

            base.OnDisable();
        }
    }
}
