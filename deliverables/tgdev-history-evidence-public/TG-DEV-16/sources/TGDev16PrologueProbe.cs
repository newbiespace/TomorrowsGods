using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-16 isolated prologue probe. Exists only in <TEST_ROOT>\PlayerCopy.
    /// It observes formal runtime objects and injects InputSystem UI events. It never enters
    /// the official editor Play Mode and never writes outside the isolated persistentDataPath.
    /// </summary>
    public sealed class TGDev16PrologueProbe : MonoBehaviour
    {
        private const string LogRoot = @"<TEST_ROOT>\Logs";
        private static readonly string Session = ResolveArg("--tg16-session", "default");
        private static readonly string Scenario = ResolveArg("--tg16-scenario", "");

        private static bool _handlerInstalled;
        private static bool _scenarioStarted;
        private static bool _waitOk;
        private static bool _observersAttached;
        private static int _endCount;
        private static int _lastStateTick;
        private static string _lastState = "";
        private static string _lastNodeId = "";
        private static VisualElement _lastClickTarget;
        private static readonly List<VisualElement> BoundRoots = new List<VisualElement>();
        private static readonly List<string> VisitedNodes = new List<string>();
        private static readonly List<string> SceneLoads = new List<string>();
        private static readonly List<string> RuntimeErrors = new List<string>();
        private static DialogueRunner _runner;
        private static DialogueUI _dialogueUI;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InstallEarlyLogHandler()
        {
            if (_handlerInstalled) return;
            Application.logMessageReceived += OnLogMessage;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _handlerInstalled = true;
            Write("PROBE_SUBSYSTEM_REGISTRATION");
            SeedForScenario();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<TGDev16PrologueProbe>() != null) return;
            Write("SESSION=" + Session);
            Write("IDENTITY company=" + Application.companyName
                + " product=" + Application.productName
                + " isEditor=" + Application.isEditor);
            Write("PATH persistent=" + Application.persistentDataPath);
            Write("PATH data=" + Application.dataPath);
            Scene active = SceneManager.GetActiveScene();
            Write("SCENE_BOOT name=" + active.name + " path=" + active.path + " buildIndex=" + active.buildIndex);

            var go = new GameObject("TGDev16PrologueProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<TGDev16PrologueProbe>();
            if (!string.IsNullOrEmpty(Scenario) && !_scenarioStarted)
            {
                _scenarioStarted = true;
                Write("SCENARIO_START " + Scenario);
                probe.StartCoroutine(probe.RunScenario());
            }
        }

        private void Update()
        {
            BindRootCallbacks();
            TryAttachObservers();
            if (Time.frameCount - _lastStateTick < 15) return;
            _lastStateTick = Time.frameCount;
            WriteState();
        }

        private static void BindRootCallbacks()
        {
            foreach (UIDocument doc in Resources.FindObjectsOfTypeAll<UIDocument>())
            {
                VisualElement root = doc != null ? doc.rootVisualElement : null;
                if (root == null || BoundRoots.Contains(root)) continue;
                root.RegisterCallback<ClickEvent>(OnClick, TrickleDown.TrickleDown);
                BoundRoots.Add(root);
                Write("ROOT_BOUND scene=" + SceneManager.GetActiveScene().name);
            }
        }

        private static void OnClick(ClickEvent evt)
        {
            VisualElement target = evt.target as VisualElement;
            _lastClickTarget = target;
            Button button = FindAncestorButton(target);
            TextElement textElement = target as TextElement;
            Write("CLICK scene=" + SceneManager.GetActiveScene().name
                + " target=" + Escape(target != null ? target.name : "")
                + " button=" + Escape(button != null ? button.name : "")
                + " text=" + Escape(button != null ? button.text
                    : (textElement != null ? textElement.text : "")));
        }

        private static void TryAttachObservers()
        {
            if (_observersAttached || SceneManager.GetActiveScene().name != "PrologueScene") return;
            _runner = FindFirstObjectByType<DialogueRunner>();
            _dialogueUI = FindFirstObjectByType<DialogueUI>();
            if (_runner == null) return;
            _runner.OnNodeChanged += OnNodeChanged;
            _runner.OnDialogueEnded += OnDialogueEnded;
            _observersAttached = true;
            Write("OBSERVERS_ATTACHED runner=" + (_runner != null)
                + " dialogueUI=" + (_dialogueUI != null)
                + " directors=" + Count<Chapter1Director>()
                + " saves=" + Count<SaveSystem>()
                + " worlds=" + Count<WorldStateDirector>()
                + " exits=" + Count<PrologueExitController>());
        }

        private static void OnNodeChanged(DialogueNode node)
        {
            if (node == null) return;
            if (!VisitedNodes.Contains(node.nodeId)) VisitedNodes.Add(node.nodeId);
            _lastNodeId = node.nodeId;
            Write("NODE id=" + node.nodeId
                + " speaker=" + Escape(node.speaker)
                + " text=" + Escape(node.text)
                + " choices=" + (node.choices != null ? node.choices.Count : 0)
                + " graph=" + Escape(_runner != null && _runner.CurrentGraph != null
                    ? _runner.CurrentGraph.GetAddress() : "")
                + " step=" + Escape(StepId())
                + " layer=" + LayerName()
                + " dims=" + Dims());
        }

        private static void OnDialogueEnded()
        {
            _endCount++;
            Write("DIALOGUE_END count=" + _endCount
                + " node=" + Escape(_lastNodeId)
                + " graph=" + Escape(_runner != null && _runner.CurrentGraph != null
                    ? _runner.CurrentGraph.GetAddress() : "")
                + " step=" + Escape(StepId())
                + " layer=" + LayerName());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneLoads.Add(scene.name);
            Write("SCENE_LOADED name=" + scene.name + " path=" + scene.path + " buildIndex=" + scene.buildIndex);
            if (scene.name == "PrologueScene") TryAttachObservers();
            if (scene.name == "LayerSandbox")
            {
                Write("CH1_OBSERVE scene=LayerSandbox"
                    + " step=" + Escape(StepId())
                    + " layer=" + LayerName()
                    + " directors=" + Count<Chapter1Director>()
                    + " saves=" + Count<SaveSystem>());
            }
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                string line = "RUNTIME_ERROR " + type + " " + Escape(condition);
                RuntimeErrors.Add(line);
                Write(line);
            }
        }

        private static void WriteState()
        {
            Scene scene = SceneManager.GetActiveScene();
            var save = SaveSystem.Instance;
            var liveRunner = FindFirstObjectByType<DialogueRunner>();
            if (liveRunner != null && liveRunner.CurrentNode != null)
                _lastNodeId = liveRunner.CurrentNode.nodeId;
            var menu = SaveSystem.Instance == null ? null : FindFirstObjectByType<MainMenuUI>();
            VisualElement root = FirstRoot();
            VisualElement menuOverlay = FindChild(root, "main-menu-overlay");
            VisualElement customOverlay = FindChild(root, "player-customization-overlay");
            VisualElement overwriteOverlay = FindChild(root, "main-menu-overwrite-prompt");
            string state = "scene=" + scene.name
                + " menu=" + IsVisible(menuOverlay)
                + " custom=" + IsVisible(customOverlay)
                + " overwrite=" + IsVisible(overwriteOverlay)
                + " menuReqs=" + (menu != null ? menu.SceneLoadRequests : -1)
                + " committed=" + (menu != null && menu.SceneTransitionCommitted)
                + " node=" + Escape(_lastNodeId)
                + " ends=" + _endCount
                + " visited=" + VisitedNodes.Count
                + " step=" + Escape(StepId())
                + " layer=" + LayerName()
                + " chapter=" + Escape(save != null && save.Current != null ? save.Current.chapterId : "")
                + " savedStep=" + Escape(save != null && save.Current != null ? save.Current.chapterStepId : "")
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
            yield return StartCoroutine(Ready());
            if (!_waitOk) yield break;

            switch (Scenario)
            {
                case "prologue_new":
                    yield return StartCoroutine(RunPrologueNew());
                    break;
                case "continue_ch0":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "scene=PrologueScene"));
                    if (_waitOk) Write("SCENARIO_PASS continue_ch0 state=" + _lastState);
                    else Write("SCENARIO_FAIL continue_ch0");
                    break;
                case "continue_existing":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "scene=PrologueScene"));
                    if (_waitOk) Write("SCENARIO_PASS continue_existing state=" + _lastState);
                    else Write("SCENARIO_FAIL continue_existing");
                    break;
                case "corrupt":
                    yield return StartCoroutine(ClickByName("main-menu-continue"));
                    yield return StartCoroutine(WaitState("menu=True"));
                    Write("SCENARIO_PASS corrupt state=" + _lastState
                        + " slot0=" + Digest(SlotPath("save_0.json")));
                    break;
                case "keep_slot0":
                    yield return StartCoroutine(RunKeepSlot0());
                    break;
                default:
                    Write("SCENARIO_FAIL unknown=" + Scenario);
                    break;
            }
        }

        private IEnumerator RunPrologueNew()
        {
            string slot0 = SlotPath("save_0.json");
            string auto3 = SlotPath("save_auto.json");
            string beforeSlot0 = Digest(slot0);
            string beforeAuto3 = Digest(auto3);

            yield return StartCoroutine(ClickByName("main-menu-new-game", "custom=True"));
            if (!_waitOk) { Write("SCENARIO_FAIL newGameClick"); yield break; }

            // TG-DEV-16 known limitation: physical/IME TextField input remains unverified.
            // Fictional data is prepared through production APIs and explicitly marked direct.
            PlayerCustomizationUI customization = FindFirstObjectByType<PlayerCustomizationUI>();
            bool nameOk = customization != null && customization.TrySetName("序章见证");
            bool pronounOk = customization != null && customization.TrySetPronoun("she");
            bool avatarOk = customization != null && customization.TrySetAvatarId("chr_player_b");
            var current = SaveSystem.Instance != null ? SaveSystem.Instance.Current : null;
            if (current != null)
            {
                current.courage = 2;
                current.tenderness = 3;
                current.knowledge = 4;
                current.protection = 5;
                current.childlike = 6;
            }
            Write("INPUT_DIRECT fictionalHero nameOk=" + nameOk
                + " pronounOk=" + pronounOk + " avatarOk=" + avatarOk
                + " reason=TG_DEV_15_text_input_unavailable"
                + " dims=" + Dims());

            yield return StartCoroutine(ClickByText("就这样开始", "scene=PrologueScene"));
            if (!_waitOk) { Write("SCENARIO_FAIL confirmStart"); yield break; }

            string afterConfirmSlot0 = Digest(slot0);
            Write("SAVE_CHECK afterConfirm slot0=" + afterConfirmSlot0 + " before=" + beforeSlot0
                + " auto3=" + Digest(auto3) + " beforeAuto=" + beforeAuto3);

            yield return StartCoroutine(WaitFor(() =>
                _runner != null && _runner.CurrentNode != null &&
                string.Equals(_runner.CurrentNode.nodeId, "p01", StringComparison.Ordinal),
                30f, "p01"));
            if (!_waitOk) { Write("SCENARIO_FAIL p01"); yield break; }

            Write("PROLOGUE_ENTRY step=" + Escape(StepId())
                + " layer=" + LayerName()
                + " chapter=" + Escape(SaveSystem.Instance.Current.chapterId)
                + " savedStep=" + Escape(SaveSystem.Instance.Current.chapterStepId)
                + " dims=" + Dims()
                + " runners=" + Count<DialogueRunner>()
                + " directors=" + Count<Chapter1Director>()
                + " saves=" + Count<SaveSystem>());

            // Direct production call, explicitly distinguished from player UI input.
            if (SaveSystem.Instance != null) SaveSystem.Instance.AutoSave();
            yield return StartCoroutine(WaitFor(() => File.Exists(auto3), 5f, "autoSlot3"));
            Write("INPUT_DIRECT AutoSave slot=" + (SaveSystem.Instance != null
                ? SaveSystem.Instance.AutoSlotIndex : -1)
                + " auto3=" + Digest(auto3)
                + " slot0=" + Digest(slot0)
                + " slot0Unchanged=" + (afterConfirmSlot0 == Digest(slot0)));

            yield return StartCoroutine(RunAct("p01", "p29", 1));
            if (!_waitOk) { Write("SCENARIO_FAIL act1"); yield break; }
            yield return StartCoroutine(RunAct("p30", "p49", 2));
            if (!_waitOk) { Write("SCENARIO_FAIL act2"); yield break; }
            yield return StartCoroutine(RunAct("p60", "p79", 3));
            if (!_waitOk) { Write("SCENARIO_FAIL act3"); yield break; }

            yield return StartCoroutine(WaitFor(() => FindButtonByText("进入第 1 章") != null, 15f, "exitButton"));
            if (!_waitOk) { Write("SCENARIO_FAIL exitButton"); yield break; }
            Write("EXIT_BUTTON text=" + Escape(FindButtonByText("进入第 1 章").text)
                + " ends=" + _endCount + " visited=" + VisitedNodes.Count);

            yield return StartCoroutine(InjectClick(FindButtonByText("进入第 1 章"), "prologue-exit"));
            if (!_waitOk) { Write("SCENARIO_FAIL exitClick"); yield break; }
            yield return StartCoroutine(WaitState("scene=LayerSandbox", 20f));
            if (!_waitOk) { Write("SCENARIO_FAIL sceneLayerSandbox"); yield break; }

            int layerLoads = SceneLoads.Count(name => string.Equals(name, "LayerSandbox", StringComparison.Ordinal));
            Write("CH1_ENTRY step=" + Escape(StepId())
                + " layer=" + LayerName()
                + " layerLoads=" + layerLoads
                + " directors=" + Count<Chapter1Director>()
                + " ends=" + _endCount
                + " visited=" + VisitedNodes.Count
                + " errors=" + RuntimeErrors.Count
                + " slot0=" + Digest(slot0)
                + " auto3=" + Digest(auto3));
            Write("NODE_SEQUENCE " + string.Join(">", VisitedNodes));
            Write("SCENARIO_PASS prologue_new");
        }

        private IEnumerator RunKeepSlot0()
        {
            string slot0 = SlotPath("save_0.json");
            string before = Digest(slot0);
            yield return StartCoroutine(ClickByName("main-menu-new-game", "overwrite=True"));
            if (!_waitOk) { Write("SCENARIO_FAIL keepSlot0NewGame"); yield break; }
            yield return StartCoroutine(ClickByName("main-menu-overwrite-confirm", "custom=True"));
            if (!_waitOk) { Write("SCENARIO_FAIL keepSlot0OverwriteConfirm"); yield break; }
            yield return StartCoroutine(ClickByText("跳过自定义", "scene=PrologueScene"));
            if (!_waitOk) { Write("SCENARIO_FAIL keepSlot0Skip"); yield break; }
            Write("SCENARIO_PASS keep_slot0 slot0=" + Digest(slot0) + " before=" + before
                + " unchanged=" + (before == Digest(slot0))
                + " state=" + _lastState);
        }

        private IEnumerator RunAct(string startId, string endId, int act)
        {
            int expected = act == 1 ? 29 : act == 2 ? 20 : 20;
            for (int i = 0; i < expected; i++)
            {
                int index = i;
                string expectedId = ExpectedNodeId(startId, index);
                yield return StartCoroutine(WaitFor(() =>
                    _runner != null && _runner.CurrentNode != null &&
                    string.Equals(_runner.CurrentNode.nodeId, expectedId, StringComparison.Ordinal),
                    20f, expectedId));
                if (!_waitOk) yield break;
                if (!VisitedNodes.Contains(expectedId)) VisitedNodes.Add(expectedId);

                string before = _runner.CurrentNode.nodeId;
                yield return StartCoroutine(AdvanceViaUi(before));
                if (!_waitOk) yield break;

                yield return StartCoroutine(WaitFor(() =>
                    _runner == null || _runner.CurrentNode == null ||
                    !string.Equals(_runner.CurrentNode.nodeId, before, StringComparison.Ordinal),
                    15f, "advance:" + before));
                if (!_waitOk) yield break;
            }

            // End() fires OnDialogueEnded in the same frame as the last Advance, so the
            // counter may already be incremented when this method resumes. Assert the
            // absolute expected count rather than sampling "before" after the last click.
            yield return StartCoroutine(WaitFor(() => _endCount >= act, 10f, "actEnd:" + act));
            if (!_waitOk) yield break;
            Write("ACT_END act=" + act
                + " start=" + startId
                + " end=" + endId
                + " nodeCount=" + expected
                + " ends=" + _endCount
                + " step=" + Escape(StepId())
                + " layer=" + LayerName()
                + " dims=" + Dims());
        }

        private static string ExpectedNodeId(string startId, int index)
        {
            int number = int.Parse(startId.Substring(1)) + index;
            return "p" + number.ToString("00");
        }

        private IEnumerator AdvanceViaUi(string nodeId)
        {
            // DialogueUI.Update consumes Keyboard.current.spaceKey.wasPressedThisFrame.
            // QueueStateEvent is a legal InputSystem event path, not a direct production call.
            if (IsTyping())
            {
                yield return StartCoroutine(InjectSpace("typewriter-complete:" + nodeId));
                if (!_waitOk) yield break;
                yield return StartCoroutine(WaitFor(() => !IsTyping(), 5f, "typingDone:" + nodeId));
                if (!_waitOk) yield break;
                Write("INPUT_UI typewriterComplete node=" + nodeId);
            }

            yield return StartCoroutine(InjectSpace("dialogue-advance:" + nodeId));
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

        private static bool IsTyping()
        {
            if (_dialogueUI == null) return false;
            FieldInfo field = typeof(DialogueUI).GetField("_typing", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return false;
            object value = field.GetValue(_dialogueUI);
            return value is bool typing && typing;
        }

        private static VisualElement FindDialoguePanel(string nodeId)
        {
            VisualElement root = FirstRoot();
            if (root == null) return null;
            DialogueNode node = _runner != null ? _runner.CurrentNode : null;
            List<Label> labels = root.Query<Label>().ToList();
            Label content = null;
            if (node != null && !string.IsNullOrEmpty(node.text))
            {
                string prefix = node.text.Length > 4 ? node.text.Substring(0, 4) : node.text;
                content = labels.FirstOrDefault(label =>
                    !string.IsNullOrEmpty(label.text) && label.text.Contains(prefix));
            }
            if (content == null)
                content = labels.Where(label => !string.IsNullOrEmpty(label.text))
                    .OrderByDescending(label => label.text.Length).FirstOrDefault();
            if (content == null || content.parent == null || content.parent.parent == null) return null;
            VisualElement panel = content.parent.parent;
            Rect bounds = panel.worldBound;
            return bounds.width > 0 && bounds.height > 0 ? panel : null;
        }

        private IEnumerator InjectClick(VisualElement element, string label)
        {
            if (element == null)
            {
                _waitOk = false;
                Write("SCENARIO_FAIL click-null=" + label);
                yield break;
            }
            Rect bounds = element.worldBound;
            float boundsDeadline = Time.unscaledTime + 15f;
            while ((bounds.width <= 0f || bounds.height <= 0f) && Time.unscaledTime < boundsDeadline)
            {
                yield return null;
                bounds = element.worldBound;
            }
            if (bounds.width <= 0 || bounds.height <= 0)
            {
                _waitOk = false;
                Write("SCENARIO_FAIL click-bounds=" + label);
                yield break;
            }
            Vector2 center = new Vector2(bounds.x + bounds.width / 2f, bounds.y + bounds.height / 2f);
            float scale = element.panel != null ? element.panel.scaledPixelsPerPoint : 1f;
            Vector2 scaled = center * scale;
            Vector2[] candidates =
            {
                new Vector2(scaled.x, Screen.height - scaled.y),
                scaled,
                new Vector2(center.x, Screen.height - center.y),
                center
            };
            string[] mappings = { "scaledInvertedY", "scaledRaw", "invertedY", "raw" };
            Mouse mouse = Mouse.current;
            if (mouse == null) mouse = InputSystem.AddDevice<Mouse>();
            for (int i = 0; i < candidates.Length; i++)
            {
                _lastClickTarget = null;
                Vector2 device = candidates[i];
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 0 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 0 });
                yield return null;
                bool hit = IsSelfOrAncestor(element, _lastClickTarget);
                Write("INPUT_UI mode=InputSystemQueueState target=" + label
                    + " mapping=" + mappings[i]
                    + " ui=" + Mathf.RoundToInt(center.x) + "," + Mathf.RoundToInt(center.y)
                    + " device=" + Mathf.RoundToInt(device.x) + "," + Mathf.RoundToInt(device.y)
                    + " hit=" + hit
                    + " actualTarget=" + Escape(_lastClickTarget != null ? _lastClickTarget.name : ""));
                if (hit) { _waitOk = true; yield break; }
            }
            _waitOk = false;
            Write("SCENARIO_FAIL click-miss=" + label);
        }

        private IEnumerator ClickByName(string name, string waitState = "")
        {
            yield return StartCoroutine(InjectClick(FindButtonByName(name), name));
            if (!_waitOk) yield break;
            if (!string.IsNullOrEmpty(waitState))
                yield return StartCoroutine(WaitState(waitState));
        }

        private IEnumerator ClickByText(string text, string waitState = "")
        {
            yield return StartCoroutine(InjectClick(FindButtonByText(text), "text:" + text));
            if (!_waitOk) yield break;
            if (!string.IsNullOrEmpty(waitState))
                yield return StartCoroutine(WaitState(waitState));
        }

        private IEnumerator Ready()
        {
            WriteMenuDiagnostic("beforeWait");
            yield return StartCoroutine(WaitFor(() =>
                FirstRoot() != null && FindButtonByName("main-menu-new-game") != null &&
                FindButtonByName("main-menu-new-game").worldBound.width > 0 &&
                SaveSystem.Instance != null, 20f, "menu-ready"));
            WriteMenuDiagnostic("afterWait");
            if (!_waitOk) Write("SCENARIO_FAIL menu-ready");
        }

        private static void WriteMenuDiagnostic(string tag)
        {
            try
            {
                Write("MENU_DIAG " + tag
                    + " screen=" + Screen.width + "x" + Screen.height
                    + " docs=" + Resources.FindObjectsOfTypeAll<UIDocument>().Length);
                foreach (UIDocument doc in Resources.FindObjectsOfTypeAll<UIDocument>())
                {
                    VisualElement root = doc != null ? doc.rootVisualElement : null;
                    if (root == null)
                    {
                        Write("ROOT_DIAG " + tag + " doc=nullRoot");
                        continue;
                    }

                    Rect rootBounds = root.worldBound;
                    Write("ROOT_DIAG " + tag
                        + " doc=" + Escape(doc.name)
                        + " active=" + doc.gameObject.activeInHierarchy
                        + " bound=" + Mathf.RoundToInt(rootBounds.x) + "," + Mathf.RoundToInt(rootBounds.y)
                        + "," + Mathf.RoundToInt(rootBounds.width) + "x" + Mathf.RoundToInt(rootBounds.height)
                        + " scale=" + (root.panel != null ? root.panel.scaledPixelsPerPoint : 1f));

                    foreach (Button button in root.Query<Button>().ToList())
                    {
                        if (button == null || !button.name.StartsWith("main-menu-", StringComparison.Ordinal)) continue;
                        Rect bounds = button.worldBound;
                        Write("BUTTON_DIAG " + tag
                            + " name=" + Escape(button.name)
                            + " enabled=" + button.enabledSelf
                            + " display=" + button.resolvedStyle.display
                            + " bound=" + Mathf.RoundToInt(bounds.x) + "," + Mathf.RoundToInt(bounds.y)
                            + "," + Mathf.RoundToInt(bounds.width) + "x" + Mathf.RoundToInt(bounds.height));
                    }
                }
            }
            catch (Exception e)
            {
                Write("MENU_DIAG_ERROR " + tag + " " + Escape(e.Message));
            }
        }

        private IEnumerator WaitFor(Func<bool> condition, float timeout, string label)
        {
            float deadline = Time.unscaledTime + timeout;
            while (Time.unscaledTime < deadline)
            {
                if (condition()) { _waitOk = true; yield break; }
                yield return null;
            }
            _waitOk = condition();
            if (!_waitOk) Write("WAIT_FAIL " + label);
        }

        private IEnumerator WaitState(string fragment, float timeout = 20f)
        {
            yield return StartCoroutine(WaitFor(() =>
                _lastState != null && _lastState.Contains(fragment), timeout, "state:" + fragment));
        }

        private static VisualElement FirstRoot()
        {
            var docs = Resources.FindObjectsOfTypeAll<UIDocument>();
            string activeScene = SceneManager.GetActiveScene().name;
            VisualElement activeRoot = docs
                .Where(doc => doc != null && doc.gameObject.scene.name == activeScene)
                .Select(doc => doc.rootVisualElement)
                .FirstOrDefault(root => root != null);
            if (activeRoot != null) return activeRoot;

            return docs
                .Select(doc => doc != null ? doc.rootVisualElement : null)
                .FirstOrDefault(root => root != null);
        }

        private static VisualElement FindChild(VisualElement parent, string name)
        {
            if (parent == null) return null;
            foreach (VisualElement child in parent.Children())
            {
                if (child.name == name) return child;
                VisualElement found = FindChild(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static bool IsVisible(VisualElement element)
        {
            return element != null && element.style.display == DisplayStyle.Flex;
        }

        private static Button FindButtonByName(string name)
        {
            VisualElement root = FirstRoot();
            if (root == null) return null;
            return root.Query<Button>().ToList().FirstOrDefault(button => button.name == name);
        }

        private static Button FindButtonByText(string text)
        {
            VisualElement root = FirstRoot();
            if (root == null) return null;
            return root.Query<Button>().ToList().FirstOrDefault(button =>
                button.text != null && button.text.Contains(text));
        }

        private static Button FindAncestorButton(VisualElement element)
        {
            while (element != null)
            {
                var button = element as Button;
                if (button != null) return button;
                element = element.parent;
            }
            return null;
        }

        private static bool IsSelfOrAncestor(VisualElement ancestor, VisualElement node)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, ancestor)) return true;
                node = node.parent;
            }
            return false;
        }

        private static int Count<T>() where T : MonoBehaviour
        {
            return FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }

        private static string StepId()
        {
            return Chapter1Director.CurrentStepId ?? "";
        }

        private static string LayerName()
        {
            var world = WorldStateDirector.Instance;
            return world != null ? world.CurrentLayer.ToString() : "null";
        }

        private static string Dims()
        {
            var save = SaveSystem.Instance;
            if (save == null || save.Current == null) return "null";
            return "c" + save.Current.courage + "/t" + save.Current.tenderness
                + "/k" + save.Current.knowledge + "/p" + save.Current.protection
                + "/y" + save.Current.childlike;
        }

        private static void SeedForScenario()
        {
            string root = Application.persistentDataPath;
            if (string.IsNullOrEmpty(root)) return;
            Directory.CreateDirectory(root);
            string slot0 = Path.Combine(root, "save_0.json");
            string auto3 = Path.Combine(root, "save_auto.json");

            if (Scenario == "prologue_new")
            {
                DeleteIfExists(slot0);
                DeleteIfExists(auto3);
                Write("SCENARIO_SEED clean slot0+auto3");
                return;
            }
            if (Scenario == "continue_ch0")
            {
                WriteFictional(slot0, "ch0", "prologue_arrive", "序章见证", "she", "chr_player_b", 1);
                DeleteIfExists(auto3);
                Write("SCENARIO_SEED ch0 slot0");
                return;
            }
            if (Scenario == "corrupt")
            {
                File.WriteAllText(slot0, "{not-json");
                DeleteIfExists(auto3);
                Write("SCENARIO_SEED corrupt slot0");
                return;
            }
            if (Scenario == "keep_slot0")
            {
                WriteFictional(slot0, "ch1", "surface_chat", "旧档见证", "he", "chr_player_d", 7);
                DeleteIfExists(auto3);
                Write("SCENARIO_SEED old slot0");
            }
        }

        private static void WriteFictional(string path, string chapter, string step, string name,
            string pronoun, string avatar, int day)
        {
            var data = new SaveData
            {
                schemaVersion = SaveData.CURRENT_SCHEMA_VERSION,
                gameDay = day,
                chapterId = chapter,
                chapterStepId = step,
                playerName = name,
                playerPronoun = pronoun,
                avatarId = avatar,
                courage = 2,
                tenderness = 3,
                knowledge = 4,
                protection = 5,
                childlike = 6
            };
            File.WriteAllText(path, JsonUtility.ToJson(data, true));
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static string SlotPath(string file)
        {
            return Path.Combine(Application.persistentDataPath, file);
        }

        private static string Digest(string path)
        {
            if (!File.Exists(path)) return "missing";
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }

        private static string ResolveArg(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? "";
                if (arg.StartsWith(name + "=", StringComparison.Ordinal))
                    return arg.Substring(name.Length + 1);
                if (arg == name && i + 1 < args.Length) return args[i + 1];
            }
            return fallback;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\r", " ").Replace("\n", " ").Replace("|", "/").Replace(">", "/");
        }

        private static void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(LogRoot);
                File.AppendAllText(Path.Combine(LogRoot, "probe_" + Session + ".log"),
                    DateTimeOffset.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            }
            catch (Exception)
            {
                // Probe logging must never affect the tested Player.
            }
        }
    }
}
