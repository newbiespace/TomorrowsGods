using System;

namespace MRS.Core.Resonance
{
    /// <summary>
    /// 一次"回合"的结果快照，供 UI 演出与单元测试断言。
    /// 所有 Delta 为相对于回合开始的变化量（负=减少）。
    /// </summary>
    public struct TurnResult
    {
        public bool Valid;             // 行动是否合法（专注足够、战斗进行中）
        public PlayerAction Action;
        public int WallDelta;
        public int SurgeDelta;
        public int FocusDelta;
        public int CopiesDelta;
        public bool Split;             // 谣言/网暴是否发生了分裂/增殖
        public bool Responded;         // 本回合是否"回应"了（非沉默）
        public BattleStatus StatusAfter;
        public string Log;             // 给 UI / 日记的可读描述
    }

    /// <summary>
    /// 共鸣对决状态机（纯逻辑，不依赖 UnityEngine，可直接单元测试）。
    ///
    /// 设计文档 §5：非暴力战斗，目标是理解而非消灭。回合制，
    /// 一回合 = 玩家行动 → 心结体反应 → 敌人被动 → 专注恢复 → 胜负判定。
    ///
    /// ⚠️ 写死红线：
    ///  · 谣言 / 网络暴力 —— 被"回应"（任何非沉默行动）就分裂 / 增殖，沉默使其停止复制。
    ///  · 无惩罚性失败 —— Focus<=0 只触发"梦境崩塌"(Collapsed)，不死亡、不 Game Over。
    /// </summary>
    public class ResonanceManager
    {
        public ResonanceBattleContext Context { get; private set; }

        // —— 事件（供 UI 第二步订阅）——
        public delegate void TurnHandler(TurnResult result);
        public event TurnHandler OnTurnResolved;
        public event Action OnResonated;
        public event Action OnCollapsed;

        // —— 起始配置（可被覆写；默认按心结类型给出，见 ResonanceConfig.For）——
        public ResonanceConfig Config { get; set; } = ResonanceConfig.For(KnotType.Obsession);

        // =========================================================
        //  生命周期
        // =========================================================

        /// <summary>开始一场共鸣对决。dimensions 为玩家当前心灵维度。</summary>
        public void Start(KnotType knot, MindDimensions dimensions, ResonanceConfig? config = null)
        {
            var c = config ?? ResonanceConfig.For(knot);
            Config = c;
            Context = new ResonanceBattleContext
            {
                Knot = knot,
                Wall = c.Wall,
                WallMax = c.Wall,
                Surge = c.Surge,
                Copies = c.Copies,
                CopiesMax = c.Copies,
                Focus = c.Focus,
                FocusMax = c.FocusMax,
                Dimensions = dimensions,
                Turn = 0,
                Status = BattleStatus.Ongoing,
                TurnsRemaining = ResonanceKnots.HasNameTimer(knot)
                    ? ResonanceTuning.ForgetfulnessDefaultTurns
                    : 0,
            };
        }

        // =========================================================
        //  回合推进（实例方法，会触发事件）
        // =========================================================

        /// <summary>
        /// 处理玩家一次行动。返回结果快照；非法行动（战斗已结束 / 专注不足）不改写状态。
        /// </summary>
        public TurnResult ResolveTurn(PlayerAction action)
        {
            // Context 是属性，不能按 ref 传递；用本地副本推演后写回。
            var ctx = Context;
            var result = Step(ref ctx, action);
            Context = ctx;
            if (result.Valid)
            {
                OnTurnResolved?.Invoke(result);
                if (result.StatusAfter == BattleStatus.Resonated) OnResonated?.Invoke();
                else if (result.StatusAfter == BattleStatus.Collapsed) OnCollapsed?.Invoke();
            }
            return result;
        }

        // =========================================================
        //  纯逻辑核心（静态，便于无实例单元测试）
        // =========================================================

        /// <summary>
        /// 在给定上下文上推演一回合（按引用改写 ctx）。供单测直接调用。
        /// </summary>
        public static TurnResult Simulate(ref ResonanceBattleContext ctx, PlayerAction action)
            => Step(ref ctx, action);

