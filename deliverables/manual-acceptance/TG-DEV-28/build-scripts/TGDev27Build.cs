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
    /// TG-DEV-27 isolated-only build entry. Never copy into production.
    /// Builds from a clean, no-Library source tree with an isolated identity.
    /// </summary>
    public static class TGDev27Build
    {
        public const string ExpectedMainSha = "f9c83eb07cc84da46c0f82b9fceae8681b6b1498";
        public const string CompanyName = "TGDev27Accept";
        public const string ProductName = "ManualAcceptance";
        public const string OutputPath = @"D:/TGWorkspace/AcceptancePlayer/Build/Windows/TGDev27Player.exe";

        private const string ResultPath = @"D:/TGWorkspace/AcceptancePlayer/Results/build_identity.json";
        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrologueScene = "Assets/_Project/Scenes/PrologueScene.unity";
        private const string LayerSandboxScene = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string FragmentSandboxScene = "Assets/_Project/Scenes/FragmentSandbox.unity";

        public static void BuildWindowsPlayer()
        {
            Debug.Log("TG27_BUILD_PHASE=ENTER");

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("TG27_BUILD_BLOCKED: no enabled build scenes");

            string[] required = { MainMenuScene, PrologueScene, LayerSandboxScene, FragmentSandboxScene };
            foreach (string scene in required)
                if (!scenes.Contains(scene))
                    throw new InvalidOperationException("TG27_BUILD_BLOCKED: missing " + scene);

            scenes = new[] { MainMenuScene }
                .Concat(scenes.Where(path => !string.Equals(path, MainMenuScene, StringComparison.Ordinal)))
                .ToArray();

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));

            Debug.Log("TG27_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG27_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG27_BUILD_OUTPUT=" + OutputPath);
            Debug.Log("TG27_BUILD_UNITY_VERSION=" + Application.unityVersion);
            Debug.Log("TG27_BUILD_PHASE=BUILDPLAYER_START");

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG27_BUILD_PHASE=BUILDPLAYER_DONE");
            Debug.Log("TG27_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            WriteIdentityJson(scenes, report);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("TG27_BUILD_FAILED: " + report.summary.result);
            Debug.Log("TG27_BUILD_PHASE=COMPLETE");
        }

        private static void WriteIdentityJson(string[] scenes, BuildReport report)
        {
            string[] assetPaths =
            {
                "Assets/_Project/Scripts/MRS.Core/Save/PlayerCustomization.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/PlayerCustomizationUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/DialogueUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/PortraitBook.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/MainMenuUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/DemoEndScreen.cs",
                "Assets/_Project/Scripts/MRS.Core/Save/SaveSystem.cs",
                "Assets/_Project/Scripts/MRS.EditorTools/Editor/TGArt19SaveIsolationGate.cs",
                "Assets/_Project/Scenes/MainMenu.unity",
                "Assets/_Project/Scenes/PrologueScene.unity",
                "Assets/_Project/Scenes/LayerSandbox.unity",
                "Assets/_Project/Scenes/FragmentSandbox.unity",
                "Assets/_Project/Data/Resources/Portraits/chr_xiaoman_neutral.png",
                "Assets/_Project/Data/Resources/Portraits/chr_laozhou_neutral.png"
            };

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"tg27.build.v1\",\n");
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
            sb.Append("  \"gatePreEntryCancellationRuntimeVerified\": ").Append(GateConstantIsFalse() ? "false" : "TRUE_UNEXPECTED").Append(",\n");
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
            Debug.Log("TG27_BUILD_IDENTITY_FILE=" + ResultPath);
        }

        private static bool GateConstantIsFalse()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(),
                "Assets/_Project/Scripts/MRS.EditorTools/Editor/TGArt19SaveIsolationGate.cs");
            if (!File.Exists(path)) return false;
            return File.ReadAllText(path).Contains("private const bool PreEntryCancellationRuntimeVerified = false;");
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
