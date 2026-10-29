using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键搭建「对话测试场景」。
    ///
    /// 【为什么需要它】
    /// DialogueUI 是纯 C# 动态构建的 UI Toolkit 界面，它依赖三样在场景里必须存在、
    /// 但顺手配置极容易漏的东西：
    ///   1. UIDocument + PanelSettings（少了任何一个，UI 就是一个字都不显示的空面板）；
    ///   2. PanelSettings 的主题样式表（.tss）—— 运行时新建的 PanelSettings 没有主题，
    ///      UI 能跑但文字不渲染，属于最难查的一类失败；
    ///   3. DialogueRunner 的 graph、DialogueUI 的 runner —— 都是 [SerializeField] private，
    ///      手拖容易漏、漏了只报一句「未指定 DialogueGraph」。
    /// 这三样都由本脚本自动生成并接线，把「第一次跑通」的成本压到一次菜单点击。
    ///
    /// 【不做什么】
    /// 不生成 DialogueGraph 资产本身（那是 CSV 导入管线的职责，
    /// 见 MRS/工具/从 CSV 导入对话图（ch1）），只负责把它接进场景。
    ///
    /// 纪律：不覆盖已有资产、可重复执行；重复执行时复用已存在的
    /// PanelSettings / 场景文件，不制造副本。
    /// </summary>
    public static class SetupDialogueScene
    {
        private const string UiFolder = "Assets/_Project/UI";
        private const string ThemePath = UiFolder + "/UnityDefaultRuntimeTheme.tss";
        private const string PanelSettingsPath = UiFolder + "/DialoguePanelSettings.asset";
        private const string ScenesFolder = "Assets/_Project/Scenes";
        private const string ScenePath = ScenesFolder + "/DialogueTest.unity";
        private const string GraphPath = "Assets/_Project/Data/SO/DialogueGraph_ch1.asset";
        private const string StartNodeId = "a01";

        [MenuItem("MRS/工程配置/创建对话测试场景 %#t", priority = 20)]
        public static void CreateDialogueTestScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(UiFolder);
            EnsureFolder(ScenesFolder);

            var theme = EnsureTheme();
            if (theme == null)
            {
                EditorUtility.DisplayDialog(
                    "创建失败",
                    $"无法生成或加载主题样式表：\n{ThemePath}\n\n" +
                    "可手动新建一个 UI Toolkit 的 UIDocument，Unity 会自动生成默认主题，然后重试。",
                    "好");
                return;
            }

            var panelSettings = EnsurePanelSettings(theme);
            if (panelSettings == null) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 相机：UI Toolkit 全屏叠加不需要相机渲染 UI，但没有相机时 Game 视图是一片
            // 「No cameras rendering」的告警底色，看不出 UI 是否真的画出来了。
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.15f, 0.19f);   // 深紫灰，非纯黑
            cam.orthographic = true;
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            // 系统层：SaveSystem 提供五维，WorldStateDirector 决定心尘条是否显示
            var systemsGo = new GameObject("Systems");
            var saveSystem = systemsGo.AddComponent<SaveSystem>();
            var worldDirector = systemsGo.AddComponent<WorldStateDirector>();

            // 对话运行时
            var runnerGo = new GameObject("DialogueRunner");
            var runner = runnerGo.AddComponent<DialogueRunner>();

            // UI：UIDocument 与 DialogueUI 必须同一个 GameObject
            var uiGo = new GameObject("DialogueUI");
            var doc = uiGo.AddComponent<UIDocument>();
            var ui = uiGo.AddComponent<DialogueUI>();

            // 挂 PanelSettings 并校验。挂不上时用工程内已有资产兜底，仍失败则明确报错，
            // 绝不允许生成「看似正常、点了 Play 一个字都没有」的场景。
            if (!AssignPanelSettings(doc, panelSettings))
            {
                var fallback = FindAnyPanelSettings();
                if (fallback != null && AssignPanelSettings(doc, fallback))
                {
                    Debug.LogWarning(
                        "[Setup] 新建的 PanelSettings 未能挂上，已用工程内已有资产兜底：" +
                        AssetDatabase.GetAssetPath(fallback));
                }
                else
                {
                    Debug.LogError(
                        "[Setup] UIDocument 仍未挂上 PanelSettings —— Play 后 UI 不会渲染。" +
                        $"请手动把 {PanelSettingsPath} 拖到 UIDocument 的 Panel Settings 字段。");
                }
            }

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(GraphPath);
            if (graph == null)
            {
                Debug.LogWarning(
                    $"[Setup] 没找到 {GraphPath}。场景已建好，但对话图未接线。" +
                    "请先执行 MRS/工具/从 CSV 导入对话图（ch1），再把资产拖到 DialogueRunner 的 graph 字段。");
            }

            WireRunner(runner, graph, saveSystem, worldDirector);
            WireUi(ui, runner, saveSystem);

            // 顺序有讲究：先让 PanelSettings 落盘（GUID 稳定化），再存引用它的场景，
            // 否则场景里可能存了一个尚未持久化的资产引用，重开工程后解析不到。
            AssetDatabase.SaveAssets();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            AssetDatabase.SaveAssets();
            AddSceneToBuildSettings(ScenePath);

            EditorUtility.DisplayDialog(
                "对话测试场景已就绪",
                $"场景：{ScenePath}\n主题：{ThemePath}\nPanelSettings：{PanelSettingsPath}\n\n" +
                (graph == null
                    ? "⚠ 对话图未找到，请先导入 CSV。\n\n"
                    : $"已接线对话图：{GraphPath}\n起始节点：{StartNodeId}\n\n") +
                "直接点 Play 即可测试：\n" +
                "· 空格 / 回车 / 点击对话框：出整句 → 推进\n" +
                "· ↑↓ 或十字键：切换选项（首项高亮）\n" +
                "· 长按空格 0.4s：跳过已读\n" +
                "· 灰显选项：点击会抖动并说明缺哪个维度",
                "开始测试");
        }

        // ============ 资产生成 ============

        /// <summary>
        /// 生成 UI Toolkit 的默认运行时主题。
        /// 文件内容是 Unity 自己生成 UIDocument 时写入的那一行 —— 内建的 default 主题导入。
        /// </summary>
        private static ThemeStyleSheet EnsureTheme()
        {
            if (!File.Exists(ThemePath))
            {
                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(ThemePath, ImportAssetOptions.ForceUpdate);
            }

            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null)
            {
                Debug.LogError(
                    $"[Setup] {ThemePath} 没能导入成 ThemeStyleSheet。" +
                    "请确认文件内容是 @import url(\"unity-theme://default\");");
            }
            return theme;
        }

        /// <summary>
        /// 取得（必要时创建）PanelSettings。
        ///
        /// 【这里踩过坑，改动必须有理由】
        /// 旧实现把 ScriptableObject.CreateInstance 得到的**内存实例**直接返回并挂到 UIDocument 上，
        /// 结果 Play 时报「[DialogueUI] UIDocument 没有指定 PanelSettings」。两个可疑成因：
        ///   1. CreateInstance 出来的实例与磁盘资产不是同一个对象图入口。未经
        ///      SaveAssets + ImportAsset + 重新 LoadAssetAtPath 就交给场景序列化，
        ///      重开工程 / 域重载后可能解析不到（表现为字段为 null）。
        ///   2. 赋值后没有显式 SetDirty，组件改动可能不随场景落盘。
        /// 本实现针对两点同时加固：创建 → 落盘 → 强制重新导入 → **只交出磁盘资产引用**；
        /// 并在调用侧做后置校验，挂不上就报错，绝不留静默失败。
        /// </summary>
        private static PanelSettings EnsurePanelSettings(ThemeStyleSheet theme)
        {
            var existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (existing != null)
            {
                if (existing.themeStyleSheet == null)
                {
                    existing.themeStyleSheet = theme;
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            if (ps == null)
            {
                Debug.LogError(
                    $"[Setup] 无法创建 PanelSettings 实例（Unity {Application.unityVersion}）。");
                return null;
            }

            ps.themeStyleSheet = theme;
            // 与 Steam Deck / PC 双端共同分辨率基准对齐：1280x800 与 1920x1080 都落在同一缩放下
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;

            AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(PanelSettingsPath, ImportAssetOptions.ForceUpdate);

            // 关键：丢弃内存实例，改用从磁盘重新加载的资产引用
            var persisted = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (persisted == null)
            {
                Debug.LogError(
                    $"[Setup] PanelSettings 已写入 {PanelSettingsPath}，但重新加载失败。");
                return ps;
            }

            if (persisted.themeStyleSheet == null)
            {
                persisted.themeStyleSheet = theme;
                EditorUtility.SetDirty(persisted);
            }
            return persisted;
        }

        /// <summary>
        /// 把 PanelSettings 挂到 UIDocument 上，并**验证真的挂上了**。
        /// 双通道赋值：先走公开属性；不生效再直接写序列化字段 m_PanelSettings。
        /// 挂不上必须出声 —— 「能编译、能运行、一个字都不显示」是最难查的一类失败。
        /// </summary>
        private static bool AssignPanelSettings(UIDocument doc, PanelSettings ps)
        {
            if (doc == null || ps == null) return false;

            doc.panelSettings = ps;
            EditorUtility.SetDirty(doc);
            if (doc.panelSettings != null) return true;

            var so = new SerializedObject(doc);
            var prop = so.FindProperty("m_PanelSettings");
            if (prop != null)
            {
                prop.objectReferenceValue = ps;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(doc);
            }
            return doc.panelSettings != null;
        }

        /// <summary>全工程兜底找一个可用的 PanelSettings（自建失败时的最后一道保险）。</summary>
        private static PanelSettings FindAnyPanelSettings()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:PanelSettings"))
            {
                var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(
                    AssetDatabase.GUIDToAssetPath(guid));
                if (ps != null) return ps;
            }
            return null;
        }

        // ============ 接线 ============

        private static void WireRunner(
            DialogueRunner runner,
            DialogueGraphAsset graph,
            SaveSystem saveSystem,
            WorldStateDirector worldDirector)
        {
            var so = new SerializedObject(runner);
            SetRef(so, "graph", graph);
            SetRef(so, "saveSystem", saveSystem);
            SetRef(so, "worldDirector", worldDirector);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireUi(DialogueUI ui, DialogueRunner runner, SaveSystem saveSystem)
        {
            var so = new SerializedObject(ui);
            SetRef(so, "runner", runner);
            SetRef(so, "saveSystem", saveSystem);

            var startNode = so.FindProperty("startNodeId");
            if (startNode != null) startNode.stringValue = StartNodeId;

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRef(SerializedObject so, string fieldName, Object value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                // 字段改名了却没人更新本脚本时，这里必须炸出声，否则会静默生成一个「看似正常」的场景
                Debug.LogError(
                    $"[Setup] {so.targetObject.GetType().Name} 上找不到字段 {fieldName}，" +
                    "场景接线不完整。请同步更新 SetupDialogueScene。");
                return;
            }
            prop.objectReferenceValue = value;
        }

        // ============ 场景与工程 ============

        private static void AddSceneToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes)
            {
                if (s.path == path)
                {
                    s.enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>逐级创建文件夹（AssetDatabase.CreateFolder 不能一次建多级）。</summary>
        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent)) return;
            parent = parent.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
