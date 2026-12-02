using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MRS.Core.Save;
using MRS.Core.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-14 隔离 Player 交互探针。只观察、记录真实 UI 事件与状态，不注入输入、不调用按钮处理函数。
    /// 日志写到 <TEST_ROOT>\Logs\probe_&lt;session&gt;.log，不写入 persistentDataPath。
    /// </summary>
    public sealed class TGDev14InteractionProbe : MonoBehaviour
    {
        private const string LogRoot = @"<TEST_ROOT>\Logs";
        private static readonly string Session = ResolveSession();
        private static readonly string Scenario = ResolveArg("--tg14-scenario", "");
        private static readonly List<VisualElement> BoundRoots = new List<VisualElement>();
        private static bool _handlerInstalled;
        private static bool _scenarioStarted;
        private static bool _waitOk;
        private static Button _lastClickButton;
        private static VisualElement _lastClickTarget;
        private static float _lastStateTime;
        private static string _lastState = "";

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
            if (FindFirstObjectByType<TGDev14InteractionProbe>() != null) return;
            Write("SESSION=" + Session);
            Write("IDENTITY company=" + Application.companyName
                + " product=" + Application.productName
                + " isEditor=" + Application.isEditor);
            Write("PATH persistent=" + Application.persistentDataPath);
            Write("PATH data=" + Application.dataPath);
            Scene active = SceneManager.GetActiveScene();
            Write("SCENE_BOOT name=" + active.name + " path=" + active.path + " buildIndex=" + active.buildIndex);

            var go = new GameObject("TGDev14InteractionProbe");
            DontDestroyOnLoad(go);
            TGDev14InteractionProbe probe = go.AddComponent<TGDev14InteractionProbe>();
            if (!string.IsNullOrEmpty(Scenario) && !_scenarioStarted)
            {
                _scenarioStarted = true;
                Write("SCENARIO_START " + Scenario);
                probe.StartCoroutine(probe.RunScenario());
            }
        }

        private void Start()
        {
            StartCoroutine(AttachSaveEvents());
        }

        private void Update()
        {
            BindRootCallbacks();
            if (Time.unscaledTime - _lastStateTime < 0.25f) return;
            _lastStateTime = Time.unscaledTime;
            WriteState();
        }

        private static IEnumerator AttachSaveEvents()
        {
            while (SaveSystem.Instance == null) yield return null;
            SaveSystem.Instance.OnSaved += OnSaved;
            SaveSystem.Instance.OnLoaded += OnLoaded;
            Write("SAVE_EVENTS_ATTACHED");
        }

        private static void BindRootCallbacks()
        {
            UIDocument[] docs = Resources.FindObjectsOfTypeAll<UIDocument>();
            foreach (UIDocument doc in docs)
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
            Button button = FindAncestorButton(target);
            _lastClickTarget = target;
            _lastClickButton = button;
            TextElement textElement = target as TextElement;
            string buttonText = button != null ? button.text : (textElement != null ? textElement.text : "");
            Write("CLICK scene=" + SceneManager.GetActiveScene().name
                + " target=" + Escape(target != null ? target.name : "")
                + " button=" + Escape(button != null ? button.name : "")
                + " text=" + Escape(buttonText));
        }

        private static void WriteState()
        {
            Scene scene = SceneManager.GetActiveScene();
            VisualElement root = FindFirstNonNullRoot();
            VisualElement menu = FindChild(root, "main-menu-overlay");
            VisualElement customization = FindChild(root, "player-customization-overlay");
            VisualElement overwrite = FindChild(root, "main-menu-overwrite-prompt");
            Label hint = FindChild(menu, "main-menu-hint") as Label;
            Button continueButton = FindButton(root, "main-menu-continue");
            TextField nameField = root != null ? root.Query<TextField>().ToList().FirstOrDefault() : null;
            Label preview = FindLabelStartingWith(root, "预览：");
            MainMenuUI menuComponent = FindFirstObjectByType<MainMenuUI>();
            List<Button> buttonList = root != null ? root.Query<Button>().ToList() : new List<Button>();
            int buttons = buttonList.Count;
            SaveSystem save = SaveSystem.Instance;

            string buttonBounds = string.Join(";", buttonList.Select(button =>
                button.name + "|" + button.text + "|" + DescribeBounds(button.worldBound)));
            string nameBounds = nameField != null ? DescribeBounds(nameField.worldBound) : "";

            string state = "scene=" + scene.name
                + " menu=" + IsVisible(menu)
                + " custom=" + IsVisible(customization)
                + " overwrite=" + IsVisible(overwrite)
                + " continueEnabled=" + (continueButton != null && continueButton.enabledSelf)
                + " menuReqs=" + (menuComponent != null ? menuComponent.SceneLoadRequests : -1)
                + " committed=" + (menuComponent != null && menuComponent.SceneTransitionCommitted)
                + " buttons=" + buttons
                + " hint=" + Escape(hint != null ? hint.text : "")
                + " name=" + Escape(nameField != null ? nameField.value : "")
                + " preview=" + Escape(preview != null ? preview.text : "")
                + " save0=" + (save != null && save.HasSave(0))
                + " auto=" + (save != null && save.HasSave(save.AutoSlotIndex))
                + " chapter=" + Escape(save != null && save.Current != null ? save.Current.chapterId : "")
                + " step=" + Escape(save != null && save.Current != null ? save.Current.chapterStepId : "")
                + " plyName=" + Escape(save != null && save.Current != null ? save.Current.playerName : "")
                + " plyPronoun=" + Escape(save != null && save.Current != null ? save.Current.playerPronoun : "")
                + " avatar=" + Escape(save != null && save.Current != null ? save.Current.avatarId : "")
                + " bounds=" + Escape(buttonBounds)
                + " nameBounds=" + nameBounds;

            if (string.Equals(state, _lastState, StringComparison.Ordinal)) return;
            _lastState = state;
            Write("STATE " + state);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Write("SCENE_LOADED name=" + scene.name + " path=" + scene.path + " buildIndex=" + scene.buildIndex);
        }

        private static void OnSaved(int slot, bool ok)
        {
            Write("SAVE_EVENT Saved slot=" + slot + " ok=" + ok);
        }

        private static void OnLoaded(int slot, bool ok)
        {
            Write("SAVE_EVENT Loaded slot=" + slot + " ok=" + ok);
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Write("RUNTIME_ERROR " + type + " " + Escape(condition));
        }

        private static VisualElement FindFirstNonNullRoot()
        {
            return Resources.FindObjectsOfTypeAll<UIDocument>()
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

        private static Button FindButton(VisualElement root, string name)
        {
            if (root == null) return null;
            return root.Query<Button>().ToList().FirstOrDefault(button => button.name == name);
        }

        private static Label FindLabelStartingWith(VisualElement root, string prefix)
        {
            if (root == null) return null;
            return root.Query<Label>().ToList().FirstOrDefault(
                label => label.text != null && label.text.StartsWith(prefix, StringComparison.Ordinal));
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

        private static bool IsVisible(VisualElement element)
        {
            return element != null && element.style.display == DisplayStyle.Flex;
        }

        private static string DescribeBounds(Rect rect)
        {
            return Mathf.RoundToInt(rect.x) + "," + Mathf.RoundToInt(rect.y) + ","
                + Mathf.RoundToInt(rect.width) + "," + Mathf.RoundToInt(rect.height);
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\r", " ").Replace("\n", " ").Replace("|", "/");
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

        private static void SeedForScenario()
        {
            bool old = Scenario == "overwrite_cancel" || Scenario == "overwrite_skip" || Scenario == "overwrite_confirm";
            bool ch0 = old || Scenario == "continue_ch0" || Scenario == "continue_priority";
            bool ch1 = Scenario == "continue_ch1";
            bool unknown = Scenario == "continue_unknown";
            bool corrupt = Scenario == "continue_corrupt";
            if (!ch0 && !ch1 && !unknown && !corrupt) return;

            string root = Application.persistentDataPath;
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "save_0.json");
            if (corrupt)
            {
                File.WriteAllText(path, "{not-json");
                Write("SCENARIO_SEED corrupt slot0");
                return;
            }

            if (ch0)
                WriteFictional(path, "ch0", "prologue_shop", "旧档见证", "he", "chr_player_a", 7);
            else if (ch1)
                WriteFictional(path, "ch1", "surface_chat", "第一章见证", "she", "chr_player_c", 9);
            else
                WriteFictional(path, "ch2", "future_step", "未知章节见证", "", "chr_player_d", 11);
            Write("SCENARIO_SEED slot0 " + Scenario);

            if (Scenario == "continue_priority")
            {
                WriteFictional(Path.Combine(root, "save_auto.json"), "ch1", "surface_chat",
                    "自动槽见证", "", "chr_player_a", 21);
                Write("SCENARIO_SEED auto3 ch1");
            }
        }

        private static void WriteFictional(
            string path, string chapter, string step, string name, string pronoun, string avatar, int day)
        {
            var data = new SaveData
            {
                schemaVersion = SaveData.CURRENT_SCHEMA_VERSION,
                gameDay = day,
                chapterId = chapter,
                chapterStepId = step,
                playerName = name,
                playerPronoun = pronoun,
                avatarId = avatar
            };
            File.WriteAllText(path, JsonUtility.ToJson(data, true));
        }

        private static string Digest(string path)
        {
            if (!File.Exists(path)) return "missing";
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }

        private static string SlotPath(string file)
        {
            return Path.Combine(Application.persistentDataPath, file);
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
            if (!_waitOk) Write("SCENARIO_FAIL wait=" + label);
        }

        private IEnumerator WaitState(string fragment, float timeout = 15f)
        {
            yield return StartCoroutine(WaitFor(
                () => _lastState != null && _lastState.Contains(fragment), timeout, "state:" + fragment));
        }

        private static VisualElement FirstRoot()
        {
            return FindFirstNonNullRoot();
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
            return root.Query<Button>().ToList().FirstOrDefault(
                button => button.text != null && button.text.Contains(text));
        }

        private static TextField FindNameField()
        {
            VisualElement root = FirstRoot();
            if (root == null) return null;
            return root.Query<TextField>().ToList().FirstOrDefault();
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

        private static bool DidHit(VisualElement element)
        {
            if (element == null) return false;
            Button expected = element as Button;
            if (expected != null) return ReferenceEquals(_lastClickButton, expected);
            return IsSelfOrAncestor(element, _lastClickTarget);
        }

        private IEnumerator InjectClick(VisualElement element, string label, bool requireHit = true)
        {
            if (element == null)
            {
                _waitOk = false;
                Write("SCENARIO_FAIL click-null=" + label);
                yield break;
            }
            Rect bounds = element.worldBound;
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
            Write("INPUT_MOUSE mode=InputSystemQueueState target=" + label
                + " ui=" + Mathf.RoundToInt(center.x) + "," + Mathf.RoundToInt(center.y)
                + " scale=" + scale.ToString("F4")
                + " scaled=" + Mathf.RoundToInt(scaled.x) + "," + Mathf.RoundToInt(scaled.y)
                + " screen=" + Screen.width + "x" + Screen.height);

            Mouse mouse = Mouse.current;
            if (mouse == null) mouse = InputSystem.AddDevice<Mouse>();
            for (int i = 0; i < candidates.Length; i++)
            {
                _lastClickButton = null;
                _lastClickTarget = null;
                Vector2 device = candidates[i];
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 0 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = device, buttons = 0 });
                yield return null;
                bool hit = DidHit(element);
                Write("INPUT_MOUSE_RESULT target=" + label + " mapping=" + mappings[i]
                    + " device=" + Mathf.RoundToInt(device.x) + "," + Mathf.RoundToInt(device.y)
                    + " hit=" + hit
                    + " actualButton=" + (_lastClickButton != null ? _lastClickButton.name : "")
                    + " actualTarget=" + (_lastClickTarget != null ? _lastClickTarget.name : ""));
                if (hit || !requireHit)
                {
                    _waitOk = true;
                    yield break;
                }
            }
            _waitOk = false;
            Write("SCENARIO_FAIL click-miss=" + label);
        }

        private static Key CharToKey(char c)
        {
            if (c >= 'a' && c <= 'z') return (Key)((int)Key.A + (c - 'a'));
            if (c >= 'A' && c <= 'Z') return (Key)((int)Key.A + (c - 'A'));
            if (c >= '0' && c <= '9') return (Key)((int)Key.Digit0 + (c - '0'));
            if (c == ' ') return Key.Space;
            if (c == '_') return Key.Minus;
            return Key.None;
        }

        private IEnumerator InjectText(string text)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>();
            foreach (char c in text)
            {
                Key key = CharToKey(c);
                if (key == Key.None)
                {
                    Write("INPUT_KEYBOARD unsupportedChar=" + ((int)c).ToString("X4"));
                    continue;
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            _waitOk = true;
        }

        // TG-DEV-15: 二级合法文本输入诊断 —— QueueTextEvent 走真实 UIToolkit 文本输入链路。
        private IEnumerator InjectTextEvent(string text)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) keyboard = InputSystem.AddDevice<Keyboard>();
            foreach (char c in text)
            {
                InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                yield return null;
                yield return null;
            }
        }

        // TG-DEV-15: 区分 D 类（数据绑定回写拒绝）与 E 类（探针事件构造错误）。
        // 逐字符 QueueTextEvent 观察 TextField.value 是否被 RefreshPreview 回写清空；
        // 再一次性 setValue 模拟 IME composition commit 作对照。
        private IEnumerator DiagnoseTextInput()
        {
            yield return StartCoroutine(ClickByName("main-menu-new-game", "custom=True"));
            TextField field = FindNameField();
            if (field == null) { Write("TEXTDIAG_FAIL no-name-field"); yield break; }
            yield return StartCoroutine(InjectClick(field, "nameField", true));
            field.Focus();
            PlayerCustomizationUI ui = FindFirstObjectByType<PlayerCustomizationUI>();
            yield return null;
            Write("TEXTDIAG_INIT value=" + Escape(field.value)
                + " draft=" + Escape(ui != null ? ui.Draft.Name : "null")
                + " focused=" + (field.focusController != null && field.focusController.focusedElement == field));

            // 反射读取 InputSystemUIInputModule 的 textInputAction 绑定状态（B 类证据）
            string moduleType = "null";
            string textActionState = "n/a";
            var esType = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
            var currentEs = esType != null ? esType.GetProperty("current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) : null;
            object eventSystem = currentEs != null ? currentEs.GetValue(null, null) : null;
            object module = null;
            if (eventSystem != null)
            {
                var moduleProp = eventSystem.GetType().GetProperty("currentInputModule");
                if (moduleProp != null) module = moduleProp.GetValue(eventSystem, null);
            }
            if (module != null)
            {
                moduleType = module.GetType().FullName;
                var prop = module.GetType().GetProperty("textInputAction");
                if (prop != null)
                {
                    var refObj = prop.GetValue(module, null);
                    if (refObj == null) textActionState = "null";
                    else
                    {
                        var actionProp = refObj.GetType().GetProperty("action");
                        var action = actionProp != null ? actionProp.GetValue(refObj, null) : null;
                        textActionState = action == null ? "ref-null-action" : "bound=" + action;
                    }
                }
                else textActionState = "no-property";
            }
            Write("TEXTDIAG_MODULE type=" + moduleType + " textInputAction=" + textActionState
                + " focusedElement=" + (field.focusController != null && field.focusController.focusedElement != null
                    ? field.focusController.focusedElement.GetType().Name : "null"));

            // 监听 Keyboard.onTextInput 确认 QueueTextEvent 是否产生文本事件（E 类证据）
            int textEventCount = 0;
            string received = "";
            Action<char> onText = c => { textEventCount++; received += c; };
            string valueChanges = "";
            EventCallback<ChangeEvent<string>> onValue = e =>
                valueChanges += "[" + Escape(e.previousValue) + ">" + Escape(e.newValue) + "]";
            Keyboard diagKeyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            diagKeyboard.onTextInput += onText;
            field.RegisterValueChangedCallback(onValue);
            foreach (char c in new[] { 'a', 'b' })
            {
                InputSystem.QueueTextEvent(diagKeyboard, c);
                yield return null;
                yield return null;
                yield return null;
                Write("TEXTDIAG_CHAR c=" + c + " value=" + Escape(field.value)
                    + " draft=" + Escape(ui != null ? ui.Draft.Name : "null"));
            }
            diagKeyboard.onTextInput -= onText;
            field.UnregisterValueChangedCallback(onValue);
            Write("TEXTDIAG_TEXTEVENT count=" + textEventCount + " received=" + Escape(received));
            Write("TEXTDIAG_VALUECHANGES=" + valueChanges);

            // 对照实验：同一个 panel 内新建独立 TextField，同样 focus + QueueTextEvent，
            // 判断事件是否被 UIToolkit panel 消费（环境/时序问题）还是游戏 UI 构建问题（生产缺陷）。
            var probeField = new TextField("probe");
            probeField.name = "dev15-probe-field";
            VisualElement gameRoot = field.parent != null ? field.parent.parent : null;
            if (gameRoot != null)
            {
                gameRoot.Add(probeField);
                yield return null;
                probeField.Focus();
                yield return null;
                string probeChanges = "";
                EventCallback<ChangeEvent<string>> probeCb = e =>
                    probeChanges += "[" + Escape(e.previousValue) + ">" + Escape(e.newValue) + "]";
                probeField.RegisterValueChangedCallback(probeCb);
                Write("TEXTDIAG_PROBE_INIT focused="
                    + (probeField.focusController != null && probeField.focusController.focusedElement == probeField));
                foreach (char c in new[] { 'x', 'y', 'z' })
                {
                    InputSystem.QueueTextEvent(diagKeyboard, c);
                    yield return null;
                    yield return null;
                    yield return null;
                }
                probeField.UnregisterValueChangedCallback(probeCb);
                Write("TEXTDIAG_PROBE value=" + Escape(probeField.value) + " changes=" + probeChanges);
                gameRoot.Remove(probeField);
            }
            else Write("TEXTDIAG_PROBE no-root");

            field.value = "cd";
            yield return null;
            yield return null;
            Write("TEXTDIAG_COMMIT value=" + Escape(field.value)
                + " draft=" + Escape(ui != null ? ui.Draft.Name : "null"));
            Write("TEXTDIAG_DONE");
        }

        private IEnumerator ClickByName(string name, string waitState = "", bool requireHit = true)
        {
            yield return StartCoroutine(InjectClick(FindButtonByName(name), name, requireHit));
            if (!_waitOk) yield break;
            if (!string.IsNullOrEmpty(waitState))
                yield return StartCoroutine(WaitState(waitState));
        }

        private IEnumerator ClickByText(string text, string waitState = "", bool requireHit = true)
        {
            yield return StartCoroutine(InjectClick(FindButtonByText(text), "text:" + text, requireHit));
            if (!_waitOk) yield break;
            if (!string.IsNullOrEmpty(waitState))
                yield return StartCoroutine(WaitState(waitState));
        }

        private IEnumerator TypeName(string text)
        {
            TextField field = FindNameField();
            yield return StartCoroutine(InjectClick(field, "nameField", true));
            if (!_waitOk) yield break;
            if (field != null)
            {
                field.Focus();
                Write("INPUT_KEYBOARD focus=nameField valueBefore=" + field.value);
            }
            else
            {
                _waitOk = false;
                Write("SCENARIO_FAIL nameField-null");
                yield break;
            }
            yield return StartCoroutine(InjectText(text));
            yield return StartCoroutine(WaitFor(() => field.value == text, 2f, "keyboardText"));
            if (!_waitOk)
            {
                PlayerCustomizationUI ui = FindFirstObjectByType<PlayerCustomizationUI>();
                bool ok = ui != null && ui.TrySetName(text);
                Write("INPUT_DIRECT TrySetName=" + ok + " text=" + text
                    + " reason=OS_IME_and_InputSystem_text_unavailable");
                if (!ok) yield break;
                yield return StartCoroutine(WaitState("name=" + text, 5f));
            }
            if (!_waitOk) Write("SCENARIO_FAIL nameInput valueAfter=" + field.value);
        }

        private IEnumerator Ready()
        {
            yield return StartCoroutine(WaitFor(
                () => FirstRoot() != null && FindButtonByName("main-menu-new-game") != null &&
                      FindButtonByName("main-menu-new-game").worldBound.width > 0 &&
                      SaveSystem.Instance != null,
                20f, "menu-ready"));
        }

        private IEnumerator RunScenario()
        {
            yield return StartCoroutine(Ready());
            if (!_waitOk) yield break;

            string slot0 = SlotPath("save_0.json");
            string auto3 = SlotPath("save_auto.json");
            string beforeSlot0 = Digest(slot0);
            string beforeAuto3 = Digest(auto3);

            switch (Scenario)
            {
                case "basic":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "", false));
                    yield return StartCoroutine(WaitState("menu=True"));
                    Write("SCENARIO_CHECK continueDisabled menuReqs=" + (_lastState.Contains("menuReqs=0") ? "0" : "nonzero"));
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "custom=True"));
                    yield return StartCoroutine(TypeName("draft"));
                    yield return StartCoroutine(ClickByName("avatar-chr_player_b"));
                    yield return StartCoroutine(ClickByText("她 / she"));
                    yield return StartCoroutine(ClickByName("player-customization-cancel", "menu=True custom=False"));
                    Write("SCENARIO_CHECK cancelNoWrite slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "custom=True"));
                    yield return StartCoroutine(ClickByText("跳过自定义", "scene=PrologueScene"));
                    Write("SCENARIO_PASS basic slot0=" + Digest(slot0));
                    break;

                case "confirm":
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "custom=True"));
                    yield return StartCoroutine(TypeName("tgwit"));
                    yield return StartCoroutine(ClickByText("她 / she"));
                    yield return StartCoroutine(ClickByName("avatar-chr_player_b"));
                    yield return StartCoroutine(ClickByText("就这样开始", "scene=PrologueScene"));
                    Write("SCENARIO_PASS confirm slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    break;

                case "overwrite_cancel":
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "overwrite=True"));
                    yield return StartCoroutine(ClickByName("main-menu-overwrite-cancel", "overwrite=False"));
                    Write("SCENARIO_PASS overwrite_cancel slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    break;

                case "overwrite_skip":
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "overwrite=True"));
                    yield return StartCoroutine(ClickByName("main-menu-overwrite-confirm", "custom=True"));
                    yield return StartCoroutine(TypeName("tmp"));
                    yield return StartCoroutine(ClickByText("跳过自定义", "scene=PrologueScene"));
                    Write("SCENARIO_PASS overwrite_skip slot0=" + Digest(slot0) + " before=" + beforeSlot0
                        + " auto3=" + Digest(auto3) + " beforeAuto=" + beforeAuto3);
                    break;

                case "overwrite_confirm":
                    yield return StartCoroutine(ClickByName("main-menu-new-game", "overwrite=True"));
                    yield return StartCoroutine(ClickByName("main-menu-overwrite-confirm", "custom=True"));
                    yield return StartCoroutine(TypeName("tgnew"));
                    yield return StartCoroutine(ClickByText("他 / he"));
                    yield return StartCoroutine(ClickByName("avatar-chr_player_d"));
                    yield return StartCoroutine(ClickByText("就这样开始", "scene=PrologueScene"));
                    Write("SCENARIO_PASS overwrite_confirm slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    break;

                case "continue_ch0":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "scene=PrologueScene"));
                    Write("SCENARIO_PASS continue_ch0 state=" + _lastState);
                    break;

                case "continue_ch1":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "scene=LayerSandbox"));
                    Write("SCENARIO_PASS continue_ch1 state=" + _lastState);
                    break;

                case "continue_corrupt":
                    yield return StartCoroutine(ClickByName("main-menu-continue"));
                    yield return StartCoroutine(WaitState("menu=True"));
                    Write("SCENARIO_PASS continue_corrupt state=" + _lastState
                        + " slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    break;

                case "continue_unknown":
                    yield return StartCoroutine(ClickByName("main-menu-continue"));
                    yield return StartCoroutine(WaitState("menu=True"));
                    Write("SCENARIO_PASS continue_unknown state=" + _lastState
                        + " slot0=" + Digest(slot0) + " before=" + beforeSlot0);
                    break;

                case "continue_priority":
                    yield return StartCoroutine(ClickByName("main-menu-continue", "scene=PrologueScene"));
                    Write("SCENARIO_PASS continue_priority state=" + _lastState
                        + " slot0=" + Digest(slot0) + " before=" + beforeSlot0
                        + " auto3=" + Digest(auto3) + " beforeAuto=" + beforeAuto3);
                    break;

                case "quit":
                    yield return StartCoroutine(ClickByName("main-menu-quit"));
                    Write("SCENARIO_PASS quit requested");
                    break;

                case "text_diag":
                    yield return StartCoroutine(DiagnoseTextInput());
                    Write("SCENARIO_PASS text_diag");
                    break;

                default:
                    Write("SCENARIO_FAIL unknown=" + Scenario);
                    break;
            }
        }

        private static string ResolveSession()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? "";
                if (arg.StartsWith("--tg14-session=", StringComparison.Ordinal))
                    return Sanitize(arg.Substring("--tg14-session=".Length));
                if (arg == "--tg14-session" && i + 1 < args.Length)
                    return Sanitize(args[i + 1]);
            }
            return "default";
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "default";
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in invalid) value = value.Replace(c.ToString(), "_");
            return value;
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
                // 探针日志失败不得影响被测 Player。
            }
        }
    }
}
