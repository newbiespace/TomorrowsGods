using System;
using NUnit.Framework;
using MRS.Core.Resonance;

namespace MRS.Tests.Resonance
{
    /// <summary>
    /// 共鸣对决状态机单元测试（EditMode）。
    ///
    /// 目的：把「P4 底层逻辑不被改崩」的护城河固化下来 —— 尤其针对设计文档 §5.4 写死的两条红线：
    ///  · 谣言 / 网络暴力：被回应就分裂（Copies ×2），沉默使其消散（Copies -1）。
    ///  · 无惩罚性失败：Focus<=0 仅 Collapsed，不死亡、不 Game Over。
    ///
    /// 全部用例走 <see cref="ResonanceManager.Simulate"/> 纯逻辑入口，不依赖 UnityEngine。
    /// </summary>
    [TestFixture]
    public class ResonanceManagerTests
    {
        // —— 工具：用与运行时一致的起始配置构造一份新的战斗上下文 ——
        private static ResonanceBattleContext NewCtx(KnotType knot, MindDimensions dims, ResonanceConfig? cfg = null)
        {
            var mgr = new ResonanceManager();
            mgr.Start(knot, dims, cfg);
            return mgr.Context;
        }

        private static MindDimensions Zero() => new MindDimensions();

        // =========================================================
        //  不变量 1：谣言 —— 沉默是解，连续 3 次沉默化解；中间回合敌人不攻击
        // =========================================================
        [Test]
        public void Rumor_SilenceResolves_NoEnemyDamageBetween()
        {
            var ctx = NewCtx(KnotType.Rumor, Zero());
            Assert.AreEqual(3, ctx.Copies, "谣言起始应有 3 个副本");
            Assert.AreEqual(BattleStatus.Ongoing, ctx.Status);

            var r1 = ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            Assert.AreEqual(BattleStatus.Ongoing, ctx.Status, "第一次沉默后仍未化解");
            Assert.IsFalse(r1.Split, "沉默不应触发分裂");
            Assert.AreEqual(0, r1.FocusDelta, "沉默回合敌人不攻击，专注净变化应为 0");
            Assert.IsFalse(r1.Log.Contains("卷走"), "沉默回合不应有敌人伤害文案");

            var r2 = ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            Assert.AreEqual(BattleStatus.Ongoing, ctx.Status, "第二次沉默后仍未化解");
            Assert.AreEqual(0, r2.FocusDelta, "沉默回合敌人不攻击，专注净变化应为 0");

            var r3 = ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            Assert.AreEqual(BattleStatus.Resonated, ctx.Status, "第三次沉默后必须化解");
            Assert.AreEqual(0, ctx.Copies, "化解时副本应归零");
            Assert.IsTrue(r3.StatusAfter == BattleStatus.Resonated);
        }

        // =========================================================
        //  不变量 2：谣言 —— 任何非沉默行动都被回应，触发分裂 + 副本翻倍 + 情绪 +2
        // =========================================================
        [Test]
        public void Rumor_AnyResponseSplits_CopiesDoubled_SurgeUp()
        {
            // 用「倾听」：它本身不加 Surge，因此本回合 SurgeDelta 纯粹来自分裂反应（+2）
            var ctx = NewCtx(KnotType.Rumor, Zero());
            int before = ctx.Copies;

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Listen);
            Assert.IsTrue(r.Responded, "倾听属于「回应」");
            Assert.IsTrue(r.Split, "被回应必须分裂");
            Assert.AreEqual(before * 2, ctx.Copies, "副本应翻倍");
            Assert.AreEqual(2, r.SurgeDelta, "分裂反应固定推高情绪 +2（倾听本身不加 Surge）");
        }

        [Test]
        public void Rumor_EvidenceAndSpeakAlsoSplit()
        {
            var c1 = NewCtx(KnotType.Rumor, Zero());
            int b1 = c1.Copies;
            var r1 = ResonanceManager.Simulate(ref c1, PlayerAction.Evidence);
            Assert.IsTrue(r1.Split);
            Assert.AreEqual(b1 * 2, c1.Copies, "举证（非沉默）同样分裂");

            var c2 = NewCtx(KnotType.Rumor, Zero());
            int b2 = c2.Copies;
            var r2 = ResonanceManager.Simulate(ref c2, PlayerAction.Speak);
            Assert.IsTrue(r2.Split);
            Assert.AreEqual(b2 * 2, c2.Copies, "直说（非沉默）同样分裂");
        }