        /// <summary>
        /// 守护维度（Protection）达标时的实际伤害减免。
        /// R2 裁决：基础值保留 3，达标提升到 4；阈值复用 DimensionMatchThreshold。
        /// 仅影响"伤害减免"，不影响执念削墙（ObsessionGuardReduce 固定 3）。
        /// </summary>
        public static int EffectiveGuardDamageReduction(ResonanceBattleContext ctx)
            => ctx.Dimensions[Dimension.Protection] >= ResonanceTuning.DimensionMatchThreshold
                ? ResonanceTuning.GuardDamageReductionMatched
                : ResonanceTuning.GuardDamageReduction;

        /// <summary>该行动消耗的专注（UI 用于置灰不可行动按钮）。</summary>
        public static int FocusCost(PlayerAction a) => a switch
        {
            PlayerAction.Listen => 0,
            PlayerAction.Empathize => ResonanceTuning.EmpathizeCost,
            PlayerAction.Speak => ResonanceTuning.SpeakCost,
            PlayerAction.Evidence => ResonanceTuning.EvidenceCost,
            PlayerAction.Guard => ResonanceTuning.GuardCost,
            PlayerAction.Imagine => ResonanceTuning.ImagineCost,
            PlayerAction.Silence => ResonanceTuning.SilenceCost,
            _ => 0,
        };

        /// <summary>是否已化解（副本型看 Copies，其余看 Wall）。</summary>
        public static bool IsResolved(ResonanceBattleContext ctx)
        {
            if (ResonanceKnots.ReplicatesOnResponse(ctx.Knot)) return ctx.Copies <= 0;
            return ctx.Wall <= 0;
        }

        // =========================================================
        //  回合内部步骤
        // =========================================================

        private static TurnResult Step(ref ResonanceBattleContext ctx, PlayerAction action)
        {
            var result = new TurnResult { Valid = true, Action = action };

            if (ctx.Status != BattleStatus.Ongoing)
            {
                result.Valid = false;
                result.StatusAfter = ctx.Status;
                result.Log = "战斗已结束。";
                return result;
            }

            int cost = FocusCost(action);
            if (ctx.Focus < cost)
            {
                result.Valid = false;
                result.StatusAfter = ctx.Status;
                result.Log = "专注不足，无法行动。";
                return result;
            }

            ctx.GuardedThisTurn = false;
            bool responded = action != PlayerAction.Silence;
            result.Responded = responded;

            // 1) 玩家行动效果
            ApplyPlayerAction(ref ctx, action, ref result);
            // 2) 心结体对本次行动的"反应"（含谣言分裂写死规则）
            ApplyKnotReaction(ref ctx, action, responded, ref result);

            // 2.5)【松手判定 —— 关键，不能挪到后面】
            // 玩家这一下若已经把心墙 / 副本解到 0，当场判定共鸣达成，
            // 敌人不再有"修复 / 反击"的机会。
            //
            // 【为什么必须放在敌人回合之前】
            // 执念的机制是"每回合把心墙重新缠紧 +N"。若先让它修复、再判胜负，
            // 心墙的最低值就等于修复量 N —— 永远 > 0，永远赢不了：
            // 玩家把墙从 3 削到 0，它缠回 2；再削到 0，又缠回 2……
            // 这场对决在数学上就是死锁的，与玩家水平、与维度高低都无关。
            // 叙事上也正是如此：不是你打碎了它，是它**松开了**——松开的瞬间就来不及反悔。
            if (ctx.Status == BattleStatus.Ongoing && IsResolved(ctx))
            {
                ctx.Turn++;
                ctx.Status = BattleStatus.Resonated;
                result.Log += " 它松开了。";
                result.StatusAfter = ctx.Status;
                return result;
            }

            // 3) 敌人被动回合行动（按 Surge 烈度）
            ApplyEnemyTurn(ref ctx, action, responded, ref result);
            // 4) 每回合专注恢复（用差值记账，FocusMax 被降低时如实反映夹紧）
            int beforeRegen = ctx.Focus;
            int regen = ResonanceTuning.FocusRegenPerTurn;
            ctx.Focus = Math.Min(ctx.FocusMax, ctx.Focus + regen);
            result.FocusDelta += ctx.Focus - beforeRegen;
            // 5) 回合推进 & 遗忘限时
            ctx.Turn++;
            if (ctx.Knot == KnotType.Forgetfulness && ctx.Status == BattleStatus.Ongoing)
            {
                ctx.TurnsRemaining--;
                if (ctx.TurnsRemaining <= 0 && ctx.Wall > 0)
                {
                    ctx.Status = BattleStatus.Collapsed;
                    result.Log += " 时间耗尽，它隐入遗忘。";
                }
            }
            // 6) 胜负判定
            if (ctx.Status == BattleStatus.Ongoing)
            {
                if (IsResolved(ctx))
                {
                    ctx.Status = BattleStatus.Resonated;
                    result.Log += " 共鸣达成。";
                }
                else if (ctx.Focus <= 0)
                {
                    ctx.Status = BattleStatus.Collapsed;
                    result.Log += " 专注耗尽，梦境崩塌。";
                }
            }

            result.StatusAfter = ctx.Status;
            return result;
        }

