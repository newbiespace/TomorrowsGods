using System.Collections.Generic;
using System.IO;
using MRS.Core.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MRS.EditorTools.Skin
{
    /// <summary>
    /// 场景皮肤替换器（美术与音频资产快速替换管线 · 其一）。
    ///
    /// 【它解决什么】
    /// Demo 封版时是灰盒。美术拿到真实立绘/背景后，本工具把
    /// <see cref="SceneSkinConfig"/> 里的映射一键灌进场景：
    ///  · anchors → 按 anchorId 写 SkinAnchor.surfaceSprite（现实 _S）/ reflectiaSprite（映界 _R）；
    ///  · sprites → 按物体名/路径找到 GameObject，替换其所有 SpriteRenderer 的精灵。
    ///
    /// 【为什么分两条路径】
    /// 建筑等「同图异层」物件用 SkinAnchor（交叉淡入需要 _S/_R 两张），
    /// 角色立绘、道具等普通灰盒是单层精灵，直接换 m_Sprite 即可。
    ///
    /// 【约定】真实贴图按 &lt;id&gt;_S.png / &lt;id&gt;_R.png / &lt;name&gt;.png 命名时，
    /// 可用「从文件夹自动生成配置」自动灌表，五分钟完成换皮。
    /// </summary>
    public static class SceneSkinSwapper
    {
        private const string MenuRoot = "MRS/换皮";

        private static SceneSkinConfig FindConfig()
        {
            var guids = AssetDatabase.FindAssets("t:SceneSkinConfig");
            if (guids.Length == 0)
            {
                Debug.LogError(
                    "[换皮] 找不到 SceneSkinConfig 资产。请先创建（菜单 MRS/换皮/场景皮肤配置）。");
                return null;
            }

            if (guids.Length > 1)
                Debug.LogWarning(
                    $"[换皮] 找到 {guids.Length} 个 SceneSkinConfig，使用第一个：" +
                    AssetDatabase.GUIDToAssetPath(guids[0]));

            return AssetDatabase.LoadAssetAtPath<SceneSkinConfig>(
                AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        [MenuItem(MenuRoot + "/应用皮肤到当前场景 %#s")]
        public static void ApplyCurrent()
        {
            var cfg = FindConfig();
            if (cfg == null) return;

            var scene = EditorSceneManager.GetActiveScene();
            ApplyToScene(scene, cfg);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        [MenuItem(MenuRoot + "/应用皮肤到全部场景")]
        public static void ApplyAll()
        {
            var cfg = FindConfig();
            if (cfg == null) return;

            var paths = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Scene"))
                paths.Add(AssetDatabase.GUIDToAssetPath(g));

            int applied = 0;
            foreach (var path in paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                ApplyToScene(scene, cfg);
                EditorSceneManager.SaveScene(scene);
                applied++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[换皮] 已对 {applied} 个场景应用皮肤配置。");
        }

        [MenuItem(MenuRoot + "/从文件夹自动生成配置")]
        public static void AutoFillFromFolder()
        {
            var cfg = FindConfig();
            if (cfg == null) return;

            string folder = EditorUtility.OpenFolderPanel(
                "选择美术贴图文件夹", cfg.lastImportFolder ?? "Assets/_Project/Art", "");
            if (string.IsNullOrEmpty(folder)) return;

            string rel = ToAssetRelative(folder);
            if (string.IsNullOrEmpty(rel))
            {
                Debug.LogError("[换皮] 所选文件夹必须在 Assets 目录下。");
                return;
            }

            cfg.lastImportFolder = rel;

            int addedA = 0, addedS = 0;
            foreach (var file in Directory.GetFiles(rel, "*.*", SearchOption.AllDirectories))
            {
                if (!IsImage(file)) continue;

                string fileName = Path.GetFileName(file);
                string assetPath = rel + "/" + fileName;
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.Default);

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite == null) continue;

                string name = Path.GetFileNameWithoutExtension(file);

                if (name.EndsWith("_S", System.StringComparison.OrdinalIgnoreCase))
                {
                    string id = name.Substring(0, name.Length - 2);
                    var existing = cfg.anchors.Find(x => x.anchorId == id);
                    if (existing != null) existing.surface = sprite;
                    else cfg.anchors.Add(new SceneSkinConfig.AnchorBinding { anchorId = id, surface = sprite });
                    addedA++;
                }
                else if (name.EndsWith("_R", System.StringComparison.OrdinalIgnoreCase))
                {
                    string id = name.Substring(0, name.Length - 2);
                    var existing = cfg.anchors.Find(x => x.anchorId == id);
                    if (existing != null) existing.reflectia = sprite;
                    else cfg.anchors.Add(new SceneSkinConfig.AnchorBinding
                        { anchorId = id, surface = null, reflectia = sprite });
                    addedA++;
                }
                else
                {
                    cfg.sprites.Add(new SceneSkinConfig.SpriteBinding
                        { targetName = name, surface = sprite });
                    addedS++;
                }
            }

            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            Debug.Log(
                $"[换皮] 自动填充完成：{addedA} 条锚点（_S/_R 命名）、{addedS} 条灰盒。" +
                "请在 Inspector 核对后，再点「应用皮肤到当前/全部场景」。");
        }

        private static void ApplyToScene(UnityEngine.SceneManagement.Scene scene, SceneSkinConfig cfg)
        {
            int anchorHits = 0, spriteHits = 0;
            var unmatchedAnchors = new List<string>();
            var unmatchedSprites = new List<string>();

            // 1) SkinAnchor：按 anchorId 填 _S / _R
            var anchors = UnityEngine.Object.FindObjectsByType<SkinAnchor>(FindObjectsSortMode.None);
            var anchorIndex = new Dictionary<string, SkinAnchor>(System.StringComparer.Ordinal);
            foreach (var a in anchors)
                if (!string.IsNullOrEmpty(a.anchorId) && !anchorIndex.ContainsKey(a.anchorId))
                    anchorIndex[a.anchorId] = a;

            foreach (var b in cfg.anchors)
            {
                if (anchorIndex.TryGetValue(b.anchorId, out var a))
                {
                    var so = new SerializedObject(a);
                    if (b.surface != null)
                        so.FindProperty("surfaceSprite").objectReferenceValue = b.surface;
                    if (b.reflectia != null)
                        so.FindProperty("reflectiaSprite").objectReferenceValue = b.reflectia;
                    so.ApplyModifiedProperties();
                    anchorHits++;
                }
                else
                {
                    unmatchedAnchors.Add(b.anchorId);
                }
            }

            // 2) 普通灰盒精灵：按物体名/路径替换
            foreach (var b in cfg.sprites)
            {
                if (string.IsNullOrWhiteSpace(b.targetName) || b.surface == null) continue;

                var go = GameObject.Find(b.targetName);
                if (go == null) { unmatchedSprites.Add(b.targetName); continue; }

                var renderers = go.GetComponentsInChildren<SpriteRenderer>(true);
                if (renderers.Length == 0)
                {
                    unmatchedSprites.Add(b.targetName + "（无 SpriteRenderer）");
                    continue;
                }

                foreach (var r in renderers)
                {
                    var so = new SerializedObject(r);
                    so.FindProperty("m_Sprite").objectReferenceValue = b.surface;
                    so.ApplyModifiedProperties();
                }

                spriteHits++;
            }

            EditorSceneManager.MarkSceneDirty(scene);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine(
                $"[换皮] 场景 {scene.name}：锚点 {anchorHits}/{cfg.anchors.Count}，" +
                $"灰盒 {spriteHits}/{cfg.sprites.Count}。");
            if (unmatchedAnchors.Count > 0)
                sb.AppendLine("  ⚠ 未匹配的锚点 id：" + string.Join(", ", unmatchedAnchors));
            if (unmatchedSprites.Count > 0)
                sb.AppendLine("  ⚠ 未匹配的物体：" + string.Join(", ", unmatchedSprites));
            Debug.Log(sb.ToString());
        }

        private static bool IsImage(string f)
        {
            string e = Path.GetExtension(f).ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" ||
                   e == ".tga" || e == ".psd" || e == ".tif" || e == ".tiff";
        }

        /// <summary>把绝对路径折算成 Assets/... 相对路径；不在 Assets 下返回 null。</summary>
        private static string ToAssetRelative(string absoluteFolder)
        {
            string dataPath = Path.GetFullPath(Application.dataPath).TrimEnd('\\', '/');
            string abs = Path.GetFullPath(absoluteFolder).TrimEnd('\\', '/');
            if (!abs.StartsWith(dataPath, System.StringComparison.OrdinalIgnoreCase)) return null;

            string rel = abs.Substring(dataPath.Length).TrimStart('\\', '/');
            return "Assets/" + rel.Replace('\\', '/');
        }
    }
}
