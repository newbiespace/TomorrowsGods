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
        //  不变量 5：执念 —— 每回合修复心墙（+2）；守护当回合抑制修复
        // =========================================================
        [Test]
        public void Obsession_RepairsWall_GuardSuppresses()
        {
            var ctx = NewCtx(KnotType.Obsession, Zero());
            ctx.Wall = 5; // 压到上限以下以观察修复

            var r = ResonanceManager.Simulate(ref ctx, PlayerAction.Listen);
            Assert.AreEqual(2, r.WallDelta, "执念每回合修复心墙 +2");
            Assert.AreEqual(7, ctx.Wall, "5 + 2 修复");

            var ctx2 = NewCtx(KnotType.Obsession, Zero());
            ctx2.Wall = 5;
            var r2 = ResonanceManager.Simulate(ref ctx2, PlayerAction.Guard);
            Assert.AreEqual(0, r2.WallDelta, "守护当回合抑制执念修复");
            Assert.AreEqual(5, ctx2.Wall, "墙保持 5");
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
    }
}
