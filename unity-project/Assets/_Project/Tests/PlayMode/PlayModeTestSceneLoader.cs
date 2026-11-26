#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// PlayMode 测试专用场景加载（TG-DEV-C-10-R2 / 方案 B）。
    ///
    /// 正式 Demo 场景表只保留 LayerSandbox → FragmentSandbox，DialogueTest / PrologueScene
    /// 已从 enabled 列表移除；按名调用 SceneManager.LoadSceneAsync 会报
    /// "Scene ... couldn't be loaded because it has not been added to the active build profile"。
    ///
    /// 本 helper 仅在 Editor 内的 PlayMode 测试中使用
    /// UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode，从资源路径加载
    /// 测试场景。该 API 的官方语义正是 "without requiring the Scene to be included in the
    /// Build Settings Scene list"。运行时游戏代码、BuildScript / BuildGate、EditorBuildSettings
    /// 与正式 Demo 场景白名单均不受影响。
    ///
    /// 程序集隔离：MRS.Tests.PlayMode.asmdef 保持 includePlatforms=[] 与
    /// defineConstraints=["UNITY_INCLUDE_TESTS"]（C-09 修复不变）。所有 UnityEditor 引用都放在
    /// #if UNITY_EDITOR 内，Player 构建不解析这些类型。
    /// </summary>
    internal static class PlayModeTestSceneLoader
    {
        internal const string DialogueTestScene = "DialogueTest";
        internal const string PrologueScene = "PrologueScene";

        // 场景 .meta 中的稳定 GUID；用 AssetDatabase 解析唯一合法路径，避免硬编码路径漂移。
        private const string DialogueTestGuid = "63f0f3d3ff2fa0943b1e8c47683fefd9";
        private const string PrologueSceneGuid = "a4b9c27bb95c4c62ac06b67a1dc44f15";

        /// <summary>
        /// 以与 SceneManager.LoadSceneAsync(name, mode) 等价的 Single/Additive 语义加载测试场景。
        /// 返回 AsyncOperation，调用方照旧 yield return 等待加载完成与激活。
        /// </summary>
        internal static AsyncOperation LoadTestScene(string sceneName, LoadSceneMode mode)
        {
#if UNITY_EDITOR
            if (Application.isEditor)
            {
                var path = ResolveEditorScenePath(sceneName);
                return EditorSceneManager.LoadSceneAsyncInPlayMode(
                    path, new LoadSceneParameters(mode));
            }
#endif
            // UnityTest 只在 Editor 内运行；此分支仅为非 Editor 环境提供可诊断失败，
            // 不代表测试会在此路径通过。
            throw new InvalidOperationException(
                $"PlayMode 测试场景「{sceneName}」只能在 Editor Test Runner 内加载；当前不是 Editor 环境。");
        }

#if UNITY_EDITOR
        private static string ResolveEditorScenePath(string sceneName)
        {
            string guid;
            switch (sceneName)
            {
                case DialogueTestScene:
                    guid = DialogueTestGuid;
                    break;
                case PrologueScene:
                    guid = PrologueSceneGuid;
                    break;
                default:
                    throw new InvalidOperationException(
                        $"PlayMode 测试场景加载器不认识「{sceneName}」；本轮仅隔离 " +
                        $"{DialogueTestScene} 与 {PrologueScene}。");
            }

            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) ||
                !path.EndsWith(".unity", StringComparison.Ordinal) ||
                AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                throw new InvalidOperationException(
                    $"测试场景「{sceneName}」的 GUID {guid} 无法解析为工程内合法的 .unity 资源（得到「{path}」）。");
            }
            return path;
        }
#endif
    }
}
