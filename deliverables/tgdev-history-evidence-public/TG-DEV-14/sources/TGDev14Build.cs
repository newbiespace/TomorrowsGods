using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-DEV-14 隔离副本专用构建入口。仅存在于 <TEST_ROOT>\PlayerCopy，不提交生产主线。
    /// </summary>
    public static class TGDev14Build
    {
        public const string CompanyName = "TGDev14Isolated";
        public const string ProductName = "MenuFlow";
        public const string OutputPath = @"<TEST_ROOT>\Build\Windows\TGDev14Player.exe";

        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrologueScene = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string LayerSandboxScene = "Assets/_Project/Scenes/LayerSandbox.unity";

        public static void BuildWindowsPlayer()
        {
            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();

            if (scenes.Length == 0)
                throw new InvalidOperationException("TG14_BUILD_BLOCKED: no enabled build scenes");

            if (!string.Equals(scenes[0], MainMenuScene, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "TG14_BUILD_BLOCKED: first enabled scene is " + scenes[0]);

            foreach (string required in new[] { PrologueScene, LayerSandboxScene })
            {
                if (!scenes.Contains(required))
                    throw new InvalidOperationException("TG14_BUILD_BLOCKED: missing scene " + required);
            }

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;

            string outputDir = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(outputDir)) Directory.CreateDirectory(outputDir);

            Debug.Log("TG14_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG14_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG14_BUILD_OUTPUT=" + OutputPath);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG14_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("TG14_BUILD_FAILED: " + report.summary.result);
        }
    }
}
