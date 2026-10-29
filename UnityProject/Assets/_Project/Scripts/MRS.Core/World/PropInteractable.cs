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
    /// 【为什么顺手接了图鉴】
    /// T-02 已经把 collectCodexId 做进了节点与选项，但对话之外还有一类收集：
    /// 玩家自己走过去看的东西。它不该等到「以后做调查系统」才连上存档 ——
    /// 现在接上，图鉴 UI 一做好，这两条来源就一起亮起来。
    /// </summary>
    public class PropInteractable : Interactable
    {
        [Header("调查")]
        [SerializeField] private string propName = "";

        [TextArea(2, 4)]
        [SerializeField] private string description = "";

        [Tooltip("可选。调查时写入存档的图鉴条目 id（T-02），留空则只是看看")]
        [SerializeField] private string unlockCodexId = "";

        [Tooltip("留空则自动在场景里找 DialogueRunner（只用于写图鉴）")]
        [SerializeField] private DialogueRunner runner;

        [SerializeField] private bool autoFindRunner = true;

        protected override void OnInteract()
        {
            string label = string.IsNullOrEmpty(propName) ? name : propName;
            string body = string.IsNullOrEmpty(description) ? "（还没有写调查文本）" : description;

            // 等调查面板做好，这里换成推给 UI；现在先保证链路可验证
            Debug.Log($"[调查] {label}：{body}");

            if (string.IsNullOrWhiteSpace(unlockCodexId)) return;

            var target = ResolveRunner();
            if (target == null)
            {
                Debug.LogWarning(
                    $"[调查] {label} 想解锁图鉴「{unlockCodexId}」，但场景里没有 DialogueRunner。");
                return;
            }

            // 幂等：反复调查同一个东西不会把存档列表刷长
            target.UnlockCodex(unlockCodexId);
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
