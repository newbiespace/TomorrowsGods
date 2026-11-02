using System;

namespace MRS.Core.Controls
{
    /// <summary>
    /// 输入提供方抽象：把"这一帧的输入状态"从具体设备（键鼠 / 手柄 / 触屏）彻底解耦。
    ///
    /// 【为什么需要它】
    /// 之前 GameInput 是静态类，内部直接轮询 Keyboard.current / Gamepad.current，
    /// 没有任何触屏通路 —— 一旦上移动端，Confirm/Back 永远 false，是结构性死路。
    /// 抽出 IInputProvider 后，调用方只认这套契约，设备差异被封在提供方内部：
    ///  · <see cref="LegacyInputProvider"/> —— 键鼠 + 手柄（当前默认）。
    ///  · <see cref="TouchInputProvider"/> —— 移动端触屏（已预留，目前是占位实现）。
    ///
    /// 【GameInput 是门面不是另一套抽象】
    /// GameInput 仍是对外唯一的静态入口，内部委托给"当前激活的 IInputProvider"。
    /// 调用方（InteractPromptUI / DialogueUI / CodexUI …）完全不用改，
    /// 将来切到触屏只需 GameInput.Provider = new TouchInputProvider()。
    /// </summary>
    public interface IInputProvider
    {
        /// <summary>当前输入方案。调用方只读；切换由提供方内部按"这一帧谁动了"判定。</summary>
        InputScheme Scheme { get; }

        /// <summary>A（南键）/ 轻触：交互 / 确认。</summary>
        bool ConfirmPressed { get; }

        /// <summary>A（南键）按住（对话长按跳过已读）。</summary>
        bool ConfirmHeld { get; }

        /// <summary>B（东键）：推进对话 / 返回 / 关闭。</summary>
        bool BackPressed { get; }

        /// <summary>B（东键）按住。</summary>
        bool BackHeld { get; }

        /// <summary>Start：呼出 / 关闭存档菜单。</summary>
        bool MenuPressed { get; }

        /// <summary>Y（北键）：呼出 / 关闭手账。</summary>
        bool CodexPressed { get; }

        /// <summary>X（西键）：切层。</summary>
        bool LayerSwitchPressed { get; }

        /// <summary>纵向导航增量：-1 上 / +1 下 / 0 无。</summary>
        int VerticalNavDelta { get; }

        /// <summary>横向导航增量：-1 左 / +1 右 / 0 无。</summary>
        int HorizontalNavDelta { get; }

        /// <summary>肩键翻页增量：-1 LB / +1 RB / 0 无。</summary>
        int ShoulderNavDelta { get; }

        /// <summary>触屏点按（未来由 TouchInputProvider 提供；键鼠 / 手柄恒为 false）。</summary>
        bool TapPressed { get; }
    }
}
