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
using MRS.Core.World;
using MRS.Data;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-22 isolated-only first chapter E2E probe. Never copy into production.
    /// Single irreversible terminal state; machine-readable result file; no fake step skips.
    /// </summary>
    public sealed class TGDev22Chapter1Probe : MonoBehaviour
    {
        private enum ProbeState { NOT_STARTED, RUNNING, PASS, FAIL, BLOCKED, TIMEOUT }

        private sealed class Assertion
        {
            public string Name;
            public bool Ok;
            public string Detail;
        }

        private sealed class StepEvidence
        {
            public string StepBefore;
            public string TriggerSource;
            public string TriggerEvent;
            public string StepAfter;
            public string Node;
            public int SceneLoads;
            public string SaveChapterStep;
        }

        private const string LogRoot = @"<TEST_ROOT>/Logs";
        private const string ResultRoot = @"<TEST_ROOT>/Results";
        private const string ResultSchema = "tg22.result.v1";

        private static readonly string Session = ResolveArg("--tg22-session", "default");
        private static readonly string Scenario = ResolveArg("--tg22-scenario", "smoke");
        private static readonly string RunId = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")
            + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        private static readonly float GlobalTimeoutSeconds = ResolveFloatArg("--tg22-global-timeout", 180f);

        private static bool _handlerInstalled;
        private static bool _bootstrapStarted;
        private static bool _suppressResult;
        private static bool _resultFinalized;
        private static ProbeState _state = ProbeState.NOT_STARTED;
        private static string _terminalReason = "";
        private static readonly List<Assertion> Assertions = new List<Assertion>();
        private static readonly List<string> RuntimeErrors = new List<string>();
        private static readonly List<string> ExpectedErrorLogs = new List<string>();
        private static bool _expectCorruptSaveError;
        private static readonly List<string> SceneLoads = new List<string>();
        private static readonly List<string> Events = new List<string>();
        private static readonly List<string> ConditionRejectLogs = new List<string>();
        private static readonly List<StepEvidence> Steps = new List<StepEvidence>();
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;
        private static int _endCount;
        private static int _autoSaveStartCount;
        private static SaveSystem _save;
        private static string _manualSaveStep;
        private static int _manualSaveCourage;
        private static int _manualSaveChildlike;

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

            GameObject go = new GameObject("TGDev22Chapter1Probe");
            DontDestroyOnLoad(go);
            TGDev22Chapter1Probe probe = go.AddComponent<TGDev22Chapter1Probe>();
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
            Write("OBSERVERS_ATTACHED scene=" + SceneManager.GetActiveScene().name + " runner=" + (live != null));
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
            switch (Scenario)
            {
                case "smoke": yield return StartCoroutine(SmokeScenario()); break;
                case "chapter": yield return StartCoroutine(ChapterScenario()); break;
                case "continue": yield return StartCoroutine(ContinueScenario()); break;
                default: Fail("UNKNOWN_SCENARIO " + Scenario); break;
            }
        }

        // ---------------- baseline smoke ----------------

        private IEnumerator SmokeScenario()
        {
            yield return WaitScene("LayerSandbox", 25f, true);
            Require(SceneManager.GetActiveScene().name == "LayerSandbox", "scene-layer-sandbox",
                "scene=" + SceneManager.GetActiveScene().name);

            NpcDialogueBinding binding = FindFirstObjectByType<NpcDialogueBinding>();
            Require(binding != null, "npc-binding-present", "present=" + (binding != null));
            if (binding == null) yield break;
            Require(binding.RecordCount == 5, "npc-record-count", "recordCount=" + binding.RecordCount);
            NpcRecord[] records = binding.GetRecords();
            int nullCount = 0;
            foreach (NpcRecord record in records) if (record == null) nullCount++;
            Require(nullCount == 0, "npc-records-non-null", "nullCount=" + nullCount);
            if (nullCount != 0) yield break;

            Dictionary<string, NpcRecord> byId = new Dictionary<string, NpcRecord>(StringComparer.Ordinal);
            foreach (NpcRecord record in records)
            {
                Write("NPC_RECORD id=" + Escape(record.id) + " displayName=" + Escape(record.displayName)
                    + " portraitId=" + Escape(record.portraitId) + " initialHearts=" + Escape(record.initialHearts));
                if (!string.IsNullOrEmpty(record.id) && !byId.ContainsKey(record.id)) byId.Add(record.id, record);
            }

            string[] ids = { "npc_xiaoman", "npc_liuyi", "npc_laoyi", "npc_chenjiayi", "npc_xiaomu" };
            string[] portraits = { "xiaoman", "liuyi", "laoyi", "chenjiayi", "xiaomu" };
            string[] hearts = { "5,5,10,10,20", "10,40,20,30,5", "20,30,40,20,5", "10,50,15,35,10", "30,10,15,10,15" };
            for (int i = 0; i < ids.Length; i++)
            {
                NpcRecord r;
                bool found = byId.TryGetValue(ids[i], out r);
                Require(found, "npc-found-" + ids[i], "found=" + found);
                if (!found) continue;
                Require(string.Equals(r.portraitId, portraits[i], StringComparison.Ordinal),
                    "npc-portrait-" + ids[i], "expected=" + portraits[i] + " actual=" + Escape(r.portraitId));
                Require(string.Equals(r.initialHearts, hearts[i], StringComparison.Ordinal),
                    "npc-hearts-" + ids[i], "expected=" + hearts[i] + " actual=" + Escape(r.initialHearts));
            }

            NpcDialogueResolver resolver = new NpcDialogueResolver(records);
            Require(resolver.Count == 5, "npc-resolver-count", "count=" + resolver.Count);
            Require(resolver.DuplicateIds.Count == 0, "npc-resolver-duplicates", "duplicates=" + resolver.DuplicateIds.Count);
            for (int i = 0; i < ids.Length; i++)
            {
                NpcRecord r;
                Require(resolver.TryResolveById(ids[i], out r) && r != null, "npc-resolve-id-" + ids[i], "resolved=" + (r != null));
                Require(resolver.TryResolveByPortrait(portraits[i], out r) && r != null,
                    "npc-resolve-portrait-" + portraits[i], "resolved=" + (r != null));
            }

            Require(DialogueUI.IsReady, "dialogue-ui-ready", "ready=" + DialogueUI.IsReady);
            Require(SaveSystem.Instance != null, "save-system-present", "present=" + (SaveSystem.Instance != null));
            Require(string.Equals(Chapter1Director.CurrentStepId, "surface_chat", StringComparison.Ordinal),
                "chapter-entry-step", "step=" + Chapter1Director.CurrentStepId);
            WorldStateDirector world = WorldStateDirector.Instance;
            Require(world != null && world.CurrentLayer == WorldLayer.Surface, "chapter-entry-layer",
                "layer=" + (world == null ? "missing" : world.CurrentLayer.ToString()));

            NpcInteractable xiaoman = FindNpc("NPC_\u5C0F\u6EE1");
            Require(xiaoman != null, "xiaoman-interactable-present", "present=" + (xiaoman != null));
            if (xiaoman == null) yield break;

            MethodInfo onInteract = typeof(NpcInteractable).GetMethod("OnInteract", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(onInteract != null, "xiaoman-interact-method", "method=" + (onInteract != null));
            if (onInteract == null) yield break;
            Write("INPUT_DIRECT invoke NpcInteractable.OnInteract target=NPC_XIAOMAN");
            Events.Add("INPUT_DIRECT|NPC_INTERACT|reflection OnInteract");
            onInteract.Invoke(xiaoman, null);

            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null, 10f, "npc-interaction-node", true);
            yield return WaitForGraph("game/dialogue/ch1_s1_shop_night", 10f);
            yield return WaitForNode("s1_01", 10f);
            Require(_dialogueUI != null, "dialogue-ui-after-interaction", "present=" + (_dialogueUI != null));
            Require(_runner != null && _runner.CurrentGraph != null, "dialogue-graph-loaded", "graph=" + GraphAddress());

            bool audioFound = false;
            foreach (ScriptableObject so in Resources.FindObjectsOfTypeAll<ScriptableObject>())
            {
                if (so == null) continue;
                string typeName = so.GetType().FullName ?? "";
                Write("SCRIPTABLE_OBJECT type=" + typeName + " name=" + Escape(so.name));
                if (typeName == "MRS.Core.Audio.AudioDatabase" && so.name == "AudioDatabase") audioFound = true;
            }
            Require(audioFound, "audio-database-loaded", "found=" + audioFound);

            ScanSceneMissingScripts();
            Pass("SMOKE_ALL_ASSERTIONS_PASSED");
        }

        // ---------------- full chapter ----------------

        private IEnumerator ChapterScenario()
        {
            yield return WaitScene("LayerSandbox", 25f, true);
            _save = SaveSystem.Instance;
            Require(_save != null, "save-system-present", "present=" + (_save != null));
            if (_save == null) yield break;
            _save.OnAutoSaveStarting += OnAutoSaveStarting;

            // Fictional precondition state. Explicitly direct invocation, never a player action.
            _save.Current.courage = 0;
            _save.Current.tenderness = 0;
            _save.Current.knowledge = 0;
            _save.Current.protection = 0;
            _save.Current.childlike = 1;
            Write("INPUT_DIRECT fictional save preconditions courage=0 childlike=1");
            Events.Add("INPUT_DIRECT|SAVE_PRECONDITION|courage=0,childlike=1");

            string before = Chapter1Director.CurrentStepId;
            LogStep(before, "SCENE_BOOT", "LayerSandbox director Start");
            Require(before == "surface_chat", "ch1-step-initial", "step=" + before);

            // surface_chat -> reflectia : real player input path
            NpcInteractable xiaoman = FindNpc("NPC_\u5C0F\u6EE1");
            Require(xiaoman != null, "npc-active-present", "present=" + (xiaoman != null));
            if (xiaoman == null) yield break;
            Require(xiaoman.gameObject.activeInHierarchy, "npc-active-in-hierarchy", "active=" + xiaoman.gameObject.activeInHierarchy);
            float npcRadius = ReadPrivateFloat(xiaoman, "interactRadius");
            Require(Mathf.Approximately(npcRadius, 2.2f), "npc-interact-radius", "radius=" + npcRadius);

            yield return MoveUntilInRange(xiaoman.transform, "NPC_XIAOMAN", 2.0f, 2.0f);
            Require(xiaoman.InRange, "npc-in-range", "inRange=" + xiaoman.InRange + " distance=" + DistanceTo(xiaoman.transform));
            yield return KeyTap(Key.E);
            Events.Add("INPUT_UI|KEY_E|NPC_XIAOMAN");
            Write("INPUT_UI Key.E NPC_XIAOMAN distance=" + DistanceTo(xiaoman.transform));
            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null, 10f, "npc-dialogue-started", true);
            yield return WaitForGraph("game/dialogue/ch1_s1_shop_night", 10f);
            yield return WaitForNode("s1_01", 10f);
            Require(true, "npc-formal-dialogue-started", "graph=" + GraphAddress() + " node=" + CurrentNodeId());

            // duplicate E must not start another conversation
            string graphBeforeDup = GraphAddress();
            int endBeforeDup = _endCount;
            yield return KeyTap(Key.E);
            Events.Add("INPUT_UI|KEY_E_DUPLICATE|NPC_XIAOMAN");
            yield return WaitSeconds(0.4f);
            Require(GraphAddress() == graphBeforeDup && _endCount == endBeforeDup,
                "npc-duplicate-e-rejected", "graph=" + GraphAddress() + " endCount=" + _endCount);

            yield return AdvanceTo("s1_04", 12f);
            Require(_runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count == 3,
                "s1-04-choice-count", "count=" + (_runner.CurrentNode.choices == null ? 0 : _runner.CurrentNode.choices.Count));
            ChooseDirect(2, "s1_04_childlike_reward"); // keep courage 0 for later gate
            yield return WaitForNode("s1_05c", 8f);
            Require(_save.Current.childlike == 2, "s1-04-reward-once", "childlike=" + _save.Current.childlike);

            yield return AdvanceTo("s1_07", 12f);
            // choose the formal "go to back hill" option through UI space (first available)
            yield return KeyTap(Key.Space);
            yield return WaitSeconds(0.15f);
            yield return KeyTap(Key.Space);
            Events.Add("INPUT_UI|SPACE_CHOICE|s1_07_index0");
            yield return WaitUntil(() => CurrentNodeId() == "s1_08" || GraphAddress() == "game/dialogue/ch1_s2_pigsty_dusk",
                8f, "s1-07-choice-result", true);
            // s1_08 is an explicit Jump node: one further advance performs the cross-graph jump.
            yield return AdvanceToGraph("game/dialogue/ch1_s2_pigsty_dusk", 15f);

            yield return AdvanceTo("s2_07", 15f);
            ChooseDirect(0, "s2_07_tenderness_reward");
            yield return WaitUntil(() => CurrentNodeId() != "s2_07", 8f, "s2-07-choice-result", true);
            yield return WaitDialogueEnd(30f);
            yield return WaitStep("reflectia", 10f);
            LogStep("surface_chat", "DialogueEnded(ch1_s1->ch1_s2->ch1_b,whitelisted)", "runner.OnDialogueEnded");
            Require(Chapter1Director.CurrentStepId == "reflectia", "ch1-step-reflectia", "step=" + Chapter1Director.CurrentStepId);

            // reflectia -> fragment : formal scene entry trigger
            FragmentEntryInteractable entry = FindFirstObjectByType<FragmentEntryInteractable>();
            Require(entry != null && entry.enabled, "fragment-entry-enabled", "enabled=" + (entry != null && entry.enabled));
            if (entry == null) yield break;
            yield return WaitUntil(() => !InputLock.IsLocked, 5f, "input-unlocked-before-fragment-entry", false);
            yield return MoveUntilInRange(entry.transform, "FRAGMENT_ENTRY", 1.2f, 4.0f);
            yield return WaitUntil(() => entry.InRange && entry.IsFocused, 2f, "fragment-entry-focused", false);
            Write("FRAGMENT_ENTRY_STATE inRange=" + entry.InRange + " focused=" + entry.IsFocused
                + " focus=" + (Interactable.Focus == null ? "null" : Interactable.Focus.name)
                + " inputLocked=" + InputLock.IsLocked + " distance=" + DistanceTo(entry.transform));
            Require(entry.InRange && entry.IsFocused, "fragment-entry-input-focus",
                "inRange=" + entry.InRange + " focused=" + entry.IsFocused
                    + " focus=" + (Interactable.Focus == null ? "null" : Interactable.Focus.name));
            yield return KeyTap(Key.E);
            Events.Add("INPUT_UI|KEY_E|FRAGMENT_ENTRY");
            Write("INPUT_UI Key.E FRAGMENT_ENTRY distance=" + DistanceTo(entry.transform));
            yield return WaitSeconds(0.8f);
            if (IsTerminal(_state)) yield break;
            if (SceneManager.GetActiveScene().name == "LayerSandbox")
            {
                Write("FRAGMENT_ENTRY_RETRY scene still LayerSandbox; focus="
                    + (Interactable.Focus == null ? "null" : Interactable.Focus.name)
                    + " inputLocked=" + InputLock.IsLocked);
                yield return WaitUntil(() => entry != null && entry.enabled && entry.InRange && entry.IsFocused
                    && !InputLock.IsLocked, 3f, "fragment-entry-retry-ready", false);
                yield return KeyTap(Key.E);
                Events.Add("INPUT_UI|KEY_E_RETRY|FRAGMENT_ENTRY");
                Write("INPUT_UI Key.E retry FRAGMENT_ENTRY focus="
                    + (Interactable.Focus == null ? "null" : Interactable.Focus.name));
            }
            yield return WaitScene("FragmentSandbox", 25f, true);
            yield return WaitStep("fragment", 12f);
            LogStep("reflectia", "EnteredScene(FragmentWorld)", "SceneManager.LoadScene(FragmentSandbox)");
            Require(Chapter1Director.CurrentStepId == "fragment", "ch1-step-fragment", "step=" + Chapter1Director.CurrentStepId);

            // fragment -> fragment_c_dialogue : resonance victory
            FragmentExitInteractable exit = FindFirstObjectByType<FragmentExitInteractable>();
            Require(exit != null && !exit.enabled, "fragment-exit-locked-before-win", "enabled=" + (exit != null && exit.enabled));
            GameObject boss = GameObject.Find("FragmentBoss_\u5171\u9E23\u5BF9\u51B3\u53F0");
            Require(boss != null, "fragment-boss-present", "present=" + (boss != null));
            if (boss == null) yield break;
            yield return MoveUntilInRange(boss.transform, "FRAGMENT_BOSS", 2.0f, 3.0f);
            yield return KeyTap(Key.E);
            Events.Add("INPUT_UI|KEY_E|FRAGMENT_BOSS");
            yield return WaitSeconds(0.8f);
            Key[] battle = { Key.Digit4, Key.Digit4, Key.Digit5, Key.Digit4, Key.Digit5 };
            for (int i = 0; i < battle.Length; i++)
            {
                yield return KeyTap(battle[i]);
                Events.Add("INPUT_UI|KEY_" + battle[i] + "|RESONANCE_TURN_" + (i + 1));
                yield return WaitSeconds(0.45f);
                if (IsTerminal(_state)) yield break;
            }
            yield return WaitStep("fragment_c_dialogue", 15f);
            LogStep("fragment", "ResonanceWon(true)", "ResonanceUI.OnResolved(true)");
            Require(Chapter1Director.CurrentStepId == "fragment_c_dialogue", "ch1-step-fragment-c-dialogue",
                "step=" + Chapter1Director.CurrentStepId);
            exit = FindFirstObjectByType<FragmentExitInteractable>();
            Require(exit != null && exit.enabled, "fragment-exit-enabled-after-win", "enabled=" + (exit != null && exit.enabled));

            // fragment_c_dialogue -> fragment_cleared : formal dialogue end
            yield return WaitForGraph("game/dialogue/ch1_c_fragment", 12f);
            yield return WaitForNode("c01", 10f);
            yield return AdvanceTo("d11", 30f);
            ChooseDirect(1, "d11_tenderness_reward");
            yield return WaitUntil(() => CurrentNodeId() != "d11", 8f, "d11-choice-result", true);
            yield return AdvanceTo("e03", 30f);
            ChooseDirect(0, "e03_listen");
            yield return WaitForNode("e04", 8f);
            yield return AdvanceTo("e06", 30f);
            ChooseDirect(0, "e06_guard");
            yield return WaitForNode("e07", 8f);
            yield return AdvanceTo("e10", 30f);
            ChooseDirect(0, "e10_childlike_reward");
            yield return WaitForNode("e11", 8f);
            yield return WaitDialogueEnd(30f);
            yield return WaitStep("fragment_cleared", 12f);
            LogStep("fragment_c_dialogue", "DialogueEnded(ch1_c_fragment)", "StartDialogue onComplete/OnDialogueEnded");
            Require(Chapter1Director.CurrentStepId == "fragment_cleared", "ch1-step-fragment-cleared",
                "step=" + Chapter1Director.CurrentStepId);

            // fragment_cleared -> ending : formal fragment exit + time jump
            exit = FindFirstObjectByType<FragmentExitInteractable>();
            Require(exit != null && exit.enabled, "fragment-exit-usable", "enabled=" + (exit != null && exit.enabled));
            if (exit == null) yield break;
            yield return WaitUntil(() => !InputLock.IsLocked, 5f, "input-unlocked-before-fragment-exit", false);
            yield return MoveUntilInRange(exit.transform, "FRAGMENT_EXIT", 1.2f, 4.0f);
            yield return WaitUntil(() => exit.InRange && exit.IsFocused, 2f, "fragment-exit-focused", false);
            WorldStackDirector stack = WorldStackDirector.Instance;
            Write("FRAGMENT_EXIT_STATE inRange=" + exit.InRange + " focused=" + exit.IsFocused
                + " focus=" + (Interactable.Focus == null ? "null" : Interactable.Focus.name)
                + " inputLocked=" + InputLock.IsLocked
                + " transitioning=" + (stack == null ? "null" : stack.IsTransitioning.ToString())
                + " distance=" + DistanceTo(exit.transform));
            Require(exit.InRange && exit.IsFocused, "fragment-exit-input-focus",
                "inRange=" + exit.InRange + " focused=" + exit.IsFocused
                    + " focus=" + (Interactable.Focus == null ? "null" : Interactable.Focus.name));
            yield return KeyTap(Key.E);
            Events.Add("INPUT_UI|KEY_E|FRAGMENT_EXIT");
            Write("INPUT_UI Key.E FRAGMENT_EXIT distance=" + DistanceTo(exit.transform));
            yield return WaitSeconds(0.8f);
            if (IsTerminal(_state)) yield break;
            if (SceneManager.GetActiveScene().name == "FragmentSandbox")
            {
                Write("FRAGMENT_EXIT_RETRY scene still FragmentSandbox; focus="
                    + (Interactable.Focus == null ? "null" : Interactable.Focus.name)
                    + " inputLocked=" + InputLock.IsLocked);
                yield return WaitUntil(() => exit != null && exit.enabled && exit.InRange && exit.IsFocused
                    && !InputLock.IsLocked, 3f, "fragment-exit-retry-ready", false);
                yield return KeyTap(Key.E);
                Events.Add("INPUT_UI|KEY_E_RETRY|FRAGMENT_EXIT");
                Write("INPUT_UI Key.E retry FRAGMENT_EXIT focus="
                    + (Interactable.Focus == null ? "null" : Interactable.Focus.name));
            }
            yield return WaitScene("LayerSandbox", 25f, true);
            yield return WaitStep("ending", 25f);
            LogStep("fragment_cleared", "EnteredScene(LayerSandbox)+TimeJumpComplete", "FragmentExit then PlayTimeJumpThen");
            Require(Chapter1Director.CurrentStepId == "ending", "ch1-step-ending", "step=" + Chapter1Director.CurrentStepId);
            yield return WaitForGraph("game/dialogue/ch1_ending", 12f);
            yield return WaitForNode("f01", 10f);

            // manual slot 0 written from the real runtime step
            _manualSaveStep = Chapter1Director.CurrentStepId;
            _manualSaveCourage = _save.Current.courage;
            _manualSaveChildlike = _save.Current.childlike;
            bool manualOk = _save.Save(0);
            Events.Add("INPUT_DIRECT|SAVE_SLOT_0|step=" + _manualSaveStep);
            Require(manualOk, "manual-slot0-saved", "ok=" + manualOk);
            SaveData peek0 = _save.Peek(0);
            Require(peek0 != null && string.Equals(peek0.chapterStepId, _manualSaveStep, StringComparison.Ordinal),
                "manual-slot0-real-step", "expected=" + _manualSaveStep + " actual=" + (peek0 == null ? "null" : peek0.chapterStepId));

            // ending -> finale : gated choices, illegal choices must be rejected
            yield return AdvanceTo("f04", 20f);
            Require(_runner.CurrentNode.choices.Count >= 3, "f04-choice-count", "count=" + _runner.CurrentNode.choices.Count);
            Require(string.Equals(_runner.CurrentNode.choices[2].condition, "courage:ge:1", StringComparison.Ordinal),
                "f04-gate-condition", "condition=" + _runner.CurrentNode.choices[2].condition);
            _save.Current.courage = 0;
            int heartsBeforeReject = _save.Current.tenderness + _save.Current.childlike;
            ChooseDirect(2, "f04_illegal_gated_choice");
            yield return WaitSeconds(0.5f);
            Require(CurrentNodeId() == "f04", "f04-illegal-choice-rejected", "node=" + CurrentNodeId());
            Require(_save.Current.tenderness + _save.Current.childlike == heartsBeforeReject,
                "f04-illegal-choice-no-reward", "before=" + heartsBeforeReject
                    + " after=" + (_save.Current.tenderness + _save.Current.childlike));
            Require(ConditionRejectLogs.Count > 0, "f04-condition-rejection-logged", "count=" + ConditionRejectLogs.Count);
            _save.Current.courage = 1;
            ChooseDirect(2, "f04_legal_gated_choice");
            yield return WaitForNode("f04b", 8f);
            Require(true, "f04-gated-choice-available-when-satisfied", "node=" + CurrentNodeId());

            yield return AdvanceTo("f08", 20f);
            Require(string.Equals(_runner.CurrentNode.choices[1].condition, "childlike:ge:2", StringComparison.Ordinal),
                "f08-gate-condition", "condition=" + _runner.CurrentNode.choices[1].condition);
            _save.Current.childlike = 1;
            int childBefore = _save.Current.childlike;
            ChooseDirect(1, "f08_illegal_gated_choice");
            yield return WaitSeconds(0.5f);
            Require(CurrentNodeId() == "f08", "f08-illegal-choice-rejected", "node=" + CurrentNodeId());
            Require(_save.Current.childlike == childBefore, "f08-illegal-choice-no-reward", "childlike=" + _save.Current.childlike);
            _save.Current.childlike = 2;
            ChooseDirect(1, "f08_legal_gated_choice");
            yield return WaitForNode("f08b", 8f);
            Require(_save.Current.childlike == 3, "f08-reward-applied-once", "childlike=" + _save.Current.childlike);
            Write("INPUT_DIRECT runner.Choose f08_repeat_choice index=1 node=" + CurrentNodeId());
            Events.Add("INPUT_DIRECT|CHOICE|f08_repeat_choice|index=1|node=" + CurrentNodeId());
            _runner.Choose(1);
            yield return WaitSeconds(0.3f);
            Require(_save.Current.childlike == 3, "f08-repeat-no-double-reward", "childlike=" + _save.Current.childlike);

            // f29 -> ch1_to_ch2 is a Jump node; advancing through it enters ch2_test.
            yield return AdvanceToGraph("game/dialogue/ch2_test", 40f);
            Write("CROSS_GRAPH ch1_ending:ch1_to_ch2 -> ch2_test:" + CurrentNodeId());
            Events.Add("INPUT_DIRECT|DIALOGUE_CROSS_GRAPH|ch1_to_ch2->ch2_test");
            yield return WaitDialogueEnd(40f);
            yield return WaitStep("finale", 15f);
            LogStep("ending", "DialogueEnded(ch1_ending->ch2_test)", "onComplete fallback + OnDialogueEnded");
            Require(Chapter1Director.CurrentStepId == "finale", "ch1-step-finale", "step=" + Chapter1Director.CurrentStepId);
            Require(SceneLoads.Count == 3, "chapter-scene-load-count", "loads=" + string.Join(",", SceneLoads.ToArray()));

            // finale end screen and auto slot
            yield return WaitUntil(() => ReadPrivateBool(DemoEndScreen.Instance, "_shown"), 8f, "end-screen-shown", true);
            Require(DemoEndScreen.Instance != null && ReadPrivateBool(DemoEndScreen.Instance, "_shown"),
                "finale-end-screen-visible", "shown=" + (DemoEndScreen.Instance != null && ReadPrivateBool(DemoEndScreen.Instance, "_shown")));
            SaveData peekAuto = _save.Peek(_save.AutoSlotIndex);
            Require(peekAuto != null && string.Equals(peekAuto.chapterStepId, "finale", StringComparison.Ordinal),
                "auto-slot3-finale-step", "step=" + (peekAuto == null ? "null" : peekAuto.chapterStepId));
            int endScreenInstances = FindObjectsByType<DemoEndScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            Require(endScreenInstances == 1, "finale-single-end-screen", "count=" + endScreenInstances);

            ScanSceneMissingScripts();
            Pass("CHAPTER1_E2E_ALL_ASSERTIONS_PASSED");
        }

        // ---------------- save / restore ----------------

        private IEnumerator ContinueScenario()
        {
            yield return WaitScene("LayerSandbox", 25f, true);
            _save = SaveSystem.Instance;
            Require(_save != null, "save-system-present", "present=" + (_save != null));
            if (_save == null) yield break;
            SaveData manual = _save.Peek(0);
            SaveData auto = _save.Peek(_save.AutoSlotIndex);
            Require(manual != null, "manual-slot0-exists", "exists=" + (manual != null));
            Require(auto != null, "auto-slot3-exists", "exists=" + (auto != null));
            if (manual == null) yield break;

            // formal continue path: MainMenu + GameOpeningController.BeginContinueGame
            SceneManager.LoadScene("MainMenu");
            yield return WaitScene("MainMenu", 20f, true);
            yield return WaitSeconds(0.5f);
            GameOpeningController opening = FindFirstObjectByType<GameOpeningController>();
            Require(opening != null, "game-opening-controller-present", "present=" + (opening != null));
            if (opening == null) yield break;

            // 隔离构建把 LayerSandbox 设为首场景以承载探针，因此 MainMenu 场景内序列化的
            // SaveSystem 是重复实例，会被生产单例保护逻辑销毁。这里用控制器的公开 Bind
            // 重新绑定权威实例；不改变继续游戏语义，也不跳过任何章节步骤恢复。
            PlayerCustomizationUI customization = FindFirstObjectByType<PlayerCustomizationUI>();
            MainMenuUI menu = FindFirstObjectByType<MainMenuUI>();
            Require(menu != null, "main-menu-ui-present", "present=" + (menu != null));
            if (menu == null) yield break;
            opening.Bind(_save, customization);
            menu.Bind(_save, opening, customization);
            Write("INPUT_DIRECT GameOpeningController.Bind + MainMenuUI.Bind authoritative SaveSystem.Instance");
            Events.Add("INPUT_DIRECT|OPENING_BIND|authoritative SaveSystem.Instance");
            Events.Add("INPUT_DIRECT|MAIN_MENU_BIND|authoritative SaveSystem.Instance");

            bool began = opening.BeginContinueGame();
            Write("CONTINUE_BEGIN_RESULT ok=" + began + " lastError=" + Escape(opening.LastError));
            Events.Add("INPUT_DIRECT|CONTINUE_GAME|GameOpeningController.BeginContinueGame");
            Require(began, "continue-game-began", "ok=" + began + " lastError=" + Escape(opening.LastError));
            yield return WaitScene("LayerSandbox", 25f, true);
            yield return WaitSeconds(0.5f);
            Require(string.Equals(Chapter1Director.CurrentStepId, manual.chapterStepId, StringComparison.Ordinal),
                "continue-step-restored", "expected=" + manual.chapterStepId + " actual=" + Chapter1Director.CurrentStepId);
            Require(_save.Current.courage == manual.courage && _save.Current.childlike == manual.childlike,
                "continue-hearts-restored", "expected=" + manual.courage + "/" + manual.childlike
                    + " actual=" + _save.Current.courage + "/" + _save.Current.childlike);
            NpcDialogueBinding binding = FindFirstObjectByType<NpcDialogueBinding>();
            Require(binding != null && binding.ResolvedCount == 5, "continue-npc-binding-restored",
                "resolved=" + (binding == null ? -1 : binding.ResolvedCount));

            // auto slot restore (finale) through production OnAfterLoad -> SaveStateBridge.Apply
            if (auto != null)
            {
                _save.Load(_save.AutoSlotIndex);
                Events.Add("INPUT_DIRECT|LOAD_AUTO_SLOT3|SaveSystem.Load(3)");
                yield return WaitSeconds(0.5f);
                Require(string.Equals(Chapter1Director.CurrentStepId, auto.chapterStepId, StringComparison.Ordinal),
                    "auto-slot3-restored", "expected=" + auto.chapterStepId + " actual=" + Chapter1Director.CurrentStepId);
            }

            // corrupted fictional save must be rejected
            string corruptPath = Path.Combine(Application.persistentDataPath, "save_2.json");
            string snapshotStep = Chapter1Director.CurrentStepId;
            int snapshotCourage = _save.Current.courage;
            // 无效虚构存档载荷。生产层对它输出的读档失败错误是本次测试的预期信号，
            // 仅在本次 Load(2) 窗口内归类为 expectedErrorLogs，不计入未知 runtimeErrorCount。
            File.WriteAllText(corruptPath, "null", new UTF8Encoding(false));
            Events.Add("INPUT_DIRECT|CORRUPT_FICTIONAL_SAVE|slot=2");
            bool corruptLoaded;
            _expectCorruptSaveError = true;
            try { corruptLoaded = _save.Load(2); }
            finally { _expectCorruptSaveError = false; }
            Require(!corruptLoaded, "corrupt-save-rejected", "loaded=" + corruptLoaded);
            Require(ExpectedErrorLogs.Count > 0, "corrupt-save-expected-error-logged",
                "count=" + ExpectedErrorLogs.Count);
            Require(string.Equals(Chapter1Director.CurrentStepId, snapshotStep, StringComparison.Ordinal)
                    && _save.Current.courage == snapshotCourage,
                "corrupt-save-no-state-pollution", "step=" + Chapter1Director.CurrentStepId + " courage=" + _save.Current.courage);

            // timed auto save vs direct auto save. TimeScale 由探针显式复位为 1，
            // 避免 finale 结束屏或任何测试态暂停污染「计时触发」这一条的判定。
            Time.timeScale = 1f;
            Events.Add("INPUT_DIRECT|TIME_SCALE_RESET|1");
            _save.OnAutoSaveStarting += OnAutoSaveStarting;
            _autoSaveStartCount = 0;
            _save.SetAutoSaveInterval(3f);
            int beforeTimed = _autoSaveStartCount;
            Write("AUTO_SAVE_TIMER_BEFORE timeScale=" + Time.timeScale + " delta=" + Time.deltaTime
                + " interval=" + ReadPrivateFloat(_save, "autoSaveInterval")
                + " timer=" + ReadPrivateFloat(_save, "_autoSaveTimer")
                + " enabled=" + _save.enabled + " authoritative=" + (SaveSystem.Instance == _save));
            yield return WaitUntil(() => _autoSaveStartCount > beforeTimed, 6f,
                "auto-save-timer-observed", false);
            Write("AUTO_SAVE_TIMER_AFTER count=" + _autoSaveStartCount + " timer="
                + ReadPrivateFloat(_save, "_autoSaveTimer") + " delta=" + Time.deltaTime);
            Require(_autoSaveStartCount > beforeTimed, "auto-save-timer-triggered",
                "before=" + beforeTimed + " after=" + _autoSaveStartCount);
            int beforeDirect = _autoSaveStartCount;
            _save.AutoSave();
            Events.Add("INPUT_DIRECT|AUTO_SAVE|SaveSystem.AutoSave()");
            Require(_autoSaveStartCount == beforeDirect + 1, "auto-save-direct-triggered",
                "before=" + beforeDirect + " after=" + _autoSaveStartCount);

            ScanSceneMissingScripts();
            Pass("SAVE_RESTORE_ALL_ASSERTIONS_PASSED");
        }

        // ---------------- helpers ----------------

        private static void OnAutoSaveStarting()
        {
            _autoSaveStartCount++;
            Write("AUTO_SAVE_STARTING count=" + _autoSaveStartCount);
        }

        private static NpcInteractable FindNpc(string name)
        {
            NpcInteractable[] all = FindObjectsByType<NpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (NpcInteractable npc in all) if (npc.name == name) return npc;
            return null;
        }

        private static float DistanceTo(Transform target)
        {
            GameObject player = GameObject.Find("Player");
            if (player == null || target == null) return -1f;
            return Vector2.Distance(player.transform.position, target.position);
        }

        private static IEnumerator MoveUntilInRange(Transform target, string label, float desired, float maxSeconds)
        {
            float elapsed = 0f;
            while (!IsTerminal(_state) && elapsed < maxSeconds)
            {
                float d = DistanceTo(target);
                if (d >= 0f && d <= desired) break;
                yield return KeyHold(Key.D, 0.35f);
                elapsed += 0.35f;
                Write("MOVE step label=" + label + " distance=" + DistanceTo(target).ToString("F2"));
            }
            Events.Add("INPUT_UI|MOVE_D|" + label + "|distance=" + DistanceTo(target).ToString("F2"));
            Write("MOVE_DONE label=" + label + " distance=" + DistanceTo(target).ToString("F2"));
        }

        private static Keyboard EnsureKeyboard()
        {
            if (Keyboard.current == null) InputSystem.AddDevice<Keyboard>();
            return Keyboard.current;
        }

        private static IEnumerator KeyTap(Key key)
        {
            Keyboard kb = EnsureKeyboard();
            if (kb == null) { Fail("KEYBOARD_DEVICE_MISSING"); yield break; }
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        private static IEnumerator KeyHold(Key key, float seconds)
        {
            Keyboard kb = EnsureKeyboard();
            if (kb == null) { Fail("KEYBOARD_DEVICE_MISSING"); yield break; }
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return WaitSeconds(seconds);
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        private static IEnumerator WaitScene(string sceneName, float timeout, bool required)
        {
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == sceneName, timeout, "scene:" + sceneName, required);
        }

        private static IEnumerator WaitStep(string stepId, float timeout)
        {
            yield return WaitUntil(() => string.Equals(Chapter1Director.CurrentStepId, stepId, StringComparison.Ordinal),
                timeout, "step:" + stepId, true);
        }

        private static IEnumerator WaitForNode(string nodeId, float timeout)
        {
            yield return WaitUntil(() => CurrentNodeId() == nodeId, timeout, "node:" + nodeId, true);
            Require(CurrentNodeId() == nodeId, "node-reached-" + nodeId,
                "expected=" + nodeId + " actual=" + CurrentNodeId());
        }

        private static IEnumerator WaitForGraph(string graph, float timeout)
        {
            yield return WaitUntil(() => GraphAddress() == graph, timeout, "graph:" + graph, true);
            Require(GraphAddress() == graph, "graph-reached-" + graph,
                "expected=" + graph + " actual=" + GraphAddress());
        }

        private static IEnumerator AdvanceTo(string nodeId, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (!IsTerminal(_state) && CurrentNodeId() != nodeId
                    && Time.realtimeSinceStartup - start < timeout)
            {
                yield return KeyTap(Key.Space);
                Events.Add("INPUT_UI|SPACE_ADVANCE|target=" + nodeId);
            }
            if (IsTerminal(_state)) yield break;
            Require(CurrentNodeId() == nodeId, "advance-to-" + nodeId,
                "expected=" + nodeId + " actual=" + CurrentNodeId());
        }

        private static IEnumerator AdvanceToGraph(string graph, float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (!IsTerminal(_state) && GraphAddress() != graph
                    && Time.realtimeSinceStartup - start < timeout)
            {
                yield return KeyTap(Key.Space);
                Events.Add("INPUT_UI|SPACE_ADVANCE|targetGraph=" + graph);
            }
            if (IsTerminal(_state)) yield break;
            Require(GraphAddress() == graph, "graph-reached-" + graph,
                "expected=" + graph + " actual=" + GraphAddress());
        }

        private static IEnumerator WaitDialogueEnd(float timeout)
        {
            float start = Time.realtimeSinceStartup;
            while (!IsTerminal(_state) && _runner != null && _runner.CurrentNode != null
                    && Time.realtimeSinceStartup - start < timeout)
            {
                yield return KeyTap(Key.Space);
                Events.Add("INPUT_UI|SPACE_ADVANCE|target=DIALOGUE_END");
            }
            yield return WaitUntil(() => _runner != null && _runner.CurrentNode == null, 5f, "dialogue-end", true);
            Require(_runner != null && _runner.CurrentNode == null, "dialogue-end-reached", "node=" + CurrentNodeId());
        }

        private static void ChooseDirect(int index, string label)
        {
            if (_runner == null || _runner.CurrentNode == null || _runner.CurrentNode.choices == null)
            {
                Fail("CHOICE_UNAVAILABLE " + label);
                return;
            }
            if (index < 0 || index >= _runner.CurrentNode.choices.Count)
            {
                Fail("CHOICE_INDEX_OUT_OF_RANGE " + label + " index=" + index);
                return;
            }
            Write("INPUT_DIRECT runner.Choose " + label + " index=" + index + " node=" + CurrentNodeId());
            Events.Add("INPUT_DIRECT|CHOICE|" + label + "|index=" + index + "|node=" + CurrentNodeId());
            _runner.Choose(index);
        }

        private static IEnumerator WaitUntil(Func<bool> condition, float timeout, string label, bool required)
        {
            float start = Time.realtimeSinceStartup;
            while (!IsTerminal(_state) && !condition() && Time.realtimeSinceStartup - start < timeout)
                yield return null;
            if (IsTerminal(_state)) yield break;
            bool ok = condition();
            if (ok) Write("WAIT_OK " + label);
            else if (required) Fail("WAIT_FAIL " + label + " timeout=" + timeout.ToString("F2") + " successConditionNotMet=true");
            else Write("WAIT_SKIP " + label);
        }

        private static void LogStep(string before, string trigger, string ev)
        {
            SaveData peek = _save != null ? _save.Peek(_save.AutoSlotIndex) : null;
            Steps.Add(new StepEvidence
            {
                StepBefore = before,
                TriggerSource = trigger,
                TriggerEvent = ev,
                StepAfter = Chapter1Director.CurrentStepId,
                Node = CurrentNodeId(),
                SceneLoads = SceneLoads.Count,
                SaveChapterStep = peek == null ? "" : peek.chapterStepId
            });
            Write("STEP before=" + before + " after=" + Chapter1Director.CurrentStepId
                + " trigger=" + trigger + " event=" + ev + " node=" + CurrentNodeId()
                + " sceneLoads=" + SceneLoads.Count + " saveStep=" + (peek == null ? "" : peek.chapterStepId));
        }

        private static bool ReadPrivateBool(object target, string fieldName)
        {
            if (target == null) return false;
            FieldInfo f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            return f != null && (bool)f.GetValue(target);
        }

        private static float ReadPrivateFloat(object target, string fieldName)
        {
            if (target == null) return -1f;
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo f = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null) return Convert.ToSingle(f.GetValue(target));
                type = type.BaseType;
            }
            return -1f;
        }

        private static string CurrentNodeId()
        {
            return _runner != null && _runner.CurrentNode != null ? _runner.CurrentNode.nodeId : "";
        }

        private static string GraphAddress()
        {
            return _runner != null && _runner.CurrentGraph != null ? _runner.CurrentGraph.GetAddress() : "";
        }

        private static void ScanSceneMissingScripts()
        {
            int missing = 0;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                foreach (Transform t in transforms)
                {
                    Component[] components = t.gameObject.GetComponents<Component>();
                    for (int i = 0; i < components.Length; i++)
                        if (components[i] == null) { missing++; Write("MISSING_SCRIPT slot=" + i); }
                }
            }
            Write("SCENE_MISSING_SCRIPT_COUNT=" + missing);
            Require(missing == 0, "scene-no-missing-scripts", "missing=" + missing);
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
            foreach (Assertion a in Assertions)
                if (!a.Ok) { Fail("PASS_BLOCKED_FAILED_ASSERTION " + a.Name); return; }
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
            // 终态一旦成立就落盘并退出：即使后续 Unity 回调或探针脚本自身抛异常，
            // 也绝不允许出现「无结果文件」这种不可判定状态。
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
            foreach (Assertion a in Assertions) if (!a.Ok) failed++;
            Write("FINAL state=" + _state + " reason=" + Escape(_terminalReason)
                + " assertions=" + Assertions.Count + " failedAssertions=" + failed
                + " runtimeErrors=" + RuntimeErrors.Count + " events=" + Events.Count
                + " steps=" + Steps.Count);
            if (!_suppressResult)
            {
                string path = Path.Combine(ResultRoot, Session + ".result.json");
                File.WriteAllText(path, BuildResultJson(failed), new UTF8Encoding(false));
                Write("RESULT_FILE path=" + path);
            }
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
            AppendStringArray(sb, "sceneLoads", SceneLoads);
            sb.Append(",\n");
            AppendStringArray(sb, "events", Events);
            sb.Append(",\n");
            AppendStringArray(sb, "runtimeErrors", RuntimeErrors);
            sb.Append(",\n");
            AppendStringArray(sb, "conditionRejectLogs", ConditionRejectLogs);
            sb.Append(",\n");
            AppendStringArray(sb, "expectedErrorLogs", ExpectedErrorLogs);
            sb.Append(",\n  \"steps\": [");
            for (int i = 0; i < Steps.Count; i++)
            {
                StepEvidence s = Steps[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"stepBefore\":\"").Append(EscapeJson(s.StepBefore))
                    .Append("\",\"triggerSource\":\"").Append(EscapeJson(s.TriggerSource))
                    .Append("\",\"triggerEvent\":\"").Append(EscapeJson(s.TriggerEvent))
                    .Append("\",\"stepAfter\":\"").Append(EscapeJson(s.StepAfter))
                    .Append("\",\"node\":\"").Append(EscapeJson(s.Node))
                    .Append("\",\"sceneLoads\":").Append(s.SceneLoads)
                    .Append(",\"saveChapterStep\":\"").Append(EscapeJson(s.SaveChapterStep)).Append("\"}");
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
            if (condition != null && condition.IndexOf("选项不满足条件", StringComparison.Ordinal) >= 0)
            {
                ConditionRejectLogs.Add(condition);
                Write("CONDITION_REJECT " + Escape(condition));
            }
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (_expectCorruptSaveError && condition != null
                && condition.IndexOf("[Save] 读档失败", StringComparison.Ordinal) >= 0)
            {
                string expected = "EXPECTED_ERROR " + type + " " + Escape(condition);
                ExpectedErrorLogs.Add(expected);
                Write(expected);
                return;
            }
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
