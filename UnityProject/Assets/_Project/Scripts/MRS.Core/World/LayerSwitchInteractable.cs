using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 世界层切换点：靠近按交互键在现实 / 映界之间切换。
    ///
    /// 【为什么要有它，而不只用按 T】
    /// 按 T 是调试入口，正式玩法里切层必须发生在**具体地点**（界域之门、神社鸟居、后山入口）。
    /// 地点入口的好处是：玩家能预期「走到这里就会变」，
    /// 而不是随时随手切 —— 后者会把「世界变了」这件大事变成随手开关的滤镜。
    ///
    /// 【为什么派生 Interactable 而不自己写按键判定】
    /// 焦点仲裁、距离判定、提示标记、输入锁检查都已在基类里跑通并验证过。
    /// 这里只写「交互发生时做什么」，避免第二套判定逻辑带来的
    /// 「站在两个物体中间按一次 E 触发两件事」这类竞态。
    /// </summary>
    public class LayerSwitchInteractable : Interactable
    {
        [Header("层切换")]
        [SerializeField] private string pointName = "界域之门";

        [Tooltip("true = 每次都来回切；false = 每次都跳到固定层")]
        [SerializeField] private bool toggleMode = true;

        [SerializeField] private WorldLayer fixedTarget = WorldLayer.Reflectia;

        [Tooltip("切换前是否请求存档")]
        [SerializeField] private bool requestSave = true;

        [Tooltip("留空则自动取场景里的 WorldStateDirector")]
        [SerializeField] private WorldStateDirector director;

        protected override bool CanInteract()
        {
            var target = ResolveDirector();
            if (target == null) return false;

            // 过渡中不再触发：否则焦点还在范围内时连按 E 会让混合目标反复横跳
            return !target.IsTransitioning;
        }

        protected override void OnInteract()
        {
            var target = ResolveDirector();
            if (target == null)
            {
                Debug.LogWarning(
                    $"[层切换] {gameObject.name}：场景里没有 WorldStateDirector，无法切换。");
                return;
            }

            var next = toggleMode
                ? target.CurrentLayer == WorldLayer.Surface
                    ? WorldLayer.Reflectia
                    : WorldLayer.Surface
                : fixedTarget;

            string label = string.IsNullOrEmpty(pointName) ? name : pointName;
            Debug.Log($"[层切换] {label}：{target.CurrentLayer} → {next}");

            target.SetLayer(next, requestSave);
        }

        private WorldStateDirector ResolveDirector()
        {
            if (director != null) return director;
            director = WorldStateDirector.Instance;
            return director;
        }
    }
}