        // =========================================================
        //  不变量 3：偏见 —— 举证破除谎言之墙（-5），强行共情无效（墙不变）
        // =========================================================
        [Test]
        public void Prejudice_EvidenceBreaksWall_EmpathizeFutile()
        {
            var ctx = NewCtx(KnotType.Prejudice, Zero()); // 默认 Wall=10
            int before = ctx.Wall;

            var rEv = ResonanceManager.Simulate(ref ctx, PlayerAction.Evidence);
            Assert.AreEqual(-5, rEv.WallDelta, "举证对偏见类应大幅削墙 -5");
            Assert.AreEqual(before - 5, ctx.Wall);

            var ctx2 = NewCtx(KnotType.Prejudice, Zero());
            int before2 = ctx2.Wall;
            var rEm = ResonanceManager.Simulate(ref ctx2, PlayerAction.Empathize);
            Assert.AreEqual(0, rEm.WallDelta, "偏见只接受旧信息，共情无效，墙不变");
            Assert.AreEqual(before2, ctx2.Wall);
        }

        // =========================================================
        //  不变量 4：直说 —— 勇气不足激怒（+3 Surge，墙不降）；勇气达标破墙（-4）
        // =========================================================
        [Test]
        public void Speak_DimensionGating()
        {
            // 勇气不足
            var cLow = NewCtx(KnotType.Fear, Zero()); // Wall=10, Surge=2
            int wallLow = cLow.Wall;
            var rLow = ResonanceManager.Simulate(ref cLow, PlayerAction.Speak);
            Assert.AreEqual(3, rLow.SurgeDelta, "维度不足应激怒：Surge +3");
            Assert.AreEqual(0, rLow.WallDelta, "维度不足墙不应下降");
            Assert.AreEqual(wallLow, cLow.Wall);

            // 勇气达标
            var dims = new MindDimensions { Courage = 2 };
            var cHigh = NewCtx(KnotType.Fear, dims);
            int wallHigh = cHigh.Wall;
            var rHigh = ResonanceManager.Simulate(ref cHigh, PlayerAction.Speak);
            Assert.AreEqual(-4, rHigh.WallDelta, "维度达标应破墙 -4");
            Assert.AreEqual(0, rHigh.SurgeDelta, "维度达标不应激怒");
            Assert.AreEqual(wallHigh - 4, cHigh.Wall);
        }

        // =========================================================
        //  不变量 5：执念 —— 每回合修复心墙（+2）；守护＝正解（削墙 + 抑制修复）
        // =========================================================
        [Test]
        public void Obsession_RepairsWall_GuardSuppressesAndReduces()
        {
            // (a) 不守护：每回合修复 +2（Surge=2 → base1 + (2-1)）
            var ctx = NewCtx(KnotType.Obsession, Zero());
            ctx.Wall = 5; // 压到上限以下以观察修复

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Listen);
            Assert.AreEqual(2, r.WallDelta, "执念每回合修复心墙 +2");
            Assert.AreEqual(7, ctx.Wall, "5 + 2 修复");
            Assert.IsTrue(r.Log.Contains("重新缠紧"),
                "修复必须写进日志：看不见的修复，玩家只会以为战斗坏了");

            // (b) 守护：削墙 3，且当回合修复被完全抑制（§5.4 正解「守护」的一半）
            var ctx2 = NewCtx(KnotType.Obsession, Zero());
            ctx2.Wall = 5;

