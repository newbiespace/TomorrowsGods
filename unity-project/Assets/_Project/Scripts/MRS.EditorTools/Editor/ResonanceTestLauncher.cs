using UnityEngine;
using UnityEditor;
using UnityEngine.UIElements;
using MRS.Core.Resonance;
using MRS.Core.UI;

namespace MRS.EditorTools
{
    /// <summary>
    /// 共鸣对决（P4）调试入口。在 Play 模式下、进入场景后点菜单，即可拉起战斗 UI 试玩。
    ///
    /// 两套预设分别演示两种核心机制：
    ///  · 恐惧 —— 直说需要「勇气」达标，否则激怒（屏幕抖动反馈）；
    ///  · 谣言 —— 沉默是解（副本消散），任何回应都会让它分裂壮大（抖动反馈）。
    /// </summary>
    public static class ResonanceTestLauncher
    {
        [MenuItem("MRS/工程配置/进入共鸣对决测试（恐惧·维度门槛）")]
        public static void LaunchFear()
        {
            Launch(KnotType.Fear, new MindDimensions());
        }

        [MenuItem("MRS/工程配置/进入共鸣对决测试（谣言·沉默正解）")]
        public static void LaunchRumor()
        {
            Launch(KnotType.Rumor, new MindDimensions());
        }

        private static void Launch(KnotType knot, MindDimensions dims)
        {
            if (!Application.isPlaying)
            {
                EditorUtility.DisplayDialog(
                    "共鸣对决测试",
                    "请在 Play 模式下、进入场景后再点此菜单。",
                    "好的");
                return;
            }

            // 借用场景里已有 UIDocument 的 PanelSettings（场景生成器已挂好）
            var existing = Object.FindFirstObjectByType<UIDocument>();

            var go = new GameObject("ResonanceBattle");
            var doc = go.AddComponent<UIDocument>();
            if (existing != null) doc.panelSettings = existing.panelSettings;

            var ui = go.AddComponent<ResonanceUI>();
            ui.BeginBattle(knot, dims);
        }
    }
}
