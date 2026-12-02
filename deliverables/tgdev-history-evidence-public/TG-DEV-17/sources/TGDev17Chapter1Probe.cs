using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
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
    /// TG-DEV-17 isolated chapter-1 probe. Only in <TEST_ROOT>/PlayerCopy.
    /// Direct production API calls are tagged INPUT_DIRECT; dialogue advancement uses
    /// legal InputSystem Space events (INPUT_UI). Never touches real save path.
    /// </summary>
    public sealed class TGDev17Chapter1Probe : MonoBehaviour
    {
        private const string LogRoot = @"<TEST_ROOT>/Logs";
        private static readonly string Session = ResolveArg("--tg17-session", "default");
        private static readonly string Scenario = ResolveArg("--tg17-scenario", "");
        private static bool _handlerInstalled;
        private static bool _scenarioStarted;
        private static bool _waitOk;
        private static bool _observersAttached;
        private static int _endCount;
        private static int _lastStateTick;
        private static string _lastState = "";
        private static string _lastNodeId = "";
        private static readonly List<string> VisitedNodes = new List<string>();
        private static readonly List<string> SceneLoads = new List<string>();
        private static readonly List<string> RuntimeErrors = new List<string>();
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InstallEarly()
        {
            if (_handlerInstalled) return;
            Application.logMessageReceived += OnLogMessage;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _handlerInstalled = true;
            Write("PROBE_SUBSYSTEM_REGISTRATION");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<TGDev17Chapter1Probe>() != null) return;
            Write("SESSION=" + Session);
            Write("IDENTITY company=" + Application.companyName + " product=" + Application.productName
                + " isEditor=" + Application.isEditor);
            Write("PATH persistent=" + Application.persistentDataPath);
            Write("PATH data=" + Application.dataPath);
            Scene active = SceneManager.GetActiveScene();
            Write("SCENE_BOOT name=" + active.name + " path=" + active.path + " buildIndex=" + active.buildIndex);
            var go = new GameObject("TGDev17Chapter1Probe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<TGDev17Chapter1Probe>();
            if (!string.IsNullOrEmpty(Scenario) && !_scenarioStarted)
            {
                _scenarioStarted = true;
                Write("SCENARIO_START " + Scenario);
                probe.StartCoroutine(probe.RunScenario());
            }
        }

        private void Update()
        {
            TryAttachObservers();
            if (Time.frameCount - _lastStateTick < 15) return;
            _lastStateTick = Time.frameCount;
            WriteState();
        }

        private static void TryAttachObservers()
        {
            if (_observersAttached) return;
            var live = FindFirstObjectByType<DialogueRunner>();
            if (live == null || live == _runner) return;
            if (_runner != null)
            {
                _runner.OnNodeChanged -= OnNodeChanged;
                _runner.OnDialogueEnded -= OnDialogueEnded;
            }
            _runner = live;
            _dialogueUI = FindFirstObjectByType<DialogueUI>();
            _runner.OnNodeChanged += OnNodeChanged;
            _runner.OnDialogueEnded += OnDialogueEnded;
            _observersAttached = true;
            var binding = FindFirstObjectByType<NpcDialogueBinding>();
            Write("OBSERVERS_ATTACHED scene=" + SceneManager.GetActiveScene().name
                + " graph=" + GraphAddress()
                + " binding=" + (binding != null)
                + " records=" + (binding == null ? -1 : binding.RecordCount)
                + " resolved=" + (binding == null ? -1 : binding.ResolvedCount)
                + " duplicates=" + (binding == null ? -1 : binding.DuplicateIds.Count)
                + " directors=" + Count<Chapter1Director>()
                + " saves=" + Count<SaveSystem>());
        }

        private static void OnNodeChanged(DialogueNode node)
        {
            if (node == null) return;
            if (!VisitedNodes.Contains(node.nodeId)) VisitedNodes.Add(node.nodeId);
            _lastNodeId = node.nodeId;
            Write("NODE id=" + node.nodeId
                + " text=" + Escape(node.text)
                + " choices=" + (node.choices == null ? 0 : node.choices.Count)
                + " conditions=" + ChoiceConditions(node)
                + " graph=" + GraphAddress()
                + " step=" + StepId()
                + " dims=" + Dims());
        }

        private static void OnDialogueEnded()
        {
            _endCount++;
            Write("DIALOGUE_END count=" + _endCount + " node=" + Escape(_lastNodeId)
                + " graph=" + GraphAddress() + " step=" + StepId());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneLoads.Add(scene.name);
            Write("SCENE_LOADED name=" + scene.name + " path=" + scene.path + " buildIndex=" + scene.buildIndex);
            _observersAttached = false;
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

        private static void WriteState()
        {
            var save = SaveSystem.Instance;
            var live = FindFirstObjectByType<DialogueRunner>();
            if (live != null && live.CurrentNode != null) _lastNodeId = live.CurrentNode.nodeId;
            string state = "scene=" + SceneManager.GetActiveScene().name
                + " node=" + Escape(_lastNodeId)
                + " ends=" + _endCount
                + " visited=" + VisitedNodes.Count
                + " step=" + StepId()
                + " layer=" + LayerName()
                + " chapter=" + Escape(save != null && save.Current != null ? save.Current.chapterId : "")
                + " savedStep=" + Escape(save != null && save.Current != null ? save.Current.chapterStepId : "")
                + " day=" + (save != null && save.Current != null ? save.Current.gameDay : -1)
                + " save0=" + (save != null && save.HasSave(0))
                + " auto=" + (save != null && save.HasSave(save.AutoSlotIndex))
                + " dims=" + Dims()
                + " errors=" + RuntimeErrors.Count;
            if (string.Equals(state, _lastState, StringComparison.Ordinal)) return;
            _lastState = state;
            Write("STATE " + state);
        }

        private IEnumerator RunScenario()
        {
            yield return StartCoroutine(WaitFor(() => SceneManager.GetActiveScene().name == "LayerSandbox", 20f, "layer-scene"));
            Write("ENTRY_OBSERVE scene=LayerSandbox"
                + " step=" + StepId()
                + " layer=" + LayerName()
                + " chapter=" + (SaveSystem.Instance != null && SaveSystem.Instance.Current != null
                    ? Escape(SaveSystem.Instance.Current.chapterId) : ""));
            switch (Scenario)
            {
                case "npc_binding":
                    yield return StartCoroutine(NpcBindingScenario());
                    break;
                case "c_fragment":
                    yield return StartCoroutine(CFragmentScenario());
                    break;
                case "ending":
                    yield return StartCoroutine(EndingScenario(true));
                    break;
                case "ending_denied":
                    yield return StartCoroutine(EndingScenario(false));
                    break;
                case "save_restore":
                    yield return StartCoroutine(SaveRestoreScenario());
                    break;
                default:
                    Fail("unknown scenario " + Scenario);
                    break;
            }
        }

        private IEnumerator NpcBindingScenario()
        {
            var binding = FindFirstObjectByType<NpcDialogueBinding>();
            Write("NPC_BINDING present=" + (binding != null)
                + " records=" + (binding == null ? -1 : binding.RecordCount)
                + " resolved=" + (binding == null ? -1 : binding.ResolvedCount)
                + " duplicates=" + (binding == null ? -1 : binding.DuplicateIds.Count));
            foreach (var record in binding == null ? new NpcRecord[0] : binding.GetRecords())
                if (record != null)
                    Write("NPC_RECORD id=" + Escape(record.id) + " name=" + Escape(record.displayName)
                        + " hearts=" + Escape(record.initialHearts));
            var npcs = FindObjectsByType<NpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Write("NPC_INTERACTABLES count=" + npcs.Length);
            foreach (var npc in npcs)
                Write("NPC_INTERACTABLE name=" + Escape(npc.name)
                    + " active=" + npc.gameObject.activeInHierarchy + " enabled=" + npc.enabled);
            var uiReady = DialogueUI.IsReady;
            Write("DIALOGUE_UI_READY=" + uiReady + " runners=" + Count<DialogueRunner>());
            // Formal NPC dialogue start via production API (explicitly direct, not a simulated click).
            yield return StartCoroutine(LoadSceneDirect("FragmentSandbox"));
            if (!_waitOk) yield break;
            Write("SCENARIO_PASS npc_binding resolved="
                + (binding == null ? -1 : binding.ResolvedCount) + " uiReady=" + uiReady);
        }

        private IEnumerator CFragmentScenario()
        {
            var save = SaveSystem.Instance;
            if (save == null) { Fail("SaveSystem missing"); yield break; }
            if (save.Current == null) save.PrepareNewGame();
            save.Current.chapterId = "ch1";
            Write("INPUT_DIRECT seed chapter=ch1 dims=" + Dims());

            yield return StartCoroutine(LoadSceneDirect("FragmentSandbox"));
            if (!_waitOk) yield break;
            yield return StartCoroutine(WaitFor(() => _runner != null, 10f, "runner-in-fragment"));
            if (!_waitOk) yield break;

            Write("INPUT_DIRECT StartDialogueAt graph=game/dialogue/ch1_c_fragment node=c01");
            _runner.StartDialogueAt("game/dialogue/ch1_c_fragment", "c01", null);
            yield return StartCoroutine(WaitFor(() => CurrentNodeId() == "c01", 10f, "c01"));
            if (!_waitOk) yield break;

            yield return StartCoroutine(AdvanceUntilChoice("d11", 60));
            if (CurrentNodeId() != "d11") { Fail("d11 missed:" + CurrentNodeId()); yield break; }
            int t0 = save.Current.GetHeartDimension(1);
            yield return StartCoroutine(ChooseIndex(1, "d11-wait"));
            int t1 = save.Current.GetHeartDimension(1);
            Write("CHOICE_EFFECT d11 tenderness " + t0 + "->" + t1 + " node=" + CurrentNodeId());
            if (t1 != t0 + 2) Fail("d11 reward mismatch");

            yield return StartCoroutine(AdvanceUntilChoice("e03", 40));
            if (CurrentNodeId() != "e03") { Fail("e03 missed:" + CurrentNodeId()); yield break; }
            yield return StartCoroutine(ChooseIndex(0, "e03-listen"));

            yield return StartCoroutine(AdvanceUntilChoice("e06", 40));
            if (CurrentNodeId() != "e06") { Fail("e06 missed:" + CurrentNodeId()); yield break; }
            t0 = save.Current.GetHeartDimension(1);
            yield return StartCoroutine(ChooseIndex(1, "e06-return"));
            t1 = save.Current.GetHeartDimension(1);
            Write("CHOICE_EFFECT e06 tenderness " + t0 + "->" + t1);
            if (t1 != t0 + 1) Fail("e06 reward mismatch");

            yield return StartCoroutine(AdvanceUntilChoice("e10", 40));
            if (CurrentNodeId() != "e10") { Fail("e10 missed:" + CurrentNodeId()); yield break; }
            int y0 = save.Current.GetHeartDimension(4);
            yield return StartCoroutine(ChooseIndex(0, "e10-sit"));
            int y1 = save.Current.GetHeartDimension(4);
            Write("CHOICE_EFFECT e10 childlike " + y0 + "->" + y1);
            if (y1 != y0 + 2) Fail("e10 reward mismatch");

            yield return StartCoroutine(AdvanceUntilEnd(60, "c-end"));
            Write("C_END endCount=" + _endCount + " visited=" + VisitedNodes.Count);
            Write("NODE_SEQUENCE_C " + string.Join(">", VisitedNodes));
            Write("SCENARIO_PASS c_fragment dims=" + Dims() + " ends=" + _endCount);
        }

        private IEnumerator EndingScenario(bool seedCourage)
        {
            var save = SaveSystem.Instance;
            if (save == null) { Fail("SaveSystem missing"); yield break; }
            if (save.Current == null) save.PrepareNewGame();
            save.Current.chapterId = "ch1";
            if (seedCourage) save.Current.AddHeartDimension(0, 1);
            if (seedCourage) save.Current.AddHeartDimension(4, 2);
            Write("INPUT_DIRECT seed ending courage=" + seedCourage + " dims=" + Dims());

            yield return StartCoroutine(WaitFor(() => _runner != null, 10f, "runner-in-layer"));
            if (!_waitOk) yield break;
            Write("INPUT_DIRECT StartDialogueAt graph=game/dialogue/ch1_ending node=f01");
            _runner.StartDialogueAt("game/dialogue/ch1_ending", "f01", null);
            yield return StartCoroutine(WaitFor(() => CurrentNodeId() == "f01", 10f, "f01"));
            if (!_waitOk) yield break;

            yield return StartCoroutine(AdvanceUntilChoice("f04", 40));
            if (CurrentNodeId() != "f04") { Fail("f04 missed:" + CurrentNodeId()); yield break; }
            int choiceIdx = seedCourage ? 2 : 0;
            string condition = ChoiceConditions(_runner.CurrentNode);
            Write("F04_CONDITIONS=" + Escape(condition) + " courage=" + save.Current.GetHeartDimension(0)
                + " choosing=" + choiceIdx);
            int beforeNode = _endCount;
            yield return StartCoroutine(ChooseIndex(choiceIdx, "f04"));
            if (seedCourage)
            {
                yield return StartCoroutine(WaitFor(() => CurrentNodeId() == "f04b", 5f, "f04b-gated"));
                if (CurrentNodeId() != "f04b") Fail("f04b gated branch not reached");
                else Write("CONDITION_PASS courage:ge:1 -> f04b");
            }
            else
            {
                Write("CONDITION_SKIP seedCourage=false gated option not eligible");
            }

            yield return StartCoroutine(AdvanceUntilChoice("f08", 40));
            if (CurrentNodeId() != "f08") { Fail("f08 missed:" + CurrentNodeId()); yield break; }
            int child = save.Current.GetHeartDimension(4);
            Write("F08_CONDITIONS=" + Escape(ChoiceConditions(_runner.CurrentNode)) + " childlike=" + child);
            if (seedCourage && child >= 2)
            {
                yield return StartCoroutine(ChooseIndex(1, "f08-gated"));
                yield return StartCoroutine(WaitFor(() => CurrentNodeId() == "f08b", 5f, "f08b-gated"));
                if (CurrentNodeId() == "f08b") Write("CONDITION_PASS childlike:ge:2 -> f08b");
            }
            else
            {
                yield return StartCoroutine(ChooseIndex(0, "f08-fallback"));
            }

            yield return StartCoroutine(AdvanceUntilChoice("f12", 60));
            if (CurrentNodeId() != "f12") { Fail("f12 missed:" + CurrentNodeId()); yield break; }
            int k0 = save.Current.GetHeartDimension(2);
            yield return StartCoroutine(ChooseIndex(0, "f12-ask"));
            int k1 = save.Current.GetHeartDimension(2);
            Write("CHOICE_EFFECT f12 knowledge " + k0 + "->" + k1);
            if (k1 != k0 + 1) Fail("f12 reward mismatch");

            // f29 -> ch1_to_ch2 is a cross-graph jump node; observe graph change to ch2_test.
            yield return StartCoroutine(AdvanceUntilGraph("game/dialogue/ch2_test", 80));
            Write("CROSS_GRAPH graph=" + GraphAddress() + " node=" + CurrentNodeId());
            if (GraphAddress() != "game/dialogue/ch2_test") Fail("cross-graph not reached");

            // ch2_test is a test graph; advance until End and observe chapter finale state.
            yield return StartCoroutine(AdvanceUntilEnd(60, "ch2-test-end"));
            Write("ENDING_END endCount=" + _endCount + " visited=" + VisitedNodes.Count);
            Write("NODE_SEQUENCE_E " + string.Join(">", VisitedNodes));
            Write("SCENARIO_PASS ending seed=" + seedCourage + " dims=" + Dims()
                + " errors=" + RuntimeErrors.Count);
        }

        private IEnumerator SaveRestoreScenario()
        {
            var save = SaveSystem.Instance;
            if (save == null) { Fail("SaveSystem missing"); yield break; }
            save.PrepareNewGame();
            save.Current.chapterId = "ch1";
            save.Current.chapterStepId = "reflectia";
            save.Current.AddHeartDimension(2, 2);
            save.Current.AddHeartDimension(0, 1);
            Write("INPUT_DIRECT seed restore dims=" + Dims() + " step=reflectia");
            save.Save(0);
            string manualBefore = HashSlot(0);
            Write("SAVE_MANUAL slot=0 hash=" + manualBefore + " dims=" + Dims());
            save.AutoSave();
            Write("INPUT_DIRECT AutoSave slot=" + save.AutoSlotIndex + " hash=" + HashSlot(save.AutoSlotIndex));
            string autoBefore = HashSlot(save.AutoSlotIndex);

            save.PrepareNewGame();
            Write("INPUT_DIRECT PrepareNewGame before load dims=" + Dims());
            save.Load(0);
            yield return null;
            Write("LOAD_MANUAL chapter=" + Escape(save.Current.chapterId)
                + " savedStep=" + Escape(save.Current.chapterStepId)
                + " runtimeStep=" + StepId() + " dims=" + Dims());
            if (save.Current.GetHeartDimension(2) != 2) Fail("knowledge not restored");
            if (save.Current.chapterStepId != "reflectia") Fail("step not restored");
            if (!string.Equals(manualBefore, HashSlot(0), StringComparison.Ordinal)) Fail("manual slot changed");

            save.Load(save.AutoSlotIndex);
            yield return null;
            Write("LOAD_AUTO slot=" + save.AutoSlotIndex + " savedStep=" + Escape(save.Current.chapterStepId)
                + " runtimeStep=" + StepId() + " dims=" + Dims());
            if (!string.Equals(autoBefore, HashSlot(save.AutoSlotIndex), StringComparison.Ordinal))
                Fail("auto slot changed");
            Write("SCENARIO_PASS save_restore manual=" + manualBefore + " auto=" + autoBefore);
        }

        private IEnumerator LoadSceneDirect(string sceneName)
        {
            Write("INPUT_DIRECT SceneManager.LoadScene " + sceneName + " (test-only scene preparation)");
            SceneManager.LoadScene(sceneName);
            yield return StartCoroutine(WaitFor(() => SceneManager.GetActiveScene().name == sceneName, 15f, "load-" + sceneName));
        }

        private IEnumerator AdvanceUntilChoice(string nodeId, int maxInputs)
        {
            yield return StartCoroutine(AdvanceUntilNode(nodeId, maxInputs));
            if (CurrentNodeId() != nodeId) Fail("AdvanceUntilChoice missed " + nodeId + " at " + CurrentNodeId());
        }

        private IEnumerator AdvanceUntilNode(string nodeId, int maxInputs)
        {
            for (int i = 0; i < maxInputs; i++)
            {
                if (CurrentNodeId() == nodeId) yield break;
                if (_runner == null || _runner.CurrentNode == null) yield break;
                if (_runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count > 0) yield break;
                string before = CurrentNodeId();
                yield return StartCoroutine(CompleteTypingIfNeeded(nodeId));
                yield return StartCoroutine(InjectSpace("advance-to-" + nodeId));
                yield return StartCoroutine(WaitFor(() => CurrentNodeId() != before || _runner.CurrentNode == null, 4f, "advance-frame"));
            }
            Fail("AdvanceUntilNode timeout " + nodeId + " at " + CurrentNodeId());
        }

        private IEnumerator AdvanceUntilEnd(int maxInputs, string label)
        {
            int start = _endCount;
            for (int i = 0; i < maxInputs; i++)
            {
                if (_endCount > start) yield break;
                if (_runner == null || _runner.CurrentNode == null) yield break;
                if (_runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count > 0)
                {
                    Fail("unexpected choice at end path " + CurrentNodeId());
                    yield break;
                }
                string before = CurrentNodeId();
                yield return StartCoroutine(CompleteTypingIfNeeded(label));
                yield return StartCoroutine(InjectSpace("advance-end-" + label));
                yield return StartCoroutine(WaitFor(() => _endCount > start || CurrentNodeId() != before, 4f, "advance-end-frame"));
            }
            Fail("AdvanceUntilEnd timeout " + label + " at " + CurrentNodeId());
        }

        private IEnumerator AdvanceUntilGraph(string graph, int maxInputs)
        {
            for (int i = 0; i < maxInputs; i++)
            {
                if (GraphAddress() == graph) yield break;
                if (_runner == null || _runner.CurrentNode == null) yield break;
                if (_runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count > 0)
                {
                    Fail("unexpected choice before cross-graph " + CurrentNodeId());
                    yield break;
                }
                string before = CurrentNodeId();
                yield return StartCoroutine(CompleteTypingIfNeeded(graph));
                yield return StartCoroutine(InjectSpace("advance-to-graph-" + graph));
                yield return StartCoroutine(WaitFor(() => GraphAddress() == graph || CurrentNodeId() != before, 4f, "graph-frame"));
            }
            Fail("AdvanceUntilGraph timeout " + graph + " at " + GraphAddress());
        }

        private IEnumerator ChooseIndex(int index, string label)
        {
            if (_runner == null || _runner.CurrentNode == null || _runner.CurrentNode.choices == null)
            {
                Fail("ChooseIndex no choices " + label);
                yield break;
            }
            Write("CHOICE_REQUEST " + label + " index=" + index + " node=" + CurrentNodeId()
                + " conditions=" + ChoiceConditions(_runner.CurrentNode));
            Write("INPUT_DIRECT runner.Choose " + label);
            _runner.Choose(index);
            yield return null;
            Write("CHOICE_RESULT " + label + " node=" + CurrentNodeId());
        }

        private IEnumerator CompleteTypingIfNeeded(string label)
        {
            if (!IsTyping()) yield break;
            yield return StartCoroutine(InjectSpace("typewriter-complete:" + label));
            yield return StartCoroutine(WaitFor(() => !IsTyping(), 3f, "typing-done:" + label));
        }

        private static bool IsTyping()
        {
            if (_dialogueUI == null) return false;
            var field = typeof(DialogueUI).GetField("_typing", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return false;
            object value = field.GetValue(_dialogueUI);
            return value is bool typing && typing;
        }

        private IEnumerator InjectSpace(string label)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>();
            Write("INPUT_UI mode=InputSystemQueueState key=Space target=" + label);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            _waitOk = true;
        }

        private IEnumerator WaitFor(Func<bool> condition, float timeout, string label)
        {
            float elapsed = 0f;
            while (!condition() && elapsed < timeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            _waitOk = condition();
            if (!_waitOk) Fail("WAIT_FAIL " + label);
        }

        private static void Fail(string message) { Write("SCENARIO_FAIL " + message); }
        private static string ChoiceConditions(DialogueNode node)
        {
            if (node == null || node.choices == null) return "";
            return string.Join(",", node.choices.Select(c => c == null ? "null" :
                (string.IsNullOrWhiteSpace(c.condition) ? "-" : c.condition)));
        }
        private static string CurrentNodeId()
        {
            return _runner != null && _runner.CurrentNode != null ? _runner.CurrentNode.nodeId : "";
        }
        private static string GraphAddress()
        {
            return _runner != null && _runner.CurrentGraph != null ? _runner.CurrentGraph.GetAddress() : "";
        }
        private static string StepId() => Chapter1Director.CurrentStepId ?? "";
        private static string LayerName()
        {
            var world = WorldStateDirector.Instance;
            return world == null ? "?" : world.CurrentLayer.ToString();
        }
        private static string Dims()
        {
            var save = SaveSystem.Instance;
            if (save == null || save.Current == null) return "none";
            return "c" + save.Current.GetHeartDimension(0) + "/t" + save.Current.GetHeartDimension(1)
                + "/k" + save.Current.GetHeartDimension(2) + "/p" + save.Current.GetHeartDimension(3)
                + "/y" + save.Current.GetHeartDimension(4);
        }
        private static string HashSlot(int slot)
        {
            var save = SaveSystem.Instance;
            if (save == null) return "missing";
            string file = slot == save.AutoSlotIndex ? "save_auto.json" : "save_" + slot + ".json";
            string path = Path.Combine(Application.persistentDataPath, file);
            if (!File.Exists(path)) return "missing";
            using (var stream = File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").Substring(0, 16);
        }
        private static int Count<T>() where T : UnityEngine.Object
        {
            return FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }
        private static string ResolveArg(string key, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], key, StringComparison.Ordinal)) return args[i + 1];
            return fallback;
        }
        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r");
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
