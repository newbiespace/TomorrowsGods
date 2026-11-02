using System.Collections.Generic;
using System.IO;
using System.Linq;
using MRS.Core.World;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// 锚点检查器：批量检查「现实有、映界没有」的漏做内容。
    ///
    /// 【为什么这是本项目最重要的工具之一】
    /// 同图异层意味着每个物件要两套表现。内容一多，
    /// 「某个锚点忘了做映界版」几乎必然发生，且很难靠肉眼发现
    /// —— 因为游戏里看到的是切换后的结果，不是"缺失"。
    ///
    /// 这个工具把「漏做」从肉眼不可见变成一键可查。
    /// </summary>
    public static class AnchorValidator
    {
        private const string MenuRoot = "MRS/内容检查/锚点检查";

        [MenuItem(MenuRoot + "/检查当前场景 %#v")]
        public static void ValidateCurrentScene()
        {
            var anchors = UnityEngine.Object.FindObjectsByType<SkinAnchor>(
                FindObjectsSortMode.None);

            if (anchors.Length == 0)
            {
                Debug.Log("[锚点检查] 当前场景没有 SkinAnchor。");
                return;
            }

            var issues = new List<string>();
            var seenIds = new HashSet<string>();

            foreach (var a in anchors)
            {
                string scenePath = UnityEditor.SceneManagement.EditorSceneManager
                    .GetActiveScene().path;
                string key = $"{scenePath}::{a.anchorId}";

                if (string.IsNullOrWhiteSpace(a.anchorId))
                {
                    issues.Add($"[缺 id] {GetPath(a.transform)} —— anchorId 为空");
                }
                else if (!seenIds.Add(key))
                {
                    issues.Add($"[id 重复] {a.anchorId}");
                }

                var problem = a.Validate();
                if (problem != null) issues.Add($"[漏做] {problem}");
            }

            Report(anchors.Length, issues, $"场景：{UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name}");
        }

        [MenuItem(MenuRoot + "/检查全部场景 %#a")]
        public static void ValidateAllScenes()
        {
            var scenePaths = AssetDatabase.FindAssets("t:Scene")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToList();

            var issues = new List<string>();
            int totalAnchors = 0;
            int checkedScenes = 0;

            foreach (var path in scenePaths)
            {
                // 逐场景打开检查。仅在内容评审时使用，不进正常流程。
                var scene = UnityEditor.SceneManagement.EditorSceneManager
                    .OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                checkedScenes++;

                var anchors = UnityEngine.Object.FindObjectsByType<SkinAnchor>(
                    FindObjectsSortMode.None);
                totalAnchors += anchors.Length;

                foreach (var a in anchors)
                {
                    var problem = a.Validate();
                    if (problem != null) issues.Add($"[{Path.GetFileName(path)}] {problem}");
                }
            }

            Report(totalAnchors, issues, $"全部场景（{checkedScenes} 个）");
        }

        private static void Report(int total, List<string> issues, string scope)
        {
            if (issues.Count == 0)
            {
                Debug.Log($"[锚点检查] ✅ {scope}：{total} 个锚点全部完整。");
                return;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[锚点检查] ⚠️ {scope}：{total} 个锚点中发现 {issues.Count} 个问题：");
            foreach (var i in issues) sb.AppendLine("  · " + i);
            Debug.LogWarning(sb.ToString());
        }

        private static string GetPath(Transform t)
        {
            var names = new Stack<string>();
            while (t != null) { names.Push(t.name); t = t.parent; }
            return string.Join("/", names);
        }
    }
}
