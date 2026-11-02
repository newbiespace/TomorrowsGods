using System;

namespace MRS.Core.Resonance
{
    /// <summary>
    /// 共鸣对决的战斗上下文（纯数据）。
    /// 所有字段都是"内部数值"；玩家可见表现由 <see cref="WallWord"/> / <see cref="ResonanceWords"/> 转化为词语。
    /// 结构体便于在单元测试中按值传递与比对。
    /// </summary>
    public struct ResonanceBattleContext
    {
        public KnotType Knot;

        // —— 敌方 ——
        public int Wall;        // 心墙：当前值（越小越接近化解）
        public int WallMax;     // 心墙：初始值（用于进度与词语映射）
        public int Surge;       // 情绪强度：决定敌方每回合行动的烈度
        public int Copies;      // 谣言/网暴：副本数（起始 1 或 3），归零即化解
        public int CopiesMax;   // 谣言/网暴：副本数初始值（用于进度计算）

        // —— 我方 ——
        public int Focus;       // 专注：当前值
        public int FocusMax;    // 专注：上限
        public MindDimensions Dimensions; // 心灵维度（决定技能效果与匹配）

        // —— 流程 ——
        public int Turn;                 // 已进行的回合数
        public BattleStatus Status;      // 当前战况
        public int TurnsRemaining;       // 遗忘：说出名字的剩余回合（其它类型忽略）
        public PlayerAction? LastPlayerAction; // 嫉妒：复制玩家"上回合"行动
        public bool GuardedThisTurn;     // 守护标记（敌人行动前有效，行动后清空）

        /// <summary>
        /// 心墙可见词语（设计文档 §5.2：厚 / 裂了 / 松动 / 敞开）。
        /// 按 Wall / WallMax 的比例分四档；Wall<=0 仍归为"敞开"（化解即胜利，由 Status 区分）。
        /// </summary>
        public WallState WallWord()
        {
            if (WallMax <= 0) return WallState.Open;
            if (Wall <= 0) return WallState.Open;
            float r = (float)Wall / WallMax;
            if (r >= 0.75f) return WallState.Thick;
            if (r >= 0.40f) return WallState.Cracked;
            if (r >= 0.15f) return WallState.Loose;
            return WallState.Open;
        }

        /// <summary>化解进度 0→1（心墙视角）；副本型心结用副本比例反映。</summary>
        public float Progress()
        {
            if (ResonanceKnots.ReplicatesOnResponse(Knot))
            {
                // 副本越少越接近化解；以初始副本数为基准。
                return CopiesMax > 0 ? 1f - (float)Math.Min(Copies, CopiesMax) / CopiesMax : 1f;
            }
            return WallMax > 0 ? 1f - (float)Wall / WallMax : 1f;
        }

        public string WallWordText() => ResonanceWords.Wall(WallWord());
        public string SurgeText() => ResonanceWords.Surge(Surge);
    }
}