        /// <summary>玩家行动的基础效果（设计文档 §5.3）。</summary>
        private static void ApplyPlayerAction(ref ResonanceBattleContext ctx, PlayerAction action, ref TurnResult result)
        {
            int cost = FocusCost(action);
            ctx.Focus -= cost;
            result.FocusDelta -= cost;

            switch (action)
            {
                case PlayerAction.Listen:
                {
                    int before = ctx.Focus;
                    int gain = ResonanceTuning.ListenFocusGain;
                    ctx.Focus = Math.Min(ctx.FocusMax, ctx.Focus + gain);
                    result.FocusDelta += ctx.Focus - before;
                    result.Log += "你倾听，专注回升。";
                    break;
                }
                case PlayerAction.Empathize:
                {
                    bool matched = ctx.Dimensions[Dimension.Tenderness] >= ResonanceTuning.DimensionMatchThreshold;
                    int reduce = matched ? ResonanceTuning.EmpathizeMatchedReduce : ResonanceTuning.EmpathizeBaseReduce;
                    // 偏见：只接受旧信息，强行共情无效（§5.4）
                    if (ctx.Knot == KnotType.Prejudice) reduce = 0;
                    ctx.Wall = Math.Max(0, ctx.Wall - reduce);
                    result.WallDelta -= reduce;

                    // 绝望：温柔的陪伴缓解"专注上限"流失（§5.4：温柔+陪伴）
                    if (ctx.Knot == KnotType.Despair && matched)
                    {
                        ctx.FocusMax += 1;
                        result.Log += " 你的陪伴止住了它的下沉。";
                    }
                    result.Log += matched ? "共情与它的痛共振，心墙松动。" : "你尝试共情。";
                    break;
                }
                case PlayerAction.Speak:
                {
                    if (ctx.Knot == KnotType.Forgetfulness)
                    {
                        // 遗忘：说出它的名字，直接击碎（§5.4）
                        int nm = ResonanceTuning.ForgetfulnessNameReduce;
                        ctx.Wall = Math.Max(0, ctx.Wall - nm);
                        result.WallDelta -= nm;
                        result.Log += "你说出它的名字，它微微颤抖。";
                    }
                    else
                    {
                        bool ok = ctx.Dimensions[Dimension.Courage] >= ResonanceTuning.DimensionMatchThreshold;
                        if (ok)
                        {
                            int r = ResonanceTuning.SpeakMatchedReduce;
                            ctx.Wall = Math.Max(0, ctx.Wall - r);
                            result.WallDelta -= r;
                            result.Log += "你直说真话，心墙裂开。";
                        }
                        else
                        {
                            // 维度不足 → 激怒（Surge+）（§5.3）
                            ctx.Surge += ResonanceTuning.SpeakSurgePenalty;
                            result.SurgeDelta += ResonanceTuning.SpeakSurgePenalty;
                            result.Log += "你话未出口先怯，它更激动了。";
                        }
                    }
                    break;
                }
                case PlayerAction.Evidence:
                {
                    bool vsFalse = ctx.Knot == KnotType.Prejudice || ctx.Knot == KnotType.Rumor;
                    int e = vsFalse ? ResonanceTuning.EvidenceVsFalsehoodReduce : ResonanceTuning.EvidenceGeneralReduce;
                    // 网络暴力需 NPC 出面，玩家举证弱（§5.4）
                    if (ctx.Knot == KnotType.NetViolence) e = ResonanceTuning.EvidenceGeneralReduce;

                    // 执念：举证 = "归还记忆"（§5.4 正解的一半）。
                    // 记忆是剧情给的东西，不是练级练出来的，因此不设维度门槛——
                    // 否则玩家属性不够时，执念唯一的正解就整条消失，战斗变成数学死锁。
                    if (ctx.Knot == KnotType.Obsession)
                    {
                        e = ResonanceTuning.MemoryReturnReduce;
                        ctx.Wall = Math.Max(0, ctx.Wall - e);
                        result.WallDelta -= e;
                        result.Log += "你把那段记忆还给了它，藤蔓松了一大截。";
                        break;
                    }

                    ctx.Wall = Math.Max(0, ctx.Wall - e);
                    result.WallDelta -= e;
                    result.Log += vsFalse ? "你举出事实，谎言之墙松动。" : "你试图举证。";
                    break;
                }
                case PlayerAction.Guard:
                {
                    // 守护：减免本回合情绪伤害、护同伴（§5.3）。对执念还能抑制其修复。
                    ctx.GuardedThisTurn = true;

                    // 执念：守护 = 正解的另一半 —— 护住它想缠住的东西，藤蔓才会松手。
                    // 同样不设维度门槛：愿意挡在前面是一个选择，不是一项属性。
                    // R2：守护维度的加成只提升"伤害减免"，此处的削墙量固定为 ObsessionGuardReduce。
                    if (ctx.Knot == KnotType.Obsession)
                    {
                        int g = ResonanceTuning.ObsessionGuardReduce;
                        ctx.Wall = Math.Max(0, ctx.Wall - g);
                        result.WallDelta -= g;
                        result.Log += " 它想缠的东西被你护住了，藤蔓松了一圈。";
                    }
                    else
                    {
                        result.Log += "你挡在它与所爱之间。";
                    }
                    break;
                }
                case PlayerAction.Imagine:
                {
                    // 想象：改变场景，大幅降 Surge（§5.3）。
                    // R2：童心（Childlike）达标时降幅从基础 4 提升到 5；实际减少量不超过当前 Surge。
                    bool matched = ctx.Dimensions[Dimension.Childlike] >= ResonanceTuning.DimensionMatchThreshold;
                    int reduce = matched ? ResonanceTuning.ImagineSurgeReduceMatched : ResonanceTuning.ImagineSurgeReduce;
                    int s = Math.Min(ctx.Surge, reduce);
                    ctx.Surge -= s;
                    result.SurgeDelta -= s;
                    result.Log += "你把战场变成它怀念的地方，它的情绪平复。";
                    break;
                }
                case PlayerAction.Silence:
                {
                    // 沉默：对谣言/网暴是唯一正解；对其它心结为中性行动（不削墙）。
                    result.Log += "你沉默，不接它的话。";
                    break;
                }
            }
        }

