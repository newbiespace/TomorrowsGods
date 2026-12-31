using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-DEV-28 isolated-only build entry (name-input fix verification). Never copy into production.
    /// Outputs a NEW exe so the TG-DEV-27 player remains intact for rollback comparison.
    /// </summary>
    public static class TGDev28Build
    {
        public const string ExpectedMainSha = "f9c83eb07cc84da46c0f82b9fceae8681b6b1498";
        public const string CompanyName = "TGDev27Accept";
        public const string ProductName = "ManualAcceptance";
        public const string OutputPath = @"D:/TGWorkspace/AcceptancePlayer/Build/Windows/TGDev28Player.exe";

        private const string ResultPath = @"D:/TGWorkspace/AcceptancePlayer/Results/build_identity_tg28.json";
        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrologueScene = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string LayerSandboxScene = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string FragmentSandboxScene = "Assets/_Project/Scenes/FragmentSandbox.unity";

        public static void BuildWindowsPlayer()
        {
            Debug.Log("TG28_BUILD_PHASE=ENTER");

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("TG28_BUILD_BLOCKED: no enabled build scenes");

            string[] required = { MainMenuScene, PrologueScene, LayerSandboxScene, FragmentSandboxScene };
            foreach (string scene in required)
                if (!scenes.Contains(scene))
                    throw new InvalidOperationException("TG28_BUILD_BLOCKED: missing " + scene);

            scenes = new[] { MainMenuScene }
                .Concat(scenes.Where(path => !string.Equals(path, MainMenuScene, StringComparison.Ordinal)))
                .ToArray();

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));

            Debug.Log("TG28_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG28_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG28_BUILD_OUTPUT=" + OutputPath);
            Debug.Log("TG28_BUILD_UNITY_VERSION=" + Application.unityVersion);
            Debug.Log("TG28_BUILD_PHASE=BUILDPLAYER_START");

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG28_BUILD_PHASE=BUILDPLAYER_DONE");
            Debug.Log("TG28_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            WriteIdentityJson(scenes, report);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("TG28_BUILD_FAILED: " + report.summary.result);
            Debug.Log("TG28_BUILD_PHASE=COMPLETE");
        }

        private static void WriteIdentityJson(string[] scenes, BuildReport report)
        {
            string[] assetPaths =
            {
                "Assets/_Project/Scripts/MRS.Core/UI/PlayerCustomizationUI.cs",
                "Assets/_Project/Scripts/MRS.Core/Save/PlayerCustomization.cs",
                "Assets/_Project/Tests/Core/PlayerCustomizationEditModeTests.cs",
                "Assets/_Project/Scenes/MainMenu.unity"
            };

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"tg28.build.v1\",\n");
            sb.Append("  \"expectedMainSha\": \"").Append(ExpectedMainSha).Append("\",\n");
            sb.Append("  \"unityVersion\": \"").Append(Application.unityVersion).Append("\",\n");
            sb.Append("  \"company\": \"").Append(CompanyName).Append("\",\n");
            sb.Append("  \"product\": \"").Append(ProductName).Append("\",\n");
            sb.Append("  \"output\": \"").Append(OutputPath.Replace("\\", "/")).Append("\",\n");
            sb.Append("  \"result\": \"").Append(report.summary.result.ToString()).Append("\",\n");
            sb.Append("  \"errors\": ").Append(report.summary.totalErrors).Append(",\n");
            sb.Append("  \"warnings\": ").Append(report.summary.totalWarnings).Append(",\n");
            sb.Append("  \"scenes\": [");
            for (int i = 0; i < scenes.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(scenes[i]).Append('"');
            }
            sb.Append("],\n");
            sb.Append("  \"assetHashes\": [");
            for (int i = 0; i < assetPaths.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                string absolute = Path.Combine(Directory.GetCurrentDirectory(), assetPaths[i]);
                sb.Append("{\"path\":\"").Append(assetPaths[i]).Append("\",\"sha256\":\"")
                    .Append(Sha256(absolute)).Append("\"}");
            }
            sb.Append("]\n}\n");
            File.WriteAllText(ResultPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("TG28_BUILD_IDENTITY_FILE=" + ResultPath);
        }

        private static string Sha256(string path)
        {
            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
            catch
            {
                return "missing";
            }
        }
    }
}
