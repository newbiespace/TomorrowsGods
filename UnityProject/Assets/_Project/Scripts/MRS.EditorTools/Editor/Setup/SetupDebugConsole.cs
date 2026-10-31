using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键在<b>当前活动场景</b>里添加开发者控制台（Debug Console）。【任务 F 后配套】
    ///
    /// 【为什么单独一个文件】
    /// 与 SetupHudUi / SetupSaveUi 同构：UI 的装配集中在一处，避免"这个场景有控制台那个没有"。
    ///
    /// 【为什么"没有才加，不重复"】
    /// 控制台的消费方（give/jump/setdust）都是单例式读取；更重要的是 Update 里对 ~ 键的轮询，
    /// 多挂一份就会出现两个实例竞争同一个按键、开关行为不可预期。所以先探活：
    /// 场景里已有就选中并提示，绝不新增第二个。
    ///
    /// 【为什么自备 UIDocument】
    /// 工程里对话/存档/手账/HUD 都各自独占一个 UIDocument（见 SetupHudUi 注释），
    /// 共用一棵树会互相抢 rootVisualElement 的布局与排序。这里沿用同一套已验证做法。
    /// </summary>
    internal static class SetupDebugConsole
    {
        [MenuItem("MRS/工具/添加开发者控制台", priority = 1060)]
        public static void Add()
        {
            // —— 探活：场景里已有就不重复加 ——
            var existing = Object.FindFirstObjectByType<DebugConsoleUI>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Setup] 场景里已有开发者控制台（" + existing.name + "），未重复添加。");
                return;
            }

            // —— 拿 PanelSettings（没它控制台不会渲染，属本项目最难查的"全空白"失败）——
            var panel = SetupDialogueScene.ResolvePanelSettings();
            if (panel == null)
            {
                EditorUtility.DisplayDialog(
                    "无法添加开发者控制台",
                    "工程内找不到可用的 PanelSettings。\n请先执行「MRS/工程配置/创建对话测试场景」，" +
                    "或直接新建一个 Panel Settings Asset 后重试。",
                    "好");
                return;
            }

            // —— 建对象：自备 UIDocument（与 DustMeterUI / QuestTrackerUI 同构）——
            var go = new GameObject("DebugConsole");
            var doc = go.AddComponent<UIDocument>();
            if (!SetupDialogueScene.AssignPanelSettings(doc, panel))
                Debug.LogWarning("[Setup] PanelSettings 首次挂载未生效，保存前由最终门禁重试。");

            var ui = go.AddComponent<DebugConsoleUI>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panel);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
            Selection.activeGameObject = go;

            // 落盘前的最终门禁：保证新建的 UIDocument 真的挂上了 PanelSettings。
            SetupDialogueScene.EnsureScenePanelSettings();

            Debug.Log("[Setup] 已添加开发者控制台（DebugConsole）。按 ~ 呼出，输入 help 查看指令。");
        }
    }
}
