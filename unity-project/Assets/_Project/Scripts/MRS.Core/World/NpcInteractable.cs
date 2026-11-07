using UnityEngine;
using MRS.Core.Dialogue;
using MRS.Core.UI;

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

        [Tooltip("起始节点 id。留空 = 取目标图的默认入口（defaultStartNodeId）：" +
                 "下方 Graph Address 填了就按 graphAddress 那张目标图取，留空则按 Runner 当前图取。")]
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

            // 【留空 startNodeId 时，默认入口该由谁解析】
            // 填了 graphAddress：把空值原样透传给 StartDialogueAt，由它取**目标图**的默认入口
            // （DialogueRunner.cs:360-362）。先前在这里一律预解析 CurrentGraph 的入口，于是
            // 「跨章地址 + 留空节点」会把当前图的节点 id 送进目标图 → 找不到节点 → End() →
            // 下面那道兜底报「启动后立即结束」。解析权交给真正选图的那一方，两处才不会漂移。
            // 没填 graphAddress：保持原行为，就地取 CurrentGraph 的入口，取不到则连输入锁都不上。
            var nodeId = startNodeId;
            if (string.IsNullOrWhiteSpace(graphAddress))
            {
                if (string.IsNullOrWhiteSpace(nodeId))
                    nodeId = target.CurrentGraph?.GetDefaultStartNodeId();

                if (string.IsNullOrWhiteSpace(nodeId))
                {
                    Debug.LogWarning(
                        $"[NPC] {DisplayName()} 没指定起始节点，且对话图没有默认入口。");
                    return;
                }
            }

            // 【为什么先确认对话 UI 还活着，再锁输入】
            // UI 建不起来时它会把自己禁用，而 Awake 里的 enabled=false 会让 OnEnable 不执行，
            // 事件一行都没订阅。此时若照常锁输入并开对话，玩家看到的是
            //「按 E 之后人动不了、屏幕上什么也没有」——不崩、不报错、只是游戏坏了。
            // 这是本项目实测出现过一次的失败形态，必须在入口就挡住。
            if (!DialogueUI.IsReady)
            {
                Debug.LogError(
                    $"[NPC] {DisplayName()} 无法开始对话：对话 UI 未就绪（多半是 UIDocument " +
                    "没挂 PanelSettings）。已取消本次交互并放弃锁输入 —— " +
                    "宁可这次点不动，也不能把玩家永久锁死。请检查 Console 里 [DialogueUI] 的报错。");
                return;
            }

            // 先锁再开：反过来的话，对话框弹出的那一瞬间玩家还能挪一步
            // 来源标明为 Dialogue：这把锁只为冻住走动，DialogueUI 的空格/↑↓ 不受它挡（见 InputLockSource）。
            InputLock.Lock(InputLockSource.Dialogue);
            _dialogueRunning = true;

            if (string.IsNullOrWhiteSpace(graphAddress))
                target.StartDialogue(nodeId, OnDialogueFinished);
            else
                target.StartDialogueAt(graphAddress, nodeId, OnDialogueFinished);

            // 兜底：StartDialogue 要么同步进入节点，要么同步结束（此时回调已解锁）。
            // 两条路都走完却仍无当前节点，说明对话根本没跑起来 —— 立刻把输入还回去。
            if (_dialogueRunning && target.CurrentNode == null)
            {
                _dialogueRunning = false;
                InputLock.Unlock(InputLockSource.Dialogue);
                // 透传空值后 nodeId 可能为空走到这里，此时病因不是「节点不存在」而是目标图没有默认入口。
                var cause = string.IsNullOrWhiteSpace(nodeId)
                    ? $"目标图「{graphAddress}」没有默认入口"
                    : $"起始节点「{nodeId}」可能不存在";
                Debug.LogError(
                    $"[NPC] {DisplayName()} 的对话启动后立即结束（{cause}），已撤销输入锁。");
            }
        }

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
                InputLock.Unlock(InputLockSource.Dialogue);
            }

            base.OnDisable();
        }
    }
}
