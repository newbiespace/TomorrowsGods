using System.Linq;
using NUnit.Framework;
using UnityEngine;
using MRS.Core.Chapter;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 章节流程配置自检单测（EditMode）。
    ///
    /// 护城河目标：第 2 章 / 后续内容会大量手写 ChapterSequenceConfig。
    /// <see cref="ChapterSequenceConfig.Validate"/> 是「配错能立刻知道」的防线——
    /// 断链的 nextStepId、重复的 stepId、EnteredScene 配错场景、异步动作塞进 onComplete，
    /// 这些错误过去只能在「玩到一半流程断了」时才暴露。本测试故意造几组断链配置，
    /// 锁死 Validate 必须能正确报错，同时确认一份干净配置不会误报。
    /// </summary>
    [TestFixture]
    public class ChapterSequenceConfigValidationTests
    {
        private ChapterSequenceConfig _cfg;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<ChapterSequenceConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
        }

        private static ChapterStepConfig Step(string id, string next = "")
        {
            return new ChapterStepConfig
            {
                stepId = id,
                nextStepId = next,
            };
        }

        [Test]
        public void EmptySteps_ReportsEmptyFlow()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>();
            var issues = _cfg.Validate();
            Assert.IsNotEmpty(issues, "空流程必须报错");
            Assert.IsTrue(issues.Any(i => i.Contains("流程为空")), "应报『流程为空』");
        }

        [Test]
        public void DuplicateStepId_ReportsDuplicate()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>
            {
                Step("a", "b"),
                Step("b", ""),
                Step("a", "b"), // 重复
            };
            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("stepId 重复")), "重复 stepId 必须被报出");
        }

        [Test]
        public void NullStep_ReportsNull()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>
            {
                Step("a", "b"),
                null,
            };
            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("null 阶段")), "null 阶段必须被报出");
        }

        [Test]
        public void MissingStepId_ReportsMissing()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>
            {
                Step("a", "b"),
                new ChapterStepConfig { stepId = "", nextStepId = "" }, // 空 id
            };
            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("没有 stepId")), "缺 stepId 必须被报出");
        }

        [Test]
        public void DanglingNextStepId_ReportsBrokenLink()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>
            {
                Step("a", "ghost"), // 指向不存在的节点
            };
            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("ghost") && i.Contains("不存在")),
                "指向不存在的 nextStepId 必须被报出（断链）");
        }

        [Test]
        public void EnteredScene_SameSceneAsTriggerScene_ReportsConflict()
        {
            var s = Step("a", "");
            s.trigger = ChapterTriggerKind.EnteredScene;
            s.scene = ChapterSceneFilter.LayerWorld;
            s.triggerScene = ChapterSceneFilter.LayerWorld; // 与 scene 相同 = 误配
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig> { s };

            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("scene") && i.Contains("triggerScene")),
                "EnteredScene 的 scene 与 triggerScene 相同必须被报出");
        }

        [Test]
        public void OnComplete_WithAsyncAction_ReportsAsyncNotSupported()
        {
            var s = Step("a", "b");
            s.onComplete.startDialogue = true; // onComplete 含异步动作
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig> { s };

            var issues = _cfg.Validate();
            Assert.IsTrue(issues.Any(i => i.Contains("onComplete") && i.Contains("异步")),
                "onComplete 含异步动作必须被报出（不支持）");
        }

        [Test]
        public void ValidLinearConfig_ReportsNoIssues()
        {
            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig>
            {
                Step("a", "b"),
                Step("b", "c"),
                Step("c", ""), // 终态
            };
            var issues = _cfg.Validate();
            Assert.IsEmpty(issues, $"干净的线性流程不应报错，实际报了：{string.Join(" | ", issues)}");
        }

        [Test]
        public void ValidConfig_WithEnteredSceneCrossScene_ReportsNoIssues()
        {
            var enter = Step("arrive", "");
            enter.trigger = ChapterTriggerKind.EnteredScene;
            enter.scene = ChapterSceneFilter.Any;
            enter.triggerScene = ChapterSceneFilter.FragmentWorld; // 跨场景，合法

            var after = Step("after", "");
            after.onEnter.autoSave = true; // 同步动作，合法

            _cfg.steps = new System.Collections.Generic.List<ChapterStepConfig> { enter, after };
            var issues = _cfg.Validate();
            Assert.IsEmpty(issues, $"合法的跨场景 EnteredScene 不应报错，实际报了：{string.Join(" | ", issues)}");
        }
    }
}
