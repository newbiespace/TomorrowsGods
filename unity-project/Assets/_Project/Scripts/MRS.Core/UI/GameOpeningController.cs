using System;
using MRS.Core.Chapter;
using MRS.Core.Save;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 开局流程控制器（TG-DEV-08 / WP-C）。
    ///
    /// 【正式入口状态：PENDING_DESIGN】
    /// UI-01 §1 已设计「主菜单 → 继续游戏 / 开始新游戏」，CHAR-01 §4 已规定「开始新游戏 →
    /// S1–S4 自定义 → 序章」，但当前工程没有主菜单场景，Build Settings 首场景仍是
    /// LayerSandbox.unity。本组件因此不自动挂到任何场景、不加载场景、不改 Build Settings，
    /// 只提供可复用、可测试的新游戏/继续游戏入口状态机，等待主菜单裁决后挂载。
    ///
    /// 【本轮边界】不重复实现 DEV-07 的输入校验、持久化与占位符引擎；只负责触发时机、
    /// 回显、写盘前后流程推进与事件幂等。
    /// </summary>
    [AddComponentMenu("MRS/UI/Game Opening Controller")]
    [DisallowMultipleComponent]
    public class GameOpeningController : MonoBehaviour
    {
        /// <summary>正式入口挂载状态。未裁决前不得宣称已接入正式主菜单。</summary>
        public const string EntryBindingStatus = "PENDING_DESIGN";

        /// <summary>当前正式首场景，仅作契约记录；本组件不负责加载它。</summary>
        public const string FormalEntryScene = "Assets/_Project/Scenes/LayerSandbox.unity";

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
