using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 手账（Codex）UI 的场景装配。【P3】
    ///
    /// 与 <see cref="SetupSaveUi"/> 同源：灰盒场景与双层场景都要挂手账 UI。
    /// 复制两份的下场是「这个场景能翻页、那个场景 Tab 没反应」—— 极难联想到接线不一致。
    ///
    /// 手账是纯 UI Toolkit 面板，复用对话/存档 UI 那套 PanelSettings 借用逻辑。
    /// 呼出键（Tab）在 <see cref="CodexUI"/> 内部处理，这里只负责把组件挂上并接好 PanelSettings。
    /// </summary>
    internal static class SetupCodexUi
    {
        /// <summary>
        /// 在<b>当前活动场景</b>里装配手账 UI。
        /// </summary>
        internal static void Build(PanelSettings panelSettings)
        {
            var go = new GameObject("CodexUI");
            var doc = go.AddComponent<UIDocument>();
            if (panelSettings != null
                && !SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
            {
                Debug.LogWarning("[Setup] 手账 UI 的 UIDocument 未能挂上 PanelSettings，运行时会自动兜底。");
            }

            var ui = go.AddComponent<CodexUI>();
            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
        }
    }
}
