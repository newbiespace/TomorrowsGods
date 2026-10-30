using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// HUD 的场景装配：任务追踪条 + 按键提示气泡。【P5 体验打磨】
    ///
    /// 【为什么两个 UI 合成一个装配器】
    /// 它们是一对：追踪条说"要干嘛"，气泡说"怎么干"。
    /// 分成两个文件的结果是"这个场景有追踪条没气泡"—— 而这种不一致
    /// 只有在朋友试玩、站在 NPC 前等半天时才被发现。一个入口，要么都装，要么都不装。
    ///
    /// 【为什么每个 UI 独占一个 UIDocument】
    /// UI Toolkit 一个 UIDocument 对应一棵视觉树；两个组件共用一棵树会互相抢
    /// rootVisualElement 的布局与排序。工程里对话/存档/手账/共鸣都各自一个，
    /// 这里沿用同一套已验证的做法。
    /// </summary>
    internal static class SetupHudUi
    {
        /// <summary>在<b>当前活动场景</b>里装配追踪条与按键提示。</summary>
        internal static void Build(PanelSettings panelSettings)
        {
            BuildQuest(panelSettings);
            BuildPrompt(panelSettings);
        }

        private static void BuildQuest(PanelSettings panelSettings)
        {
            var go = new GameObject("QuestTrackerUI");
            var doc = go.AddComponent<UIDocument>();
            Assign(doc, panelSettings, "任务追踪条");

            var ui = go.AddComponent<QuestTrackerUI>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
        }

        private static void BuildPrompt(PanelSettings panelSettings)
        {
            var go = new GameObject("InteractPromptUI");
            var doc = go.AddComponent<UIDocument>();
            Assign(doc, panelSettings, "按键提示气泡");

            var ui = go.AddComponent<InteractPromptUI>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
        }

        private static void Assign(UIDocument doc, PanelSettings panelSettings, string label)
        {
            if (panelSettings == null)
            {
                Debug.LogWarning($"[Setup] {label} 没有拿到 PanelSettings，运行时会自行兜底。");
                return;
            }

            if (!SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
                Debug.LogWarning($"[Setup] {label} 的 PanelSettings 首次挂载未生效，落盘前由最终门禁重试。");
        }
    }
}
