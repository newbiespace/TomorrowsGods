using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using MRS.Core.UI;
using MRS.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-23 isolated-only NPC presentation probe. Never copy into production.
    /// Reads real UI Toolkit state (name label, portrait slot, container, node) rather than only resource IDs.
    /// </summary>
    public sealed class TGDev23PresentationProbe : MonoBehaviour
    {
        private enum ProbeState { NOT_STARTED, RUNNING, PASS, FAIL, BLOCKED, TIMEOUT }

        private sealed class Assertion
        {
            public string Name;
            public bool Ok;
            public string Detail;
        }

        private sealed class UiState
        {
            public string Phase = "";
            public string Graph = "";
            public string Node = "";
            public string Speaker = "";
            public string NodePortraitId = "";
            public string UiNode = "";
            public string NameLabel = "";
            public string NameDisplay = "";
            public string PortraitDisplay = "";
            public string PortraitSprite = "";
            public string ContainerDisplay = "";
            public string ContentPreview = "";
            public float PortraitWidth = -1f;
            public float PortraitHeight = -1f;
            public float PortraitFlexShrink = -1f;
        }

        private sealed class NpcAssetState
        {
            public string Id = "";
            public string DisplayName = "";
            public string PortraitId = "";
            public string PortraitKey = "";
            public string PortraitSprite = "";
            public string Classification = "";
        }

        private const string LogRoot = @"<TEST_ROOT>/Logs";
        private const string ResultRoot = @"<TEST_ROOT>/Results";
        private const string ResultSchema = "tg23.result.v1";

        private static readonly string Session = ResolveArg("--tg23-session", "default");
        private static readonly string Scenario = ResolveArg("--tg23-scenario", "presentation");
        private static readonly string RunId = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")
            + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        private static readonly float GlobalTimeoutSeconds = ResolveFloatArg("--tg23-global-timeout", 180f);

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
        private static readonly List<NpcAssetState> NpcAssets = new List<NpcAssetState>();
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;
        private static int _formalArtCount;
        private static int _missingArtCount;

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

            Write("RUN_ID " + RunId);
            Write("SESSION " + Session);
            Write("SCENARIO " + Scenario);
            Write("IDENTITY company=" + Application.companyName + " product=" + Application.productName
                + " isEditor=" + Application.isEditor + " unity=" + Application.unityVersion);
            Write("PATH persistent=" + Application.persistentDataPath);
            Write("PATH data=" + Application.dataPath);

            GameObject go = new GameObject("TGDev23PresentationProbe");
            DontDestroyOnLoad(go);
            TGDev23PresentationProbe probe = go.AddComponent<TGDev23PresentationProbe>();
            probe.StartCoroutine(probe.RunWithGuard());
        }

        private void Update()
        {
            TryAttachObservers();
        }

        private static void TryAttachObservers()
        {
            DialogueRunner live = FindFirstObjectByType<DialogueRunner>();
            if (live == null || live == _runner) return;
            _runner = live;
            _dialogueUI = FindFirstObjectByType<DialogueUI>();
            Write("OBSERVERS_ATTACHED runner=" + (live != null) + " ui=" + (_dialogueUI != null));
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
            if (!string.Equals(Scenario, "presentation", StringComparison.Ordinal))
            {
                Fail("UNKNOWN_SCENARIO " + Scenario);
                yield break;
            }
            yield return StartCoroutine(PresentationScenario());
        }

        // ---------------- presentation scenario ----------------

        private IEnumerator PresentationScenario()
        {
            yield return WaitScene("LayerSandbox", 25f, true);
            Require(SceneManager.GetActiveScene().name == "LayerSandbox", "scene-layer-sandbox",
                "scene=" + SceneManager.GetActiveScene().name);

            TryAttachObservers();
            Require(_runner != null, "dialogue-runner-present", "present=" + (_runner != null));
            Require(_dialogueUI != null, "dialogue-ui-present", "present=" + (_dialogueUI != null));
            if (_runner == null || _dialogueUI == null) yield break;
            yield return WaitUntil(() => DialogueUI.IsReady, 10f, "dialogue-ui-ready", true);
            Require(DialogueUI.IsReady, "dialogue-ui-ready", "ready=" + DialogueUI.IsReady);

            NpcDialogueBinding binding = FindFirstObjectByType<NpcDialogueBinding>();
            Require(binding != null, "npc-binding-present", "present=" + (binding != null));
            if (binding == null) yield break;
            Require(binding.RecordCount == 5, "npc-record-count-5", "count=" + binding.RecordCount);
            NpcRecord[] records = binding.GetRecords();
            int nullCount = 0;
            foreach (NpcRecord record in records) if (record == null) nullCount++;
            Require(nullCount == 0, "npc-records-non-null", "nullCount=" + nullCount);
            if (nullCount != 0) yield break;

            NpcDialogueResolver resolver = new NpcDialogueResolver(records);
            Require(resolver.Count == 5, "npc-resolver-count-5", "count=" + resolver.Count);
            Require(resolver.DuplicateIds.Count == 0, "npc-resolver-duplicates", "duplicates=" + resolver.DuplicateIds.Count);

            string[] ids = { "npc_xiaoman", "npc_liuyi", "npc_laoyi", "npc_chenjiayi", "npc_xiaomu" };
            string[] names = { "小满", "刘姨", "老周", "陈阿姨", "小穆" };
            string[] portraits = { "xiaoman", "liuyi", "laoyi", "chenjiayi", "xiaomu" };
            string[] hearts = { "5,5,10,10,20", "10,40,20,30,5", "20,30,40,20,5", "10,50,15,35,10", "30,10,15,10,15" };
            bool[] hasArt = { true, false, true, false, false };

            _formalArtCount = 0;
            _missingArtCount = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                NpcRecord record;
                bool found = resolver.TryResolveById(ids[i], out record);
                Require(found && record != null, "npc-record-" + ids[i], "found=" + found);
                if (!found || record == null) continue;

                Require(string.Equals(record.displayName, names[i], StringComparison.Ordinal),
                    "npc-name-" + ids[i], "expected=" + names[i] + " actual=" + Escape(record.displayName));
                Require(string.Equals(record.portraitId, portraits[i], StringComparison.Ordinal),
                    "npc-portrait-id-" + ids[i], "expected=" + portraits[i] + " actual=" + Escape(record.portraitId));
                Require(string.Equals(record.initialHearts, hearts[i], StringComparison.Ordinal),
                    "npc-hearts-unchanged-" + ids[i], "expected=" + hearts[i] + " actual=" + Escape(record.initialHearts));

                NpcRecord bySpeaker;
                Require(resolver.TryResolveBySpeaker(names[i], out bySpeaker) && bySpeaker == record,
                    "npc-speaker-resolve-" + ids[i], "resolved=" + (bySpeaker != null));

                string key = DialogueUI.ResolvePortraitKey(ids[i], ids[i]);
                Require(string.Equals(key, portraits[i], StringComparison.Ordinal),
                    "npc-portrait-key-" + ids[i], "expected=" + portraits[i] + " actual=" + Escape(key));

                string display = DialogueUI.ResolveDisplayName(ids[i], ids[i]);
                Require(string.Equals(display, names[i], StringComparison.Ordinal),
                    "npc-display-name-" + ids[i], "expected=" + names[i] + " actual=" + Escape(display));

                Sprite byDisplay = PortraitBook.Resolve(names[i]);
                Sprite byShort = PortraitBook.Resolve(portraits[i]);
                Sprite byId = PortraitBook.Resolve(ids[i]);
                string spriteName = byDisplay == null ? "" : byDisplay.name;
                string classification = hasArt[i] ? "FORMAL_ART_BOUND" : "ART_MISSING_SAFE_FALLBACK";
                if (hasArt[i]) _formalArtCount++; else _missingArtCount++;

                if (hasArt[i])
                {
                    Require(byDisplay != null && byShort != null && byId != null,
                        "portrait-resolved-" + ids[i], "display=" + (byDisplay != null) + " short=" + (byShort != null) + " id=" + (byId != null));
                    string expectedPrefix = i == 0 ? "chr_xiaoman_" : "chr_laozhou_";
                    Require(spriteName.StartsWith(expectedPrefix, StringComparison.Ordinal),
                        "portrait-sprite-" + ids[i], "expectedPrefix=" + expectedPrefix + " actual=" + Escape(spriteName));
                }
                else
                {
                    Require(byDisplay == null && byShort == null && byId == null,
                        "portrait-missing-safe-" + ids[i], "display=" + (byDisplay != null) + " short=" + (byShort != null) + " id=" + (byId != null));
                    Require(!string.Equals(spriteName, "chr_aying_neutral", StringComparison.Ordinal),
                        "portrait-no-wrong-reuse-" + ids[i], "sprite=" + Escape(spriteName));
                }

                NpcAssets.Add(new NpcAssetState
                {
                    Id = ids[i],
                    DisplayName = names[i],
                    PortraitId = record.portraitId,
                    PortraitKey = key,
                    PortraitSprite = spriteName,
                    Classification = classification
                });
                Write("NPC_ASSET id=" + ids[i] + " name=" + names[i] + " portraitId=" + record.portraitId
                    + " key=" + Escape(key) + " sprite=" + Escape(spriteName) + " class=" + classification);
            }

            Require(_formalArtCount == 2, "formal-art-count-2", "count=" + _formalArtCount);
            Require(_missingArtCount == 3, "missing-art-count-3", "count=" + _missingArtCount);

            // Read real UI Toolkit state: speaker/name/body/portrait from the same Render call.
            yield return StartAt("game/dialogue/ch1_s2_pigsty_dusk", "s2_01");
            UiState narration = CaptureUi("s2-narration");
            Require(narration.NameLabel == "旁白" && narration.NameDisplay == "Flex", "narration-name-shown", "name=" + Escape(narration.NameLabel) + " display=" + narration.NameDisplay);
            Require(narration.PortraitDisplay == "None", "narration-portrait-hidden", "display=" + narration.PortraitDisplay);
            Require(narration.ContainerDisplay == "Flex", "narration-container-visible", "display=" + narration.ContainerDisplay);

            yield return GoToAndWait("s2_02");
            yield return WaitContentContains("你别过来", 6f);
            UiState xiaomanA = CaptureUi("xiaoman-s2-02");
            Require(xiaomanA.NameLabel == "小满", "speaker-name-xiaoman", "name=" + Escape(xiaomanA.NameLabel));
            Require(xiaomanA.PortraitDisplay == "Flex", "portrait-slot-xiaoman", "display=" + xiaomanA.PortraitDisplay);
            Require(xiaomanA.PortraitSprite.StartsWith("chr_xiaoman_", StringComparison.Ordinal),
                "portrait-sprite-xiaoman", "sprite=" + Escape(xiaomanA.PortraitSprite));
            Require(xiaomanA.ContainerDisplay == "Flex", "container-xiaoman", "display=" + xiaomanA.ContainerDisplay);
            Require(xiaomanA.PortraitWidth > 0f && xiaomanA.PortraitHeight > 0f,
                "portrait-slot-sized", "width=" + xiaomanA.PortraitWidth + " height=" + xiaomanA.PortraitHeight);

            yield return GoToAndWait("s2_03");
            yield return WaitContentContains("它叫什么", 6f);
            UiState protagonist = CaptureUi("protagonist-s2-03");
            Require(protagonist.NameLabel == "主角", "speaker-switch-protagonist", "name=" + Escape(protagonist.NameLabel));
            Require(protagonist.PortraitDisplay == "Flex" && protagonist.PortraitSprite.StartsWith("chr_protagonist_", StringComparison.Ordinal), "portrait-shown-protagonist", "display=" + protagonist.PortraitDisplay + " sprite=" + Escape(protagonist.PortraitSprite));

            yield return GoToAndWait("s2_04");
            yield return WaitContentContains("新房", 6f);
            UiState xiaomanB = CaptureUi("xiaoman-s2-04");
            Require(xiaomanB.NameLabel == "小满", "speaker-back-xiaoman", "name=" + Escape(xiaomanB.NameLabel));
            Require(xiaomanB.PortraitDisplay == "Flex", "portrait-back-xiaoman", "display=" + xiaomanB.PortraitDisplay);
            Require(xiaomanB.PortraitSprite.StartsWith("chr_xiaoman_", StringComparison.Ordinal),
                "portrait-sprite-back-xiaoman", "sprite=" + Escape(xiaomanB.PortraitSprite));

            yield return StartAt("game/dialogue/ch1_s1_shop_night", "s1_31");
            yield return WaitContentContains("那个小丫头", 6f);
            UiState laoyiA = CaptureUi("laoyi-s1-31");
            Require(laoyiA.NameLabel == "老周", "speaker-name-laoyi", "name=" + Escape(laoyiA.NameLabel));
            Require(laoyiA.PortraitDisplay == "Flex", "portrait-slot-laoyi", "display=" + laoyiA.PortraitDisplay);
            Require(laoyiA.PortraitSprite.StartsWith("chr_laozhou_", StringComparison.Ordinal),
                "portrait-sprite-laoyi", "sprite=" + Escape(laoyiA.PortraitSprite));

            yield return GoToAndWait("s1_33");
            yield return WaitContentContains("怎么回答", 6f);
            UiState protagonistB = CaptureUi("protagonist-s1-33");
            Require(protagonistB.NameLabel == "主角", "speaker-switch-protagonist-b", "name=" + Escape(protagonistB.NameLabel));
            Require(protagonistB.PortraitDisplay == "Flex" && protagonistB.PortraitSprite.StartsWith("chr_protagonist_", StringComparison.Ordinal), "portrait-shown-protagonist-b", "display=" + protagonistB.PortraitDisplay + " sprite=" + Escape(protagonistB.PortraitSprite));

            yield return GoToAndWait("s1_31");
            yield return WaitContentContains("那个小丫头", 6f);
            UiState laoyiB = CaptureUi("laoyi-s1-31-return");
            Require(laoyiB.NameLabel == "老周", "speaker-back-laoyi", "name=" + Escape(laoyiB.NameLabel));
            Require(laoyiB.PortraitSprite.StartsWith("chr_laozhou_", StringComparison.Ordinal),
                "portrait-sprite-back-laoyi", "sprite=" + Escape(laoyiB.PortraitSprite));

            // Missing-art degradation: real DialogueUI.RefreshPortrait with a portraitId that has no PNG.
            MethodInfo refresh = typeof(DialogueUI).GetMethod("RefreshPortrait", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(refresh != null, "refresh-portrait-method", "present=" + (refresh != null));
            if (refresh == null) yield break;
            Exception refreshError = null;
            try
            {
                Events.Add("INPUT_DIRECT|REFRESH_PORTRAIT|missing=liuyi");
                refresh.Invoke(_dialogueUI, new object[] { "liuyi" });
            }
            catch (Exception e) { refreshError = e; }
            Require(refreshError == null, "missing-portrait-no-exception", "error=" + (refreshError == null ? "none" : Escape(refreshError.Message)));
            UiState missing = CaptureUi("missing-portrait-liuyi");
            Require(missing.PortraitDisplay == "None", "missing-portrait-slot-hidden", "display=" + missing.PortraitDisplay);
            Require(missing.PortraitDisplay == "None", "missing-portrait-slot-state", "display=" + missing.PortraitDisplay + " retainedSprite=" + Escape(missing.PortraitSprite));
            Require(missing.ContainerDisplay == "Flex", "missing-portrait-no-softlock", "container=" + missing.ContainerDisplay);

            Exception restoreError = null;
            try
            {
                Events.Add("INPUT_DIRECT|REFRESH_PORTRAIT|restore=xiaoman");
                refresh.Invoke(_dialogueUI, new object[] { "xiaoman" });
            }
            catch (Exception e) { restoreError = e; }
            Require(restoreError == null, "portrait-restore-no-exception", "error=" + (restoreError == null ? "none" : Escape(restoreError.Message)));
            UiState restored = CaptureUi("portrait-restored-xiaoman");
            Require(restored.PortraitDisplay == "Flex", "portrait-restored-slot", "display=" + restored.PortraitDisplay);
            Require(restored.PortraitSprite.StartsWith("chr_xiaoman_", StringComparison.Ordinal),
                "portrait-restored-sprite", "sprite=" + Escape(restored.PortraitSprite));

            // Cross-segment progression using real Advance/Choose, not current-step restore.
            yield return StartAt("game/dialogue/ch1_s1_shop_night", "s1_01");
            yield return AdvanceAndWait("s1_02");
            yield return AdvanceAndWait("s1_03");
            yield return AdvanceAndWait("s1_04");
            yield return ChooseAndWait(0, "s1_05a");
            yield return AdvanceAndWait("s1_06");
            yield return AdvanceAndWait("s1_07");
            yield return ChooseAndWait(1, "s1_31");
            yield return AdvanceAndWait("s1_32");
            yield return AdvanceAndWait("s1_33");
            yield return AdvanceAndWait("s1_34");
            yield return AdvanceAndWait("s1_35");
            yield return AdvanceAndWait("s1_36");
            yield return AdvanceAndWait("s1_08");
            Events.Add("INPUT_DIRECT|ADVANCE|jump-to=game/dialogue/ch1_s2_pigsty_dusk");
            _runner.Advance();
            yield return WaitForGraph("game/dialogue/ch1_s2_pigsty_dusk", 12f, true);
            yield return WaitNode("s2_01", 10f, true);
            yield return WaitUntil(() => UiNodeOf() == "s2_01", 10f, "ui-node-after-cross-segment", true);
            UiState cross = CaptureUi("cross-segment-s2-01");
            Require(cross.Graph == "game/dialogue/ch1_s2_pigsty_dusk", "cross-segment-graph", "graph=" + Escape(cross.Graph));
            Require(cross.Node == "s2_01" && cross.UiNode == "s2_01", "cross-segment-node", "node=" + cross.Node + " ui=" + cross.UiNode);
            Require(cross.ContainerDisplay == "Flex", "cross-segment-ui-visible", "display=" + cross.ContainerDisplay);

            // PR #17 protection: onComplete starts next dialogue before OnDialogueEnded fires.
            Events.Add("INPUT_DIRECT|START_DIALOGUE_WITH_COMPLETION|ch2_a14->s2_02");
            _runner.StartDialogueAt("game/dialogue/ch2_test", "ch2_a14",
                () => _runner.StartDialogueAt("game/dialogue/ch1_s2_pigsty_dusk", "s2_02"));
            yield return WaitNode("ch2_a14", 10f, true);
            yield return WaitUntil(() => UiNodeOf() == "ch2_a14", 10f, "ui-node-before-end-callback", true);
            UiState beforeEnd = CaptureUi("before-end-callback");
            Require(beforeEnd.ContainerDisplay == "Flex", "before-end-container-visible", "display=" + beforeEnd.ContainerDisplay);
            Events.Add("INPUT_DIRECT|ADVANCE|terminal=ch2_a14 with onComplete");
            _runner.Advance();
            yield return WaitNode("s2_02", 12f, true);
            yield return WaitUntil(() => UiNodeOf() == "s2_02", 12f, "ui-node-after-end-callback", true);
            yield return WaitContentContains("你别过来", 6f);
            UiState afterEnd = CaptureUi("after-end-callback");
            Require(afterEnd.ContainerDisplay == "Flex", "cross-act-ui-not-softlocked", "display=" + afterEnd.ContainerDisplay);
            Require(afterEnd.NameLabel == "小满", "cross-act-speaker-name", "name=" + Escape(afterEnd.NameLabel));
            Require(afterEnd.PortraitDisplay == "Flex", "cross-act-portrait", "display=" + afterEnd.PortraitDisplay);

            // Normal close: a terminal node without completion must hide the panel.
            yield return StartAt("game/dialogue/ch2_test", "ch2_a14");
            yield return WaitUntil(() => UiNodeOf() == "ch2_a14", 10f, "ui-node-before-normal-close", true);
            Events.Add("INPUT_DIRECT|ADVANCE|terminal=ch2_a14 normal");
            _runner.Advance();
            yield return WaitUntil(() => _runner.CurrentNode == null, 10f, "runner-current-null-after-close", true);
            yield return WaitUntil(() => UiNodeOf() == "", 10f, "ui-current-null-after-close", true);
            UiState closed = CaptureUi("dialogue-closed");
            Require(closed.ContainerDisplay == "None", "dialogue-container-hidden-after-end", "display=" + closed.ContainerDisplay);
            Require(string.IsNullOrEmpty(closed.UiNode), "ui-node-cleared-after-end", "uiNode=" + Escape(closed.UiNode));

            // Repeated interaction: start again and verify portrait/text rebuild from a clean state.
            yield return StartAt("game/dialogue/ch1_s2_pigsty_dusk", "s2_02");
            yield return WaitContentContains("你别过来", 6f);
            UiState replay = CaptureUi("replay-s2-02");
            Require(replay.NameLabel == "小满", "replay-speaker-name", "name=" + Escape(replay.NameLabel));
            Require(replay.PortraitDisplay == "Flex", "replay-portrait-slot", "display=" + replay.PortraitDisplay);
            Require(replay.PortraitSprite.StartsWith("chr_xiaoman_", StringComparison.Ordinal),
                "replay-portrait-sprite", "sprite=" + Escape(replay.PortraitSprite));
            Require(replay.ContainerDisplay == "Flex", "replay-container-visible", "display=" + replay.ContainerDisplay);

            string finalStep = Chapter1Director.CurrentStepId;
            Require(string.Equals(finalStep, "surface_chat", StringComparison.Ordinal)
                || string.Equals(finalStep, "reflectia", StringComparison.Ordinal),
                "chapter-step-valid", "step=" + finalStep);

            Pass("NPC_PRESENTATION_ALL_ASSERTIONS_PASSED");
        }

        // ---------------- runner helpers ----------------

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

        private IEnumerator AdvanceAndWait(string expectedNode)
        {
            Events.Add("INPUT_DIRECT|ADVANCE|to=" + expectedNode);
            _runner.Advance();
            yield return WaitNode(expectedNode, 10f, true);
            yield return WaitUntil(() => UiNodeOf() == expectedNode, 10f, "ui-node-" + expectedNode, true);
        }

        private IEnumerator ChooseAndWait(int index, string expectedNode)
        {
            Events.Add("INPUT_DIRECT|CHOOSE|index=" + index + " expected=" + expectedNode);
            _runner.Choose(index);
            yield return WaitNode(expectedNode, 10f, true);
            yield return WaitUntil(() => UiNodeOf() == expectedNode, 10f, "ui-node-" + expectedNode, true);
        }

        private IEnumerator WaitScene(string scene, float timeout, bool failTerminal)
        {
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == scene,
                timeout, "scene:" + scene, failTerminal);
        }

        private IEnumerator WaitNode(string node, float timeout, bool failTerminal)
        {
            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null
                && string.Equals(_runner.CurrentNode.nodeId, node, StringComparison.Ordinal),
                timeout, "node:" + node, failTerminal);
        }

        private IEnumerator WaitForGraph(string graph, float timeout, bool failTerminal)
        {
            yield return WaitUntil(() => string.Equals(GraphAddress(), graph, StringComparison.Ordinal),
                timeout, "graph:" + graph, failTerminal);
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

        private static string GraphAddress()
        {
            if (_runner == null || _runner.CurrentGraph == null) return "";
            return _runner.CurrentGraph.GetAddress() ?? "";
        }

        // ---------------- UI state capture ----------------

        private static UiState CaptureUi(string phase)
        {
            UiState state = new UiState { Phase = phase, Graph = GraphAddress(), UiNode = UiNodeOf() };
            if (_runner != null && _runner.CurrentNode != null)
            {
                state.Node = _runner.CurrentNode.nodeId ?? "";
                state.Speaker = _runner.CurrentNode.speaker ?? "";
                state.NodePortraitId = _runner.CurrentNode.portraitId ?? "";
            }
            if (_dialogueUI != null)
            {
                Label nameLabel = ReadField<Label>(_dialogueUI, "_nameLabel");
                Label contentLabel = ReadField<Label>(_dialogueUI, "_contentLabel");
                VisualElement slot = ReadField<VisualElement>(_dialogueUI, "_portraitSlot");
                VisualElement container = ReadField<VisualElement>(_dialogueUI, "_container");
                state.NameLabel = nameLabel == null || nameLabel.text == null ? "" : nameLabel.text;
                state.NameDisplay = nameLabel == null ? "" : nameLabel.style.display.ToString();
                state.ContentPreview = Preview(contentLabel == null ? "" : contentLabel.text);
                state.PortraitDisplay = slot == null ? "" : slot.style.display.ToString();
                state.PortraitSprite = slot == null ? "" : ReadPortraitSprite(slot);
                state.ContainerDisplay = container == null ? "" : container.style.display.ToString();
                state.PortraitWidth = slot == null ? -1f : ReadStyleLength(slot, "width");
                state.PortraitHeight = slot == null ? -1f : ReadStyleLength(slot, "height");
                state.PortraitFlexShrink = slot == null ? -1f : ReadStyleFloat(slot, "flexShrink");
            }
            UiStates.Add(state);
            Write("UI_STATE phase=" + phase + " graph=" + Escape(state.Graph) + " node=" + Escape(state.Node)
                + " speaker=" + Escape(state.Speaker) + " uiNode=" + Escape(state.UiNode)
                + " name=" + Escape(state.NameLabel) + " nameDisplay=" + state.NameDisplay
                + " portrait=" + state.PortraitDisplay + " sprite=" + Escape(state.PortraitSprite)
                + " container=" + state.ContainerDisplay + " size=" + state.PortraitWidth + "x" + state.PortraitHeight
                + " shrink=" + state.PortraitFlexShrink + " content=" + Escape(state.ContentPreview));
            return state;
        }

        private static T ReadField<T>(object target, string fieldName)
        {
            if (target == null) return default(T);
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(fieldName,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null) return (T)field.GetValue(target);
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
            catch
            {
                return "";
            }
        }

        private static float ReadStyleLength(VisualElement element, string propertyName)
        {
            return ReadResolvedStyleFloat(element, propertyName);
        }

        private static float ReadStyleFloat(VisualElement element, string propertyName)
        {
            return ReadResolvedStyleFloat(element, propertyName);
        }

        private static float ReadResolvedStyleFloat(VisualElement element, string propertyName)
        {
            try
            {
                object resolved = element.GetType().GetProperty("resolvedStyle").GetValue(element, null);
                object value = resolved.GetType().GetProperty(propertyName).GetValue(resolved, null);
                return Convert.ToSingle(value);
            }
            catch
            {
                return -1f;
            }
        }

        private static string Preview(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= 48 ? text : text.Substring(0, 48);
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
                + " uiStates=" + UiStates.Count + " npcAssets=" + NpcAssets.Count);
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
            sb.Append("  \"formalArtCount\": ").Append(_formalArtCount).Append(",\n");
            sb.Append("  \"missingArtCount\": ").Append(_missingArtCount).Append(",\n");
            AppendStringArray(sb, "sceneLoads", SceneLoads);
            sb.Append(",\n");
            AppendStringArray(sb, "events", Events);
            sb.Append(",\n");
            AppendStringArray(sb, "runtimeErrors", RuntimeErrors);
            sb.Append(",\n  \"npcAssets\": [");
            for (int i = 0; i < NpcAssets.Count; i++)
            {
                NpcAssetState n = NpcAssets[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"id\":\"").Append(EscapeJson(n.Id))
                    .Append("\",\"displayName\":\"").Append(EscapeJson(n.DisplayName))
                    .Append("\",\"portraitId\":\"").Append(EscapeJson(n.PortraitId))
                    .Append("\",\"portraitKey\":\"").Append(EscapeJson(n.PortraitKey))
                    .Append("\",\"portraitSprite\":\"").Append(EscapeJson(n.PortraitSprite))
                    .Append("\",\"classification\":\"").Append(EscapeJson(n.Classification)).Append("\"}");
            }
            sb.Append("],\n  \"uiStates\": [");
            for (int i = 0; i < UiStates.Count; i++)
            {
                UiState u = UiStates[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"phase\":\"").Append(EscapeJson(u.Phase))
                    .Append("\",\"graph\":\"").Append(EscapeJson(u.Graph))
                    .Append("\",\"node\":\"").Append(EscapeJson(u.Node))
                    .Append("\",\"speaker\":\"").Append(EscapeJson(u.Speaker))
                    .Append("\",\"nodePortraitId\":\"").Append(EscapeJson(u.NodePortraitId))
                    .Append("\",\"uiNode\":\"").Append(EscapeJson(u.UiNode))
                    .Append("\",\"nameLabel\":\"").Append(EscapeJson(u.NameLabel))
                    .Append("\",\"nameDisplay\":\"").Append(EscapeJson(u.NameDisplay))
                    .Append("\",\"portraitDisplay\":\"").Append(EscapeJson(u.PortraitDisplay))
                    .Append("\",\"portraitSprite\":\"").Append(EscapeJson(u.PortraitSprite))
                    .Append("\",\"containerDisplay\":\"").Append(EscapeJson(u.ContainerDisplay))
                    .Append("\",\"contentPreview\":\"").Append(EscapeJson(u.ContentPreview))
                    .Append("\",\"portraitWidth\":").Append(u.PortraitWidth.ToString("0.##"))
                    .Append(",\"portraitHeight\":").Append(u.PortraitHeight.ToString("0.##"))
                    .Append(",\"portraitFlexShrink\":").Append(u.PortraitFlexShrink.ToString("0.##")).Append("}");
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
            _runner = null;
            _dialogueUI = null;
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
