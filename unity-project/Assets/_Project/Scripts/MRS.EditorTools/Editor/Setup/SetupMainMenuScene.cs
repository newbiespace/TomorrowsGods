using System.Collections.Generic;
using System.IO;
using MRS.Core.Save;
using MRS.Core.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// TG-DEV-09：生成正式主菜单场景并同步 Demo 场景表。
    ///
    /// 只负责装配，不写剧情、不改 Save Schema、不创建美术资产。
    /// UI 本体由 MainMenuUI 在运行时用 UIToolkit 动态构建；场景内只保存组件与序列化引用。
    /// </summary>
    public static class SetupMainMenuScene
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/DialoguePanelSettings.asset";
        private const string PrologueScenePath = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string Chapter1ScenePath = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string FragmentScenePath = "Assets/_Project/Scenes/FragmentSandbox.unity";

        [MenuItem("MRS/工具/生成正式主菜单场景")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.17f, 0.16f, 0.22f, 1f);
            camera.orthographic = true;
            camera.orthographicSize = 5f;

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var menuGo = new GameObject("MainMenuUI", typeof(UIDocument));
            var doc = menuGo.GetComponent<UIDocument>();
            doc.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (doc.panelSettings == null)
                Debug.LogError("[Setup] 找不到 PanelSettings：" + PanelSettingsPath);

            var save = menuGo.AddComponent<SaveSystem>();
            var customization = menuGo.AddComponent<PlayerCustomizationUI>();
            var opening = menuGo.AddComponent<GameOpeningController>();
            var menu = menuGo.AddComponent<MainMenuUI>();

            SetFloat(save, "autoSaveInterval", 0f); // 菜单停留期间不写自动槽
            SetRef(customization, "saveSystem", save);
            SetRef(opening, "saveSystem", save);
            SetRef(opening, "customizationUI", customization);
            SetBool(opening, "autoFindSystems", true);
            SetRef(menu, "saveSystem", save);
            SetRef(menu, "openingController", opening);
            SetRef(menu, "customizationUI", customization);
            SetBool(menu, "autoFindSystems", true);
            SetFloat(menu, "defaultAutoSaveInterval", 120f);

            EditorUtility.SetDirty(menuGo);
            EditorSceneManager.SaveScene(scene, MainMenuUI.MainMenuScenePath);
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();

            Debug.Log("[Setup] 正式主菜单已生成：" + MainMenuUI.MainMenuScenePath);
        }

        /// <summary>
        /// 正式场景表：MainMenu 启动，PrologueScene 为新游戏入口，ch1 两场景保留。
        /// 其它场景仍在列表里但一律 disabled，避免误把测试场景打进包。
        /// </summary>
        private static void ConfigureBuildSettings()
        {
            var desired = new[]
            {
                MainMenuUI.MainMenuScenePath,
                PrologueScenePath,
                Chapter1ScenePath,
                FragmentScenePath,
            };

            var existingGuids = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            var scenePaths = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var existing in EditorBuildSettings.scenes)
            {
                scenePaths.Add(existing.path);
                existingGuids[existing.path] = existing.guid.ToString();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Scene"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/"))
                    scenePaths.Add(path);
            }

            var ordered = new List<EditorBuildSettingsScene>();
            foreach (var path in desired)
                ordered.Add(NewSceneEntry(path, true, existingGuids));
            foreach (var path in scenePaths)
                if (System.Array.IndexOf(desired, path) < 0)
                    ordered.Add(NewSceneEntry(path, false, existingGuids));

            EditorBuildSettings.scenes = ordered.ToArray();
        }

        private static EditorBuildSettingsScene NewSceneEntry(
            string path, bool enabled, Dictionary<string, string> existingGuids)
        {
            string guid;
            if (!existingGuids.TryGetValue(path, out guid) || string.IsNullOrEmpty(guid))
                guid = AssetDatabase.AssetPathToGUID(path);

            var entry = new EditorBuildSettingsScene(path, enabled);
            if (!string.IsNullOrEmpty(guid)) entry.guid = new GUID(guid);
            return entry;
        }

        private static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) return;
            prop.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
