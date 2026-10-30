using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 碎片出口：玩家在碎片世界内触碰它按 E，触发"反向拉远"离开碎片世界，回到映界。
    ///
    /// 【为什么不复用 FragmentEntryInteractable】
    /// 入口是"进"（推近 + 加载碎片），出口是"出"（拉远 + 加载返回场景），
    /// 方向、目标都不同。拆成两个脚本让语义一眼可辨，也避免一个字段同时承担两种含义。
    /// 实际调度都委托给 WorldStackDirector —— 它持有返回栈，才知道该回哪。
    /// </summary>
    public class FragmentExitInteractable : Interactable
    {
        protected override bool CanInteract()
        {
            var director = WorldStackDirector.Instance;
            return director != null && !director.IsTransitioning;
        }

        protected override void OnInteract()
        {
            var director = WorldStackDirector.Instance;
            if (director == null)
            {
                Debug.LogWarning(
                    $"[碎片出口] {gameObject.name}：场景里没有 WorldStackDirector，无法离开碎片世界。");
                return;
            }

            Debug.Log($"[碎片出口] {gameObject.name}：反向拉远 → 回到映界");
            director.ExitFragment();
        }
    }
}
