using System.Linq;
using MRS.Core;
using MRS.Core.Assets;
using MRS.Core.Chapter;
using MRS.Core.Codex;
using MRS.Core.Controls;
using MRS.Core.Dialogue;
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

        // ===== L10N-18：NPC / Codex 定向接入 =====

        [Test]
        public void NpcCodexEntries_HaveExpectedLocKeysAndUnchangedChinese()
        {
            AssertEntry("Codex/Codex_Ledger_LinSurface", "codex_lin_surface",
                "UI_CODEX_LIN_SURFACE_TITLE", "林阿婆的表层愿望",
                "UI_CODEX_LIN_SURFACE_BODY", "她说，最大的心愿是能再给孙女做一顿桂花糕。");
            AssertEntry("Codex/Codex_Ledger_LinTrue", "codex_lin_true",
                "UI_CODEX_LIN_TRUE_TITLE", "林阿婆的真实梦想",
                "UI_CODEX_LIN_TRUE_BODY", "其实她真正想要的，是在自己还认得所有人的时候，好好说一次再见。");
            AssertEntry("Codex/Codex_Ledger_LinRegret", "codex_lin_regret",
                "UI_CODEX_LIN_REGRET_TITLE", "林阿婆的遗憾",
                "UI_CODEX_LIN_REGRET_BODY", "那年冬天，她把孙女最爱的红围巾弄丢了，至今没敢告诉她。");
            AssertEntry("Codex/Codex_Note_Life_1", "codex_note_life_1",
                "UI_CODEX_NOTE_LIFE_1_TITLE", "衰老与记忆",
                "UI_CODEX_NOTE_LIFE_1_BODY", "海马体随年龄萎缩，记忆会先褪去最近的、再褪去最远的——所以老人常记得年少，却忘了早饭。");
            AssertEntry("Codex/Codex_Note_Animal_1", "codex_note_animal_1",
                "UI_CODEX_NOTE_ANIMAL_1_TITLE", "渡鸦的礼物",
                "UI_CODEX_NOTE_ANIMAL_1_BODY", "渡鸦会把闪亮的东西藏起来当‘礼物’。它们能记住上百个藏食点长达数月。");
        }

        [Test]
        public void NpcCodexKeys_HitZhTableAndCodexUIUsesLocalizedValues()
        {
            AssertDisplay("Codex/Codex_Ledger_LinSurface", "UI_CODEX_LIN_SURFACE_TITLE", "林阿婆的表层愿望",
                "UI_CODEX_LIN_SURFACE_BODY", "她说，最大的心愿是能再给孙女做一顿桂花糕。");
            AssertDisplay("Codex/Codex_Ledger_LinTrue", "UI_CODEX_LIN_TRUE_TITLE", "林阿婆的真实梦想",
                "UI_CODEX_LIN_TRUE_BODY", "其实她真正想要的，是在自己还认得所有人的时候，好好说一次再见。");
            AssertDisplay("Codex/Codex_Ledger_LinRegret", "UI_CODEX_LIN_REGRET_TITLE", "林阿婆的遗憾",
                "UI_CODEX_LIN_REGRET_BODY", "那年冬天，她把孙女最爱的红围巾弄丢了，至今没敢告诉她。");
            AssertDisplay("Codex/Codex_Note_Life_1", "UI_CODEX_NOTE_LIFE_1_TITLE", "衰老与记忆",
                "UI_CODEX_NOTE_LIFE_1_BODY", "海马体随年龄萎缩，记忆会先褪去最近的、再褪去最远的——所以老人常记得年少，却忘了早饭。");
            AssertDisplay("Codex/Codex_Note_Animal_1", "UI_CODEX_NOTE_ANIMAL_1_TITLE", "渡鸦的礼物",
                "UI_CODEX_NOTE_ANIMAL_1_BODY", "渡鸦会把闪亮的东西藏起来当‘礼物’。它们能记住上百个藏食点长达数月。");
        }

        [Test]
        public void NpcCodexEmptyLocKey_FallsBackToAssetChinese()
        {
            var e = ScriptableObject.CreateInstance<CodexEntry>();
            e.title = "原文标题";
            e.body = "原文正文";
            e.titleLocKey = "";
            e.bodyLocKey = "";
            Assert.That(CodexUI.LocalizedTitle(e), Is.EqualTo("原文标题"));
            Assert.That(CodexUI.LocalizedBody(e), Is.EqualTo("原文正文"));
            UnityEngine.Object.DestroyImmediate(e);
        }

        [Test]
        public void OriginalTwentyKeys_StillHitZhTable()
        {
            string[] keys =
            {
                "DLG_CH1_XIAOMAN_008", "UI_CH1_HINT_INTERACT", "UI_CH1_TOAST_CODEX_UNLOCK_PREFIX",
                "DLG_CH1_LIXIAO_002", "DLG_CH1_XIAOMAN_007", "DLG_CH1_LAOZHOU_002",
                "DLG_CH1_LAOZHOU_004", "DLG_CH1_XIAODENG_005", "DLG_CH1_XIAODENG_012",
                "DLG_CH1_AYING_002", "DLG_CH1_XIAOMAN_023", "UI_CH1_OBJECTIVE_001",
                "UI_CH1_OBJECTIVE_002", "UI_CH1_OBJECTIVE_003", "UI_CH1_TOAST_001",
                "UI_CH1_TOAST_002", "UI_CH1_TOAST_003", "UI_CH1_TIMEJUMP_TITLE",
                "UI_CH1_RESULT_TITLE", "UI_CH1_RESULT_SUBTITLE",
            };
            Assert.That(keys.Length, Is.EqualTo(20));
            foreach (var key in keys)
                Assert.That(L.Get(key, "__MISS__"), Is.Not.EqualTo("__MISS__"), $"原 Key 回归：{key}");
        }

        private static void AssertEntry(string path, string id, string titleKey, string title,
            string bodyKey, string body)
        {
            var e = Resources.Load<CodexEntry>(path);
            Assert.That(e, Is.Not.Null, $"找不到 CodexEntry：{path}");
            Assert.That(e.id, Is.EqualTo(id), $"{path} id 不应变化");
            Assert.That(e.title, Is.EqualTo(title), $"{path} 中文标题不应变化");
            Assert.That(e.body, Is.EqualTo(body), $"{path} 中文正文不应变化");
            Assert.That(e.titleLocKey, Is.EqualTo(titleKey), $"{path} titleLocKey");
            Assert.That(e.bodyLocKey, Is.EqualTo(bodyKey), $"{path} bodyLocKey");
        }

        private static void AssertDisplay(string path, string titleKey, string title,
            string bodyKey, string body)
        {
            Assert.That(L.Get(titleKey, "__MISS__"), Is.EqualTo(title), $"{titleKey} 中文命中");
            Assert.That(L.Get(bodyKey, "__MISS__"), Is.EqualTo(body), $"{bodyKey} 中文命中");

            var e = Resources.Load<CodexEntry>(path);
            Assert.That(e, Is.Not.Null, $"找不到 CodexEntry：{path}");
            Assert.That(CodexUI.LocalizedTitle(e), Is.EqualTo(title), $"{path} 标题显示值");
            Assert.That(CodexUI.LocalizedBody(e), Is.EqualTo(body), $"{path} 正文显示值");
            Assert.That(CodexUI.BuildCodexUnlockToast(CodexUI.LocalizedTitle(e)),
                Is.EqualTo("解锁新图鉴：" + title), $"{path} 解锁 Toast 前缀 + 本地化标题");
        }

        // ===== L10N-20：阿萤手册 Codex 资产与解锁接线 =====

        [Test]
        public void AyingSwineSenseEntry_DiscoveredViaAssetProvider_WithCanonicalContent()
        {
            var go = new GameObject("TestAssetProvider_L10N20");
            var ap = go.AddComponent<AssetProvider>();
            try
            {
                // 与 CodexLibrary.Reload 完全相同的加载路径（单例在 EditMode 禁用，改用组件实例）
                var all = ap.LoadAllAssets<CodexEntry>();
                Assert.That(all.Length, Is.GreaterThanOrEqualTo(6),
                    "图鉴库应至少含 6 条 CodexEntry（5 既有 + 阿萤手册）");
                Assert.That(all.Where(e => e != null).Select(e => e.id), Is.Unique,
                    "图鉴 id 必须唯一");

                var e = all.FirstOrDefault(x => x != null && x.id == "codex_note_animal_2");
                Assert.That(e, Is.Not.Null, "加载路径应能发现 codex_note_animal_2");
                Assert.That(e.category, Is.EqualTo(CodexCategory.Note), "应归科普手账分类");
                Assert.That(e.noteCategory, Is.EqualTo(NoteCategory.Animal), "应归动物子类");
                Assert.That(e.title, Is.EqualTo("手账·动物｜家猪的感官"), "标题应与定稿原文逐字一致");
                Assert.That(e.body,
                    Is.EqualTo("家猪嗅觉发达，嗅觉神经元数量约为人类的数倍；它们对陌生气味与突然的声音反应强烈。福利养殖建议提供可躲藏空间与垫料。"),
                    "正文应与定稿原文逐字一致");
                Assert.That(e.titleLocKey, Is.EqualTo("UI_CODEX_NOTE_SWINE_SENSE_TITLE"));
                Assert.That(e.bodyLocKey, Is.EqualTo("UI_CODEX_NOTE_SWINE_SENSE_BODY"));
                Assert.That(e.npcId, Is.Empty, "科普手账不引用 NPC");
                Assert.That(e.npcName, Is.Empty, "科普手账不引用 NPC");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AyingSwineSenseKeys_HitZhTable_AndDisplayOnCodexUI()
        {
            const string title = "手账·动物｜家猪的感官";
            const string body =
                "家猪嗅觉发达，嗅觉神经元数量约为人类的数倍；它们对陌生气味与突然的声音反应强烈。福利养殖建议提供可躲藏空间与垫料。";

            Assert.That(L.Get("UI_CODEX_NOTE_SWINE_SENSE_TITLE", "__MISS__"), Is.EqualTo(title),
                "标题 Key 应命中表中中文");
            Assert.That(L.Get("UI_CODEX_NOTE_SWINE_SENSE_BODY", "__MISS__"), Is.EqualTo(body),
                "正文 Key 应命中表中中文");

            var e = Resources.Load<CodexEntry>("Codex/Codex_Note_Animal_2");
            Assert.That(e, Is.Not.Null, "找不到 Codex_Note_Animal_2 资产");
            Assert.That(CodexUI.LocalizedTitle(e), Is.EqualTo(title), "标题显示值");
            Assert.That(CodexUI.LocalizedBody(e), Is.EqualTo(body), "正文显示值");
            Assert.That(CodexUI.BuildCodexUnlockToast(CodexUI.LocalizedTitle(e)),
                Is.EqualTo("解锁新图鉴：" + title), "解锁 Toast 前缀 + 本地化标题");
        }

        [Test]
        public void Ch1F13Node_WiredToAyingCodex_WithoutTouchingOtherNodes()
        {
            var graph = Resources.Load<DialogueGraph>("Dialogue/DialogueGraph_ch1");
            Assert.That(graph, Is.Not.Null, "DialogueGraph_ch1 无法从 Resources 载入");

            var f13 = graph.GetNode("f13");
            Assert.That(f13, Is.Not.Null, "找不到 f13 节点");
            Assert.That(f13.collectCodexId, Is.EqualTo("codex_note_animal_2"),
                "f13 应接线到阿萤手册条目");
            // 对白内容、说话人与跳转关系不得因接线改变。
            // 断言来源：L10N-04（TG-CH01-L10N-04）裁决为最终正典——
            //   第一章 v1.0 定稿剧本 §7.2 L309 逐字文本；CONTENT_CONFLICTS.md §1
            //   将 66 字 S10-A 扩写登记为 RuntimeTextSuperseded（扩写里的手账正文
            //   已拆到独立 Key UI_CODEX_NOTE_SWINE_SENSE_*，不得拼回对白）。
            //   c86a9f6 / 76b5e7c 之后的本地化链路与 PlayMode F13 用例均采用此 26 字短文；
            //   不存在更晚的 66 字正式批准。落点：dialogue_ch1.csv:125 /
            //   dialogue_ch1_ending.csv:22 的 text 列及两张 DialogueGraph 的 f13.text。
            Assert.That(f13.speaker, Is.EqualTo("阿萤"));
            Assert.That(f13.text,
                Is.EqualTo("它闻不出味道。它能靠鼻子找到食物，也靠鼻子认出同类。"),
                "f13 对白应与 L10N-04 批准的定稿正典逐字一致（26 字，接线不得改台词）");
            Assert.That(f13.locKey, Is.EqualTo("DLG_CH1_AYING_002"),
                "f13 本地化引用 Key 不得因接线改变");
            Assert.That(f13.nextNodeId, Is.EqualTo("f14"), "跳转关系不得改变");
            Assert.That(f13.choices, Is.Null.Or.Empty, "f13 无选项，接线不得引入选项");

            // 本轮只动 f13：相邻节点与其余节点不受影响
            Assert.That(graph.GetNode("f12").collectCodexId, Is.Empty, "f12 不应被接线");
            Assert.That(graph.GetNode("f14").collectCodexId, Is.Empty, "f14 不应被接线");
            Assert.That(graph.GetNode("a04a").collectCodexId, Is.Empty, "a04a 不应被本轮接线");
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
