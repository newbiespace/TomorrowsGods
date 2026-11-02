using UnityEngine;
using MRS.Core.Save;

namespace MRS.Core.Clock
{
    /// <summary>
    /// 游戏内天数时钟。【P3.5 日记系统】
    ///
    /// 天数存于 <see cref="SaveData.gameDay"/>，本类是唯一改写它的入口。
    /// 设计为静态工具而非 MonoBehaviour：天数本质上是一份存档状态，
    /// 放进 SaveData 即可随存档自然持久化，无需额外场景挂载与程序集牵连。
    ///
    /// 【推进规则（简单、可内容配置）】
    /// 章节流程配置里把某个阶段的 <c>onEnter.advanceDay</c> 勾上，
    /// 进入该阶段即视为「新的一天」，天数 +1；由 Chapter1Director 在到达该阶段时调用
    /// <see cref="AdvanceDay"/>。第一章标记了「映界」「猪圈清晨」两个阶段，故日记会跨多天。
    /// </summary>
    public static class DayClock
    {
        /// <summary>当前游戏天数，至少 1。新档 gameDay 为 0 时按第 1 天处理。</summary>
        public static int CurrentDay
        {
            get
            {
                var save = SaveSystem.Instance;
                int d = save?.Current != null ? save.Current.gameDay : 0;
                return d > 0 ? d : 1;
            }
        }

        /// <summary>推进天数。by 必须为正；写入 SaveData.gameDay 并随存档持久化。</summary>
        public static void AdvanceDay(int by = 1)
        {
            if (by <= 0) return;
            var save = SaveSystem.Instance;
            if (save?.Current == null) return;
            int baseDay = save.Current.gameDay > 0 ? save.Current.gameDay : 1;
            save.Current.gameDay = baseDay + by;
        }

        /// <summary>重置为第 1 天（「再玩一次」时调用）。</summary>
        public static void Reset()
        {
            var save = SaveSystem.Instance;
            if (save?.Current != null) save.Current.gameDay = 1;
        }
    }
}
