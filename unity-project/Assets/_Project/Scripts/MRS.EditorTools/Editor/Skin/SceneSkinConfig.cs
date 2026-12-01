using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.Skin
{
    /// <summary>
    /// 场景皮肤配置表（SO）。美术/策划把真实贴图拖进来，再由 <see cref="SceneSkinSwapper"/> 一键应用。
    ///
    /// 【为什么需要它】
    /// 现在是灰盒占位。美术到位后，每个物件要换成真实贴图，且「现实 / 映界」
    /// 两套表现必须成对配置。把这套映射集中在一张表里，换皮就变成「填表 + 点菜单」，
    /// 而不是去场景里一个个手动拖。
    ///
    /// 【两条映射】
    /// 1. anchors：锚点（建筑等带 SkinAnchor 的物件），按 anchorId 填 _S（现实）/ _R（映界）。
    /// 2. sprites：普通灰盒精灵（角色立绘、道具等），按物体名或路径填单层贴图。
    ///
    /// 【零代码换皮约定】
    /// 真实贴图若按 &lt;anchorId&gt;_S.png / &lt;anchorId&gt;_R.png / &lt;物体名&gt;.png 命名，
    /// 可用菜单「从文件夹自动生成配置」一次性灌进本表。
    /// </summary>
    [CreateAssetMenu(
        menuName = "MRS/换皮/场景皮肤配置 (SceneSkinConfig)",
        fileName = "SceneSkinConfig")]
    public class SceneSkinConfig : ScriptableObject
    {
        [System.Serializable]
        public class AnchorBinding
        {
            [Tooltip("与场景里 SkinAnchor.anchorId 对应（如 oldstreet_shopA）")]
            public string anchorId;

            [Tooltip("现实层贴图（_S）")]
            public Sprite surface;

            [Tooltip("映界层贴图（_R）；留空则仅替换现实层")]
            public Sprite reflectia;
        }

        [System.Serializable]
        public class SpriteBinding
        {
            [Tooltip("场景物体名或路径（如 NPC_小满/Body）。支持 GameObject.Find 的 '父/子' 路径写法")]
            public string targetName;

            [Tooltip("真实贴图，替换该物体（及其子物体）的所有 SpriteRenderer")]
            public Sprite surface;
        }

        [Header("建筑/物件锚点（现实 _S + 映界 _R 两套表现）")]
        public List<AnchorBinding> anchors = new List<AnchorBinding>();

        [Header("普通灰盒精灵（单层替换）")]
        public List<SpriteBinding> sprites = new List<SpriteBinding>();

        [Header("从文件夹自动填充时记录的最后路径（可选）")]
        public string lastImportFolder;

        /// <summary>
        /// 一键生成「默认皮肤配置」模板：把场景里已知灰盒物体的目标名预填进去，
        /// 美术到位后只需把真实贴图拖进对应槽位，再点「应用皮肤到当前场景」即可。
        ///
        /// 【预填内容】
        /// - sprites（普通灰盒）：NPC_小满/Body、Player/Body、Pig_新房/Body、Prop_窗台
        ///   （路径源自 SetupLayerScene / GrayboxVisual 的真实命名与 Body 子物体约定）
        /// - anchors（建筑锚点）：四栋建筑的 anchorId（oldstreet_shopA/_tree/_booth/_shrine），
        ///   贴图留空，等真实立面图就位后填入 _S / _R。
        ///
        /// 【幂等】资产已存在则只选中、不覆盖，避免冲掉你的手动编辑。
        /// </summary>
        [MenuItem("MRS/换皮/创建默认皮肤配置 (DefaultSkinConfig)")]
        public static void CreateDefaultSkinConfig()
        {
            // 本类型只存在于 Editor-only 的 MRS.EditorTools 程序集。配置资产不得放在 Resources 下，
            // 否则 Player 启动时会自动反序列化 Editor-only 类型，产生 serialization layout mismatch。
            const string dir = "Assets/_Project/Data/Skins";
            const string assetPath = dir + "/DefaultSkinConfig.asset";

            var existing = AssetDatabase.LoadAssetAtPath<SceneSkinConfig>(assetPath);
            if (existing != null)
            {
                Selection.activeObject = existing;
                Debug.Log("[换皮] DefaultSkinConfig 已存在，已选中（不覆盖你的手动编辑）。");
                return;
            }

            if (!Directory.Exists(Path.Combine(Application.dataPath, "_Project/Data/Skins")))
                AssetDatabase.CreateFolder("Assets/_Project/Data", "Skins");

            var cfg = CreateInstance<SceneSkinConfig>();
            cfg.sprites = new List<SpriteBinding>
            {
                new SpriteBinding { targetName = "NPC_小满/Body" },
                new SpriteBinding { targetName = "Player/Body" },
                new SpriteBinding { targetName = "Pig_新房/Body" },
                new SpriteBinding { targetName = "Prop_窗台" },
            };
            cfg.anchors = new List<AnchorBinding>
            {
                new AnchorBinding { anchorId = "oldstreet_shopA" },
                new AnchorBinding { anchorId = "oldstreet_tree" },
                new AnchorBinding { anchorId = "oldstreet_booth" },
                new AnchorBinding { anchorId = "oldstreet_shrine" },
            };

            AssetDatabase.CreateAsset(cfg, assetPath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = cfg;
            Debug.Log($"[换皮] 已生成默认皮肤配置：{assetPath}（贴图留空，待美术填入）。");
        }
    }
}
