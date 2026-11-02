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
        /// <summary>
        /// Demo 感谢屏上的反馈问卷链接。【P6】
        ///
        /// 【改这里就够了】改完重跑一次「创建双层灰盒场景」，链接会写进场景里的
        /// DemoEndScreen 组件；之后也可以在 Inspector 上直接改，不必重新编译。
        /// 留空则感谢屏只显示邮箱、不显示问卷按钮（不会报错，也不会显示死链）。
        /// </summary>
        internal const string DefaultFeedbackUrl = "";

        /// <summary>Demo 感谢屏上的备用联系方式。</summary>
        internal const string DefaultContactEmail = "";

        /// <summary>在<b>当前活动场景</b>里装配追踪条、按键提示与感谢屏。</summary>
        internal static void Build(PanelSettings panelSettings)
        {
            BuildQuest(panelSettings);
            BuildPrompt(panelSettings);
            BuildDustMeter(panelSettings);
            BuildEndScreen(panelSettings);
        }

        /// <summary>
        /// 心尘条（HUD）。常驻装配，但组件自己会在"不在映界 / 没有 DustSystem"时隐藏。
        ///
        /// 【为什么碎片世界也装】
        /// 装配器要的是"要么都装要么都不装"的一致性（见类注释）。
        /// 该不该显示是运行时的判断，交给组件自己按世界层与 DustSystem 有无决定 ——
        /// 把"这个场景要不要放"写进 Setup 的条件分支，迟早会漏一个场景。
        /// </summary>
        private static void BuildDustMeter(PanelSettings panelSettings)
        {
            var go = new GameObject("DustMeterUI");
            var doc = go.AddComponent<UIDocument>();
            Assign(doc, panelSettings, "心尘条");

            var ui = go.AddComponent<DustMeterUI>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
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

        /// <summary>
        /// 感谢屏：平时完全不可见，只在第一章通关后由 Chapter1Director 唤起。
        /// 与追踪条同批装配，避免"通关了才发现这个场景忘了放感谢屏"。
        /// </summary>
        private static void BuildEndScreen(PanelSettings panelSettings)
        {
            var go = new GameObject("DemoEndScreen");
            var doc = go.AddComponent<UIDocument>();
            Assign(doc, panelSettings, "感谢屏");

            var ui = go.AddComponent<DemoEndScreen>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            SetString(so, "feedbackUrl", DefaultFeedbackUrl);
            SetString(so, "contactEmail", DefaultContactEmail);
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

        private static void SetString(SerializedObject so, string field, string value)
        {
            var p = so.FindProperty(field);
            if (p == null)
            {
                Debug.LogWarning($"[Setup] {so.targetObject.name} 上没有字段 {field}，跳过赋值。");
                return;
            }

            p.stringValue = value ?? string.Empty;
        }
    }
}
