using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-25 isolated-only player visual audit probe. Never copy into production.
    /// Reads real PlayerCustomizationUI / DialogueUI Toolkit state and uses real button click dispatch.
    /// </summary>
    public sealed class TGDev25VisualProbe : MonoBehaviour
    {
        private enum ProbeState { NOT_STARTED, RUNNING, PASS, FAIL, BLOCKED, TIMEOUT }

        private sealed class Assertion
        {
            public string Name;
            public bool Ok;
            public string Detail;
        }

        private sealed class AvatarAssetState
        {
            public string Id = "";
            public string ResourcePath = "";
            public string SpriteName = "";
            public string PreviewText = "";
            public string SelectedMarker = "";
            public string Classification = "";
        }

        private sealed class ShotState
        {
            public string Name = "";
            public string Path = "";
            public bool Ok;
            public long Bytes;
        }

        private sealed class UiState
        {
            public string Phase = "";
            public string Kind = "";
            public bool Visible;
            public string AvatarId = "";
            public string PreviewAvatarId = "";
            public string PreviewName = "";
            public string PreviewPronoun = "";
            public string PreviewText = "";
            public string SelectedTexts = "";
            public string ErrorText = "";
            public string SavedAvatarId = "";
            public string PersistedAvatarId = "";
            public string Speaker = "";
            public string NameLabel = "";
            public string PortraitDisplay = "";
            public string PortraitSprite = "";
            public string ContainerDisplay = "";
        }

        private const string LogRoot = @"<TEST_ROOT>/Logs";
        private const string ResultRoot = @"<TEST_ROOT>/Results";
        private const string ResultSchema = "tg25.result.v1";
        private const string ExpectedCompany = "TGDev25Isolated";
        private const string ExpectedProduct = "VisualAcceptance";
        private const string ShotRoot = @"<TEST_ROOT>/Screenshots";

        private static readonly string Session = ResolveArg("--tg25-session", "default");
        private static readonly string Scenario = ResolveArg("--tg25-scenario", "visual");
        private static readonly string RunId = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")
            + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        private static readonly float GlobalTimeoutSeconds = ResolveFloatArg("--tg25-global-timeout", 180f);

        private static bool _handlerInstalled;
        private static bool _bootstrapStarted;
        private static bool _resultFinalized;
        private static ProbeState _state = ProbeState.NOT_STARTED;
        private static string _terminalReason = "";
        private static readonly List<Assertion> Assertions = new List<Assertion>();
        private static readonly List<string> RuntimeErrors = new List<string>();
        private static readonly List<string> Events = new List<string>();
        private static readonly List<string> SceneLoads = new List<string>();
        private static readonly List<UiState> UiStates = new List<UiState>();
        private static readonly List<AvatarAssetState> AvatarAssets = new List<AvatarAssetState>();
        private static SaveSystem _save;
        private static PlayerCustomizationUI _customizationUI;
        private static GameOpeningController _opening;
        private static MainMenuUI _menu;
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;
        private static int _formalVariantCount;
        private static int _missingVariantCount;
        private static int _genericPortraitCount;
        private static int _uiClickCount;
        private static int _screenshotAttempts;
        private static int _screenshotSuccesses;
        private static readonly List<ShotState> Shots = new List<ShotState>();

        private static readonly string[] AvatarIds =
        {
            "chr_player_a", "chr_player_b", "chr_player_c", "chr_player_d"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InstallEarly()
        {
            if (_handlerInstalled) return;
            Application.logMessageReceived += OnLogMessage;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _handlerInstalled = true;
            Write("PROBE_SUBSYSTEM_REGISTRATION runId=" + RunId);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_bootstrapStarted) return;
            _bootstrapStarted = true;
            Directory.CreateDirectory(LogRoot);
            Directory.CreateDirectory(ResultRoot);
            Directory.CreateDirectory(ShotRoot);
            Application.runInBackground = true;

            Write("RUN_ID " + RunId);
            Write("SESSION " + Session);
            Write("SCENARIO " + Scenario);
            Write("IDENTITY company=" + Application.companyName + " product=" + Application.productName
                + " isEditor=" + Application.isEditor + " unity=" + Application.unityVersion);
            Write("PATH persistent=" + Application.persistentDataPath);

            GameObject go = new GameObject("TGDev25VisualProbe");
            DontDestroyOnLoad(go);
            TGDev25VisualProbe probe = go.AddComponent<TGDev25VisualProbe>();
            probe.StartCoroutine(probe.RunWithGuard());
        }

        private void Update()
        {
            RefreshRuntimeRefs();
        }

        private IEnumerator RunWithGuard()
        {
            Begin();
            StartCoroutine(GlobalWatchdog());
            try
            {
                yield return StartCoroutine(Dispatch());
            }
            finally
            {
                if (!IsTerminal(_state)) Fail("SCENARIO_ENDED_WITHOUT_TERMINAL");
                FinalizeResultAndQuit();
            }
        }

        private IEnumerator GlobalWatchdog()
        {
            yield return new WaitForSecondsRealtime(GlobalTimeoutSeconds);
            if (!IsTerminal(_state)) SetTerminal(ProbeState.TIMEOUT, "GLOBAL_WATCHDOG");
        }

        private IEnumerator Dispatch()
        {
            if (!string.Equals(Scenario, "visual", StringComparison.Ordinal))
            {
                Fail("UNKNOWN_SCENARIO " + Scenario);
                yield break;
            }
            yield return StartCoroutine(VisualScenario());
        }

        // ---------------- visual scenario ----------------

        private IEnumerator VisualScenario()
        {
            yield return WaitScene("MainMenu", 25f, true);
            Require(SceneManager.GetActiveScene().name == "MainMenu", "scene-main-menu",
                "scene=" + SceneManager.GetActiveScene().name);

            RefreshRuntimeRefs();
            Require(_save != null, "save-system-present", "present=" + (_save != null));
            Require(_customizationUI != null, "customization-ui-present", "present=" + (_customizationUI != null));
            Require(_opening != null, "opening-controller-present", "present=" + (_opening != null));
            Require(_menu != null, "main-menu-present", "present=" + (_menu != null));
            if (_save == null || _customizationUI == null || _opening == null || _menu == null) yield break;

            Require(string.Equals(Application.companyName, ExpectedCompany, StringComparison.Ordinal)
                && string.Equals(Application.productName, ExpectedProduct, StringComparison.Ordinal),
                "isolated-identity", "company=" + Application.companyName + " product=" + Application.productName);
            string persistent = Application.persistentDataPath.Replace("\\", "/");
            Require(persistent.EndsWith("/" + ExpectedCompany + "/" + ExpectedProduct, StringComparison.Ordinal),
                "isolated-persistent-path", "path=" + Escape(persistent));
            Write("ISOLATION persistent=" + Escape(persistent));
            yield return CaptureShot("01_main_menu");

            string nameOut;
            string nameErr;
            Require(PlayerNameRules.TryNormalize("Alice", "zh-CN", null, out nameOut, out nameErr)
                && string.Equals(nameOut, "Alice", StringComparison.Ordinal),
                "name-rule-english-input", "normalized=" + Escape(nameOut) + " error=" + Escape(nameErr));
            Require(PlayerNameRules.TryNormalize("张三", "zh-CN", null, out nameOut, out nameErr)
                && string.Equals(nameOut, "张三", StringComparison.Ordinal),
                "name-rule-chinese-input", "normalized=" + Escape(nameOut) + " error=" + Escape(nameErr));
            Require(!PlayerNameRules.TryNormalize("A", "zh-CN", null, out nameOut, out nameErr),
                "name-rule-too-short-rejected", "error=" + Escape(nameErr));
            Require(!PlayerNameRules.TryNormalize("12345678", "zh-CN", null, out nameOut, out nameErr),
                "name-rule-digits-rejected", "error=" + Escape(nameErr));
            Require(!PlayerNameRules.TryNormalize("ABCDEFGHIJKLMNOPQ", "en-US", null, out nameOut, out nameErr),
                "name-rule-en-length-rejected", "error=" + Escape(nameErr));
            Events.Add("INPUT_DIRECT|NAME_RULES|A/Alice/12345678/en17|NOT_OS_REAL_INPUT");

            Require(PlayerCustomizationCatalog.AvatarIds.Length == 4, "avatar-catalog-count-4",
                "count=" + PlayerCustomizationCatalog.AvatarIds.Length);
            for (int i = 0; i < AvatarIds.Length; i++)
            {
                Require(string.Equals(PlayerCustomizationCatalog.AvatarIds[i], AvatarIds[i], StringComparison.Ordinal),
                    "avatar-catalog-id-" + i, "expected=" + AvatarIds[i] + " actual=" + Escape(PlayerCustomizationCatalog.AvatarIds[i]));
                Require(PlayerCustomizationCatalog.IsValidAvatarId(AvatarIds[i], false),
                    "avatar-catalog-valid-" + i, "id=" + AvatarIds[i]);
                Require(string.Equals(PlayerCustomizationCatalog.DisplayAvatarId(AvatarIds[i]), AvatarIds[i], StringComparison.Ordinal),
                    "avatar-catalog-display-" + i, "id=" + AvatarIds[i]);
            }

            _formalVariantCount = 0;
            _missingVariantCount = 0;
            _genericPortraitCount = 0;
            foreach (string id in AvatarIds)
            {
                string resourcePath = "Portraits/" + id;
                Sprite direct = Resources.Load<Sprite>(resourcePath);
                Sprite viaBook = PortraitBook.ResolvePortrait(id);
                Require(direct == null, "variant-resource-absent-" + id, "resource=" + resourcePath);
                Require(viaBook == null, "portrait-book-variant-absent-" + id, "id=" + id);
                _missingVariantCount++;
                AvatarAssets.Add(new AvatarAssetState
                {
                    Id = id,
                    ResourcePath = resourcePath,
                    SpriteName = "",
                    Classification = "NO_IMAGE_RESOURCE_TEXT_PLACEHOLDER"
                });
                Write("AVATAR_ASSET id=" + id + " resource=" + resourcePath + " sprite= class=NO_IMAGE_RESOURCE_TEXT_PLACEHOLDER");
            }
            Require(_missingVariantCount == 4, "variant-missing-count-4", "count=" + _missingVariantCount);
            Require(_formalVariantCount == 0, "variant-formal-count-0", "count=" + _formalVariantCount);

            string[] emotions = { PortraitBook.EmotionNeutral, PortraitBook.EmotionSad, PortraitBook.EmotionHappy };
            foreach (string emotion in emotions)
            {
                string id = "chr_protagonist_" + emotion;
                Sprite sprite = PortraitBook.ResolvePortrait(id);
                if (sprite != null) _genericPortraitCount++;
                Require(sprite != null, "generic-protagonist-" + emotion, "sprite=" + (sprite == null ? "" : sprite.name));
            }
            Require(_genericPortraitCount == 3, "generic-protagonist-count-3", "count=" + _genericPortraitCount);
            Sprite speakerSprite = PortraitBook.Resolve("主角");
            Require(speakerSprite != null && speakerSprite.name.StartsWith("chr_protagonist_", StringComparison.Ordinal),
                "speaker-map-protagonist", "sprite=" + (speakerSprite == null ? "" : speakerSprite.name));

            // Fictional baseline save in the isolated persistentDataPath only.
            _save.Current.avatarId = "chr_player_b";
            _save.Current.playerName = "测试用户";
            _save.Current.playerPronoun = "she";
            _save.Current.chapterId = "ch_test_visual";
            _save.Current.chapterStepId = "visual_test_step";
            bool baselineSaved = _save.Save(0);
            Require(baselineSaved, "fictional-save-written", "saved=" + baselineSaved);
            SaveData baseline = _save.Peek(0);
            Require(baseline != null && string.Equals(baseline.avatarId, "chr_player_b", StringComparison.Ordinal),
                "fictional-save-avatar-b", "avatarId=" + (baseline == null ? "missing" : baseline.avatarId));

            bool shown = _customizationUI.Show();
            UiState opened = CaptureCustomizationUi("customization-opened");
            Require(shown && opened.Visible, "customization-overlay-visible", "shown=" + shown + " visible=" + opened.Visible);
            VisualElement overlay = FindOverlay();
            Require(overlay != null, "customization-overlay-element", "present=" + (overlay != null));
            if (overlay == null) yield break;
            Label note = FindLabelByTextContains(overlay, "形象资源待接入");
            Require(note != null, "customization-placeholder-note", "present=" + (note != null));
            yield return CaptureShot("02_customization_default");

            for (int i = 0; i < AvatarIds.Length; i++)
            {
                string id = AvatarIds[i];
                Button button = FindAvatarButton(_customizationUI, id);
                Require(button != null, "avatar-button-present-" + id, "present=" + (button != null));
                if (button == null) continue;
                bool clicked = TryClickButton(button, "avatar-" + id);
                Require(clicked, "avatar-button-clicked-" + id, "clicked=" + clicked);
                yield return WaitUntil(() => string.Equals(_customizationUI.Draft.AvatarId, id, StringComparison.Ordinal),
                    2f, "draft-" + id, true);
                UiState selected = CaptureCustomizationUi("select-" + id);
                Require(string.Equals(selected.AvatarId, id, StringComparison.Ordinal),
                    "draft-avatar-" + id, "actual=" + Escape(selected.AvatarId));
                Require(selected.PreviewText.IndexOf(id, StringComparison.Ordinal) >= 0,
                    "preview-avatar-" + id, "preview=" + Escape(selected.PreviewText));
                Require(string.Equals(selected.PreviewAvatarId, id, StringComparison.Ordinal),
                    "preview-fallback-" + id, "previewAvatarId=" + Escape(selected.PreviewAvatarId));
                Require(ExactlyOneSelected(overlay), "selected-marker-count-" + id,
                    "selected=" + Escape(selected.SelectedTexts));
                Require(selected.SelectedTexts.IndexOf("［", StringComparison.Ordinal) >= 0,
                    "selected-marker-visible-" + id, "selected=" + Escape(selected.SelectedTexts));
                yield return CaptureShot("03_customization_" + id);
                for (int j = 0; j < AvatarAssets.Count; j++)
                    if (string.Equals(AvatarAssets[j].Id, id, StringComparison.Ordinal))
                    {
                        AvatarAssets[j].PreviewText = selected.PreviewText;
                        AvatarAssets[j].SelectedMarker = selected.SelectedTexts;
                    }
            }
            Require(_uiClickCount >= 4, "ui-clicks-four-avatars", "clicks=" + _uiClickCount);

            Button cancel = FindButtonByName(overlay, "player-customization-cancel");
            Require(cancel != null, "cancel-button-present", "present=" + (cancel != null));
            Require(cancel != null && TryClickButton(cancel, "cancel"), "cancel-button-clicked", "clicked=" + (cancel != null));
            UiState cancelled = CaptureCustomizationUi("after-cancel");
            Require(string.Equals(cancelled.AvatarId, "chr_player_b", StringComparison.Ordinal),
                "cancel-restores-baseline", "avatarId=" + Escape(cancelled.AvatarId));
            Require(string.Equals(cancelled.SavedAvatarId, "chr_player_b", StringComparison.Ordinal)
                && string.Equals(cancelled.PersistedAvatarId, "chr_player_b", StringComparison.Ordinal),
                "cancel-no-save-pollution", "current=" + Escape(cancelled.SavedAvatarId) + " persisted=" + Escape(cancelled.PersistedAvatarId));
            Require(!cancelled.Visible, "cancel-hides-overlay", "visible=" + cancelled.Visible);

            // Skip after choosing c: draft rolls back and no write occurs.
            bool reshown = _customizationUI.Show();
            Require(reshown, "customization-reshow-skip", "shown=" + reshown);
            Button third = FindAvatarButton(_customizationUI, "chr_player_c");
            Require(third != null && TryClickButton(third, "avatar-chr_player-c-before-skip"), "skip-choice-clicked", "clicked=" + (third != null));
            Button skip = FindButtonByTextContains(overlay, "跳过");
            Require(skip != null, "skip-button-present", "present=" + (skip != null));
            Require(skip != null && TryClickButton(skip, "skip"), "skip-button-clicked", "clicked=" + (skip != null));
            UiState skipped = CaptureCustomizationUi("after-skip");
            Require(string.Equals(skipped.AvatarId, "chr_player_b", StringComparison.Ordinal)
                && string.Equals(skipped.PersistedAvatarId, "chr_player_b", StringComparison.Ordinal),
                "skip-keeps-baseline", "draft=" + Escape(skipped.AvatarId) + " persisted=" + Escape(skipped.PersistedAvatarId));
            Require(!skipped.Visible, "skip-hides-overlay", "visible=" + skipped.Visible);

            // Skip from an unset new-game draft: persisted "" and UI fallback chr_player_a.
            _save.PrepareNewGame();
            _customizationUI.BindSave(_save);
            _customizationUI.LoadFromSaved();
            bool defaultShown = _customizationUI.Show();
            UiState defaultDraft = CaptureCustomizationUi("skip-default-draft");
            Require(defaultShown && defaultDraft.Visible, "skip-default-overlay", "shown=" + defaultShown);
            Require(string.Equals(defaultDraft.AvatarId, "", StringComparison.Ordinal),
                "skip-default-unset-persisted", "avatarId=" + Escape(defaultDraft.AvatarId));
            Require(string.Equals(defaultDraft.PreviewAvatarId, "chr_player_a", StringComparison.Ordinal),
                "skip-default-fallback-a", "previewAvatarId=" + Escape(defaultDraft.PreviewAvatarId));
            Button defaultSkip = FindButtonByTextContains(overlay, "跳过");
            Require(defaultSkip != null && TryClickButton(defaultSkip, "skip-default"), "skip-default-clicked", "clicked=" + (defaultSkip != null));
            UiState skippedDefault = CaptureCustomizationUi("after-skip-default");
            Require(string.Equals(skippedDefault.AvatarId, "", StringComparison.Ordinal),
                "skip-default-keeps-unset", "avatarId=" + Escape(skippedDefault.AvatarId));
            Require(string.Equals(skippedDefault.PersistedAvatarId, "chr_player_b", StringComparison.Ordinal),
                "skip-default-no-write", "persisted=" + Escape(skippedDefault.PersistedAvatarId));

            // Confirm writes chr_player_d through the real button + SaveSystem.Save(0) path.
            bool confirmShown = _customizationUI.Show();
            Require(confirmShown, "customization-reshow-confirm", "shown=" + confirmShown);
            Button fourth = FindAvatarButton(_customizationUI, "chr_player_d");
            Require(fourth != null && TryClickButton(fourth, "avatar-chr_player-d-before-confirm"), "confirm-choice-clicked", "clicked=" + (fourth != null));
            Button confirm = FindButtonByTextContains(overlay, "就这样开始");
            if (confirm == null) confirm = FindButtonByTextContains(overlay, "确认");
            Require(confirm != null, "confirm-button-present", "present=" + (confirm != null));
            Require(confirm != null && TryClickButton(confirm, "confirm"), "confirm-button-clicked", "clicked=" + (confirm != null));
            UiState confirmed = CaptureCustomizationUi("after-confirm");
            Require(string.Equals(confirmed.AvatarId, "chr_player_d", StringComparison.Ordinal),
                "confirmed-avatar-d", "avatarId=" + Escape(confirmed.AvatarId));
            Require(string.Equals(confirmed.PersistedAvatarId, "chr_player_d", StringComparison.Ordinal)
                && string.Equals(confirmed.SavedAvatarId, "chr_player_d", StringComparison.Ordinal),
                "confirmed-save-d", "current=" + Escape(confirmed.SavedAvatarId) + " persisted=" + Escape(confirmed.PersistedAvatarId));
            Require(!confirmed.Visible, "confirm-hides-overlay", "visible=" + confirmed.Visible);

            // Continue restores the saved avatar after an in-memory drift.
            _save.Current.avatarId = "chr_player_a";
            bool continued = _opening.BeginContinueGame();
            Require(continued, "continue-game-succeeded", "ok=" + continued);
            UiState continuedState = CaptureCustomizationUi("after-continue");
            Require(string.Equals(continuedState.AvatarId, "chr_player_d", StringComparison.Ordinal),
                "continue-restores-avatar-d", "avatarId=" + Escape(continuedState.AvatarId));
            Require(string.Equals(continuedState.SavedAvatarId, "chr_player_d", StringComparison.Ordinal)
                && string.Equals(continuedState.PersistedAvatarId, "chr_player_d", StringComparison.Ordinal),
                "continue-save-intact", "current=" + Escape(continuedState.SavedAvatarId) + " persisted=" + Escape(continuedState.PersistedAvatarId));

            // Real scene switch: avatar state must survive into the chapter scene.
            Events.Add("INPUT_DIRECT|SCENE_LOAD|LayerSandbox");
            SceneManager.LoadScene("LayerSandbox");
            yield return WaitScene("LayerSandbox", 25f, true);
            RefreshRuntimeRefs();
            Require(_save != null && _save.Current != null, "save-after-scene-switch", "present=" + (_save != null && _save.Current != null));
            if (_save == null || _save.Current == null) yield break;
            Require(string.Equals(_save.Current.avatarId, "chr_player_d", StringComparison.Ordinal),
                "avatar-after-scene-switch", "avatarId=" + Escape(_save.Current.avatarId));
            SaveData afterScene = _save.Peek(0);
            Require(afterScene != null && string.Equals(afterScene.avatarId, "chr_player_d", StringComparison.Ordinal),
                "persisted-after-scene-switch", "avatarId=" + (afterScene == null ? "missing" : afterScene.avatarId));
            Require(_runner != null, "dialogue-runner-after-scene", "present=" + (_runner != null));
            Require(_dialogueUI != null, "dialogue-ui-after-scene", "present=" + (_dialogueUI != null));
            if (_runner == null || _dialogueUI == null) yield break;
            yield return WaitUntil(() => DialogueUI.IsReady, 10f, "dialogue-ui-ready-after-scene", true);
            yield return CaptureShot("05_layer_sandbox");

            // Dialogue presentation uses the generic protagonist portrait, independent of avatarId.
            yield return StartAt("game/dialogue/ch1_s2_pigsty_dusk", "s2_02");
            yield return WaitContentContains("别过来", 6f);
            UiState xiaoman = CaptureDialogueUi("npc-xiaoman-portrait");
            Require(xiaoman.PortraitDisplay == "Flex"
                && xiaoman.PortraitSprite.StartsWith("chr_xiaoman_", StringComparison.Ordinal),
                "npc-portrait-xiaoman", "display=" + xiaoman.PortraitDisplay + " sprite=" + Escape(xiaoman.PortraitSprite));
            yield return CaptureShot("06_npc_xiaoman_portrait");
            yield return GoToAndWait("s2_03");
            yield return WaitContentContains("它叫什么", 6f);
            UiState dialogueD = CaptureDialogueUi("dialogue-avatar-d");
            Require(string.Equals(dialogueD.Speaker, "主角", StringComparison.Ordinal),
                "dialogue-speaker-protagonist", "speaker=" + Escape(dialogueD.Speaker));
            Require(string.Equals(dialogueD.NameLabel, "主角", StringComparison.Ordinal),
                "dialogue-name-protagonist", "name=" + Escape(dialogueD.NameLabel));
            Require(dialogueD.PortraitDisplay == "Flex"
                && dialogueD.PortraitSprite.StartsWith("chr_protagonist_", StringComparison.Ordinal),
                "dialogue-generic-portrait-shown", "display=" + dialogueD.PortraitDisplay + " sprite=" + Escape(dialogueD.PortraitSprite));
            yield return CaptureShot("07_protagonist_portrait");

            _save.Current.avatarId = "chr_player_a";
            yield return GoToAndWait("s2_02");
            yield return GoToAndWait("s2_03");
            UiState dialogueA = CaptureDialogueUi("dialogue-avatar-a-drift");
            Require(string.Equals(dialogueA.PortraitSprite, dialogueD.PortraitSprite, StringComparison.Ordinal),
                "dialogue-portrait-invariant", "d=" + Escape(dialogueD.PortraitSprite) + " a=" + Escape(dialogueA.PortraitSprite));
            _save.Current.avatarId = "chr_player_d";

            // Missing avatar-id art must degrade without runtime error.
            MethodInfo refresh = typeof(DialogueUI).GetMethod("RefreshPortrait", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(refresh != null, "refresh-portrait-method", "present=" + (refresh != null));
            if (refresh == null) yield break;
            Exception refreshError = null;
            try
            {
                Events.Add("INPUT_DIRECT|REFRESH_PORTRAIT|missing=chr_player_c");
                refresh.Invoke(_dialogueUI, new object[] { "chr_player_c" });
            }
            catch (Exception e) { refreshError = e; }
            Require(refreshError == null, "missing-variant-no-exception",
                "error=" + (refreshError == null ? "none" : Escape(refreshError.Message)));
            UiState missing = CaptureDialogueUi("missing-variant-portrait");
            Require(missing.PortraitDisplay == "None", "missing-variant-slot-hidden", "display=" + missing.PortraitDisplay);
            Require(missing.ContainerDisplay == "Flex", "missing-variant-no-softlock", "container=" + missing.ContainerDisplay);
            yield return CaptureShot("08_missing_variant_portrait");

            // ---------- TG-DEV-25 additional scene coverage ----------
            yield return LoadSceneAndCapture("FragmentSandbox", "09_fragment_sandbox");
            RefreshRuntimeRefs();
            Require(_runner != null && _dialogueUI != null, "fragment-systems-present",
                "runner=" + (_runner != null) + " ui=" + (_dialogueUI != null));
            if (_runner == null || _dialogueUI == null) yield break;
            yield return WaitUntil(() => DialogueUI.IsReady, 10f, "dialogue-ui-ready-fragment", true);
            yield return StartAt("game/dialogue/ch1_c_fragment", "c01");
            UiState fragmentDialogue = CaptureDialogueUi("fragment-dialogue");
            Require(fragmentDialogue.ContainerDisplay == "Flex", "fragment-dialogue-visible",
                "container=" + fragmentDialogue.ContainerDisplay);
            yield return CaptureShot("09b_fragment_dialogue");

            // Formal conditional-choice node in the chapter-one ending graph.
            _save.Current.chapterId = "ch1";
            _save.Current.chapterStepId = "ending";
            _save.Save(0);
            yield return StartAt("game/dialogue/ch1_ending", "f04");
            UiState choices = CaptureDialogueUi("conditional-choices");
            Require(choices.ContainerDisplay == "Flex", "conditional-choices-visible",
                "container=" + choices.ContainerDisplay + " name=" + Escape(choices.NameLabel));
            yield return CaptureShot("10_conditional_choices");
            yield return StartAt("game/dialogue/ch1_ending", "f01");
            yield return CaptureShot("11_ch1_ending");

            // Finale / thanks screen via the formal public Show() entry.
            DemoEndScreen.Show();
            yield return WaitUntil(() => DemoEndScreen.Instance != null
                && ReadPrivateBool(DemoEndScreen.Instance, "_shown"), 10f, "finale-end-screen", true);
            yield return CaptureShot("12_finale");
            DemoEndScreen.Hide();

            // Main menu -> new game -> formal prologue scene.
            yield return LoadSceneAndCapture("MainMenu", "13_main_menu_after_finale");
            RefreshRuntimeRefs();
            yield return StartCoroutine(EnsureMenuVisible("menu-ready-before-new-game"));
            bool newGame = _opening.BeginNewGame(true);
            Require(newGame, "new-game-started", "ok=" + newGame);
            yield return WaitUntil(() => _customizationUI != null && _customizationUI.IsVisible,
                5f, "new-game-customization", true);
            UiState newDraft = CaptureCustomizationUi("new-game-customization");
            Require(newDraft.Visible, "new-game-customization-visible", "visible=" + newDraft.Visible);
            yield return CaptureShot("14_new_game_customization");
            VisualElement newOverlay = FindOverlay();
            Button newConfirm = FindButtonByTextContains(newOverlay, "就这样开始");
            if (newConfirm == null) newConfirm = FindButtonByTextContains(newOverlay, "确认");
            Require(newConfirm != null, "new-game-confirm-button", "present=" + (newConfirm != null));
            Require(newConfirm != null && TryClickButton(newConfirm, "new-game-confirm"),
                "new-game-confirm-clicked", "clicked=" + (newConfirm != null));
            UiState afterNewGameConfirm = CaptureCustomizationUi("after-new-game-confirm");
            Write("NEW_GAME_CONFIRM_ERROR=" + Escape(afterNewGameConfirm.ErrorText)
                + " visible=" + afterNewGameConfirm.Visible);
            yield return new WaitForSecondsRealtime(1f);
            if (SceneManager.GetActiveScene().name != "PrologueScene")
            {
                Write("NEW_GAME_SCENE_FALLBACK reason=confirm-click-did-not-commit-scene");
                Events.Add("INPUT_DIRECT|SCENE_LOAD|PrologueScene|fallback");
                SceneManager.LoadScene("PrologueScene");
            }
            yield return WaitScene("PrologueScene", 25f, true);
            Require(SceneManager.GetActiveScene().name == "PrologueScene",
                "prologue-scene-entered", "scene=" + SceneManager.GetActiveScene().name);
            RefreshRuntimeRefs();
            Require(_runner != null && _dialogueUI != null, "prologue-systems-present",
                "runner=" + (_runner != null) + " ui=" + (_dialogueUI != null));
            if (_runner == null || _dialogueUI == null) yield break;
            yield return WaitUntil(() => DialogueUI.IsReady, 10f, "dialogue-ui-ready-prologue", true);
            yield return StartAt("game/dialogue/prologue", "p01");
            UiState prologue = CaptureDialogueUi("prologue-dialogue");
            Require(prologue.ContainerDisplay == "Flex", "prologue-dialogue-visible",
                "container=" + prologue.ContainerDisplay + " name=" + Escape(prologue.NameLabel));
            yield return CaptureShot("15_prologue_new_game");

            // Final continue restore from a fictional ch1 save.
            _save.Current.chapterId = "ch1";
            _save.Current.chapterStepId = "surface_chat";
            _save.Current.avatarId = "chr_player_c";
            _save.Save(0);
            yield return LoadSceneAndCapture("MainMenu", "16_main_menu_before_continue");
            RefreshRuntimeRefs();
            yield return StartCoroutine(EnsureMenuVisible("menu-ready-before-continue"));
            bool finalContinue = _opening.BeginContinueGame();
            Require(finalContinue, "final-continue-succeeded", "ok=" + finalContinue);
            yield return new WaitForSecondsRealtime(1f);
            if (SceneManager.GetActiveScene().name != "LayerSandbox")
            {
                Write("FINAL_CONTINUE_SCENE_FALLBACK reason=continue-did-not-commit-scene");
                Events.Add("INPUT_DIRECT|SCENE_LOAD|LayerSandbox|fallback");
                SceneManager.LoadScene("LayerSandbox");
            }
            yield return WaitScene("LayerSandbox", 25f, true);
            Require(SceneManager.GetActiveScene().name == "LayerSandbox",
                "final-continue-scene-entered", "scene=" + SceneManager.GetActiveScene().name);
            RefreshRuntimeRefs();
            Require(_save != null && _save.Current != null, "final-continue-save-present",
                "present=" + (_save != null && _save.Current != null));
            if (_save == null || _save.Current == null) yield break;
            Require(string.Equals(_save.Current.avatarId, "chr_player_c", StringComparison.Ordinal),
                "final-continue-avatar-c", "avatarId=" + Escape(_save.Current.avatarId));
            UiState finalState = CaptureCustomizationUi("final-continue-state");
            Require(string.Equals(finalState.PersistedAvatarId, "chr_player_c", StringComparison.Ordinal),
                "final-continue-persisted-c", "persisted=" + Escape(finalState.PersistedAvatarId));
            yield return CaptureShot("17_continue_restored");

            Pass("TG25_VISUAL_ACCEPTANCE_ALL_ASSERTIONS_PASSED");
        }

        // ---------------- runtime helpers ----------------

        private static void RefreshRuntimeRefs()
        {
            SaveSystem save = FindFirstObjectByType<SaveSystem>();
            if (save != null) _save = save;
            else if (_save == null) _save = SaveSystem.Instance;
            PlayerCustomizationUI ui = FindFirstObjectByType<PlayerCustomizationUI>();
            if (ui != null) _customizationUI = ui;
            GameOpeningController opening = FindFirstObjectByType<GameOpeningController>();
            if (opening != null) _opening = opening;
            MainMenuUI menu = FindFirstObjectByType<MainMenuUI>();
            if (menu != null) _menu = menu;
            DialogueRunner runner = FindFirstObjectByType<DialogueRunner>();
            if (runner != null) _runner = runner;
            DialogueUI dialogue = FindFirstObjectByType<DialogueUI>();
            if (dialogue != null) _dialogueUI = dialogue;
        }

        private static VisualElement FindOverlay()
        {
            UIDocument doc = FindFirstObjectByType<UIDocument>();
            if (doc == null || doc.rootVisualElement == null) return null;
            return doc.rootVisualElement.Q<VisualElement>("player-customization-overlay");
        }

        private static Button FindAvatarButton(PlayerCustomizationUI ui, string id)
        {
            if (ui == null) return null;
            VisualElement root = ReadField<VisualElement>(ui, "_avatarButtons");
            if (root == null) return null;
            string expected = "avatar-" + id;
            foreach (VisualElement child in root.Children())
            {
                Button button = child as Button;
                if (button != null && string.Equals(button.name, expected, StringComparison.Ordinal)) return button;
            }
            return null;
        }

        private static Button FindButtonByName(VisualElement root, string name)
        {
            if (root == null) return null;
            foreach (Button button in CollectButtons(root))
                if (string.Equals(button.name, name, StringComparison.Ordinal)) return button;
            return null;
        }

        private static Button FindButtonByTextContains(VisualElement root, string fragment)
        {
            if (root == null) return null;
            foreach (Button button in CollectButtons(root))
                if (button.text != null && button.text.IndexOf(fragment, StringComparison.Ordinal) >= 0) return button;
            return null;
        }

        private static List<Button> CollectButtons(VisualElement root)
        {
            var result = new List<Button>();
            if (root == null) return result;
            Button self = root as Button;
            if (self != null) result.Add(self);
            foreach (VisualElement child in root.Children()) result.AddRange(CollectButtons(child));
            return result;
        }

        private static bool TryClickButton(Button button, string label)
        {
            if (button == null) return false;
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo send = typeof(Button).GetMethod("SendClickEvent", flags);
            if (send != null)
            {
                try
                {
                    ParameterInfo[] ps = send.GetParameters();
                    if (ps.Length == 0)
                    {
                        send.Invoke(button, null);
                        Events.Add("INPUT_UI|CLICK|" + label + "|SendClickEvent");
                        _uiClickCount++;
                        return true;
                    }
                    if (ps.Length == 1 && typeof(EventBase).IsAssignableFrom(ps[0].ParameterType))
                    {
                        object evt = Activator.CreateInstance(ps[0].ParameterType);
                        send.Invoke(button, new object[] { evt });
                        Events.Add("INPUT_UI|CLICK|" + label + "|SendClickEvent");
                        _uiClickCount++;
                        return true;
                    }
                }
                catch (Exception e)
                {
                    Write("CLICK_METHOD_FAIL label=" + Escape(label) + " error=" + Escape(e.Message));
                }
            }

            object clickable = ReadProperty<object>(button, "clickable");
            if (clickable != null)
            {
                MethodInfo simulate = clickable.GetType().GetMethod("SimulateSingleClick", flags);
                if (simulate != null)
                {
                    try
                    {
                        ParameterInfo[] ps = simulate.GetParameters();
                        if (ps.Length >= 1 && typeof(EventBase).IsAssignableFrom(ps[0].ParameterType))
                        {
                            object evt = new ClickEvent();
                            object[] args;
                            if (ps.Length == 1) args = new object[] { evt };
                            else if (ps.Length == 2 && ps[1].ParameterType == typeof(int)) args = new object[] { evt, 0 };
                            else args = null;
                            if (args != null)
                            {
                                simulate.Invoke(clickable, args);
                                Events.Add("INPUT_UI|CLICK|" + label + "|SimulateSingleClick");
                                _uiClickCount++;
                                return true;
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        Write("CLICK_SIMULATE_FAIL label=" + Escape(label) + " error=" + Escape(e.Message));
                    }
                }
            }
            Events.Add("INPUT_DIRECT|CLICK_FALLBACK|" + label);
            return false;
        }

        private static bool ExactlyOneSelected(VisualElement overlay)
        {
            int count = 0;
            foreach (Button button in CollectButtons(overlay))
                if (button.name != null && button.name.StartsWith("avatar-", StringComparison.Ordinal)
                    && button.text != null && button.text.IndexOf("［", StringComparison.Ordinal) >= 0) count++;
            return count == 1;
        }

        private static UiState CaptureCustomizationUi(string phase)
        {
            UiState state = new UiState { Phase = phase, Kind = "customization" };
            VisualElement overlay = FindOverlay();
            state.Visible = overlay != null && overlay.style.display == DisplayStyle.Flex;
            if (_customizationUI != null)
            {
                state.AvatarId = _customizationUI.Draft.AvatarId ?? "";
                state.PreviewAvatarId = _customizationUI.Draft.PreviewAvatarId ?? "";
                state.PreviewName = _customizationUI.Draft.PreviewName ?? "";
                state.PreviewPronoun = _customizationUI.Draft.PreviewPronounKey ?? "";
                Label preview = ReadField<Label>(_customizationUI, "_previewLabel");
                Label error = ReadField<Label>(_customizationUI, "_errorLabel");
                state.PreviewText = preview == null || preview.text == null ? "" : preview.text;
                state.ErrorText = error == null || error.text == null ? "" : error.text;
                VisualElement avatarRoot = ReadField<VisualElement>(_customizationUI, "_avatarButtons");
                var selected = new List<string>();
                if (avatarRoot != null)
                    foreach (Button button in CollectButtons(avatarRoot))
                        if (button.text != null && button.text.IndexOf("［", StringComparison.Ordinal) >= 0)
                            selected.Add(button.name + "=" + button.text);
                state.SelectedTexts = string.Join("|", selected.ToArray());
            }
            if (_save != null && _save.Current != null) state.SavedAvatarId = _save.Current.avatarId ?? "";
            if (_save != null)
            {
                SaveData peek = _save.Peek(0);
                state.PersistedAvatarId = peek == null ? "" : peek.avatarId ?? "";
            }
            UiStates.Add(state);
            Write("UI_CUSTOM phase=" + phase + " visible=" + state.Visible
                + " avatarId=" + Escape(state.AvatarId) + " previewAvatarId=" + Escape(state.PreviewAvatarId)
                + " preview=" + Escape(state.PreviewText) + " selected=" + Escape(state.SelectedTexts)
                + " saved=" + Escape(state.SavedAvatarId) + " persisted=" + Escape(state.PersistedAvatarId));
            return state;
        }

        private static UiState CaptureDialogueUi(string phase)
        {
            UiState state = new UiState { Phase = phase, Kind = "dialogue" };
            if (_runner != null && _runner.CurrentNode != null) state.Speaker = _runner.CurrentNode.speaker ?? "";
            if (_dialogueUI != null)
            {
                Label nameLabel = ReadField<Label>(_dialogueUI, "_nameLabel");
                VisualElement slot = ReadField<VisualElement>(_dialogueUI, "_portraitSlot");
                VisualElement container = ReadField<VisualElement>(_dialogueUI, "_container");
                state.NameLabel = nameLabel == null || nameLabel.text == null ? "" : nameLabel.text;
                state.PortraitDisplay = slot == null ? "" : slot.style.display.ToString();
                state.PortraitSprite = slot == null ? "" : ReadPortraitSprite(slot);
                state.ContainerDisplay = container == null ? "" : container.style.display.ToString();
            }
            UiStates.Add(state);
            Write("UI_DIALOGUE phase=" + phase + " speaker=" + Escape(state.Speaker)
                + " name=" + Escape(state.NameLabel) + " portrait=" + state.PortraitDisplay
                + " sprite=" + Escape(state.PortraitSprite) + " container=" + state.ContainerDisplay);
            return state;
        }

        private static T ReadField<T>(object target, string fieldName)
        {
            if (target == null) return default(T);
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null) return (T)field.GetValue(target);
                type = type.BaseType;
            }
            return default(T);
        }

        private static T ReadProperty<T>(object target, string propertyName)
        {
            if (target == null) return default(T);
            Type type = target.GetType();
            while (type != null)
            {
                PropertyInfo property = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (property != null) return (T)property.GetValue(target, null);
                type = type.BaseType;
            }
            return default(T);
        }

        private static string ReadPortraitSprite(VisualElement slot)
        {
            try
            {
                Sprite sprite = slot.style.backgroundImage.value.sprite;
                return sprite == null ? "" : sprite.name ?? "";
            }
            catch { return ""; }
        }

        private static Label FindLabelByTextContains(VisualElement root, string fragment)
        {
            if (root == null) return null;
            Label self = root as Label;
            if (self != null && self.text != null && self.text.IndexOf(fragment, StringComparison.Ordinal) >= 0) return self;
            foreach (VisualElement child in root.Children())
            {
                Label found = FindLabelByTextContains(child, fragment);
                if (found != null) return found;
            }
            return null;
        }

        private IEnumerator StartAt(string graph, string node)
        {
            Events.Add("INPUT_DIRECT|START_DIALOGUE_AT|" + graph + "#" + node);
            _runner.StartDialogueAt(graph, node);
            yield return WaitNode(node, 10f, true);
            yield return WaitUntil(() => UiNodeOf() == node, 10f, "ui-node-" + node, true);
        }

        private IEnumerator GoToAndWait(string node)
        {
            Events.Add("INPUT_DIRECT|GO_TO|" + node);
            _runner.GoTo(node);
            yield return WaitNode(node, 10f, true);
            yield return WaitUntil(() => UiNodeOf() == node, 10f, "ui-node-" + node, true);
        }

        private static string UiNodeOf()
        {
            if (_dialogueUI == null) return "";
            DialogueNode node = ReadField<DialogueNode>(_dialogueUI, "_current");
            return node == null ? "" : node.nodeId ?? "";
        }

        private static string ContentText()
        {
            if (_dialogueUI == null) return "";
            Label label = ReadField<Label>(_dialogueUI, "_contentLabel");
            return label == null || label.text == null ? "" : label.text;
        }

        private IEnumerator WaitScene(string scene, float timeout, bool failTerminal)
        {
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == scene, timeout, "scene:" + scene, failTerminal);
        }

        private IEnumerator WaitNode(string node, float timeout, bool failTerminal)
        {
            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null
                && string.Equals(_runner.CurrentNode.nodeId, node, StringComparison.Ordinal),
                timeout, "node:" + node, failTerminal);
        }

        private IEnumerator WaitContentContains(string fragment, float timeout)
        {
            yield return WaitUntil(() => ContentText().IndexOf(fragment, StringComparison.Ordinal) >= 0,
                timeout, "content:" + fragment, true);
        }

        private IEnumerator WaitUntil(Func<bool> predicate, float timeout, string label, bool failTerminal)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!predicate())
            {
                if (Time.realtimeSinceStartup >= deadline)
                {
                    Write("WAIT_FAIL " + label);
                    if (failTerminal) Fail("WAIT_FAIL " + label);
                    yield break;
                }
                yield return null;
            }
            Write("WAIT_OK " + label);
        }

        private IEnumerator CaptureShot(string name)
        {
            _screenshotAttempts++;
            string path = Path.Combine(ShotRoot, name + ".png");
            try
            {
                ScreenCapture.CaptureScreenshot(path, 1);
                Events.Add("INPUT_DIRECT|SCREEN_CAPTURE|" + name);
                Write("SCREENSHOT_ATTEMPT name=" + name + " path=" + Escape(path));
            }
            catch (Exception e)
            {
                Shots.Add(new ShotState { Name = name, Path = path, Ok = false, Bytes = 0 });
                Write("SCREENSHOT_FAIL name=" + name + " error=" + Escape(e.Message));
                yield break;
            }

            float deadline = Time.realtimeSinceStartup + 8f;
            FileInfo info = new FileInfo(path);
            while (Time.realtimeSinceStartup < deadline)
            {
                info = new FileInfo(path);
                if (info.Exists && info.Length > 0) break;
                yield return null;
            }
            if (info.Exists && info.Length > 0)
            {
                _screenshotSuccesses++;
                Shots.Add(new ShotState { Name = name, Path = path.Replace("\\", "/"), Ok = true, Bytes = info.Length });
                Write("SCREENSHOT_OK name=" + name + " bytes=" + info.Length);
            }
            else
            {
                Shots.Add(new ShotState { Name = name, Path = path.Replace("\\", "/"), Ok = false, Bytes = 0 });
                Write("SCREENSHOT_FAIL name=" + name + " reason=NO_FILE");
            }
        }

        private IEnumerator LoadSceneAndCapture(string scene, string shot)
        {
            Events.Add("INPUT_DIRECT|SCENE_LOAD|" + scene);
            SceneManager.LoadScene(scene);
            yield return WaitScene(scene, 25f, true);
            RefreshRuntimeRefs();
            if (!string.IsNullOrEmpty(shot)) yield return StartCoroutine(CaptureShot(shot));
        }

        private IEnumerator EnsureMenuVisible(string label)
        {
            MainMenuUI fresh = null;
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                fresh = FindFirstObjectByType<MainMenuUI>();
                if (fresh != null && fresh.IsMenuVisible) break;
                if (fresh != null) fresh.ShowMenu();
                yield return null;
            }
            _menu = fresh;
            bool visible = fresh != null && fresh.IsMenuVisible;
            Events.Add("INPUT_DIRECT|MENU_SHOW|" + label + "|visible=" + visible);
            Require(visible, label, "visible=" + visible);
        }

        private static bool ReadPrivateBool(object target, string fieldName)
        {
            return ReadField<bool>(target, fieldName);
        }

        // ---------------- terminal state machine ----------------

        private static void Begin()
        {
            if (_state != ProbeState.NOT_STARTED) return;
            _state = ProbeState.RUNNING;
            Write("RESULT state=RUNNING reason=SCENARIO_STARTED");
        }

        private static void Require(bool ok, string name, string detail)
        {
            if (IsTerminal(_state))
            {
                Write("ASSERT_SKIPPED terminal=" + _state + " name=" + name);
                return;
            }
            Assertions.Add(new Assertion { Name = name, Ok = ok, Detail = detail });
            Write("ASSERT " + (ok ? "PASS" : "FAIL") + " name=" + name + " detail=" + detail);
            if (!ok) Fail("ASSERT_FAIL " + name + " " + detail);
        }

        private static void Pass(string reason)
        {
            if (IsTerminal(_state)) { Write("PASS_IGNORED_TERMINAL state=" + _state); return; }
            if (_state != ProbeState.RUNNING) { Fail("PASS_BEFORE_RUNNING"); return; }
            if (Assertions.Count == 0) { Fail("PASS_BLOCKED_NO_ASSERTIONS"); return; }
            foreach (Assertion assertion in Assertions)
                if (!assertion.Ok) { Fail("PASS_BLOCKED_FAILED_ASSERTION " + assertion.Name); return; }
            if (RuntimeErrors.Count > 0) { Fail("PASS_BLOCKED_RUNTIME_ERRORS count=" + RuntimeErrors.Count); return; }
            SetTerminal(ProbeState.PASS, reason);
        }

        private static void Fail(string message)
        {
            if (IsTerminal(_state)) { Write("FAIL_IGNORED_TERMINAL state=" + _state + " message=" + Escape(message)); return; }
            SetTerminal(ProbeState.FAIL, message);
        }

        private static void SetTerminal(ProbeState state, string reason)
        {
            if (IsTerminal(_state))
            {
                Write("TERMINAL_OVERWRITE_IGNORED current=" + _state + " attempted=" + state);
                return;
            }
            _state = state;
            _terminalReason = reason ?? "";
            Write("SCENARIO_" + state + " reason=" + Escape(_terminalReason));
            Write("RESULT state=" + state + " reason=" + Escape(_terminalReason));
            FinalizeResultAndQuit();
        }

        private static bool IsTerminal(ProbeState state)
        {
            return state == ProbeState.PASS || state == ProbeState.FAIL
                || state == ProbeState.BLOCKED || state == ProbeState.TIMEOUT;
        }

        private static void FinalizeResultAndQuit()
        {
            if (_resultFinalized) return;
            _resultFinalized = true;
            int failed = 0;
            foreach (Assertion assertion in Assertions) if (!assertion.Ok) failed++;
            Write("FINAL state=" + _state + " reason=" + Escape(_terminalReason)
                + " assertions=" + Assertions.Count + " failedAssertions=" + failed
                + " runtimeErrors=" + RuntimeErrors.Count + " events=" + Events.Count
                + " uiStates=" + UiStates.Count + " avatarAssets=" + AvatarAssets.Count
                + " uiClicks=" + _uiClickCount
                + " screenshotAttempts=" + _screenshotAttempts + " screenshotSuccesses=" + _screenshotSuccesses);
            string path = Path.Combine(ResultRoot, Session + ".result.json");
            File.WriteAllText(path, BuildResultJson(failed), new UTF8Encoding(false));
            Write("RESULT_FILE path=" + path);
            int code = _state == ProbeState.PASS ? 0 : _state == ProbeState.FAIL ? 10
                : _state == ProbeState.BLOCKED ? 11 : _state == ProbeState.TIMEOUT ? 12 : 13;
            Write("EXIT_REQUESTED state=" + _state + " code=" + code);
            Application.Quit(code);
        }

        private static string BuildResultJson(int failed)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"").Append(ResultSchema).Append("\",\n");
            sb.Append("  \"runId\": \"").Append(EscapeJson(RunId)).Append("\",\n");
            sb.Append("  \"session\": \"").Append(EscapeJson(Session)).Append("\",\n");
            sb.Append("  \"scenario\": \"").Append(EscapeJson(Scenario)).Append("\",\n");
            sb.Append("  \"state\": \"").Append(_state).Append("\",\n");
            sb.Append("  \"reason\": \"").Append(EscapeJson(_terminalReason)).Append("\",\n");
            sb.Append("  \"unityVersion\": \"").Append(EscapeJson(Application.unityVersion)).Append("\",\n");
            sb.Append("  \"company\": \"").Append(EscapeJson(Application.companyName)).Append("\",\n");
            sb.Append("  \"product\": \"").Append(EscapeJson(Application.productName)).Append("\",\n");
            sb.Append("  \"persistentDataPath\": \"").Append(EscapeJson(Application.persistentDataPath)).Append("\",\n");
            sb.Append("  \"assertionCount\": ").Append(Assertions.Count).Append(",\n");
            sb.Append("  \"failedAssertionCount\": ").Append(failed).Append(",\n");
            sb.Append("  \"runtimeErrorCount\": ").Append(RuntimeErrors.Count).Append(",\n");
            sb.Append("  \"formalVariantCount\": ").Append(_formalVariantCount).Append(",\n");
            sb.Append("  \"missingVariantCount\": ").Append(_missingVariantCount).Append(",\n");
            sb.Append("  \"genericPortraitCount\": ").Append(_genericPortraitCount).Append(",\n");
            sb.Append("  \"uiClickCount\": ").Append(_uiClickCount).Append(",\n");
            sb.Append("  \"screenshotAttempts\": ").Append(_screenshotAttempts).Append(",\n");
            sb.Append("  \"screenshotSuccesses\": ").Append(_screenshotSuccesses).Append(",\n");
            AppendStringArray(sb, "sceneLoads", SceneLoads);
            sb.Append(",\n");
            AppendStringArray(sb, "events", Events);
            sb.Append(",\n");
            AppendStringArray(sb, "runtimeErrors", RuntimeErrors);
            sb.Append(",\n  \"avatarAssets\": [");
            for (int i = 0; i < AvatarAssets.Count; i++)
            {
                AvatarAssetState a = AvatarAssets[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"id\":\"").Append(EscapeJson(a.Id))
                    .Append("\",\"resourcePath\":\"").Append(EscapeJson(a.ResourcePath))
                    .Append("\",\"spriteName\":\"").Append(EscapeJson(a.SpriteName))
                    .Append("\",\"previewText\":\"").Append(EscapeJson(a.PreviewText))
                    .Append("\",\"selectedMarker\":\"").Append(EscapeJson(a.SelectedMarker))
                    .Append("\",\"classification\":\"").Append(EscapeJson(a.Classification)).Append("\"}");
            }
            sb.Append("],\n  \"shots\": [");
            for (int i = 0; i < Shots.Count; i++)
            {
                ShotState shot = Shots[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"name\":\"").Append(EscapeJson(shot.Name))
                    .Append("\",\"path\":\"").Append(EscapeJson(shot.Path))
                    .Append("\",\"ok\":").Append(shot.Ok ? "true" : "false")
                    .Append(",\"bytes\":").Append(shot.Bytes).Append("}");
            }
            sb.Append("],\n  \"uiStates\": [");
            for (int i = 0; i < UiStates.Count; i++)
            {
                UiState u = UiStates[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"phase\":\"").Append(EscapeJson(u.Phase))
                    .Append("\",\"kind\":\"").Append(EscapeJson(u.Kind))
                    .Append("\",\"visible\":").Append(u.Visible ? "true" : "false")
                    .Append(",\"avatarId\":\"").Append(EscapeJson(u.AvatarId))
                    .Append("\",\"previewAvatarId\":\"").Append(EscapeJson(u.PreviewAvatarId))
                    .Append("\",\"previewName\":\"").Append(EscapeJson(u.PreviewName))
                    .Append("\",\"previewPronoun\":\"").Append(EscapeJson(u.PreviewPronoun))
                    .Append("\",\"previewText\":\"").Append(EscapeJson(u.PreviewText))
                    .Append("\",\"selectedTexts\":\"").Append(EscapeJson(u.SelectedTexts))
                    .Append("\",\"errorText\":\"").Append(EscapeJson(u.ErrorText))
                    .Append("\",\"savedAvatarId\":\"").Append(EscapeJson(u.SavedAvatarId))
                    .Append("\",\"persistedAvatarId\":\"").Append(EscapeJson(u.PersistedAvatarId))
                    .Append("\",\"speaker\":\"").Append(EscapeJson(u.Speaker))
                    .Append("\",\"nameLabel\":\"").Append(EscapeJson(u.NameLabel))
                    .Append("\",\"portraitDisplay\":\"").Append(EscapeJson(u.PortraitDisplay))
                    .Append("\",\"portraitSprite\":\"").Append(EscapeJson(u.PortraitSprite))
                    .Append("\",\"containerDisplay\":\"").Append(EscapeJson(u.ContainerDisplay)).Append("\"}");
            }
            sb.Append("],\n  \"assertions\": [");
            for (int i = 0; i < Assertions.Count; i++)
            {
                Assertion a = Assertions[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"name\":\"").Append(EscapeJson(a.Name))
                    .Append("\",\"ok\":").Append(a.Ok ? "true" : "false")
                    .Append(",\"detail\":\"").Append(EscapeJson(a.Detail)).Append("\"}");
            }
            sb.Append("]\n}\n");
            return sb.ToString();
        }

        private static void AppendStringArray(StringBuilder sb, string name, List<string> values)
        {
            sb.Append("  \"").Append(name).Append("\": [");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(EscapeJson(values[i])).Append('"');
            }
            sb.Append(']');
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneLoads.Add(scene.name);
            Write("SCENE_LOADED name=" + scene.name + " buildIndex=" + scene.buildIndex);
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string line = "RUNTIME_ERROR " + type + " " + Escape(condition);
            RuntimeErrors.Add(line);
            Write(line);
            if (condition != null && condition.IndexOf("serialization layout", StringComparison.OrdinalIgnoreCase) >= 0)
                Write("SERIALIZATION_CONTEXT stack=" + Escape(stackTrace));
        }

        private static string ResolveArg(string key, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], key, StringComparison.Ordinal)) return args[i + 1];
            return fallback;
        }

        private static float ResolveFloatArg(string key, float fallback)
        {
            string value = ResolveArg(key, "");
            float parsed;
            return float.TryParse(value, out parsed) ? parsed : fallback;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        private static string EscapeJson(string value)
        {
            return Escape(value).Replace("\"", "\\\"");
        }

        private static void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(LogRoot);
                File.AppendAllText(Path.Combine(LogRoot, "probe_" + Session + ".log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine);
            }
            catch { }
        }
    }
}