        /// <summary>
        /// 心结体对"本次行动"的反应。这里是写死红线所在（§5.4）。
        /// </summary>
        private static void ApplyKnotReaction(ref ResonanceBattleContext ctx, PlayerAction action, bool responded, ref TurnResult result)
        {
            // —— 谣言 / 网络暴力：被回应就分裂 / 增殖；沉默使其停止复制 ——
            if (ResonanceKnots.ReplicatesOnResponse(ctx.Knot))
            {
                if (responded)
                {
                    // 写死：每被回应一次分裂成两个
                    int before = ctx.Copies;
                    ctx.Copies = Math.Min(ResonanceTuning.RumorSplitCap, ctx.Copies * 2);
                    result.CopiesDelta = ctx.Copies - before;
                    result.Split = true;
                    // 回应同时推高情绪烈度
                    int surgeUp = 2;
                    ctx.Surge += surgeUp;
                    result.SurgeDelta += surgeUp;
                    result.Log += " 它分裂成更多团黑雾——回应只会让它壮大。";
                }
                else // 沉默
                {
                    int before = ctx.Copies;
                    ctx.Copies = Math.Max(0, ctx.Copies - ResonanceTuning.RumorDissipateOnSilence);
                    result.CopiesDelta = ctx.Copies - before;
                    result.Log += " 你不回应，黑雾慢慢散去。";
                }
            }
            // 其它心结对单次行动无额外"分裂"型反应；其机制体现在敌人被动回合（ApplyEnemyTurn）。
        }

