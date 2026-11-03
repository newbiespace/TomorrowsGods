using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;
using MRS.Core.Save;
using MRS.Core.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 存档 UI 的场景装配。【P1】
    ///
    /// 【为什么单独一个文件，而不是塞进两个生成器里各写一遍】
    /// 灰盒场景与双层场景都要挂这套东西。复制两份的下场是：
    /// 修了一边的接线，另一边悄悄落后 —— 而「存档 UI 在这个场景能用、在那个场景点不动」
    /// 是极难联想到接线不一致的问题。
    ///
    /// 【为什么必须建 EventSystem】
    /// UI Toolkit 的按钮点击要靠 EventSystem 路由指针事件。
    /// 工程此前从未建过它（对话 UI 全靠键盘推进，所以一直没暴露），
    /// 存档菜单是要用鼠标点的，缺了它就会「菜单画出来了，但点了没反应」。
    /// 【为什么它是 internal】
    /// <see cref="SetupDialogueScene"/> 也要建同一个东西：对话 UI 的「点击对话框推进」
    /// 与「点击灰显选项抖动」同样依赖指针事件路由。两处各写一份等于把同一个 bug 修两遍。
    /// </summary>
    internal static class SetupSaveUi
    {
        /// <summary>
        /// 在<b>当前活动场景</b>里装配存档菜单、提示条与状态桥接层。
        /// </summary>
        internal static void Build(PanelSettings panelSettings, string chapterId, int gameDay)
        {
            EnsureEventSystem();

            // ---- 存档菜单 ----
            var menuGo = new GameObject("SaveMenu");
            var doc = menuGo.AddComponent<UIDocument>();
            if (panelSettings != null
                && !SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
            {
                Debug.LogWarning("[Setup] 存档菜单的 UIDocument 未能挂上 PanelSettings，运行时会自动兜底。");
            }

            var menu = menuGo.AddComponent<SaveMenuUI>();
            var menuSo = new SerializedObject(menu);
            SetupDialogueScene.SetRef(menuSo, "fallbackPanelSettings", panelSettings);
            menuSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- 状态桥接层 ----
            // 没有它，存档里不会有玩家位置与当前层：SaveData 有这些字段，但无人写入。
            var bridgeGo = new GameObject("SaveBridge");
            var bridge = bridgeGo.AddComponent<SaveStateBridge>();
            var bridgeSo = new SerializedObject(bridge);
            SetString(bridgeSo, "chapterId", chapterId);
            SetInt(bridgeSo, "gameDay", gameDay);
            // areaId 留空 → 运行取当前场景名，不必让生成器猜
            SetString(bridgeSo, "areaId", string.Empty);
            bridgeSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(menuGo);
            EditorUtility.SetDirty(bridgeGo);
        }

        internal static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            // 工程是纯 Input System 后端（ProjectSettings.activeInputHandler = 1），
            // 必须配 InputSystemUIInputModule；挂旧输入模块会直接收不到任何事件。
            go.AddComponent<InputSystemUIInputModule>();

            Debug.Log("[Setup] 已创建 EventSystem（UI Toolkit 的指针点击要靠它路由）。");
        }

        private static void SetString(SerializedObject so, string fieldName, string value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogWarning($"[Setup] {so.targetObject} 上没有字段 {fieldName}，跳过赋值。");
                return;
            }
            prop.stringValue = value ?? string.Empty;
        }

        private static void SetInt(SerializedObject so, string fieldName, int value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogWarning($"[Setup] {so.targetObject} 上没有字段 {fieldName}，跳过赋值。");
                return;
            }
            prop.intValue = value;
        }
    }
}
