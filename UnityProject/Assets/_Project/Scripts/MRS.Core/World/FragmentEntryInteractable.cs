using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 碎片入口：玩家在映界（或任何世界）触碰它按 E，触发"缩小穿越"进入碎片世界。
    ///
    /// 【为什么派生 Interactable 而不自己写按键判定】
    /// 焦点仲裁、距离判定、提示标记、输入锁检查都已在基类跑通并验证过。
    /// 这里只写"交互发生时做什么"，避免第二套判定逻辑带来的竞态
    /// （站在两个物体中间按一次 E 触发两件事）。
    ///
    /// 【为什么只写入口、不写出口】
    /// 出口是碎片世界内部的专属交互（FragmentExitInteractable），两者方向相反、
    /// 目标场景不同，拆开更清晰，也不让一个脚本承担两套语义。
    /// </summary>
    public class FragmentEntryInteractable : Interactable
    {
        [Header("碎片入口")]
        [Tooltip("目标碎片场景名（需在 Build Settings 中）。例如 FragmentSandbox。")]
        [SerializeField] private string fragmentSceneName = "FragmentSandbox";

        [Tooltip("离开碎片时回到的场景名（压入 WorldStackDirector 的返回栈）。")]
        [SerializeField] private string returnSceneName = "LayerSandbox";

        [Tooltip("穿越前是否请求自动存档。")]
        [SerializeField] private bool requestSave = true;

        protected override bool CanInteract()
        {
            var director = WorldStackDirector.Instance;
            // 没有导演或正在穿越中：不触发（否则焦点还在范围内时连按 E 会让混合目标反复横跳）
            return director != null && !director.IsTransitioning;
        }

        protected override void OnInteract()
        {
            var director = WorldStackDirector.Instance;
            if (director == null)
            {
                Debug.LogWarning(
                    $"[碎片入口] {gameObject.name}：场景里没有 WorldStackDirector，无法进入碎片世界。");
                return;
            }

            if (string.IsNullOrEmpty(fragmentSceneName))
            {
                Debug.LogWarning($"[碎片入口] {gameObject.name}：未配置目标碎片场景名。");
                return;
            }

            Debug.Log($"[碎片入口] {gameObject.name}：缩小穿越 → {fragmentSceneName}");
            director.EnterFragment(fragmentSceneName, returnSceneName, requestSave);
        }
    }
}