        /// <summary>
        /// 敌人被动回合行动（按 Surge 烈度）。设计文档 §5.2 / §5.4。
        /// </summary>
        private static void ApplyEnemyTurn(ref ResonanceBattleContext ctx, PlayerAction action, bool responded, ref TurnResult result)
        {
            int severity = ctx.Surge;
            int damage = 0;

            switch (ctx.Knot)
            {
                case KnotType.Fear:
                    // 恐惧：制造幻象降低专注
                    damage = ResonanceTuning.FearFocusDrainBase + Math.Max(0, severity - 1);
                    break;

                case KnotType.Obsession:
                    // 执念：每回合修复心墙；守护可抑制（你护住了它想缠住的东西）
                    int repair = ResonanceTuning.ObsessionRepairBase + Math.Max(0, severity - 1);

                    // 藤蔓也会累：僵持越久，它每回合缠回去的越少。
                    // 这是"绝不卡死"的兜底 —— 用 Turn（单调递增）而不是"连续无进展数"，
                    // 否则会出现"松动一回合 → 计数清零 → 又缠紧"的震荡，玩家永远走不出去。
                    int weaken = ctx.Turn / ResonanceTuning.StallTurnsPerWeaken;
                    if (weaken > 0)
                    {
                        repair = Math.Max(0, repair - weaken);
                        result.Log += " 它缠得比刚才松了一点。";
                    }

                    if (ctx.GuardedThisTurn) repair = Math.Max(0, repair - EffectiveGuardDamageReduction(ctx));
                    ctx.Wall = Math.Min(ctx.WallMax, ctx.Wall + repair);
                    result.WallDelta += repair;

                    // 修复量必须写出来。心墙自己长回去却不告诉玩家，
                    // 玩家只会得出"我明明削了它，怎么没变化"——然后判定这个战斗是坏的。
                    if (repair > 0) result.Log += $" 它重新缠紧，心墙 +{repair}。";
                    else result.Log += " 它没能缠回去。";
                    break;

                case KnotType.Despair:
                    // 绝望：每回合降低专注上限
                    int fd = ResonanceTuning.DespairFocusMaxDrainBase + Math.Max(0, severity - 1);
                    ctx.FocusMax = Math.Max(1, ctx.FocusMax - fd);
                    damage = ResonanceTuning.EnemyBaseSurgeDamage;
                    break;

                case KnotType.Jealousy:
                    // 嫉妒：复制玩家"上回合"行动 → 若上回合是竞争性行动则它更激动（Surge+）；
                    //       共情 / 沉默不与它比较，安全（§5.4）。
                    if (ctx.LastPlayerAction.HasValue
                        && ctx.LastPlayerAction.Value != PlayerAction.Empathize
                        && ctx.LastPlayerAction.Value != PlayerAction.Silence)
                    {
                        ctx.Surge += 1;
                        result.SurgeDelta += 1;
                    }
                    damage = ResonanceTuning.EnemyBaseSurgeDamage;
                    break;

                case KnotType.Rumor:
                case KnotType.NetViolence:
                    // 副本越多，每回合侵蚀专注越狠；沉默（未回应）时它被动，不攻击。
                    damage = responded
                        ? (1 + Math.Max(0, ctx.Copies - 1) + Math.Max(0, severity - 1))
                        : 0;
                    break;

                default:
                    damage = ResonanceTuning.EnemyBaseSurgeDamage + Math.Max(0, severity - 1);
                    break;
            }

            // 守护减免本回合情绪伤害（执念已在上面单独处理过修复抑制）
            if (ctx.GuardedThisTurn && ctx.Knot != KnotType.Obsession)
                damage = Math.Max(0, damage - EffectiveGuardDamageReduction(ctx));

            if (damage > 0)
            {
                ctx.Focus = Math.Max(0, ctx.Focus - damage);
                result.FocusDelta -= damage;
                result.Log += $" 它的情绪卷走 {damage} 点专注。";
            }

            ctx.GuardedThisTurn = false;
            ctx.LastPlayerAction = action;
        }
    }
}
