using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键在<b>当前活动场景</b>里添加实时性能面板（Performance Profiler UI）。【任务 G 配套】
    ///
    /// 与 SetupDebugConsole 同构：先探活、不重复添加；自备 UIDocument，复用场景 PanelSettings。
    /// 面板本身只读、不暂停游戏，组件多挂一份也只是多一个观察窗口，不会像控制台那样竞争按键，
    /// 但依旧遵循"没有才加"的纪律，保持场景整洁。
    /// </summary>
    internal static class SetupPerfProfiler
    {
        [MenuItem("MRS/工具/添加性能基准面板", priority = 1061)]
        public static void Add()
        {
            var existing = Object.FindFirstObjectByType<PerformanceProfilerUI>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Setup] 场景里已有性能基准面板（" + existing.name + "），未重复添加。");
                return;
            }

            var panel = SetupDialogueScene.ResolvePanelSettings();
            if (panel == null)
            {
                EditorUtility.DisplayDialog(
                    "无法添加性能基准面板",
                    "工程内找不到可用的 PanelSettings。\n请先执行「MRS/工程配置/创建对话测试场景」，" +
                    "或直接新建一个 Panel Settings Asset 后重试。",
                    "好");
                return;
            }

            var go = new GameObject("PerformanceProfiler");
            var doc = go.AddComponent<UIDocument>();
            if (!SetupDialogueScene.AssignPanelSettings(doc, panel))
                Debug.LogWarning("[Setup] PanelSettings 首次挂载未生效，保存前由最终门禁重试。");

            go.AddComponent<PerformanceProfilerUI>();

            EditorUtility.SetDirty(go);
            Selection.activeGameObject = go;

            SetupDialogueScene.EnsureScenePanelSettings();

            Debug.Log("[Setup] 已添加性能基准面板（PerformanceProfiler）。按 F1 呼出，显示 FPS / Draw Calls / Mono 堆 / 当前世界层。");
        }
    }
}
