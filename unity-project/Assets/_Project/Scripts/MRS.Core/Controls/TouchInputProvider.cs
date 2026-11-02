using System;
using UnityEngine;

namespace MRS.Core.Controls
{
    /// <summary>
    /// 移动端触屏输入提供方（【预留位】，当前为占位实现）。
    ///
    /// 【为什么现在就建它】
    /// 高层要求"移动端不能是死路"。把它作为 IInputProvider 的具体实现预留，
    /// 等于把"触屏方案 + 触屏提示文案 + 触屏确认语义"的接入点一次性钉死；
    /// 将来做真触屏时只需填实下面标 TODO 的几处，GameInput.Provider 一行切换即可，
    /// 所有 UI 提示（按 E → 轻触）、所有 ConfirmPressed 调用方都自动跟着变，
    /// 不需要回头改任何一个消费方。
    ///
    /// 【当前行为（占位）】
    ///  · Scheme 固定返回 Touch（在非触屏平台也不会被误选，因为 GameInput 默认用 LegacyInputProvider，
    ///    只有显式 GameInput.Provider = new TouchInputProvider() 才会启用）。
    ///  · 所有 Confirm/Back/Menu… 默认 false、导航 0、TapPressed false。
    ///    即：现在挂上它游戏在手机上"按了没反应"——这是预期，因为我们尚未接入屏幕点按映射。
    ///    架构已通，差的只是把屏幕坐标命中可交互物 → TapPressed/ConfirmPressed 的那层（未来工作）。
    /// </summary>
    public sealed class TouchInputProvider : IInputProvider
    {
        public InputScheme Scheme => InputScheme.Touch;

        // TODO(移动端): 接入 UI Toolkit 的 PointerDownEvent / IPointerDownHandler，
        // 当点按命中可交互物或屏幕任意处时，把对应语义置位并维持一帧 wasPressed 语义。
        public bool ConfirmPressed => false;
        public bool ConfirmHeld => false;
        public bool BackPressed => false;
        public bool BackHeld => false;
        public bool MenuPressed => false;
        public bool CodexPressed => false;
        public bool LayerSwitchPressed => false;

        // TODO(移动端): 由滑动手势驱动；当前直接返回 0（无导航）。
        public int VerticalNavDelta => 0;
        public int HorizontalNavDelta => 0;
        public int ShoulderNavDelta => 0;

        // TODO(移动端): 屏幕点按的"这一帧刚按下"边沿。
        public bool TapPressed => false;
    }
}
