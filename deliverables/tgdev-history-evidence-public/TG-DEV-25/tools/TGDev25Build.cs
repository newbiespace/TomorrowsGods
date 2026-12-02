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
    /// TG-DEV-25 isolated-only build script. Never copy into production.
    /// </summary>
    public static class TGDev25Build
    {
        public const string ExpectedMainSha = "b0eb862827f4d1fc920253e1ff7ab4540e706793";
        public const string CompanyName = "TGDev25Isolated";
        public const string ProductName = "VisualAcceptance";
        public const string OutputPath = @"<TEST_ROOT>/Build/Windows/TGDev25Player.exe";
        private const string ResultPath = @"<TEST_ROOT>/Results/build_identity.json";

        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrologueScene = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string LayerSandboxScene = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string FragmentSandboxScene = "Assets/_Project/Scenes/FragmentSandbox.unity";

        public static void BuildWindowsPlayer()
        {
            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("TG25_BUILD_BLOCKED: no enabled build scenes");

            string[] required = { MainMenuScene, PrologueScene, LayerSandboxScene, FragmentSandboxScene };
            foreach (string scene in required)
                if (!scenes.Contains(scene)) throw new InvalidOperationException("TG25_BUILD_BLOCKED: missing " + scene);

            scenes = new[] { MainMenuScene }
                .Concat(scenes.Where(path => !string.Equals(path, MainMenuScene, StringComparison.Ordinal)))
                .ToArray();

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));

            Debug.Log("TG25_TEST_ENTRY=MainMenu (isolated player visual acceptance only)");
            Debug.Log("TG25_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG25_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG25_BUILD_OUTPUT=" + OutputPath);
            Debug.Log("TG25_UNITY_VERSION=" + Application.unityVersion);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG25_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            WriteIdentityJson(scenes, report);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("TG25_BUILD_FAILED: " + report.summary.result);
        }

        private static void WriteIdentityJson(string[] scenes, BuildReport report)
        {
            string[] assetPaths =
            {
                "Assets/_Project/Scripts/MRS.Core/Save/PlayerCustomization.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/PlayerCustomizationUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/PortraitBook.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/DialogueUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/MainMenuUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/GameOpeningController.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/DemoEndScreen.cs",
                "Assets/_Project/Scripts/MRS.Core/Save/SaveSystem.cs",
                "Assets/_Project/Scenes/MainMenu.unity",
                "Assets/_Project/Scenes/PrologueScene.unity",
                "Assets/_Project/Scenes/LayerSandbox.unity",
                "Assets/_Project/Scenes/FragmentSandbox.unity",
                "Assets/_Project/Data/Resources/Portraits/chr_protagonist_neutral.png",
                "Assets/_Project/Data/Resources/Portraits/chr_xiaoman_neutral.png",
                "Assets/_Project/Data/Resources/Portraits/chr_laozhou_neutral.png"
            };

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"tg25.build.v1\",\n");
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
            Debug.Log("TG25_BUILD_IDENTITY_FILE=" + ResultPath);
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
