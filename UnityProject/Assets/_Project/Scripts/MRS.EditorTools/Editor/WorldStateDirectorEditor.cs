using MRS.Core.World;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// 世界层状态检查器：编辑器内一键在现实/映界间切换。
    ///
    /// 【这是美术日常最高频的工具】
    /// 调映界效果时，不需要进 Play 模式、不需要跑图。
    /// 它解决的问题很具体：做一张映界贴图时，
    /// 你需要立刻看到「它在真实环境里是什么样子」。
    ///
    /// 用法：选中场景里的 WorldStateDirector，点 MRS/世界层/切到映界。
    /// </summary>
    [CustomEditor(typeof(WorldStateDirector))]
    // 用完全限定名，不写裸 Editor：一旦 MRS.EditorTools 下出现名为 Editor 的子命名空间，
    // 裸写会被解析成命名空间并报 CS0118。这是本工程的复发坑，这里永久免疫。
    public class WorldStateDirectorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var director = (WorldStateDirector)target;

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("快速切换（编辑器预览）", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                EditorGUILayout.HelpBox(
                    "需要在 Play 模式下才能实时预览。\n" +
                    "非 Play 模式时可直接修改 Inspector 的过渡时长做静态检查。",
                    MessageType.Info);
            }

            if (GUILayout.Button("进入映界"))
            {
                if (Application.isPlaying) director.EnterReflectia();
                else Debug.Log("[世界层] 请在 Play 模式下使用。");
            }

            if (GUILayout.Button("回到现实"))
            {
                if (Application.isPlaying) director.EnterSurface();
                else Debug.Log("[世界层] 请在 Play 模式下使用。");
            }

            EditorGUILayout.Space(4);

            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("当前状态", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("层", director.CurrentLayer.ToString());
                EditorGUILayout.LabelField(
                    $"混合值 {director.Blend:0.00}",
                    $"过渡中：{(director.IsTransitioning ? "是" : "否")}");
            }
        }

        private void OnInspectorUpdate()
        {
            if (Application.isPlaying && target != null)
            {
                // 单人开发时 Editor 每帧刷新，代价可接受；
                // 换来的是「拖动 Inspector 就能看到混合值变化」的直观调试体验。
                Repaint();
            }
        }
    }

    /// <summary>全局快捷键面板：不论选中什么都能切换世界层。</summary>
    public static class WorldLayerQuickSwitch
    {
        // 快捷键改为 %#1 / %#2：原先两条都写成 %#r 会重复冲突（Unity 只认先注册的那条）。
        [MenuItem("MRS/世界层/进入映界 %#1")]
        static void EnterReflectia() => Apply(true);

        [MenuItem("MRS/世界层/回到现实 %#2")]
        static void EnterSurface() => Apply(false);

        private static void Apply(bool reflectia)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[世界层] 请在 Play 模式下使用。");
                return;
            }

            var director = WorldStateDirector.Instance;
            if (director == null)
            {
                Debug.LogWarning("[世界层] 场景中没有 WorldStateDirector。");
                return;
            }

            if (reflectia) director.EnterReflectia();
            else director.EnterSurface();
        }
    }
}
