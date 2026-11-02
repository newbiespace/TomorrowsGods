using UnityEngine;
using UnityEngine.InputSystem;
using MRS.Core.Controls;

namespace MRS.Core.World
{
    /// <summary>
    /// 按 T 键在现实 / 映界之间切换（P2 灰盒验证用）。
    ///
    /// 【为什么切换入口要单独成一个组件】
    /// 按 T 只是**测试入口**，不是玩法本身。正式流程里切层应当来自剧情节点、道具或特定地点，
    /// 那些入口各自有不同的条件与演出。把它做成独立组件，
    /// 将来删掉这个 GameObject 就能彻底拿掉调试入口，不会在正式代码里留下"测试后门"。
    ///
    /// 【防线】
    /// 1. InputLock 锁着（对话中 / 过场中）不响应 —— 否则玩家能在对话中途把世界切走；
    /// 2. 正在过渡中不响应 —— 否则连按 T 会让 blend 目标反复横跳，画面抽搐；
    /// 3. 没有 WorldStateDirector 时只告警一次 —— 每帧刷屏会把真正有用的日志淹掉。
    /// </summary>
    [DisallowMultipleComponent]
    public class LayerSwitchInput : MonoBehaviour
    {
        [Header("按键")]
        [Tooltip("切换键。灰盒阶段用 T")]
        [SerializeField] private Key toggleKey = Key.T;

        [Header("切换")]
        [Tooltip("true = 来回切换；false = 每次都跳到固定层")]
        [SerializeField] private bool toggleMode = true;

        [SerializeField] private WorldLayer fixedTarget = WorldLayer.Reflectia;

        [Tooltip("切换前是否请求存档。SaveSystem 会把这个请求落到最近使用的槽位")]
        [SerializeField] private bool requestSave = true;

        [Header("调试")]
        [SerializeField] private bool logSwitch = true;

        private bool _warnedNoDirector;

        private void Update()
        {
            if (InputLock.IsLocked) return;

            var kb = Keyboard.current;
            bool pressed = false;

            if (kb != null)
            {
                var control = kb[toggleKey];
                pressed = control != null && control.wasPressedThisFrame;
            }

            // 手柄 X（西键）= T 的等价物。这条链路必须有手柄出路：
            // 心尘醒来的提示文案承诺了「按 T 可以再沉进去」，
            // Steam Deck 玩家没有键盘，承诺就落空了。
            // X 而不是 Y：Y 已被手账占用（UI-01 §1）。
            if (!pressed) pressed = GameInput.LayerSwitchPressed;
            if (!pressed) return;

            var director = WorldStateDirector.Instance;
            if (director == null)
            {
                if (!_warnedNoDirector)
                {
                    _warnedNoDirector = true;
                    Debug.LogWarning(
                        "[层切换] 场景里没有 WorldStateDirector，无法切换世界层。", this);
                }
                return;
            }

            // 过渡中再按一次会让混合目标反复横跳，表现为画面抽搐
            if (director.IsTransitioning) return;

            var target = toggleMode
                ? director.CurrentLayer == WorldLayer.Surface
                    ? WorldLayer.Reflectia
                    : WorldLayer.Surface
                : fixedTarget;

            if (logSwitch)
                Debug.Log($"[层切换] {director.CurrentLayer} → {target}");

            director.SetLayer(target, requestSave);
        }
    }
}
