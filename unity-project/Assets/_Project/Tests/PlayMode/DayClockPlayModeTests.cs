using System.Collections;
using System.Reflection;
using MRS.Core.Clock;
using MRS.Core.Save;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 天数时钟测试（PlayMode · 只测 DayClock，不碰 Chapter1Director）。
    ///
    /// 【为什么不在 EditMode】DayClock 三个成员全走 SaveSystem.Instance，而 Instance 只在
    /// private Awake() 里赋值（SaveSystem.cs:223-226）。2026-11-07 一次性探针实测：EditMode 下
    /// AddComponent&lt;SaveSystem&gt;() **不触发 Awake** → Instance 恒 null → AdvanceDay/Reset 全是
    /// no-op（gameDay 始终 0）、CurrentDay 恒 1。在 EditMode 写断言只会得到「绿但什么都没测到」。
    /// PlayMode 下 Awake 自然运行，才测得到真逻辑。探针取证后已删除。
    ///
    /// 【存档安全】只改 SaveData 的内存字段，全程不调 Save()/AutoSave()。写盘的两条触发路径都掐掉：
    /// ① autoSaveInterval 置 0（Update 首行即 `if (autoSaveInterval &lt;= 0f) return`，SaveSystem.cs:242）
    /// —— PlayMode 下 Update 真的跑，不掐就是 120 秒后覆盖开发机真实的 save_auto.json；
    /// ② WorldStateDirector.SaveRequest 置 null —— Awake 把 AutoSave 挂在了它上面。
    /// SaveSystem 只在 Save/AutoSave 里写盘，OnDestroy 不写，故本夹具不碰任何存档文件。
    ///
    /// 【覆盖边界】这里测的是 DayClock 的纯逻辑；「进入某阶段才推进、同阶段只推进一次」由
    /// Chapter1Director 的 s_advancedDays 决定，按 2026-11-07 裁决暂缓，等人工 Play 确认日数稳定后再定。
    /// </summary>
    [TestFixture]
    public class DayClockPlayModeTests
    {
        private GameObject _go;
        private SaveSystem _save;

        [SetUp]
        public void SetUp()
        {
            // Instance 是先到先得（Awake 里 if (Instance != null) return），不清场就抢不到它，
            // DayClock 会去读写别人的存档 —— 断言看着绿，测的却不是本用例的数据。
            foreach (var existing in Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(existing.gameObject);

            _go = new GameObject("DayClockTestSaveSystem");
            _save = _go.AddComponent<SaveSystem>();
            DisableAutoSave();
            // 写盘路径有两条，Update 只是其中一条：Awake 还把 AutoSave 挂上了这个静态委托
            // （SaveSystem.cs:232），场景里任何 WorldStateDirector 变动都能触发它。两条都掐掉，
            // 「本夹具不碰存档文件」才是真的，而不是一句愿望。
            WorldStateDirector.SaveRequest = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            // Awake 把 AutoSave 挂上了这个静态委托；实例销毁后还留着它，
            // 之后任何 SaveRequest 都会打到已销毁对象上。
            WorldStateDirector.SaveRequest = null;
        }

        [UnityTest]
        public IEnumerator CurrentDay_FreshSave_IsDayOne()
        {
            yield return Ready();
            _save.Current.gameDay = 0;
            Assert.That(DayClock.CurrentDay, Is.EqualTo(1), "新档 gameDay=0 应按第 1 天处理");
        }

        [UnityTest]
        public IEnumerator CurrentDay_NegativeValue_ClampsToOne()
        {
            yield return Ready();
            _save.Current.gameDay = -4;
            Assert.That(DayClock.CurrentDay, Is.EqualTo(1), "脏档的负数天数不该显示成第 -4 天");
        }

        [UnityTest]
        public IEnumerator AdvanceDay_FromFreshSave_LandsOnDayTwo()
        {
            yield return Ready();
            _save.Current.gameDay = 0;
            DayClock.AdvanceDay();
            Assert.That(_save.Current.gameDay, Is.EqualTo(2),
                "gameDay=0 的基准按第 1 天算，推进一次应落第 2 天（不是第 1 天）");
            Assert.That(DayClock.CurrentDay, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator AdvanceDay_ByN_AddsExactlyN()
        {
            yield return Ready();
            _save.Current.gameDay = 5;
            DayClock.AdvanceDay(3);
            Assert.That(_save.Current.gameDay, Is.EqualTo(8));
            Assert.That(DayClock.CurrentDay, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator AdvanceDay_NonPositive_IsNoOp()
        {
            yield return Ready();
            _save.Current.gameDay = 5;
            DayClock.AdvanceDay(0);
            DayClock.AdvanceDay(-3);
            Assert.That(_save.Current.gameDay, Is.EqualTo(5), "by<=0 必须原样返回，不许倒流");
        }

        [UnityTest]
        public IEnumerator AdvanceDay_TwiceFromNewSave_ReachesDayThree()
        {
            yield return Ready();
            _save.Current.gameDay = 0;
            DayClock.AdvanceDay();
            DayClock.AdvanceDay();
            Assert.That(DayClock.CurrentDay, Is.EqualTo(3),
                "第一章 reflectia 与 ending 各推进一次：第 1 天 → 2 → 3（人工 Play 的日数断言即此）");
        }

        [UnityTest]
        public IEnumerator Reset_ReturnsToDayOne()
        {
            yield return Ready();
            _save.Current.gameDay = 7;
            DayClock.Reset();
            Assert.That(_save.Current.gameDay, Is.EqualTo(1));
            Assert.That(DayClock.CurrentDay, Is.EqualTo(1));
        }

        /// <summary>让 Awake 落定，并确认本用例真的抢到了 Instance（否则测的是别人的存档）。</summary>
        private IEnumerator Ready()
        {
            yield return null;
            Assert.That(SaveSystem.Instance, Is.SameAs(_save),
                "PlayMode 下 AddComponent 应触发 Awake 并抢到 Instance；不成立则 DayClock 读写的不是本用例的数据");
            Assert.That(_save.Current, Is.Not.Null);
        }

        /// <summary>
        /// 掐掉自动存档计时。字段是 private serialized，没有公开 setter；
        /// 找不到就**失败**而不是跳过 —— 静默跳过等于把「跑批覆盖真实存档」的风险留给人。
        /// </summary>
        private void DisableAutoSave()
        {
            var field = typeof(SaveSystem).GetField("autoSaveInterval",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null,
                "SaveSystem.autoSaveInterval 改名或消失了：自动存档未被掐掉，跑批可能覆盖真实 save_auto.json，先修测试再继续");
            field.SetValue(_save, 0f);
        }
    }
}