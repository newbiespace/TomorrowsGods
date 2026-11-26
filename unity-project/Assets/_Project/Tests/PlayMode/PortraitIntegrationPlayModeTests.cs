using System.Collections;
using MRS.Core.Dialogue;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 对话立绘接入的真实链路验收（PlayMode）。
    ///
    /// 【为什么需要这一层】
    /// batchmode 数值验收能证明「资源在、委托返回对、bounds 对」，证明不了
    /// 「玩家真的看到立绘」。这里加载 DialogueTest 场景、真实起播小满台词，
    /// 从 UIDocument 的公开元素树断言立绘槽位由隐藏变可见、背景图是对应 Sprite。
    ///
    /// 【只用公开 API / 公开元素树】
    /// 不读 DialogueUI 的私有字段：槽位按它自己的规格（110×150）定位，
    /// 显示状态与背景图从 style 读，重构 UI 内部实现时不必改测试。
    /// </summary>
    [TestFixture]
    public class PortraitIntegrationPlayModeTests
    {
        private const string SceneName = "DialogueTest";
        private const string XiaoManNode = "a09";      // speaker = 小满, portraitId = npc_xiaoman
        private const string NarrationNode = "a08";    // speaker = 旁白, portraitId 为空
        private const string XiaoDengNode = "a04c";    // speaker = 小灯, 2026-11-15 补立绘
        private const string LaoZhouNode = "br_paint_03"; // speaker = 老周, portraitId = npc_laoyi
        private const float SlotWidth = 110f;
        private const float SlotHeight = 150f;

        private DialogueRunner _runner;
        private UIDocument _doc;

        [TearDown]
        public void TearDown()
        {
            PortraitBook.ResetEmotions();
            // StartDialogue 起播会上对话锁；不复位会让后续测试继承锁态。
            InputLock.Unlock();
        }

        private IEnumerator Open()
        {
            PortraitBook.Install();
            PortraitBook.ResetEmotions();

            var op = PlayModeTestSceneLoader.LoadTestScene(SceneName, LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null, "DialogueTest 场景必须在 Build Settings 里");
            yield return op;
            yield return null;   // 让 DialogueUI.Start() 的 autoStart 跑完

            PortraitBook.Install();   // 域重载 / 场景切换后幂等再注册
            _runner = Object.FindFirstObjectByType<DialogueRunner>();
            _doc = Object.FindFirstObjectByType<UIDocument>();
            Assert.That(_runner, Is.Not.Null, "场景里没有 DialogueRunner");
            Assert.That(_doc, Is.Not.Null, "场景里没有 UIDocument");
        }

        /// <summary>在公开元素树里按槽位规格（110×150）找立绘容器。</summary>
        private static VisualElement FindSlot(VisualElement root)
        {
            if (root == null) return null;
            var w = root.style.width.value;
            var h = root.style.height.value;
            if (Mathf.Abs(w.value - SlotWidth) < 0.1f && Mathf.Abs(h.value - SlotHeight) < 0.1f)
                return root;
            foreach (var child in root.Children())
            {
                var found = FindSlot(child);
                if (found != null) return found;
            }
            return null;
        }

        [UnityTest]
        public IEnumerator XiaoManLine_ShowsPortraitSlotWithXiaoManSprite()
        {
            yield return Open();

            _runner.StartDialogue(XiaoManNode);
            yield return null;

            Assert.That(_runner.CurrentNode, Is.Not.Null);
            Assert.That(_runner.CurrentNode.speaker, Is.EqualTo("小满"),
                "起播节点 a09 应当是小满台词");

            var slot = FindSlot(_doc.rootVisualElement);
            Assert.That(slot, Is.Not.Null, "找不到 110×150 立绘槽位");
            Assert.That(slot.style.display.value, Is.EqualTo(DisplayStyle.Flex),
                "小满说话时立绘槽位应当显示（无图时默认 None）");
            var sprite = slot.style.backgroundImage.value.sprite;
            Assert.That(sprite, Is.Not.Null, "槽位没有设置立绘 Sprite");
            Assert.That(sprite.name, Is.EqualTo("chr_xiaoman_neutral"),
                "小满 neutral 立绘没接上");
        }

        [UnityTest]
        public IEnumerator EmotionSwitch_ChangesPortraitSpriteInSlot()
        {
            yield return Open();

            _runner.StartDialogue(XiaoManNode);
            yield return null;
            var slot = FindSlot(_doc.rootVisualElement);
            Assert.That(slot, Is.Not.Null);
            Assert.That(slot.style.backgroundImage.value.sprite.name,
                Is.EqualTo("chr_xiaoman_neutral"), "默认应为 neutral");

            // GoTo 会重新触发 OnNodeChanged -> DialogueUI.Render -> RefreshPortrait，
            // 因此不用重新起播整段对话就能验证表情切换在 UI 上真的生效。
            PortraitBook.SetEmotion("xiaoman", "sad");
            _runner.GoTo(XiaoManNode);
            yield return null;
            Assert.That(slot.style.backgroundImage.value.sprite.name,
                Is.EqualTo("chr_xiaoman_sad"), "切到 sad 后槽位应换图");

            PortraitBook.SetEmotion("xiaoman", "happy");
            _runner.GoTo(XiaoManNode);
            yield return null;
            Assert.That(slot.style.backgroundImage.value.sprite.name,
                Is.EqualTo("chr_xiaoman_happy"), "切到 happy 后槽位应换图");
        }

        [UnityTest]
        public IEnumerator NarrationLine_HidesPortraitSlot()
        {
            yield return Open();

            _runner.StartDialogue(NarrationNode);
            yield return null;

            var slot = FindSlot(_doc.rootVisualElement);
            Assert.That(slot, Is.Not.Null);
            Assert.That(slot.style.display.value, Is.EqualTo(DisplayStyle.None),
                "旁白无立绘，槽位应隐藏，对话框排版回退到纯文本");
        }

        /// <summary>2026-11-15 补齐：小灯（第一章台词 41 行）真实节点起播应显示其立绘。</summary>
        [UnityTest]
        public IEnumerator XiaoDengLine_ShowsPortraitSlotWithXiaoDengSprite()
        {
            yield return Open();

            _runner.StartDialogue(XiaoDengNode);
            yield return null;

            Assert.That(_runner.CurrentNode, Is.Not.Null);
            Assert.That(_runner.CurrentNode.speaker, Is.EqualTo("小灯"),
                "起播节点 a04c 应当是小灯台词");
            var slot = FindSlot(_doc.rootVisualElement);
            Assert.That(slot, Is.Not.Null);
            Assert.That(slot.style.display.value, Is.EqualTo(DisplayStyle.Flex),
                "小灯说话时立绘槽位应当显示");
            Assert.That(slot.style.backgroundImage.value.sprite, Is.Not.Null,
                "槽位没有设置小灯立绘 Sprite");
            Assert.That(slot.style.backgroundImage.value.sprite.name,
                Is.EqualTo("chr_xiaodeng_neutral"), "小灯 neutral 立绘没接上");
        }

        /// <summary>2026-11-15 补齐：老周（第一章台词 11 行）真实节点起播应显示其立绘。</summary>
        [UnityTest]
        public IEnumerator LaoZhouLine_ShowsPortraitSlotWithLaoZhouSprite()
        {
            yield return Open();

            _runner.StartDialogue(LaoZhouNode);
            yield return null;

            Assert.That(_runner.CurrentNode, Is.Not.Null);
            Assert.That(_runner.CurrentNode.speaker, Is.EqualTo("老周"),
                "起播节点 br_paint_03 应当是老周台词");
            var slot = FindSlot(_doc.rootVisualElement);
            Assert.That(slot, Is.Not.Null);
            Assert.That(slot.style.display.value, Is.EqualTo(DisplayStyle.Flex),
                "老周说话时立绘槽位应当显示");
            Assert.That(slot.style.backgroundImage.value.sprite, Is.Not.Null,
                "槽位没有设置老周立绘 Sprite");
            Assert.That(slot.style.backgroundImage.value.sprite.name,
                Is.EqualTo("chr_laozhou_neutral"), "老周 neutral 立绘没接上");
        }
    }
}
