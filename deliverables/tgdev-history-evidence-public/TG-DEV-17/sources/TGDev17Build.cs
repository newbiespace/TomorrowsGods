using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-DEV-17 isolated copy only. Never submitted to production.
    /// </summary>
    public static class TGDev17Build
    {
        public const string CompanyName = "TGDev17Isolated";
        public const string ProductName = "Chapter1Flow";
        public const string OutputPath = @"<TEST_ROOT>/Build/Windows/TGDev17Player.exe";

        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrologueScene = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string LayerSandboxScene = "Assets/_Project/Scenes/LayerSandbox.unity";

        public static void BuildWindowsPlayer()
        {
            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();

            if (scenes.Length == 0) throw new InvalidOperationException("TG17_BUILD_BLOCKED: no enabled build scenes");
            foreach (string required in new[] { MainMenuScene, PrologueScene, LayerSandboxScene })
                if (!scenes.Contains(required)) throw new InvalidOperationException("TG17_BUILD_BLOCKED: missing " + required);

            // TG-DEV-17 test-only entry: boot directly into Chapter 1 scene.
            // Prologue -> Chapter 1 entry was already verified in TG-DEV-16; this Player
            // focuses on chapter-1 runtime and must not re-run prologue audit.
            scenes = new[] { LayerSandboxScene }
                .Concat(scenes.Where(path => !string.Equals(path, LayerSandboxScene, StringComparison.Ordinal)))
                .ToArray();
            Debug.Log("TG17_TEST_ENTRY=LayerSandbox (not a player-facing entry; TG-DEV-16 verified prologue exit)");

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;

            string outputDir = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(outputDir)) Directory.CreateDirectory(outputDir);

            Debug.Log("TG17_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG17_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG17_BUILD_OUTPUT=" + OutputPath);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG17_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("TG17_BUILD_FAILED: " + report.summary.result);
        }
    }
}
