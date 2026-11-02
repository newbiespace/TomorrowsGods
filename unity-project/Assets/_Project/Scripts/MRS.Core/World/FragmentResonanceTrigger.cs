using UnityEngine;
using MRS.Core.Resonance;
using MRS.Core.Save;
using MRS.Core.UI;

namespace MRS.Core.World
{
    /// <summary>
    /// 碎片世界第四区（共鸣对决台）：玩家走近按 E，拉起一场共鸣对决。
    ///
    /// 【为什么是独立交互体，而不是在 Chapter1Director 里硬写坐标】
    /// 触发点是一个世界里的具体位置（Boss 台），用交互体表达天然带"距离判定 + 焦点仲裁 +
    /// 提示标记"，和碎片入口 / 出口同一套语言。导演只监听结局，不关心触发器长什么样。
    ///
    /// 【维度从哪来】
    /// 直接用存档里玩家当前的五维心灵属性（courage / tenderness / …），
    /// 让战斗难度反映玩家在现实里积累的成长 —— 这是"现实影响梦境"的机械落点。
    /// </summary>
    public class FragmentResonanceTrigger : Interactable
    {
        [Header("共鸣对决")]
        [Tooltip("本场心结类型。默认执念（记忆深处，正解 = 守护 + 归还记忆）。")]
        [SerializeField] private KnotType knot = KnotType.Obsession;

        protected override void OnInteract()
        {
            var ui = Object.FindFirstObjectByType<ResonanceUI>();
            if (ui == null)
            {
                Debug.LogWarning(
                    "[碎片对决] 场景里没有 ResonanceUI，无法开始共鸣对决。" +
                    "请确认碎片场景已挂 ResonanceUI 组件。");
                return;
            }

            MindDimensions dims = BuildDimensions(SaveSystem.Instance);
            ui.BeginBattle(knot, dims);
        }

        private static MindDimensions BuildDimensions(SaveSystem save)
        {
            var dims = new MindDimensions();
            if (save?.Current == null) return dims;
            var c = save.Current;
            dims.Courage = c.courage;
            dims.Tenderness = c.tenderness;
            dims.Knowledge = c.knowledge;
            dims.Protection = c.protection;
            dims.Childlike = c.childlike;
            return dims;
        }
    }
}
