using System;
using MRS.Core.Chapter;
using MRS.Core.Save;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 开局流程控制器（TG-DEV-08 / WP-C）。
    ///
    /// 【正式入口状态：BOUND_TO_MAIN_MENU】
    /// UI-01 §1 的最小菜单（开始新游戏 / 继续游戏 / 退出游戏）已由 TG-DEV-09 落地为
    /// MainMenu.unity，并成为 Build Settings 启动场景。CHAR-01 §4 的 S1–S4 自定义流程继续由
    /// PlayerCustomizationUI 承担；本组件挂载在主菜单，负责内存初始化、回显、写盘时机与事件幂等。
    /// 场景加载不在这里做，由 MainMenuUI 订阅 FlowCompleted 后按正式章节入口路由。
    ///
    /// 【本轮边界】不重复实现 DEV-07 的输入校验、持久化与占位符引擎；只负责触发时机、
    /// 回显、写盘前后流程推进与事件幂等。
    /// </summary>
    [AddComponentMenu("MRS/UI/Game Opening Controller")]
    [DisallowMultipleComponent]
    public class GameOpeningController : MonoBehaviour
    {
        /// <summary>正式入口挂载状态。主菜单已由 TG-DEV-09 接入并成为启动场景。</summary>
        public const string EntryBindingStatus = "BOUND_TO_MAIN_MENU";

        /// <summary>正式启动场景；本组件不负责加载它。</summary>
        public const string FormalEntryScene = MainMenuUI.MainMenuScenePath;

        /// <summary>新游戏完成自定义后进入的正式序章场景（ch0，2026-11-17 用户裁决）。</summary>
        public const string PrologueEntryScene = MainMenuUI.PrologueScenePath;

        /// <summary>继续第一章时进入的正式场景。</summary>
        public const string Chapter1EntryScene = MainMenuUI.Chapter1ScenePath;

        /// <summary>新游戏首档必须落在新游戏实际进入的正式章节，否则再次继续会跳到 ch1。</summary>
        public const string NewGameChapterId = "ch0";
        public const string NewGameStepId = "prologue_arrive";

        public enum OpeningMode
        {
            None,
            NewGame,
            ContinueGame,
        }

        [SerializeField] private SaveSystem saveSystem;
        [SerializeField] private PlayerCustomizationUI customizationUI;
        [SerializeField] private bool autoFindSystems = true;

        private bool _subscribed;
        private PlayerCustomizationUI _subscribedUi;
        private bool _completionSent;

        public OpeningMode CurrentMode { get; private set; } = OpeningMode.None;
        public bool IsFlowActive { get; private set; }
        public string LastError { get; private set; } = "";

        /// <summary>已请求显示自定义界面（即使场景没有 UIDocument，请求本身也已发生）。</summary>
        public event Action CustomizationRequested;

        /// <summary>开局流程完成且只触发一次。参数区分新游戏与继续游戏。</summary>
        public event Action<OpeningMode> FlowCompleted;

        private void Awake()
        {
            if (autoFindSystems)
            {
                if (saveSystem == null) saveSystem = SaveSystem.Instance;
                if (customizationUI == null) customizationUI = FindFirstObjectByType<PlayerCustomizationUI>();
            }
            Subscribe(customizationUI);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        /// <summary>显式绑定依赖；重复调用不会重复注册事件。</summary>
        public void Bind(SaveSystem save, PlayerCustomizationUI ui)
        {
            saveSystem = save;
            customizationUI = ui;
            Subscribe(ui);
        }

        /// <summary>
        /// 开始新游戏：只重置内存状态与章节进度，不删除也不覆盖任何已保存槽位。
        /// 默认请求自定义界面；玩家确认/跳过后再推进，取消则停留在界面。
        /// </summary>
        public bool BeginNewGame(bool showCustomization = true)
        {
            LastError = "";
            if (saveSystem == null)
            {
                LastError = "存档系统尚未就绪";
                return false;
            }

            CurrentMode = OpeningMode.NewGame;
            IsFlowActive = true;
            _completionSent = false;

            saveSystem.PrepareNewGame();
            // TC-09 审查 H1：S4 确认会立即把这个内存状态写进 slot 0。
            // 若不登记 ch0 首步，"继续游戏"会把新档误判成 ch1 并跳过整段序章。
            saveSystem.Current.chapterId = NewGameChapterId;
            saveSystem.Current.chapterStepId = NewGameStepId;
            Chapter1Director.ResetProgress();

            if (customizationUI != null) customizationUI.BindSave(saveSystem);
            if (showCustomization) return RequestCustomization();

            CompleteFlow();
            return true;
        }

        /// <summary>
        /// 继续游戏：只读加载槽位 0 并回显已有主角配置；不显示自定义界面、不写盘。
        /// 槽位 0 是玩家手动存档，AutoSlotIndex 另算，本方法不会碰自动槽。
        /// </summary>
        public bool BeginContinueGame()
        {
            LastError = "";
            if (saveSystem == null)
            {
                LastError = "存档系统尚未就绪";
                return false;
            }

            CurrentMode = OpeningMode.ContinueGame;
            IsFlowActive = true;
            _completionSent = false;

            if (!saveSystem.Load(0))
            {
                LastError = "槽位 0 没有可读取的存档";
                IsFlowActive = false;
                return false;
            }

            Chapter1Director.RestoreStep(saveSystem.Current.chapterStepId);
            if (customizationUI != null)
            {
                customizationUI.BindSave(saveSystem);
                customizationUI.LoadFromSaved();
            }
            CompleteFlow();
            return true;
        }

        /// <summary>请求显示自定义界面；重复请求只回显数据，不修改存档。</summary>
        public bool RequestCustomization()
        {
            if (!IsFlowActive || CurrentMode != OpeningMode.NewGame)
            {
                LastError = "当前没有正在进行的新游戏流程";
                return false;
            }

            if (customizationUI != null)
            {
                customizationUI.BindSave(saveSystem);
                customizationUI.LoadFromSaved();
                customizationUI.Show();
            }
            CustomizationRequested?.Invoke();
            return true;
        }

        private void OnCustomizationConfirmed()
        {
            if (!IsFlowActive) return; // UI 仍可独立编辑配置；已结束的开局流程不重复推进。
            CompleteFlow();
        }

        private void OnCustomizationSkipped()
        {
            if (!IsFlowActive) return;
            CompleteFlow();
        }

        private void OnCustomizationCancelled()
        {
            // 取消只表示「返回修改」：草稿已由 UI 回滚，流程保持活动且不写盘、不推进。
        }

        private void CompleteFlow()
        {
            if (_completionSent) return;
            _completionSent = true;
            IsFlowActive = false;
            FlowCompleted?.Invoke(CurrentMode);
        }

        private void Subscribe(PlayerCustomizationUI ui)
        {
            if (_subscribed && ReferenceEquals(_subscribedUi, ui)) return;
            Unsubscribe();

            _subscribedUi = ui;
            if (ui == null) return;
            ui.OnConfirmed += OnCustomizationConfirmed;
            ui.OnCancelled += OnCustomizationCancelled;
            ui.OnSkipped += OnCustomizationSkipped;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || _subscribedUi == null) return;
            _subscribedUi.OnConfirmed -= OnCustomizationConfirmed;
            _subscribedUi.OnCancelled -= OnCustomizationCancelled;
            _subscribedUi.OnSkipped -= OnCustomizationSkipped;
            _subscribedUi = null;
            _subscribed = false;
        }
    }
}
