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
    /// TG-DEV-23 isolated-only build script. Never copy into production.
    /// Identity and output are isolated from every previous batch.
    /// </summary>
    public static class TGDev23Build
    {
        public const string ExpectedMainSha = "b0eb862827f4d1fc920253e1ff7ab4540e706793";
        public const string CompanyName = "TGDev23Isolated";
        public const string ProductName = "Chapter1Presentation";
        public const string OutputPath = @"<TEST_ROOT>/Build/Windows/TGDev23Player.exe";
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
            if (scenes.Length == 0) throw new InvalidOperationException("TG23_BUILD_BLOCKED: no enabled build scenes");

            string[] required = { MainMenuScene, PrologueScene, LayerSandboxScene, FragmentSandboxScene };
            foreach (string scene in required)
                if (!scenes.Contains(scene)) throw new InvalidOperationException("TG23_BUILD_BLOCKED: missing " + scene);

            // Isolated presentation probe boots directly into LayerSandbox where the five NpcRecords are bound.
            scenes = new[] { LayerSandboxScene }
                .Concat(scenes.Where(path => !string.Equals(path, LayerSandboxScene, StringComparison.Ordinal)))
                .ToArray();

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));

            Debug.Log("TG23_TEST_ENTRY=LayerSandbox (isolated presentation probe only)");
            Debug.Log("TG23_BUILD_SCENES=" + string.Join("|", scenes));
            Debug.Log("TG23_BUILD_IDENTITY=" + CompanyName + "/" + ProductName);
            Debug.Log("TG23_BUILD_OUTPUT=" + OutputPath);
            Debug.Log("TG23_UNITY_VERSION=" + Application.unityVersion);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4
            });

            Debug.Log("TG23_BUILD_RESULT=" + report.summary.result
                + " errors=" + report.summary.totalErrors
                + " warnings=" + report.summary.totalWarnings
                + " size=" + report.summary.totalSize);

            WriteIdentityJson(scenes, report);
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("TG23_BUILD_FAILED: " + report.summary.result);
        }

        private static void WriteIdentityJson(string[] scenes, BuildReport report)
        {
            string[] assetPaths =
            {
                "Assets/_Project/Data/SO/Npc/NpcRecord_npc_xiaoman.asset",
                "Assets/_Project/Data/SO/Npc/NpcRecord_npc_liuyi.asset",
                "Assets/_Project/Data/SO/Npc/NpcRecord_npc_laoyi.asset",
                "Assets/_Project/Data/SO/Npc/NpcRecord_npc_chenjiayi.asset",
                "Assets/_Project/Data/SO/Npc/NpcRecord_npc_xiaomu.asset",
                "Assets/_Project/Scripts/MRS.Data/NpcDialogueResolver.cs",
                "Assets/_Project/Scripts/MRS.Core/Dialogue/NpcDialogueBinding.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/DialogueUI.cs",
                "Assets/_Project/Scripts/MRS.Core/UI/PortraitBook.cs",
                "Assets/_Project/Scenes/LayerSandbox.unity",
                "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_s2.asset",
                "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_s1_shop_night.asset"
            };

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"tg23.build.v1\",\n");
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
            Debug.Log("TG23_BUILD_IDENTITY_FILE=" + ResultPath);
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
