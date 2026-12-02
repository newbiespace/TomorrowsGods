using System.IO;
using MRS.EditorTools.Skin;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-DEV-20：DefaultSkinConfig 的 Editor/Player 资源边界回归。
    /// 该配置只由 Editor-only 的 MRS.EditorTools 使用，不得位于 Resources 下，
    /// 否则 Player 启动时会尝试反序列化 Editor-only 类型并产生 serialization layout mismatch。
    /// </summary>
    [TestFixture]
    public class DefaultSkinConfigBoundaryEditModeTests
    {
        private const string AssetPath = "Assets/_Project/Data/Skins/DefaultSkinConfig.asset";
        private const string AssetGuid = "44363ee24d031cb4ba04e5a42faaaf6d";
        private const string ScriptGuid = "8fca4c1232f386c4696b43ada80e7c24";

        private static readonly string[] ExpectedAnchors =
        {
            "oldstreet_shopA", "oldstreet_tree", "oldstreet_booth", "oldstreet_shrine"
        };

        private static readonly string[] ExpectedSprites =
        {
            "NPC_小满/Body", "Player/Body", "Pig_新房/Body", "Prop_窗台"
        };

        [Test]
        public void DefaultSkinConfig_KeepsGuidAndConfigurationValues()
        {
            Assert.AreEqual(AssetGuid, AssetDatabase.AssetPathToGUID(AssetPath),
                "DefaultSkinConfig.asset 必须在移动后保持原 GUID");

            SceneSkinConfig config = AssetDatabase.LoadAssetAtPath<SceneSkinConfig>(AssetPath);
            Assert.IsNotNull(config, "Editor 工具必须能从新路径加载 DefaultSkinConfig");

            Assert.AreEqual(ExpectedAnchors.Length, config.anchors.Count, "锚点数量不得丢失");
            Assert.AreEqual(ExpectedSprites.Length, config.sprites.Count, "精灵绑定数量不得丢失");

            for (int i = 0; i < ExpectedAnchors.Length; i++)
            {
                Assert.AreEqual(ExpectedAnchors[i], config.anchors[i].anchorId, "锚点 id 不得变化");
                Assert.IsNull(config.anchors[i].surface, "锚点现实层贴图必须保持为空");
                Assert.IsNull(config.anchors[i].reflectia, "锚点映界层贴图必须保持为空");
            }

            for (int i = 0; i < ExpectedSprites.Length; i++)
            {
                Assert.AreEqual(ExpectedSprites[i], config.sprites[i].targetName, "精灵目标名不得变化");
                Assert.IsNull(config.sprites[i].surface, "精灵贴图必须保持为空");
            }

            Assert.IsTrue(string.IsNullOrEmpty(config.lastImportFolder), "lastImportFolder 必须保持为空");

            string yaml = File.ReadAllText(Path.Combine(
                Directory.GetParent(Application.dataPath).FullName, AssetPath));
            StringAssert.Contains(
                "m_Script: {fileID: 11500000, guid: " + ScriptGuid + ", type: 3}", yaml,
                "配置必须继续引用原 SceneSkinConfig 脚本 GUID");
        }

        [Test]
        public void DefaultSkinConfig_IsOutsideResourcesAndUnique()
        {
            string[] guids = AssetDatabase.FindAssets("t:SceneSkinConfig");
            Assert.AreEqual(1, guids.Length,
                "Editor 工具必须且只能找到一份 SceneSkinConfig，避免重复配置");
            Assert.AreEqual(AssetPath, AssetDatabase.GUIDToAssetPath(guids[0]),
                "SceneSkinConfig 必须位于新的 Editor-only 数据路径");

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Assert.IsFalse(path.Contains("/Resources/"),
                    "Editor-only 配置不得位于 Resources，否则会被打进 Player");
            }
        }

        [Test]
        public void CreateDefaultSkinConfigMenu_IsIdempotentAtNewPath()
        {
            Object previous = Selection.activeObject;
            try
            {
                SceneSkinConfig.CreateDefaultSkinConfig();

                string[] guids = AssetDatabase.FindAssets("t:SceneSkinConfig");
                Assert.AreEqual(1, guids.Length,
                    "再次点击创建菜单不得在旧 Resources 路径生成第二份配置");
                Assert.AreEqual(AssetPath, AssetDatabase.GUIDToAssetPath(guids[0]));
            }
            finally
            {
                Selection.activeObject = previous;
            }
        }

        [Test]
        public void FormalScenes_DoNotReferenceDefaultSkinConfigGuid()
        {
            foreach (string sceneGuid in AssetDatabase.FindAssets("t:Scene"))
            {
                string scenePath = AssetDatabase.GUIDToAssetPath(sceneGuid);
                if (!scenePath.EndsWith(".unity")) continue;

                string fullPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, scenePath);
                if (!File.Exists(fullPath)) continue;

                string text = File.ReadAllText(fullPath);
                Assert.IsFalse(text.Contains(AssetGuid),
                    "正式场景不得序列化引用 DefaultSkinConfig 的 GUID: " + scenePath);
            }
        }
    }
}