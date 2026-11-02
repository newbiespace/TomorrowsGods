using UnityEditor;
using UnityEngine;
using MRS.Core.UI;

namespace MRS.EditorTools
{
    /// <summary>
    /// 开发者控制台的编辑器侧辅助：【进入 Play 时自动聚焦 Game 视图】。
    ///
    /// 【为什么需要它】
    /// 工程是纯 Input System 后端（activeInputHandler = 1）。运行时的键盘输入（~ 开关控制台）
    /// 与 UI Toolkit 输入框的打字，都只在 <b>Game 视图获得焦点</b>时才被 Input System / UI Toolkit 接收。
    ///
    /// 平时点 Play 会自动聚焦 Game 视图，一切正常；
    /// 但若在 Hierarchy 里选中了 DebugConsole 物体再点 Play，焦点会停在 Hierarchy/Inspector，
    /// Game 视图没拿到焦点 —— 于是 ~ 唤不出控制台、输入框也收不到按键（表现为"选中物体就开不了"）。
    ///
    /// 本辅助在进入 Play 时，若场景里存在 DebugConsole，就把 Game 视图抢回焦点，
    /// 让「选中物体也能直接按 ~ 开控制台、能打字」成立。无 DebugConsole 时完全不干预。
    /// </summary>
    [InitializeOnLoad]
    internal static class DebugConsolePlayFocus
    {
        static DebugConsolePlayFocus()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            if (Object.FindFirstObjectByType<DebugConsoleUI>() == null) return;

            var game = FindGameView();
            if (game != null) game.Focus();
        }

        private static EditorWindow FindGameView()
        {
            foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                var t = w.titleContent.text;
                if (t == "Game" || t == "游戏") return w;
            }
            return null;
        }
    }
}
