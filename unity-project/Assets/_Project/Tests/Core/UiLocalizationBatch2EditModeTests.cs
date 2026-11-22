using MRS.Core;
using MRS.Core.Chapter;
using MRS.Core.Controls;
using MRS.Core.UI;
using NUnit.Framework;
using UnityEngine;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 第一章 UI 本地化第二批（L10N-14）EditMode 回归。
    ///
    /// 覆盖三条真实调用链的取值规则：章节目标/Toast/过场标题从 ch1.asset 取 key + 中文原文，
    /// 图鉴解锁 Toast 仅前缀走 L.Get，输入设备按键替换仍在 L.Get 之后按原顺序执行。
    /// 本夹具只读正式资产，不修改任何剧情数据、不写存档。
    /// </summary>
    [TestFixture]
    public class UiLocalizationBatch2EditModeTests
    {
        private ChapterSequenceConfig _ch1;

        [SetUp]
        public void SetUp()
        {
            _ch1 = Resources.Load<ChapterSequenceConfig>("Chapter/ch1");
            Assert.That(_ch1, Is.Not.Null, "ch1.asset 无法从 Resources 载入");
        }

        [Test]
        public void Ch1Asset_ObjectiveAndToastKeys_MappedWithCanonicalChineseFallback()
        {
            Assert.That(_ch1.timeJumpTitleLocKey, Is.EqualTo("UI_CH1_TIMEJUMP_TITLE"));
            Assert.That(_ch1.timeJumpTitle, Is.EqualTo("第二天清晨"));

            AssertObjective("surface_chat", "UI_CH1_OBJECTIVE_001", "去后山看看小满");
            AssertObjective("reflectia", "UI_CH1_OBJECTIVE_002", "寻找碎片入口");
            AssertObjective("fragment", "UI_CH1_OBJECTIVE_003", "面对执念");

            AssertToast("surface_chat", "UI_CH1_TOAST_001", "你伏在柜台上睡着了，世界沉入映界……");
            AssertToast("fragment", "UI_CH1_TOAST_002", "心结消解，归途之门在身后开启。");
            AssertToast("finale", "UI_CH1_TOAST_003", "第 1 章《小猪的新房》· 完");
        }

        [Test]
        public void Ch1Asset_OnlySixApprovedStepKeys_AreMapped()
        {
            int objectives = 0;
            int toasts = 0;
            foreach (var step in _ch1.steps)
            {
                if (step == null) continue;
                foreach (var actions in new[] { step.onEnter, step.onComplete })
                {
                    if (actions == null) continue;
                    if (!string.IsNullOrEmpty(actions.objectiveLocKey)) objectives++;
                    if (!string.IsNullOrEmpty(actions.toastLocKey)) toasts++;
                }
            }
            Assert.That(objectives, Is.EqualTo(3), "仅允许 3 条目标 Key 映射");
            Assert.That(toasts, Is.EqualTo(3), "仅允许 3 条 Toast Key 映射");
        }

        [Test]
        public void CodexUnlockToast_UsesLocalizedPrefixAndOriginalName()
        {
            Assert.That(CodexUI.BuildCodexUnlockToast("小满"), Is.EqualTo("解锁新图鉴：小满"));
            Assert.That(CodexUI.BuildCodexUnlockToast("missing-id"), Is.EqualTo("解锁新图鉴：missing-id"));
        }

        [Test]
        public void InputPromptManager_Localize_DeviceConversionUnchanged()
        {
            const string hint = "按 E 交谈";
            Assert.That(InputPromptManager.Localize(hint, InputScheme.KeyboardMouse), Is.EqualTo("按 E 交谈"));
            Assert.That(InputPromptManager.Localize(hint, InputScheme.Gamepad), Is.EqualTo("按 A 交谈"));
            // 触屏替换保留原文里的空格（既有行为，本轮不改变替换顺序与结果）。
            Assert.That(InputPromptManager.Localize(hint, InputScheme.Touch), Is.EqualTo("轻触 交谈"));
            Assert.That(InputPromptManager.Localize("按 T 切换", InputScheme.Gamepad), Is.EqualTo("按 X 切换"));
            Assert.That(InputPromptManager.Localize("按 T 切换", InputScheme.Touch), Is.EqualTo("切换层 切换"));
        }

        [Test]
        public void L_Get_MissingOrEmptyKey_ReturnsChineseFallback()
        {
            Assert.That(L.Get("UI_CH1_NOT_EXIST_TEST", "中文回退"), Is.EqualTo("中文回退"));
            Assert.That(L.Get(null, "中文回退"), Is.EqualTo("中文回退"));
            Assert.That(L.Get(string.Empty, "中文回退"), Is.EqualTo("中文回退"));
        }

        private void AssertObjective(string stepId, string key, string chinese)
        {
            var step = _ch1.FindStep(stepId);
            Assert.That(step, Is.Not.Null, $"找不到步骤 {stepId}");
            Assert.That(step.onEnter.objectiveLocKey, Is.EqualTo(key), $"{stepId} 目标 Key");
            Assert.That(step.onEnter.objectiveText, Is.EqualTo(chinese), $"{stepId} 目标中文 fallback");
        }

        private void AssertToast(string stepId, string key, string chinese)
        {
            var step = _ch1.FindStep(stepId);
            Assert.That(step, Is.Not.Null, $"找不到步骤 {stepId}");
            string actualKey = step.onEnter.toastLocKey;
            string actualText = step.onEnter.toastText;
            if (string.IsNullOrEmpty(actualKey))
            {
                actualKey = step.onComplete.toastLocKey;
                actualText = step.onComplete.toastText;
            }
            Assert.That(actualKey, Is.EqualTo(key), $"{stepId} Toast Key");
            Assert.That(actualText, Is.EqualTo(chinese), $"{stepId} Toast 中文 fallback");
        }
    }
}
