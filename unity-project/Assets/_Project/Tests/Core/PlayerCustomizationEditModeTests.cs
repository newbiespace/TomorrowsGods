using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.Core
{
    /// <summary>
    /// TG-DEV-07 / WP-C：主角自定义输入、持久化与占位符替换的针对性 EditMode 验证。
    ///
    /// 约束：不进入 Play Mode；所有 I/O 重定向到系统临时目录；不读取真实玩家存档；
    /// 不修改正式 DialogueGraph / 冻结剧情 / Save Schema。
    /// </summary>
    [TestFixture]
    public class PlayerCustomizationEditModeTests
    {
        private const BindingFlags InstanceAll =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticAll =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] FormalGraphPaths =
        {
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_s1_shop_night.asset",
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_s2.asset",
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_b_mirror_night.asset",
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_c_fragment.asset",
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_ending.asset",
        };

        private string _tempRoot;
        private string _previousRoot;
        private GameObject _saveGo;
        private GameObject _uiGo;
        private GameObject _dialogueUiGo;
        private SaveSystem _save;
        private PlayerCustomizationUI _ui;
        private DialogueUI _dialogueUi;

        [SetUp]
        public void SetUp()
        {
            _previousRoot = SaveSystem.SlotRootOverrideForTests;
            _tempRoot = Path.Combine(Path.GetTempPath(), "TG_DEV07_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            typeof(SaveSystem).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);
            _saveGo = new GameObject("Dev07Save");
            _save = _saveGo.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Instance", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { _save });
            ResetCurrent(new SaveData());

            _uiGo = new GameObject("Dev07CustomizationUI");
            _ui = _uiGo.AddComponent<PlayerCustomizationUI>();
            _ui.BindSave(_save);
            _dialogueUiGo = new GameObject("Dev07DialogueUI");
            _dialogueUi = _dialogueUiGo.AddComponent<DialogueUI>();
            DialogueUI.TextPostProcessor = null;
        }

        [TearDown]
        public void TearDown()
        {
            DialogueUI.TextPostProcessor = null;
            if (_dialogueUiGo != null) UnityEngine.Object.DestroyImmediate(_dialogueUiGo);
            if (_uiGo != null) UnityEngine.Object.DestroyImmediate(_uiGo);
            if (_saveGo != null) UnityEngine.Object.DestroyImmediate(_saveGo);
            typeof(SaveSystem).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);

            SaveSystem.SlotRootOverrideForTests = null;
            if (!string.IsNullOrEmpty(_previousRoot))
            {
                try { SaveSystem.SlotRootOverrideForTests = _previousRoot; }
                catch { /* 旧覆盖根可能已失效，不影响本用例清理 */ }
            }
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 临时目录清理失败不影响用例结果 */ }
        }

        // ---------- 姓名 ----------

        [Test]
        public void Name_ValidChineseAndFullWidthNormalization()
        {
            Assert.That(PlayerNameRules.TryNormalize("小雨", "zh-CN", null, out string name, out _), Is.True);
            Assert.That(name, Is.EqualTo("小雨"));

            Assert.That(PlayerNameRules.TryNormalize("Ａｌｉｃｅ", "zh-CN", null, out name, out _), Is.True);
            Assert.That(name, Is.EqualTo("Alice"));

            Assert.That(PlayerNameRules.TryNormalize("　阿禾　", "zh-CN", null, out name, out _), Is.True);
            Assert.That(name, Is.EqualTo("阿禾"));
        }

        [Test]
        public void Name_LengthRulesZhAndEnAndEmpty()
        {
            Assert.That(PlayerNameRules.TryNormalize("", "zh-CN", null, out string name, out string error), Is.True);
            Assert.That(name, Is.Empty);
            Assert.That(error, Is.Null.Or.Empty);

            Assert.That(PlayerNameRules.TryNormalize("阿", "zh-CN", null, out _, out _), Is.False);
            Assert.That(PlayerNameRules.TryNormalize("一二三四五六七八九", "zh-CN", null, out _, out _), Is.False);
            Assert.That(PlayerNameRules.TryNormalize("一二三四五六七八", "zh-CN", null, out _, out _), Is.True);
            Assert.That(PlayerNameRules.TryNormalize("Alexandria", "zh-CN", null, out _, out _), Is.False);
            Assert.That(PlayerNameRules.TryNormalize("Alexandria", "en-US", null, out _, out _), Is.True);
        }

        [Test]
        public void Name_RejectsDigitsEmojiControlsAndAngleBrackets()
        {
            string[] invalid = { "阿1", "阿😀", "阿\n禾", "<阿禾>", "阿-禾", "阿_禾" };
            foreach (string raw in invalid)
                Assert.That(PlayerNameRules.TryNormalize(raw, "zh-CN", null, out _, out string error),
                    Is.False, "应拒绝非法姓名：" + raw);
        }

        [Test]
        public void Name_UnicodeSurrogatePairCountsAsOneButStillRejected()
        {
            // 代理对按文本元素计数不会误判长度；但 emoji 本身不在允许字符集内。
            Assert.That(PlayerNameRules.TryNormalize("😀😀", "zh-CN", null, out _, out _), Is.False);
            Assert.That(PlayerNameRules.TryNormalize("小林", "ja-JP", null, out _, out _), Is.True);
        }

        [Test]
        public void Name_BlockedTermCollectionIsInjectedNotInvented()
        {
            var blocked = new List<string> { "admin" };
            Assert.That(PlayerNameRules.TryNormalize("Admin", "en-US", blocked, out _, out _), Is.False);
            Assert.That(PlayerNameRules.TryNormalize("Alice", "en-US", blocked, out _, out _), Is.True);
        }

        // ---------- 代词 / 外观 ----------

        [Test]
        public void Pronoun_CanonicalValuesAndDocumentAliases()
        {
            string[] accepted = { "", null, "   ", "0", "TA", "they", "她", "1", "she", "PLY_PRONOUN_1", "2", "he", "他" };
            foreach (string raw in accepted)
                Assert.That(PlayerPronounCodes.TryNormalize(raw, out _), Is.True, "应接受代词值：" + (raw ?? "null"));

            Assert.That(PlayerPronounCodes.TryNormalize("她", out string she), Is.True);
            Assert.That(she, Is.EqualTo("she"));
            Assert.That(PlayerPronounCodes.TryNormalize("他", out string he), Is.True);
            Assert.That(he, Is.EqualTo("he"));
            Assert.That(PlayerPronounCodes.TryNormalize("不说", out string none), Is.True);
            Assert.That(none, Is.Empty);
        }

        [Test]
        public void Pronoun_InvalidValueRejected()
        {
            Assert.That(PlayerPronounCodes.TryNormalize("x", out _), Is.False);
            var draft = new PlayerCustomizationDraft();
            Assert.That(draft.TrySetPronoun("x", out string error), Is.False);
            Assert.That(error, Is.EqualTo("未知代词选项"));
        }

        [Test]
        public void Avatar_ValidIdsAndMissingResourceFallback()
        {
            foreach (string id in PlayerCustomizationCatalog.AvatarIds)
            {
                Assert.That(PlayerCustomizationCatalog.IsValidAvatarId(id), Is.True, id);
                Assert.That(PlayerCustomizationCatalog.NormalizeAvatarId(id), Is.EqualTo(id));
            }
            Assert.That(PlayerCustomizationCatalog.IsValidAvatarId("chr_player_e"), Is.False);
            Assert.That(PlayerCustomizationCatalog.IsValidAvatarId(""), Is.True);
            Assert.That(PlayerCustomizationCatalog.DisplayAvatarId("chr_player_e"),
                Is.EqualTo(PlayerCustomizationCatalog.FallbackAvatarId));
            Assert.That(PlayerCustomizationCatalog.DisplayAvatarId(""),
                Is.EqualTo(PlayerCustomizationCatalog.FallbackAvatarId));
        }

        // ---------- 草稿 / 存档 ----------

        [Test]
        public void Draft_LoadFromExistingSaveEchoesValues()
        {
            Current.playerName = "小满的客人";
            Current.playerPronoun = "she";
            Current.avatarId = "chr_player_c";

            var draft = new PlayerCustomizationDraft();
            draft.LoadFrom(Current);

            Assert.That(draft.Name, Is.EqualTo("小满的客人"));
            Assert.That(draft.Pronoun, Is.EqualTo("she"));
            Assert.That(draft.AvatarId, Is.EqualTo("chr_player_c"));
            Assert.That(draft.IsDirty, Is.False);
        }

        [Test]
        public void Draft_ConfirmWritesSameSaveObjectAndRepeatedConfirmIsIdempotent()
        {
            SaveData target = Current;
            var draft = new PlayerCustomizationDraft();
            Assert.That(draft.TrySetName("小雨", out _), Is.True);
            Assert.That(draft.TrySetPronoun("她", out _), Is.True);
            Assert.That(draft.TrySetAvatarId("chr_player_b", out _), Is.True);

            Assert.That(draft.TryApplyTo(target, out _), Is.True);
            Assert.That(target.playerName, Is.EqualTo("小雨"));
            Assert.That(target.playerPronoun, Is.EqualTo("she"));
            Assert.That(target.avatarId, Is.EqualTo("chr_player_b"));

            Assert.That(draft.TryApplyTo(target, out _), Is.True);
            Assert.That(ReferenceEquals(target, Current), Is.True);
            Assert.That(target.playerName, Is.EqualTo("小雨"));
            Assert.That(draft.IsDirty, Is.False);
        }

        [Test]
        public void Draft_CancelRestoresLastConfirmedValuesAndDoesNotClearSave()
        {
            Current.playerName = "阿禾";
            Current.playerPronoun = "";
            Current.avatarId = "chr_player_a";

            var draft = new PlayerCustomizationDraft();
            draft.LoadFrom(Current);
            Assert.That(draft.TrySetName("小雨", out _), Is.True);
            Assert.That(draft.IsDirty, Is.True);
            draft.ResetToSaved();

            Assert.That(draft.Name, Is.EqualTo("阿禾"));
            Assert.That(Current.playerName, Is.EqualTo("阿禾"));
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.False);
        }

        [Test]
        public void Draft_InvalidInputNeverPollutesSave()
        {
            Current.playerName = "原值";
            Current.playerPronoun = "he";
            Current.avatarId = "chr_player_d";

            var draft = new PlayerCustomizationDraft();
            draft.LoadFrom(Current);
            Assert.That(draft.TrySetName("阿😀", out _), Is.False);
            Assert.That(draft.TrySetPronoun("未知", out _), Is.False);
            Assert.That(draft.TrySetAvatarId("chr_player_z", out _), Is.False);
            // 非法值绕过 setter 直接进入草稿时，确认阶段仍必须拒绝（defense in depth）。
            SetPrivateField(draft, "<Name>k__BackingField", "阿😀");
            Assert.That(draft.TryApplyTo(Current, out string error), Is.False);
            Assert.That(error, Is.Not.Empty);

            Assert.That(Current.playerName, Is.EqualTo("原值"));
            Assert.That(Current.playerPronoun, Is.EqualTo("he"));
            Assert.That(Current.avatarId, Is.EqualTo("chr_player_d"));
        }

        [Test]
        public void UI_CancelDoesNotWriteAndConfirmUsesExistingSaveSystemPath()
        {
            Current.playerName = "已存档";
            _ui.LoadFromSaved();
            Assert.That(_ui.TrySetName("临时名"), Is.True);
            _ui.Cancel();
            Assert.That(Current.playerName, Is.EqualTo("已存档"));
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.False);

            Assert.That(_ui.TrySetPronoun("她"), Is.True);
            Assert.That(_ui.TrySetAvatarId("chr_player_c"), Is.True);
            Assert.That(_ui.Confirm(), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.True);

            ResetCurrent(new SaveData());
            Assert.That(_save.Load(0), Is.True);
            Assert.That(Current.playerName, Is.EqualTo("已存档"));
            Assert.That(Current.playerPronoun, Is.EqualTo("she"));
            Assert.That(Current.avatarId, Is.EqualTo("chr_player_c"));
        }

        [Test]
        public void SchemaV3_MigrationKeepsCustomizationFields()
        {
            var data = new SaveData
            {
                schemaVersion = 1,
                playerName = null,
                playerPronoun = null,
                avatarId = null,
                chapterStepId = null,
                unlockedCodex = null,
                resolvedKnots = null,
                diary = null,
                relations = null,
            };
            var migrators = new Dictionary<int, Action<SaveData>>();
            SaveMigrations.RegisterBuiltins(migrators);
            SaveMigrations.Migrate(data, migrators, SaveData.CURRENT_SCHEMA_VERSION);

            Assert.That(data.schemaVersion, Is.EqualTo(3));
            Assert.That(data.playerName, Is.Empty);
            Assert.That(data.playerPronoun, Is.Empty);
            Assert.That(data.avatarId, Is.Empty);
            Assert.That(data.chapterStepId, Is.Empty);
            Assert.That(data.unlockedCodex, Is.Not.Null);
            Assert.That(data.relations, Is.Not.Null);

            var v2 = new SaveData { schemaVersion = 2, playerName = "小雨", playerPronoun = "she", avatarId = "chr_player_b" };
            SaveMigrations.Migrate(v2, migrators, SaveData.CURRENT_SCHEMA_VERSION);
            Assert.That(v2.playerName, Is.EqualTo("小雨"));
            Assert.That(v2.playerPronoun, Is.EqualTo("she"));
            Assert.That(v2.avatarId, Is.EqualTo("chr_player_b"));
        }

        // ---------- 占位符替换 ----------

        [Test]
        public void Placeholder_ReplacesAllFourOfficialTokens()
        {
            var save = new SaveData { playerName = "小雨", playerPronoun = "她" };
            string result = PlayerDialogueTextResolver.Resolve(
                "{PLY_NAME}，{PLY_PRONOUN}看见{PLY_POSSESSIVE}灯；{PLY_PRONOUN_O}在等你。",
                save, "zh-CN", (key, fallback) => fallback);

            Assert.That(result, Is.EqualTo("小雨，她看见她的灯；她在等你。"));
        }

        [Test]
        public void Placeholder_UnknownAndMalformedTokensStayIntact()
        {
            string raw = "开头{UNKNOWN}中段{PLY_NAME后段}结尾";
            string result = PlayerDialogueTextResolver.Resolve(
                raw, "小雨", "", "zh-CN", (key, fallback) => fallback);
            Assert.That(result, Is.EqualTo(raw));
        }

        [Test]
        public void Placeholder_EscapedBracesAndSpecialChars()
        {
            string result = PlayerDialogueTextResolver.Resolve(
                "{{PLY_NAME}} / {PLY_NAME} / {PLY_PRONOUN}",
                "A{B}C", "她", "zh-CN", (key, fallback) => fallback);
            Assert.That(result, Is.EqualTo("{PLY_NAME} / A{B}C / 她"));
        }

        [Test]
        public void Placeholder_NullEmptyAndFallbackValues()
        {
            Assert.That(PlayerDialogueTextResolver.Resolve(null, new SaveData()), Is.Empty);
            Assert.That(PlayerDialogueTextResolver.Resolve("", new SaveData()), Is.Empty);

            string result = PlayerDialogueTextResolver.Resolve(
                "{PLY_NAME}/{PLY_PRONOUN}/{PLY_POSSESSIVE}",
                new SaveData(), "zh-CN", (key, fallback) => fallback);
            Assert.That(result, Is.EqualTo("阿禾/TA/TA 的"));

            string en = PlayerDialogueTextResolver.Resolve(
                "{PLY_PRONOUN}/{PLY_PRONOUN_O}/{PLY_POSSESSIVE}",
                new SaveData { playerPronoun = "he" }, "en-US", (key, fallback) => fallback);
            Assert.That(en, Is.EqualTo("he/him/his"));
        }

        [Test]
        public void Placeholder_LocalizationDelegateIsUsed()
        {
            string result = PlayerDialogueTextResolver.Resolve(
                "{PLY_PRONOUN}", new SaveData { playerPronoun = "she" }, "en-US",
                (key, fallback) => key == "PLY_PRONOUN_1" ? "she-from-table" : fallback);
            Assert.That(result, Is.EqualTo("she-from-table"));
        }

        // ---------- 显示层接线与正式链路 ----------

        [Test]
        public void DialogueUI_BuildChoices_UsesTextPostProcessor()
        {
            var oldHook = DialogueUI.TextPostProcessor;
            try
            {
                DialogueUI.TextPostProcessor = text => "[" + text + "]";
                SetField(_dialogueUi, "_choices", new UnityEngine.UIElements.VisualElement());
                var node = new DialogueNode
                {
                    nodeId = "dev07_choice",
                    speaker = "",
                    choices = new List<DialogueChoice>
                    {
                        new DialogueChoice { text = "告诉{PLY_NAME}", nextNodeId = "end" },
                    },
                };
                InvokeInstance(_dialogueUi, "BuildChoices", node);
                var choices = (UnityEngine.UIElements.VisualElement)GetField(_dialogueUi, "_choices");
                var label = choices.ElementAt(0).ElementAt(0) as UnityEngine.UIElements.Label;
                Assert.That(label, Is.Not.Null);
                Assert.That(label.text, Does.Contain("[告诉{PLY_NAME}]"));
            }
            finally { DialogueUI.TextPostProcessor = oldHook; }
        }

        [Test]
        public void DialogueUI_DefaultResolver_UsesCurrentSave()
        {
            Current.playerName = "小雨";
            Current.playerPronoun = "he";
            var method = typeof(DialogueUI).GetMethod("ResolveDialogueText", InstanceAll);
            Assert.That(method, Is.Not.Null, "DialogueUI 应保留 ResolveDialogueText 显示层钩子");
            string result = (string)method.Invoke(_dialogueUi, new object[] { "{PLY_NAME} / {PLY_PRONOUN}" });
            Assert.That(result, Is.EqualTo("小雨 / 他"));
        }

        [Test]
        public void FormalCh1Graphs_AreNotModifiedByPlaceholderCapability()
        {
            foreach (string path in FormalGraphPaths)
            {
                var graph = AssetDatabase.LoadAssetAtPath<DialogueGraph>(path);
                Assert.That(graph, Is.Not.Null, "正式图缺失：" + path);
                foreach (var node in graph.nodes)
                {
                    if (node == null) continue;
                    string original = node.text;
                    string resolved = PlayerDialogueTextResolver.Resolve(
                        original, new SaveData { playerName = "小雨" }, "zh-CN",
                        (key, fallback) => fallback);
                    Assert.That(node.text, Is.EqualTo(original), "替换引擎不得改写图资产");
                    Assert.That(resolved, Is.Not.Null);

                    if (node.choices == null) continue;
                    foreach (var choice in node.choices)
                    {
                        if (choice == null) continue;
                        string condition = choice.condition;
                        string target = choice.nextNodeId;
                        PlayerDialogueTextResolver.Resolve(choice.text, "小雨", "she", "zh-CN",
                            (key, fallback) => fallback);
                        Assert.That(choice.condition, Is.EqualTo(condition), "条件不得被改写");
                        Assert.That(choice.nextNodeId, Is.EqualTo(target), "跳转不得被改写");
                    }
                }
            }
        }

        [Test]
        public void FormalCh1Graphs_HaveNoApprovedPlaceholderYet()
        {
            // 明确区分「替换能力已实现」与「实际剧情内容已接入」：
            // 当前正式图没有任何 PLY 占位符，本测试把这一事实锁住，避免误报已接入。
            foreach (string path in FormalGraphPaths)
            {
                var graph = AssetDatabase.LoadAssetAtPath<DialogueGraph>(path);
                Assert.That(graph, Is.Not.Null, path);
                foreach (var node in graph.nodes)
                {
                    if (node == null) continue;
                    if (!string.IsNullOrEmpty(node.text))
                        Assert.That(node.text, Does.Not.Contain("{PLY_"), path);
                    if (node.choices == null) continue;
                    foreach (var choice in node.choices)
                        if (choice != null && !string.IsNullOrEmpty(choice.text))
                            Assert.That(choice.text, Does.Not.Contain("{PLY_"), path);
                }
            }
        }

        [Test]
        public void SaveSafety_InjectionStillRejectsProjectRoot()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(projectRoot, out _, out _), Is.False);
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.EqualTo(_tempRoot));
        }

        // ---------- TG-DEV-28 姓名输入回环回归（I03 / I04 / I05） ----------

        /// <summary>
        /// 复现 I03：首字符 "A" 因长度 &lt; 2 被 draft 拒绝；修复前 RefreshPreview 会把
        /// TextField.value 强行写回 Draft.Name（空串），英文永远卡在 1 个字符。
        /// </summary>
        [Test]
        public void TG28_NameField_NotReverted_WhenDraftRejectsFirstEnglishLetter()
        {
            var field = new UnityEngine.UIElements.TextField();
            SetField(_ui, "_nameField", field);
            SetField(_ui, "_previewLabel", new UnityEngine.UIElements.Label());

            field.value = "A";
            Assert.That(_ui.TrySetName("A"), Is.False, "单字母应被姓名规则拒绝");

            Assert.That(field.value, Is.EqualTo("A"), "输入框不得被草稿旧值回写撤销");
        }

        /// <summary>
        /// 复现 I05：从 "阿禾" 退格到 "阿"，长度 &lt; 2 被拒；修复前 value 被写回 "阿禾"，表现为删除弹回。
        /// </summary>
        [Test]
        public void TG28_NameField_NotReverted_OnBackspaceBelowMinLength()
        {
            Assert.That(_ui.TrySetName("阿禾"), Is.True);
            var field = new UnityEngine.UIElements.TextField();
            SetField(_ui, "_nameField", field);
            SetField(_ui, "_previewLabel", new UnityEngine.UIElements.Label());
            field.value = "阿禾"; // 模拟已回显的合法值

            field.value = "阿";   // 真实退格
            Assert.That(_ui.TrySetName("阿"), Is.False, "退格后不足 2 字应被规则拒绝");

            Assert.That(field.value, Is.EqualTo("阿"), "退格后的中间态不得被回写撤销");
        }

        /// <summary>英文逐字输入：每一步输入框保持用户所见，最终草稿与输入框一致为 "Alice"。</summary>
        [Test]
        public void TG28_EnglishProgressiveInput_EndsConsistent()
        {
            var field = new UnityEngine.UIElements.TextField();
            SetField(_ui, "_nameField", field);
            SetField(_ui, "_previewLabel", new UnityEngine.UIElements.Label());

            string typed = "";
            foreach (char c in "Alice")
            {
                typed += c;
                field.value = typed;      // UI Toolkit 先写入用户输入
                _ui.TrySetName(typed);    // ValueChangedCallback 等价路径
                Assert.That(field.value, Is.EqualTo(typed), "逐字输入 " + typed + " 不得被撤销");
            }
            Assert.That(_ui.Draft.Name, Is.EqualTo("Alice"), "合法全名应写入草稿");
            Assert.That(field.value, Is.EqualTo("Alice"));
        }

        /// <summary>
        /// 复现 I04：模拟 IME 组合上屏中间态（拼音片段），任一中间态都不得被回写打断 composition。
        /// 注：这是 UI 层回写回归锁，不是真实 OS IME 验收证据。
        /// </summary>
        [Test]
        public void TG28_IMECompositionIntermediates_NeverReverted()
        {
            var field = new UnityEngine.UIElements.TextField();
            SetField(_ui, "_nameField", field);
            SetField(_ui, "_previewLabel", new UnityEngine.UIElements.Label());

            string[] stages = { "n", "ni", "nih", "nihao", "你好" };
            foreach (string stage in stages)
            {
                field.value = stage;
                _ui.TrySetName(stage);
                Assert.That(field.value, Is.EqualTo(stage), "IME 中间态 " + stage + " 不得被回写打断");
            }
            Assert.That(_ui.Draft.Name, Is.EqualTo("你好"), "组合完成后的合法中文应写入草稿");
        }

        /// <summary>数据回显入口仍须能把草稿同步到输入框，使用 SetValueWithoutNotify 不触发回环。</summary>
        [Test]
        public void TG28_SyncNameFieldFromDraft_EchoesWithoutLoop()
        {
            var field = new UnityEngine.UIElements.TextField();
            SetField(_ui, "_nameField", field);
            SetField(_ui, "_previewLabel", new UnityEngine.UIElements.Label());
            Assert.That(_ui.TrySetName("阿禾"), Is.True);

            InvokeInstance(_ui, "SyncNameFieldFromDraft");

            Assert.That(field.value, Is.EqualTo("阿禾"), "数据加载时输入框应回显草稿值");
        }

        // ---------- helpers ----------

        private SaveData Current
        {
            get { return _save.Current; }
            set
            {
                typeof(SaveSystem).GetProperty("Current", BindingFlags.Instance | BindingFlags.Public)
                    .GetSetMethod(true).Invoke(_save, new object[] { value });
            }
        }

        private static void ResetCurrent(SaveData data)
        {
            var saveGo = new GameObject("temp-reset");
            var tmp = saveGo.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Current", BindingFlags.Instance | BindingFlags.Public)
                .GetSetMethod(true).Invoke(tmp, new object[] { data });
            UnityEngine.Object.DestroyImmediate(saveGo);
        }

        private static object InvokeInstance(object target, string name, params object[] args)
        {
            var method = target.GetType().GetMethod(name, InstanceAll);
            Assert.That(method, Is.Not.Null, "应保留方法：" + name);
            return method.Invoke(target, args);
        }

        private static object GetField(object target, string name)
        {
            var field = target.GetType().GetField(name, InstanceAll);
            Assert.That(field, Is.Not.Null, "应保留字段：" + name);
            return field.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, InstanceAll);
            Assert.That(field, Is.Not.Null, "应保留字段：" + name);
            field.SetValue(target, value);
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, InstanceAll);
            Assert.That(field, Is.Not.Null, "应保留自动属性后备字段：" + name);
            field.SetValue(target, value);
        }
    }
}
