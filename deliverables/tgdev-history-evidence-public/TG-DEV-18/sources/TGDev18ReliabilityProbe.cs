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
    /// TG-DEV-18 isolated-only reliability probe. Never copy into the production repository.
    /// Implements a single irreversible terminal state and machine-readable result file.
    /// </summary>
    public sealed class TGDev18ReliabilityProbe : MonoBehaviour
    {
        private enum ProbeState { NOT_STARTED, RUNNING, PASS, FAIL, BLOCKED, TIMEOUT }

        private sealed class Assertion
        {
            public string Name;
            public bool Ok;
            public string Detail;
        }

        private sealed class ExpectedNpc
        {
            public string Id;
            public string PortraitId;
            public string InitialHearts;

            public ExpectedNpc(string id, string portraitId, string initialHearts)
            {
                Id = id;
                PortraitId = portraitId;
                InitialHearts = initialHearts;
            }
        }

        private const string LogRoot = @"<TEST_ROOT>/Logs";
        private const string ResultRoot = @"<TEST_ROOT>/Results";
        private const string ResultSchema = "tg18.result.v1";

        private static readonly string Session = ResolveArg("--tg18-session", "default");
        private static readonly string Scenario = ResolveArg("--tg18-scenario", "smoke");
        private static readonly string RunId = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")
            + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        private static readonly float GlobalTimeoutSeconds = ResolveFloatArg("--tg18-global-timeout", 120f);

        private static readonly ExpectedNpc[] ExpectedNpcs =
        {
            new ExpectedNpc("npc_xiaoman", "xiaoman", "5,5,10,10,20"),
            new ExpectedNpc("npc_liuyi", "liuyi", "10,40,20,30,5"),
            new ExpectedNpc("npc_laoyi", "laoyi", "20,30,40,20,5"),
            new ExpectedNpc("npc_chenjiayi", "chenjiayi", "10,50,15,35,10"),
            new ExpectedNpc("npc_xiaomu", "xiaomu", "30,10,15,10,15")
        };

        private static bool _handlerInstalled;
        private static bool _bootstrapStarted;
        private static bool _suppressResult;
        private static bool _resultFinalized;
        private static ProbeState _state = ProbeState.NOT_STARTED;
        private static string _terminalReason = "";
        private static readonly List<Assertion> Assertions = new List<Assertion>();
        private static readonly List<string> RuntimeErrors = new List<string>();
        private static readonly List<string> SceneLoads = new List<string>();
        private static readonly List<string> ExpectedEvents = new List<string>();
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;
        private static int _endCount;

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

            GameObject go = new GameObject("TGDev18ReliabilityProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<TGDev18ReliabilityProbe>().StartCoroutine(go.GetComponent<TGDev18ReliabilityProbe>().RunWithGuard());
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
            Write("OBSERVERS_ATTACHED scene=" + SceneManager.GetActiveScene().name
                + " runner=" + (live != null));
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
                case "fault_node_mismatch": yield return StartCoroutine(FaultNodeMismatch()); break;
                case "fault_choice_fail": yield return StartCoroutine(FaultChoiceFail()); break;
                case "fault_timeout": yield return StartCoroutine(FaultTimeout()); break;
                case "fault_runtime_exception": throw new InvalidOperationException("intentional runtime exception");
                case "fault_write_pass_after_fail": FaultWritePassAfterFail(); break;
                case "fault_missing_result": FaultMissingResult(); break;
                case "fault_early_exit": FaultEarlyExit(); break;
                default: Fail("UNKNOWN_SCENARIO " + Scenario); break;
            }
        }

        private IEnumerator SmokeScenario()
        {
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "LayerSandbox", 20f,
                "layer-scene", true);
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
                    + " portraitId=" + Escape(record.portraitId)
                    + " initialHearts=" + Escape(record.initialHearts));
                if (!string.IsNullOrEmpty(record.id) && !byId.ContainsKey(record.id)) byId.Add(record.id, record);
            }

            foreach (ExpectedNpc expected in ExpectedNpcs)
            {
                NpcRecord record;
                bool found = byId.TryGetValue(expected.Id, out record);
                Require(found, "npc-found-" + expected.Id, "found=" + found);
                if (!found) continue;
                Require(string.Equals(record.portraitId, expected.PortraitId, StringComparison.Ordinal),
                    "npc-portrait-" + expected.Id, "expected=" + expected.PortraitId + " actual=" + Escape(record.portraitId));
                Require(string.Equals(record.initialHearts, expected.InitialHearts, StringComparison.Ordinal),
                    "npc-hearts-" + expected.Id, "expected=" + expected.InitialHearts + " actual=" + Escape(record.initialHearts));
            }

            NpcDialogueResolver resolver = new NpcDialogueResolver(records);
            Require(resolver.Count == 5, "npc-resolver-count", "count=" + resolver.Count);
            Require(resolver.DuplicateIds.Count == 0, "npc-resolver-duplicates",
                "duplicates=" + resolver.DuplicateIds.Count);
            foreach (ExpectedNpc expected in ExpectedNpcs)
            {
                NpcRecord resolved;
                Require(resolver.TryResolveById(expected.Id, out resolved) && resolved != null,
                    "npc-resolve-id-" + expected.Id, "resolved=" + (resolved != null));
                Require(resolver.TryResolveByPortrait(expected.Id, out resolved) && resolved != null,
                    "npc-resolve-portrait-" + expected.Id, "resolved=" + (resolved != null));
            }

            Require(DialogueUI.IsReady, "dialogue-ui-ready", "ready=" + DialogueUI.IsReady);
            Require(SaveSystem.Instance != null, "save-system-present",
                "present=" + (SaveSystem.Instance != null));
            Require(string.Equals(Chapter1Director.CurrentStepId, "surface_chat", StringComparison.Ordinal),
                "chapter-entry-step", "step=" + Chapter1Director.CurrentStepId);
            WorldStateDirector world = WorldStateDirector.Instance;
            Require(world != null && world.CurrentLayer == WorldLayer.Surface, "chapter-entry-layer",
                "layer=" + (world == null ? "missing" : world.CurrentLayer.ToString()));

            NpcInteractable[] npcs = FindObjectsByType<NpcInteractable>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            NpcInteractable xiaoman = null;
            foreach (NpcInteractable npc in npcs)
                if (npc.name == "NPC_小满") xiaoman = npc;
            Require(xiaoman != null, "xiaoman-interactable-present", "count=" + npcs.Length);
            if (xiaoman == null) yield break;

            MethodInfo onInteract = typeof(NpcInteractable).GetMethod("OnInteract",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(onInteract != null, "xiaoman-interact-method", "method=" + (onInteract != null));
            if (onInteract == null) yield break;

            Write("INPUT_DIRECT invoke NpcInteractable.OnInteract target=NPC_小满");
            onInteract.Invoke(xiaoman, null);
            ExpectedEvents.Add("NPC_INTERACT_INPUT_DIRECT");

            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null, 10f,
                "npc-interaction-node", true);
            yield return WaitForGraph("game/dialogue/ch1_s1_shop_night", 10f);
            yield return WaitForNode("s1_01", 10f);

            _dialogueUI = FindFirstObjectByType<DialogueUI>();
            Require(_dialogueUI != null, "dialogue-ui-after-interaction",
                "present=" + (_dialogueUI != null));
            Require(_runner != null && _runner.CurrentGraph != null, "dialogue-graph-loaded",
                "graph=" + GraphAddress());

            ScanSceneMissingScripts();
            ScanLoadedScriptableObjects();

            Pass("SMOKE_ALL_ASSERTIONS_PASSED");
        }

        private IEnumerator FaultNodeMismatch()
        {
            yield return WaitForNode("__tg18_missing_node__", 0.8f);
            Require(CurrentNodeId() == "__tg18_missing_node__", "fault-node-mismatch-check",
                "actual=" + CurrentNodeId());
        }

        private IEnumerator FaultChoiceFail()
        {
            yield return WaitUntil(() => _runner != null && _runner.CurrentNode != null, 5f,
                "fault-choice-runner", false);
            yield return ChooseIndex(99, "fault-choice-index");
        }

        private IEnumerator FaultTimeout()
        {
            yield return WaitUntil(() => false, 0.8f, "fault-timeout", true);
        }

        private void FaultWritePassAfterFail()
        {
            Fail("INTENTIONAL_FAIL_BEFORE_PASS");
            Pass("PASS_AFTER_FAIL_SHOULD_BE_IGNORED");
        }

        private void FaultMissingResult()
        {
            _suppressResult = true;
            SetTerminal(ProbeState.FAIL, "INTENTIONAL_MISSING_RESULT_FILE");
        }

        private void FaultEarlyExit()
        {
            _suppressResult = true;
            Write("INTENTIONAL_EARLY_EXIT_WITHOUT_RESULT");
            Application.Quit(13);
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
                    {
                        if (components[i] != null) continue;
                        missing++;
                        Write("MISSING_SCRIPT path=" + HierarchyPath(t) + " slot=" + i);
                    }
                }
            }
            Write("SCENE_MISSING_SCRIPT_COUNT=" + missing);
        }

        private static string HierarchyPath(Transform t)
        {
            string path = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        private static void ScanLoadedScriptableObjects()
        {
            ScriptableObject[] all = Resources.FindObjectsOfTypeAll<ScriptableObject>();
            Write("SCRIPTABLE_OBJECT_COUNT=" + all.Length);
            foreach (ScriptableObject so in all)
            {
                if (so == null) continue;
                string typeName = so.GetType().FullName ?? "";
                if (typeName.StartsWith("MRS.") || typeName.IndexOf("Audio", StringComparison.OrdinalIgnoreCase) >= 0)
                    Write("SCRIPTABLE_OBJECT type=" + typeName + " name=" + Escape(so.name));
            }
        }

        private IEnumerator WaitForNode(string nodeId, float timeout)
        {
            yield return WaitUntil(() => CurrentNodeId() == nodeId, timeout, "node:" + nodeId, true);
            Require(CurrentNodeId() == nodeId, "node-reached-" + nodeId,
                "expected=" + nodeId + " actual=" + CurrentNodeId());
        }

        private IEnumerator WaitForChoice(string nodeId, float timeout)
        {
            Func<bool> condition = () => CurrentNodeId() == nodeId
                && _runner != null && _runner.CurrentNode != null
                && _runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count > 0;
            yield return WaitUntil(condition, timeout, "choice:" + nodeId, true);
            Require(condition(), "choice-reached-" + nodeId, "actual=" + CurrentNodeId());
        }

        private IEnumerator WaitForEnd(int startCount, float timeout)
        {
            yield return WaitUntil(() => _endCount > startCount, timeout, "dialogue-end", true);
            Require(_endCount > startCount, "dialogue-end-reached",
                "start=" + startCount + " actual=" + _endCount);
        }

        private IEnumerator WaitForGraph(string graph, float timeout)
        {
            yield return WaitUntil(() => GraphAddress() == graph, timeout, "graph:" + graph, true);
            Require(GraphAddress() == graph, "graph-reached-" + graph,
                "expected=" + graph + " actual=" + GraphAddress());
        }

        private IEnumerator ChooseIndex(int index, string label)
        {
            bool hasChoices = _runner != null && _runner.CurrentNode != null
                && _runner.CurrentNode.choices != null && _runner.CurrentNode.choices.Count > 0;
            Require(hasChoices, "choice-available-" + label, "hasChoices=" + hasChoices);
            Require(index >= 0, "choice-index-valid-" + label,
                "index=" + index + " choices=" + (hasChoices ? _runner.CurrentNode.choices.Count.ToString() : "0"));
            if (!hasChoices || index < 0) yield break;
            if (index >= _runner.CurrentNode.choices.Count)
            {
                Fail("CHOICE_INDEX_OUT_OF_RANGE " + label + " index=" + index
                    + " count=" + _runner.CurrentNode.choices.Count);
                yield break;
            }

            string before = CurrentNodeId();
            int endBefore = _endCount;
            Write("INPUT_DIRECT runner.Choose " + label + " index=" + index + " node=" + before);
            _runner.Choose(index);
            yield return WaitUntil(() => CurrentNodeId() != before || _endCount > endBefore,
                5f, "choice-result:" + label, true);
        }

        private IEnumerator WaitUntil(Func<bool> condition, float timeout, string label, bool required)
        {
            float elapsed = 0f;
            while (!IsTerminal(_state) && !condition() && elapsed < timeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (IsTerminal(_state)) yield break;

            bool ok = condition();
            if (ok)
            {
                Write("WAIT_OK " + label + " elapsed=" + elapsed.ToString("F2"));
            }
            else if (required)
            {
                Fail("WAIT_FAIL " + label + " timeout=" + timeout.ToString("F2")
                    + " successConditionNotMet=true");
            }
            else
            {
                Write("WAIT_SKIP " + label + " elapsed=" + elapsed.ToString("F2"));
            }
        }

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
            if (IsTerminal(_state))
            {
                Write("PASS_IGNORED_TERMINAL state=" + _state + " reason=" + Escape(reason));
                return;
            }
            if (_state != ProbeState.RUNNING)
            {
                Fail("PASS_BEFORE_RUNNING");
                return;
            }
            if (Assertions.Count == 0)
            {
                Fail("PASS_BLOCKED_NO_ASSERTIONS");
                return;
            }
            foreach (Assertion assertion in Assertions)
                if (!assertion.Ok)
                {
                    Fail("PASS_BLOCKED_FAILED_ASSERTION " + assertion.Name);
                    return;
                }
            if (RuntimeErrors.Count > 0)
            {
                Fail("PASS_BLOCKED_RUNTIME_ERRORS count=" + RuntimeErrors.Count);
                return;
            }
            SetTerminal(ProbeState.PASS, reason);
        }

        private static void Fail(string message)
        {
            if (IsTerminal(_state))
            {
                Write("FAIL_IGNORED_TERMINAL state=" + _state + " message=" + Escape(message));
                return;
            }
            SetTerminal(ProbeState.FAIL, message);
        }

        private static void Blocked(string message)
        {
            if (IsTerminal(_state)) return;
            SetTerminal(ProbeState.BLOCKED, message);
        }

        private static void SetTerminal(ProbeState state, string reason)
        {
            if (!IsTerminal(_state) && state == ProbeState.RUNNING) return;
            if (IsTerminal(_state))
            {
                Write("TERMINAL_OVERWRITE_IGNORED current=" + _state + " attempted=" + state
                    + " reason=" + Escape(reason));
                return;
            }
            _state = state;
            _terminalReason = reason ?? "";
            Write("SCENARIO_" + state + " reason=" + Escape(_terminalReason));
            Write("RESULT state=" + state + " reason=" + Escape(_terminalReason));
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

            int failedAssertions = 0;
            foreach (Assertion assertion in Assertions) if (!assertion.Ok) failedAssertions++;

            Write("FINAL state=" + _state + " reason=" + Escape(_terminalReason)
                + " assertions=" + Assertions.Count + " failedAssertions=" + failedAssertions
                + " runtimeErrors=" + RuntimeErrors.Count
                + " expectedEvents=" + ExpectedEvents.Count);

            if (_suppressResult)
            {
                Write("RESULT_FILE_SUPPRESSED_INTENTIONALLY");
            }
            else
            {
                string path = Path.Combine(ResultRoot, Session + ".result.json");
                string json = BuildResultJson(failedAssertions);
                File.WriteAllText(path, json, new UTF8Encoding(false));
                Write("RESULT_FILE path=" + path + " sha256=" + Sha256(path));
            }

            int exitCode = ExitCodeForState(_state);
            Write("EXIT_REQUESTED state=" + _state + " code=" + exitCode);
            Application.Quit(exitCode);
        }

        private static string BuildResultJson(int failedAssertions)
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
            sb.Append("  \"failedAssertionCount\": ").Append(failedAssertions).Append(",\n");
            sb.Append("  \"runtimeErrorCount\": ").Append(RuntimeErrors.Count).Append(",\n");
            sb.Append("  \"expectedEvents\": [");
            for (int i = 0; i < ExpectedEvents.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(EscapeJson(ExpectedEvents[i])).Append('"');
            }
            sb.Append("],\n");
            sb.Append("  \"sceneLoads\": [");
            for (int i = 0; i < SceneLoads.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(EscapeJson(SceneLoads[i])).Append('"');
            }
            sb.Append("],\n");
            sb.Append("  \"runtimeErrors\": [");
            for (int i = 0; i < RuntimeErrors.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(EscapeJson(RuntimeErrors[i])).Append('"');
            }
            sb.Append("],\n");
            sb.Append("  \"assertions\": [");
            for (int i = 0; i < Assertions.Count; i++)
            {
                Assertion assertion = Assertions[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"name\":\"").Append(EscapeJson(assertion.Name))
                    .Append("\",\"ok\":").Append(assertion.Ok ? "true" : "false")
                    .Append(",\"detail\":\"").Append(EscapeJson(assertion.Detail)).Append("\"}");
            }
            sb.Append("]\n}\n");
            return sb.ToString();
        }

        private static int ExitCodeForState(ProbeState state)
        {
            switch (state)
            {
                case ProbeState.PASS: return 0;
                case ProbeState.FAIL: return 10;
                case ProbeState.BLOCKED: return 11;
                case ProbeState.TIMEOUT: return 12;
                default: return 13;
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneLoads.Add(scene.name);
            Write("SCENE_LOADED name=" + scene.name + " path=" + scene.path + " buildIndex=" + scene.buildIndex);
            _runner = null;
            _dialogueUI = null;
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string line = "RUNTIME_ERROR " + type + " " + Escape(condition);
            RuntimeErrors.Add(line);
            Write(line);
            if (condition != null &&
                condition.IndexOf("serialization layout", StringComparison.OrdinalIgnoreCase) >= 0)
                Write("SERIALIZATION_CONTEXT stack=" + Escape(stackTrace));
        }

        private static string CurrentNodeId()
        {
            return _runner != null && _runner.CurrentNode != null ? _runner.CurrentNode.nodeId : "";
        }

        private static string GraphAddress()
        {
            return _runner != null && _runner.CurrentGraph != null ? _runner.CurrentGraph.GetAddress() : "";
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

        private static string Sha256(string path)
        {
            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").Substring(0, 16);
            }
            catch
            {
                return "missing";
            }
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
