using UnityEngine;
using MRS.Core.Dialogue;

namespace MRS.Core.World
{
    /// <summary>
    /// NPC 交互体：靠近后按交互键，从指定节点开始一段对话。
    ///
    /// 【为什么锁输入用 InputLock，而不是让 PlayerController 自己判断】
    /// 对话期间玩家不该走动，但「不该走动」的原因不止对话一种（层间过渡、过场同理）。
    /// 若控制器要挨个问一遍，加一个新系统就得改控制器。
    /// 这里只做一件事：开对话前 Lock，对话结束后 Unlock。
    ///
    /// 【为什么解锁挂在完成回调而不是只监听 OnDialogueEnded】
    /// StartDialogueAt 在目标图解析失败时只会回调 onComplete，不会触发 OnDialogueEnded。
    /// 只监听事件的话，一次 address 拼错就会让玩家永久走不动 —— 这正是最坏的一类失败：
    /// 没有报错弹窗、没有崩溃，只是「游戏坏了」。完成回调在两条路径上都会被调用。
    /// </summary>
    public class NpcInteractable : Interactable
    {
        [Header("对话")]
        [Tooltip("留空则自动在场景里找 DialogueRunner")]
        [SerializeField] private DialogueRunner runner;

        [Tooltip("起始节点 id。留空则用目标图的默认入口")]
        [SerializeField] private string startNodeId = "a01";

        [Tooltip("可选。填了就从这张图开始（address），用于一个 NPC 跨章说话；留空用 Runner 的当前图")]
        [SerializeField] private string graphAddress = "";

        [SerializeField] private bool autoFindRunner = true;

        [Header("身份")]
        [Tooltip("仅用于日志与将来的气泡提示，不影响逻辑")]
        [SerializeField] private string npcName = "";

        private bool _dialogueRunning;

        /// <summary>运行时改起始节点（例如剧情推进后 NPC 换一套台词）。</summary>
        public void SetStartNodeId(string nodeId) => startNodeId = nodeId;

        protected override void OnInteract()
        {
            var target = ResolveRunner();
            if (target == null)
            {
                Debug.LogWarning(
                    $"[NPC] {DisplayName()} 找不到 DialogueRunner，交互未生效。" +
                    "请在场景里放一个挂了 DialogueRunner 的物体，或手动拖进来。");
                return;
            }

            var nodeId = string.IsNullOrWhiteSpace(startNodeId)
                ? target.CurrentGraph?.GetDefaultStartNodeId()
                : startNodeId;

            if (string.IsNullOrWhiteSpace(nodeId))
            {
                Debug.LogWarning(
                    $"[NPC] {DisplayName()} 没指定起始节点，且对话图没有默认入口。");
                return;
            }

            // 先锁再开：反过来的话，对话框弹出的那一瞬间玩家还能挪一步
            InputLock.Lock();
            _dialogueRunning = true;

            if (string.IsNullOrWhiteSpace(graphAddress))
                target.StartDialogue(nodeId, OnDialogueFinished);
            else
                target.StartDialogueAt(graphAddress, nodeId, OnDialogueFinished);
        }

        private void OnDialogueFinished()
        {
            if (!_dialogueRunning) return;
            _dialogueRunning = false;
            InputLock.Unlock();
        }

        private DialogueRunner ResolveRunner()
        {
            if (runner != null) return runner;
            if (!autoFindRunner) return null;

            runner = Object.FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
                Debug.LogWarning("[NPC] 场景里没有 DialogueRunner。");

            return runner;
        }

        private string DisplayName() =>
            string.IsNullOrEmpty(npcName) ? name : npcName;

        protected override void OnDisable()
        {
            // 对话进行中物体被禁用（切场景/剧情移除）：必须把输入还给玩家
            if (_dialogueRunning)
            {
                _dialogueRunning = false;
                InputLock.Unlock();
            }

            base.OnDisable();
        }
    }
}
