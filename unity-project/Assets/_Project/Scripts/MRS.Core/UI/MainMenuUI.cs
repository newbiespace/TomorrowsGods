using System;
using MRS.Core.Save;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.UI
{
    /// <summary>
    /// 正式主菜单 UI 与启动流程控制器（TG-DEV-09）。
    ///
    /// 设计依据：UI-01 §1 的最小菜单（开始新游戏 / 继续游戏 / 退出游戏），CHAR-01 §4 的新游戏
    /// 自定义流程，以及 2026-11-17 已裁决并入库的 PrologueScene / ch0 正式序章入口。
    ///
    /// 边界：
    /// - 不修改冻结剧情、Save Schema v3、NPC SO GUID；不把历史测试巨图当序章。
    /// - 菜单视觉为明确标记的临时 UI 占位，不是正式美术定稿。
    /// - 开始新游戏只重置内存；槽位 0 已存在时必须先显式确认覆盖，确认前绝不写盘或删档。
    /// - 菜单期间暂停 SaveSystem 自动存档；真正进入场景前恢复默认间隔。
    /// - 不进入 Play Mode 的 EditMode 验证只检查契约与静态引用，不宣称真实点击体验已验证。
    /// </summary>
    [AddComponentMenu("MRS/UI/Main Menu UI")]
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        public const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string PrologueScenePath = "Assets/_Project/Scenes/PrologueScene.unity";
        public const string Chapter1ScenePath = "Assets/_Project/Scenes/LayerSandbox.unity";

        public const string NoSaveHint = "槽位 0 没有存档，无法继续游戏。";
        public const string HasSaveHint = "槽位 0 已有存档，可继续游戏。";
        public const string OverwriteHint = "检测到槽位 0 已有存档；开始新游戏并确认自定义后会覆盖它。";
        public const string PlaceholderLabel = "临时 UI 占位 · 非美术定稿";
        public const string UnsupportedChapterHint = "当前章节尚无正式场景入口，已保留进度且未切换场景。";

        [SerializeField] private SaveSystem saveSystem;
        [SerializeField] private GameOpeningController openingController;
        [SerializeField] private PlayerCustomizationUI customizationUI;
        [SerializeField] private bool autoFindSystems = true;
        [SerializeField] private float defaultAutoSaveInterval = 120f;

        private UIDocument _doc;
        private VisualElement _overlay;
        private VisualElement _overwritePrompt;
        private Button _continueButton;
        private Label _hintLabel;
        private GameOpeningController _subscribedController;
        private PlayerCustomizationUI _subscribedCustomizationUi;

        private bool _newGameStarted;
        private bool _sceneLoadIssued;
        private bool _overwritePromptRequested;

        /// <summary>菜单覆盖层是否可见。</summary>
        public bool IsMenuVisible => _overlay != null && _overlay.style.display == DisplayStyle.Flex;

        /// <summary>覆盖存档确认层是否可见（无 UIDocument 时为 false，但契约仍有效）。</summary>
        public bool IsOverwritePromptVisible =>
            _overwritePrompt != null && _overwritePrompt.style.display == DisplayStyle.Flex;

        /// <summary>覆盖存档提示是否已向玩家发出，逻辑层据此允许确认/取消。</summary>
        public bool OverwritePromptRequested => _overwritePromptRequested;

        /// <summary>槽位 0 是否存在可继续的存档（只读查询，不加载、不写盘）。</summary>
        public bool CanContinue => saveSystem != null && saveSystem.HasSave(0);

        /// <summary>最近一次给玩家看的状态提示。</summary>
        public string LastMessage { get; private set; } = "";

        /// <summary>继续游戏按钮对应的提示文本。</summary>
        public string ContinueHint => CanContinue ? HasSaveHint : NoSaveHint;

        /// <summary>最近一次请求加载的场景路径；编辑态下只记录，不真正加载。</summary>
        public string LastRequestedScene { get; private set; } = "";

        /// <summary>场景加载请求次数；重复点击不应增加。</summary>
        public int SceneLoadRequests { get; private set; }

        /// <summary>是否已经提交正式转场；未提交时菜单必须保持可用。</summary>
        public bool SceneTransitionCommitted => _sceneLoadIssued;

        /// <summary>覆盖存档是否被玩家明确确认；取消或新流程开始时重置。</summary>
        public bool OverwriteConfirmed { get; private set; }

        /// <summary>场景加载请求事件。EditMode 断言与未来转场表现层都可订阅。</summary>
        public event Action<string> SceneLoadRequested;

        private void Awake()
        {
            if (autoFindSystems)
            {
                if (saveSystem == null) saveSystem = SaveSystem.Instance;
                if (openingController == null) openingController = FindFirstObjectByType<GameOpeningController>();
                if (customizationUI == null) customizationUI = FindFirstObjectByType<PlayerCustomizationUI>();
            }

            SuspendAutoSaveForMenu();
            Bind(saveSystem, openingController, customizationUI);
        }

        private void Start()
        {
            // UIDocument.rootVisualElement 在 Awake 阶段尚未必就绪，放到 Start 构建覆盖层。
            ShowMenu();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        /// <summary>显式绑定依赖；重复调用不会重复注册事件。</summary>
        public void Bind(
            SaveSystem save,
            GameOpeningController controller,
            PlayerCustomizationUI ui)
        {
            saveSystem = save;
            openingController = controller;
            customizationUI = ui;

            if (_subscribedController != null && !ReferenceEquals(_subscribedController, controller))
                UnsubscribeController();

            if (controller != null && !ReferenceEquals(_subscribedController, controller))
            {
                controller.FlowCompleted += OnFlowCompleted;
                _subscribedController = controller;
            }

            if (_subscribedCustomizationUi != null && !ReferenceEquals(_subscribedCustomizationUi, ui))
                UnsubscribeCustomization();

            if (ui != null && !ReferenceEquals(_subscribedCustomizationUi, ui))
            {
                ui.OnCancelled += OnCustomizationCancelled;
                _subscribedCustomizationUi = ui;
            }

            RefreshMenuState();
        }

        /// <summary>菜单停留期间不写自动槽，避免空 Current 覆盖玩家既有进度。</summary>
        public void SuspendAutoSaveForMenu()
        {
            if (saveSystem != null) saveSystem.SetAutoSaveInterval(0f);
        }

        /// <summary>显示主菜单；重复调用只刷新可用状态。</summary>
        public bool ShowMenu()
        {
            if (!BuildIfNeeded()) return false;
            _overlay.style.display = DisplayStyle.Flex;
            HideOverwritePrompt();
            RefreshMenuState();
            return true;
        }

        public void HideMenu()
        {
            if (_overlay != null) _overlay.style.display = DisplayStyle.None;
        }

        /// <summary>玩家点击「开始新游戏」。存在旧槽位时先要求显式确认覆盖。</summary>
        public void OnNewGameClicked()
        {
            LastMessage = "";
            if (_sceneLoadIssued) return;
            if (openingController == null)
            {
                LastMessage = "开局控制器尚未就绪";
                RefreshMenuState();
                return;
            }

            if (saveSystem != null && saveSystem.HasSave(0))
            {
                OverwriteConfirmed = false;
                LastMessage = OverwriteHint;
                ShowOverwritePrompt();
                RefreshMenuState();
                return;
            }

            StartNewGameCore();
        }

        /// <summary>玩家在覆盖提示里选择「确认覆盖并开始」。</summary>
        public void ConfirmOverwriteAndStartNewGame()
        {
            if (!_overwritePromptRequested) return;
            OverwriteConfirmed = true;
            HideOverwritePrompt();
            StartNewGameCore();
        }

        /// <summary>玩家取消覆盖提示：旧存档原样保留，不进入新游戏流程。</summary>
        public void CancelOverwrite()
        {
            if (!_overwritePromptRequested) return;
            OverwriteConfirmed = false;
            HideOverwritePrompt();
            LastMessage = "已保留原存档，未开始新游戏。";
            RefreshMenuState();
        }

        /// <summary>玩家点击「继续游戏」。</summary>
        public void OnContinueClicked()
        {
            LastMessage = "";
            if (_sceneLoadIssued) return;
            if (openingController == null)
            {
                LastMessage = "开局控制器尚未就绪";
                RefreshMenuState();
                return;
            }

            if (!CanContinue)
            {
                LastMessage = NoSaveHint;
                RefreshMenuState();
                return;
            }

            bool ok = openingController.BeginContinueGame();
            if (!ok)
            {
                LastMessage = string.IsNullOrEmpty(openingController.LastError)
                    ? "槽位 0 存档无法读取"
                    : openingController.LastError;
                RefreshMenuState();
            }
            // 场景是否真的可进由 OnFlowCompleted 裁定；在此之前不能隐藏菜单，否则不支持的章节会软锁。
        }

        /// <summary>玩家点击「退出游戏」。编辑器内只记录请求，不真的关闭编辑器。</summary>
        public void QuitGame()
        {
            LastMessage = "退出请求已记录。";
#if UNITY_EDITOR
            Debug.Log("[MainMenu] 编辑器环境不退出应用；仅记录退出请求。");
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// 继续游戏的正式场景映射。ch0 走已裁决的 PrologueScene；ch1 / 老档空值走 LayerSandbox；
        /// 其它章节没有正式入口时返回空串并保留待接入状态，不猜测、不加载历史测试场景。
        /// </summary>
        public static string ResolveContinueScene(SaveData data)
        {
            if (data == null) return "";
            string step = data.chapterStepId ?? "";
            if (string.Equals(data.chapterId, "ch0", StringComparison.Ordinal) ||
                step.StartsWith("prologue_", StringComparison.Ordinal))
                return PrologueScenePath;

            if (string.IsNullOrEmpty(data.chapterId) ||
                string.Equals(data.chapterId, "ch1", StringComparison.Ordinal))
                return Chapter1ScenePath;

            return "";
        }

        private void StartNewGameCore()
        {
            if (_newGameStarted || _sceneLoadIssued) return;
            _newGameStarted = true;

            SuspendAutoSaveForMenu();
            bool ok = openingController.BeginNewGame(true);
            if (!ok)
            {
                _newGameStarted = false;
                LastMessage = string.IsNullOrEmpty(openingController.LastError)
                    ? "新游戏初始化失败"
                    : openingController.LastError;
                RefreshMenuState();
                return;
            }

            HideMenu();
        }

        private void OnFlowCompleted(GameOpeningController.OpeningMode mode)
        {
            if (_sceneLoadIssued) return;

            string scene;
            if (mode == GameOpeningController.OpeningMode.NewGame)
            {
                scene = PrologueScenePath;
            }
            else
            {
                scene = ResolveContinueScene(saveSystem != null ? saveSystem.Current : null);
                if (string.IsNullOrEmpty(scene))
                {
                    LastMessage = UnsupportedChapterHint;
                    RefreshMenuState();
                    return;
                }

                // 继续游戏的数据已在主菜单读好；目标场景的 SaveStateBridge 要等场景加载后才订阅。
                if (Application.isPlaying && saveSystem != null)
                    SceneManager.sceneLoaded += OnContinueSceneLoaded;
            }

            RequestSceneLoad(scene);
        }

        private void RequestSceneLoad(string scenePath)
        {
            if (_sceneLoadIssued || string.IsNullOrEmpty(scenePath)) return;
            _sceneLoadIssued = true;
            LastRequestedScene = scenePath;
            SceneLoadRequests++;

            if (saveSystem != null) saveSystem.SetAutoSaveInterval(defaultAutoSaveInterval);
            HideMenu();
            SceneLoadRequested?.Invoke(scenePath);

            // EditMode 下 Application.isPlaying=false：只记录请求，不切换真实场景。
            // 运行时按场景名加载，与 PrologueExitController / WorldStackDirector 的既有口径一致。
            if (Application.isPlaying)
                SceneManager.LoadScene(System.IO.Path.GetFileNameWithoutExtension(scenePath));
        }

        private void OnContinueSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnContinueSceneLoaded;
            saveSystem?.ReapplyLoadedStateForScene();
        }

        private void ShowOverwritePrompt()
        {
            _overwritePromptRequested = true;
            if (!BuildIfNeeded()) return;
            _overwritePrompt.style.display = DisplayStyle.Flex;
        }

        private void HideOverwritePrompt()
        {
            _overwritePromptRequested = false;
            if (_overwritePrompt != null) _overwritePrompt.style.display = DisplayStyle.None;
        }

        private void RefreshMenuState()
        {
            if (_continueButton != null) _continueButton.SetEnabled(CanContinue);
            if (_hintLabel != null)
                _hintLabel.text = string.IsNullOrEmpty(LastMessage) ? ContinueHint : LastMessage;
        }

        private bool BuildIfNeeded()
        {
            if (_overlay != null) return true;

            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = FindFirstObjectByType<UIDocument>();
            if (_doc == null)
            {
                Debug.LogWarning("[MainMenu] 场景里没有 UIDocument；菜单逻辑可用，但覆盖层不显示。");
                return false;
            }

            VisualElement root = _doc.rootVisualElement;
            if (root == null) return false;

            _overlay = new VisualElement { name = "main-menu-overlay" };
            _overlay.style.position = Position.Absolute;
            _overlay.style.top = 0;
            _overlay.style.left = 0;
            _overlay.style.right = 0;
            _overlay.style.bottom = 0;
            _overlay.style.paddingLeft = Length.Percent(8);
            _overlay.style.paddingRight = Length.Percent(8);
            _overlay.style.paddingTop = Length.Percent(8);
            _overlay.style.paddingBottom = Length.Percent(8);
            _overlay.style.backgroundColor = new StyleColor(new Color(0.17f, 0.16f, 0.22f, 1f));
            _overlay.style.alignItems = Align.Center;
            _overlay.style.justifyContent = Justify.Center;
            _overlay.style.display = DisplayStyle.None;

            _overlay.Add(BuildTitle(L.Get("UI_MAIN_MENU_TITLE", "明日神明"), 34, new Color(0.97f, 0.93f, 0.86f)));
            _overlay.Add(BuildTitle(L.Get("UI_MAIN_MENU_SUBTITLE", "Tomorrow's Gods"), 18, new Color(0.93f, 0.87f, 0.74f)));
            _overlay.Add(BuildTitle(PlaceholderLabel, 13, new Color(0.72f, 0.70f, 0.68f)));

            _hintLabel = new Label { name = "main-menu-hint" };
            _hintLabel.style.whiteSpace = WhiteSpace.Normal;
            _hintLabel.style.marginTop = 18;
            _hintLabel.style.color = new StyleColor(new Color(0.93f, 0.87f, 0.74f));
            _overlay.Add(_hintLabel);

            var actions = new VisualElement { name = "main-menu-actions" };
            actions.style.marginTop = 20;
            actions.style.alignItems = Align.Center;

            actions.Add(new Button(OnNewGameClicked)
            {
                name = "main-menu-new-game",
                text = L.Get("UI_MAIN_MENU_NEW_GAME", "开始新游戏")
            });
            _continueButton = new Button(OnContinueClicked)
            {
                name = "main-menu-continue",
                text = L.Get("UI_MAIN_MENU_CONTINUE", "继续游戏")
            };
            actions.Add(_continueButton);
            actions.Add(new Button(QuitGame)
            {
                name = "main-menu-quit",
                text = L.Get("UI_MAIN_MENU_QUIT", "退出游戏")
            });
            _overlay.Add(actions);

            _overwritePrompt = BuildOverwritePrompt();
            _overlay.Add(_overwritePrompt);

            root.Add(_overlay);
            return true;
        }

        private VisualElement BuildOverwritePrompt()
        {
            var prompt = new VisualElement { name = "main-menu-overwrite-prompt" };
            prompt.style.position = Position.Absolute;
            prompt.style.top = 0;
            prompt.style.left = 0;
            prompt.style.right = 0;
            prompt.style.bottom = 0;
            prompt.style.paddingLeft = Length.Percent(10);
            prompt.style.paddingRight = Length.Percent(10);
            prompt.style.paddingTop = Length.Percent(10);
            prompt.style.paddingBottom = Length.Percent(10);
            prompt.style.backgroundColor = new StyleColor(new Color(0.12f, 0.11f, 0.16f, 0.96f));
            prompt.style.alignItems = Align.Center;
            prompt.style.justifyContent = Justify.Center;
            prompt.style.display = DisplayStyle.None;

            var message = new Label(L.Get(
                "UI_MAIN_MENU_OVERWRITE_WARNING",
                "槽位 0 已有存档。开始新游戏并在自定义确认后，会覆盖该槽位；旧存档不会被删除。"))
            {
                name = "main-menu-overwrite-message"
            };
            message.style.whiteSpace = WhiteSpace.Normal;
            message.style.color = new StyleColor(new Color(0.97f, 0.93f, 0.86f));
            prompt.Add(message);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginTop = 18;
            row.Add(new Button(ConfirmOverwriteAndStartNewGame)
            {
                name = "main-menu-overwrite-confirm",
                text = L.Get("UI_MAIN_MENU_OVERWRITE_CONFIRM", "确认覆盖并开始")
            });
            row.Add(new Button(CancelOverwrite)
            {
                name = "main-menu-overwrite-cancel",
                text = L.Get("UI_MAIN_MENU_OVERWRITE_CANCEL", "返回")
            });
            prompt.Add(row);
            return prompt;
        }

        private static Label BuildTitle(string text, int fontSize, Color color)
        {
            var label = new Label(text);
            label.style.fontSize = fontSize;
            label.style.color = new StyleColor(color);
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        private void Unsubscribe()
        {
            UnsubscribeController();
            UnsubscribeCustomization();
        }

        private void UnsubscribeController()
        {
            if (_subscribedController == null) return;
            _subscribedController.FlowCompleted -= OnFlowCompleted;
            _subscribedController = null;
        }

        private void UnsubscribeCustomization()
        {
            if (_subscribedCustomizationUi == null) return;
            _subscribedCustomizationUi.OnCancelled -= OnCustomizationCancelled;
            _subscribedCustomizationUi = null;
        }

        private void OnCustomizationCancelled()
        {
            if (_sceneLoadIssued) return;
            _newGameStarted = false;
            OverwriteConfirmed = false;
            LastMessage = "已取消自定义，未开始新游戏。";
            ShowMenu();
            RefreshMenuState();
        }
    }
}