            var r2 = ResonanceManager.Simulate(ref ctx2, PlayerAction.Guard);
            Assert.AreEqual(-ResonanceTuning.ObsessionGuardReduce, r2.WallDelta,
                "守护对执念：削心墙，且修复被抑制");
            Assert.AreEqual(5 - ResonanceTuning.ObsessionGuardReduce, ctx2.Wall);
        }

        // =========================================================
        //  不变量 7（回归）：零维度下执念仍必须可赢 —— 守护路径
        //
        //  【这次的 bug】设计文档 §5.4 写的执念正解是「守护 + 归还记忆」，
        //  但实现里"归还记忆"根本不存在，唯一削墙手段（共情/直说）又卡在
        //  温柔/勇气的维度门槛后面。新档玩家五维是 0 → 共情只削 1，
        //  而执念每回合修复 2 → 心墙单调递增，数学上无法获胜。
        //  正解不设维度门槛：愿意挡在前面是选择，不是属性。
        // =========================================================
        [Test]
        public void Obsession_ZeroDimensions_StillWinnableViaGuard()
        {
            var ctx = NewCtx(KnotType.Obsession, Zero());
            Assert.AreEqual(12, ctx.Wall, "执念起始心墙");

            int turns = 0;
            while (ctx.Status == BattleStatus.Ongoing && turns < 12)
            {
                ResonanceManager.Simulate(ref ctx, PlayerAction.Guard);
                turns++;
            }

            Assert.AreEqual(BattleStatus.Resonated, ctx.Status,
                "五维全 0 时，纯守护路径仍必须能化解执念（正解不得依赖属性门槛）");
            Assert.LessOrEqual(turns, 6, "正解路径应在 6 回合内结束，不该磨");
        }

        // =========================================================
        //  不变量 8：归还记忆 —— 举证对执念必须能净削心墙（零维度下同样成立）
        // =========================================================
        [Test]
        public void Obsession_EvidenceReturnsMemory_NetNegative_ZeroDimensions()
        {
            var ctx = NewCtx(KnotType.Obsession, Zero());
            int before = ctx.Wall;

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Evidence);

            Assert.Less(ctx.Wall, before,
                "零维度下归还记忆必须让心墙净下降（削墙 > 当回合修复）");
            Assert.IsTrue(r.Log.Contains("记忆"), "归还记忆应在日志里说清楚做了什么");
        }

        // =========================================================
        //  不变量 9（回归·根因）：松手判定 —— 削到 0 的当回合必须胜利
        //
        //  【真正的 bug】胜负判定原本在回合最末，而执念的"每回合修复 +N"在它之前。
        //  于是心墙最低只能降到修复量 N，永远 > 0：玩家把墙从 3 削到 0，它缠回 2，
        //  再削到 0，又缠回 2……无论玩家多会玩、维度多高，数学上都赢不了。
        //  修复方式：把"松手"判定提到敌人回合之前 —— 它不是被打碎的，是松开的。
        // =========================================================
        [Test]
        public void Obsession_ZeroWallResolvesImmediately_RepairCannotRevive()
        {
            var ctx = NewCtx(KnotType.Obsession, Zero());
            ctx.Wall = ResonanceTuning.MemoryReturnReduce; // 一击恰好归零的临界值

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Evidence);

            Assert.AreEqual(BattleStatus.Resonated, ctx.Status,
                "削到 0 的当回合必须判定共鸣达成（修复不得抢在它前面）");
            Assert.AreEqual(0, ctx.Wall, "修复不得在松手判定时把心墙拉回正数");
            Assert.IsTrue(r.Log.Contains("松开"), "松手应在日志里被说成「松开」而不是「打碎」");
        }

        // =========================================================
        //  不变量 10：正解之外仍要留一条可行路 —— 温柔达标时共情路径也能赢
        // =========================================================
        [Test]
        public void Obsession_MatchedEmpathize_AlsoWins()
        {
            var dims = new MindDimensions { Tenderness = ResonanceTuning.DimensionMatchThreshold };
            var ctx = NewCtx(KnotType.Obsession, dims);

            int turns = 0;
            while (ctx.Status == BattleStatus.Ongoing && turns < 30)
            {
                ResonanceManager.Simulate(ref ctx, PlayerAction.Empathize);
                turns++;
            }

            Assert.AreEqual(BattleStatus.Resonated, ctx.Status,
                "温柔达标时，不靠守护也应能靠共情赢（正解是最快的路，不该是唯一的路）");
            Assert.LessOrEqual(turns, 15, "这条次优路径不该磨太久");
        }

        // =========================================================
        //  不变量 6：非法行动（战斗已结束 / 专注不足）不改写上下文
        // =========================================================
        [Test]
        public void IllegalAction_DoesNotMutateContext()
        {
            // (a) 战斗已结束：先把谣言化解，再尝试行动
            var ctx = NewCtx(KnotType.Rumor, Zero());
            ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            ResonanceManager.Simulate(ref ctx, PlayerAction.Silence);
            Assert.AreEqual(BattleStatus.Resonated, ctx.Status);

            int turnSnap = ctx.Turn;
            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Speak);
            Assert.IsFalse(r.Valid, "战斗已结束的行动应判非法");
            Assert.AreEqual(BattleStatus.Resonated, ctx.Status, "状态不应被改写");
            Assert.AreEqual(turnSnap, ctx.Turn, "回合数不应推进");

            // (b) 专注不足：自定义配置 Focus=1，却要花 2 的直说
            var cfg = new ResonanceConfig { Wall = 10, Surge = 2, Focus = 1, FocusMax = 10, Copies = 1 };
            var ctx2 = NewCtx(KnotType.Fear, Zero(), cfg);
            Assert.AreEqual(1, ctx2.Focus);
            var r2 = ResonanceManager.Simulate(ref ctx2, PlayerAction.Speak);
            Assert.IsFalse(r2.Valid, "专注不足的直说应判非法");
            Assert.AreEqual(1, ctx2.Focus, "专注不应被扣");
            Assert.AreEqual(10, ctx2.Wall, "墙不应被动");
            Assert.AreEqual(0, ctx2.Turn, "回合不应推进");
        }

        // =========================================================
        //  TG-WB-SOUL-02-R2：Guard / Imagine 五维达标加成
        //  裁决：基础效果保留；Protection/Childlike >= DimensionMatchThreshold 时加成。
        // =========================================================
        [TestCase(0, ResonanceTuning.GuardDamageReduction)]
        [TestCase(1, ResonanceTuning.GuardDamageReduction)]
        [TestCase(2, ResonanceTuning.GuardDamageReductionMatched)]
        [TestCase(100, ResonanceTuning.GuardDamageReductionMatched)]
        public void R2_Guard_ProtectionBoostsDamageReduction(int protection, int expectedReduction)
        {
            var dims = new MindDimensions { Protection = protection };
            var ctx = NewCtx(KnotType.Fear, dims);
            Assert.AreEqual(expectedReduction, ResonanceManager.EffectiveGuardDamageReduction(ctx),
                "守护伤害减免应按 Protection 是否达标取值");

            // 实际回合：高 Surge 让 Fear 的情绪伤害足够大，以便区分减免 3 与 4
            var cfg = new ResonanceConfig { Wall = 10, Surge = 10, Focus = 15, FocusMax = 20, Copies = 1 };
            var ctx2 = NewCtx(KnotType.Fear, dims, cfg);
            var r = ResonanceManager.Simulate(ref ctx2, PlayerAction.Guard);
            int damageBeforeReduction = ResonanceTuning.FearFocusDrainBase + (cfg.Surge - 1);
            int expectedFocusDelta = -ResonanceTuning.GuardCost
                - (damageBeforeReduction - expectedReduction)
                + ResonanceTuning.FocusRegenPerTurn;
            Assert.AreEqual(expectedFocusDelta, r.FocusDelta,
                "Protection 达标时情绪伤害应少损失 1 点专注，基础效果不得丢失");
        }

        [TestCase(0, ResonanceTuning.ImagineSurgeReduce)]
        [TestCase(1, ResonanceTuning.ImagineSurgeReduce)]
        [TestCase(2, ResonanceTuning.ImagineSurgeReduceMatched)]
        [TestCase(100, ResonanceTuning.ImagineSurgeReduceMatched)]
        public void R2_Imagine_ChildlikeBoostsSurgeReduction(int childlike, int expectedReduce)
        {
            // Surge 足够大，避免 min 夹紧掩盖 4 与 5 的差异
            var cfg = new ResonanceConfig { Wall = 10, Surge = 20, Focus = 6, FocusMax = 20, Copies = 1 };
            var dims = new MindDimensions { Childlike = childlike };
            var ctx = NewCtx(KnotType.Fear, dims, cfg);

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Imagine);

            Assert.AreEqual(-expectedReduce, r.SurgeDelta,
                $"Childlike={childlike} 时的 Surge 降幅应为 -{expectedReduce}");
            Assert.AreEqual(cfg.Surge - expectedReduce, ctx.Surge, "想象后的当前 Surge");
        }

        [Test]
        public void R2_Imagine_NearZeroSurge_NeverNegative()
        {
            // Childlike 满级降幅 5 > 当前 Surge 2，实际降幅必须被夹到 2，Surge 不得为负
            var cfg = new ResonanceConfig { Wall = 10, Surge = 2, Focus = 6, FocusMax = 20, Copies = 1 };
            var dims = new MindDimensions { Childlike = 100 };
            var ctx = NewCtx(KnotType.Fear, dims, cfg);

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Imagine);

            Assert.AreEqual(-2, r.SurgeDelta, "实际降幅不得超过当前 Surge");
            Assert.AreEqual(0, ctx.Surge, "Surge 不得为负");
        }

        [Test]
        public void R2_Guard_NearZeroDamage_FocusNeverNegative()
        {
            // Surge=1 → Fear 情绪伤害 = 1，小于守护减免（含加成 4），减免后伤害为 0
            var cfg = new ResonanceConfig { Wall = 10, Surge = 1, Focus = 2, FocusMax = 20, Copies = 1 };
            var dims = new MindDimensions { Protection = 100 };
            var ctx = NewCtx(KnotType.Fear, dims, cfg);

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Guard);

            Assert.IsTrue(r.Valid, "专注恰好等于消耗时守护仍合法");
            Assert.GreaterOrEqual(ctx.Focus, 0, "专注不得为负");
            Assert.AreEqual(0, r.FocusDelta + ResonanceTuning.GuardCost - ResonanceTuning.FocusRegenPerTurn,
                "伤害被减到 0 后，专注损失仅来自消耗与回合恢复");
        }

        [Test]
        public void R2_Guard_ZeroDimensions_StillWinsObsession()
        {
            // R2 加成不得破坏既有不变量：五维全 0 仍能凭守护赢执念
            var ctx = NewCtx(KnotType.Obsession, Zero());
            int turns = 0;
            while (ctx.Status == BattleStatus.Ongoing && turns < 12)
            {
                ResonanceManager.Simulate(ref ctx, PlayerAction.Guard);
                turns++;
            }
            Assert.AreEqual(BattleStatus.Resonated, ctx.Status,
                "R2 加成不得给守护加维度门槛，全零维度仍须可胜执念");
            Assert.LessOrEqual(turns, 6, "守护路径仍应在 6 回合内结束");
        }

        [Test]
        public void R2_OtherActions_Unchanged()
        {
            // 直说：勇气不足激怒、达标破墙，均不受本轮改动影响
            var cfg = new ResonanceConfig { Wall = 10, Surge = 1, Focus = 10, FocusMax = 20, Copies = 1 };

            var cLow = NewCtx(KnotType.Fear, Zero(), cfg);
            var rSpeakLow = ResonanceManager.Simulate(ref cLow, PlayerAction.Speak);
            Assert.AreEqual(ResonanceTuning.SpeakSurgePenalty, rSpeakLow.SurgeDelta,
                "勇气不足仍激怒（Surge +3）");

            var dimsCourage = new MindDimensions { Courage = ResonanceTuning.DimensionMatchThreshold };
            var cHigh = NewCtx(KnotType.Fear, dimsCourage, cfg);
            var rSpeakHigh = ResonanceManager.Simulate(ref cHigh, PlayerAction.Speak);
            Assert.AreEqual(-ResonanceTuning.SpeakMatchedReduce, rSpeakHigh.WallDelta,
                "勇气达标仍大幅破墙");

            // 共情：温柔达标削墙强度不变
            var dimsTender = new MindDimensions { Tenderness = ResonanceTuning.DimensionMatchThreshold };
            var cEmp = NewCtx(KnotType.Fear, dimsTender, cfg);
            var rEmp = ResonanceManager.Simulate(ref cEmp, PlayerAction.Empathize);
            Assert.AreEqual(-ResonanceTuning.EmpathizeMatchedReduce, rEmp.WallDelta,
                "温柔达标共情强度不变");
        }
    }
}
