//------------------------------------------------------------------------------
// 《明日神明 / Tomorrow's Gods》- URP 2D 渲染管线一键配置工具
//
// 【这个工具解决什么问题】
// URP 的 Pipeline Asset / Renderer Data 是 .asset 序列化文件，无法用文本生成，
// 手工在 Project Settings 的 Graphics / Quality / Player / Editor 四处来回点，
// 极易漏配某一处（最常见的坑：只配了 Graphics 没配 Quality，打包后画面发紫）。
// 本脚本把「创建资产 -> 指派到 Graphics/Quality -> 色彩空间 -> 图集模式」
// 全部一次性做完，并可重复执行（已存在则复用，不重复创建）。
//
// 【技术纪律】与 Docs/30-技术/03-Unity技术栈方案（个人AI开发版）保持一致：
//   1. 引擎锁死 Unity 6.3 LTS（6000.3.x），URP 17.3.x，永不升级。
//   2. 必须走 2D Renderer：同图异层依赖 Light2D、Sprite Mask、Sorting Group。
//   3. 同图异层只做「表现层替换」（贴图切换 + 2D 光照 + 色调 + 交叉淡入），
//      绝不做顶点变形。本脚本不做任何顶点相关配置。
//   4. 画质档位（Low/Medium/High）由 Docs/90-技术规范/02 另行拆分资产，
//      本脚本只产出「基准资产」，并把所有 Quality Level 指向它。
//
// 【用法】Unity 菜单：MRS/工程配置/一键配置 URP 2D 管线
//------------------------------------------------------------------------------

using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MRS.EditorTools.Setup
{
    public static class SetupURP2D
    {
        private const string MenuRoot = "MRS/工程配置/";

        // 资产落盘位置。放在 _Project 下，避免和 Unity 默认 Assets/Settings 混淆。
        private const string SettingsFolder = "Assets/_Project/Settings";
        private const string UrpAssetPath = SettingsFolder + "/URP2D-Asset.asset";
        private const string RendererAssetPath = SettingsFolder + "/URP2D-Renderer.asset";

        // URP 包路径，ResourceReloader 用它定位包内默认资源（shader / PostProcessData）。
        private const string UrpPackagePath = "Packages/com.unity.render-pipelines.universal";
        private const string DefaultPostProcessDataPath =
            UrpPackagePath + "/Runtime/Data/PostProcessData.asset";

        [MenuItem(MenuRoot + "一键配置 URP 2D 管线")]
        public static void Run()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine("========== [MRS] URP 2D 管线配置开始 ==========");

            EnsureFolder(SettingsFolder);

            var rendererData = CreateOrLoadRenderer2DData(log);
            var urpAsset = CreateOrLoadUrpAsset(rendererData, log);

            ConfigureUrpAsset(urpAsset, log);
            AssignToGraphicsSettings(urpAsset, log);
            AssignToAllQualityLevels(urpAsset, log);
            ConfigureProjectSettings(log);
            EnsureUrpGlobalSettings(log);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine("========== [MRS] URP 2D 管线配置完成 ==========");
            Debug.Log(log.ToString());
        }

        [MenuItem(MenuRoot + "检查渲染管线配置")]
        public static void Verify()
        {
            var urp = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline;
            var allQualityOk = true;
            var originalLevel = QualitySettings.GetQualityLevel();

            for (var i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                if (QualitySettings.renderPipeline == null)
                    allQualityOk = false;
            }

            QualitySettings.SetQualityLevel(originalLevel, true);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("========== [MRS] 渲染管线配置检查 ==========");
            sb.AppendLine("Graphics.defaultRenderPipeline : "
                + (urp == null ? "❌ 未指派" : urp.name + " (" + urp.GetType().Name + ")"));
            sb.AppendLine("Quality 全部档位已指派           : " + (allQualityOk ? "✅ 是" : "❌ 否"));
            sb.AppendLine("PlayerSettings.colorSpace       : " + PlayerSettings.colorSpace);
            sb.AppendLine("EditorSettings.spritePackerMode : " + EditorSettings.spritePackerMode);

            if (urp is UniversalRenderPipelineAsset urpAsset)
            {
                // m_RendererDataList 是 internal，这里用公开的 rendererDataList（ReadOnlySpan）。
                var renderers = urpAsset.rendererDataList;
                var rendererCount = renderers.Length;
                var is2D = rendererCount > 0 && renderers[0] is Renderer2DData;

                sb.AppendLine("RendererData[0] 是否为 2D       : " + (is2D ? "✅ 是" : "❌ 否"));
                sb.AppendLine("SRP Batcher                     : " + urpAsset.useSRPBatcher);
                sb.AppendLine("RenderScale                     : " + urpAsset.renderScale);
            }

            sb.AppendLine("=============================================");
            Debug.Log(sb.ToString());
        }

        //------------------------------------------------------------------
        // 1. 2D Renderer Data
        //------------------------------------------------------------------

        private static Renderer2DData CreateOrLoadRenderer2DData(System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Renderer2DData>(RendererAssetPath);
            if (existing != null)
            {
                log.AppendLine("· 2D Renderer 已存在，复用：" + RendererAssetPath);
                return existing;
            }

            var data = ScriptableObject.CreateInstance<Renderer2DData>();
            AssetDatabase.CreateAsset(data, RendererAssetPath);

            // 关键：Renderer2DData 带 [ReloadGroup]，包内默认 shader 需要显式回填，
            // 否则 Light2D / Sprite Mask 会拿到空 shader（表现为洋红色）。
            // ResourceReloader 是 public API，直接使用，无需反射。
            ResourceReloader.ReloadAllNullIn(data, UrpPackagePath);

            // postProcessData 的 setter 是 internal，改用 SerializedObject 写入。
            // 这是 Unity 官方 Renderer2DMenus 创建 2D Renderer 时做的同一件事。
            var postProcessData =
                AssetDatabase.LoadAssetAtPath<PostProcessData>(DefaultPostProcessDataPath);
            if (postProcessData != null)
            {
                var so = new SerializedObject(data);
                var prop = so.FindProperty("m_PostProcessData");
                if (prop != null)
                {
                    prop.objectReferenceValue = postProcessData;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            EditorUtility.SetDirty(data);
            log.AppendLine("· 已创建 2D Renderer：" + RendererAssetPath);
            return data;
        }

        //------------------------------------------------------------------
        // 2. URP Asset（带 2D Renderer）
        //------------------------------------------------------------------

        private static UniversalRenderPipelineAsset CreateOrLoadUrpAsset(
            ScriptableRendererData rendererData, System.Text.StringBuilder log)
        {
            var existing =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (existing != null)
            {
                log.AppendLine("· URP Asset 已存在，复用：" + UrpAssetPath);
                return existing;
            }

            // 与 Unity 菜单 Create > Rendering > URP Asset (with 2D Renderer) 完全同构：
            // UniversalRenderPipelineAsset.Create(rendererData) 是 public API（Editor-only）。
            var asset = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(asset, UrpAssetPath);
            EditorUtility.SetDirty(asset);

            log.AppendLine("· 已创建 URP Asset：" + UrpAssetPath);
            return asset;
        }

        //------------------------------------------------------------------
        // 3. URP Asset 参数（面向 2.5D 水彩绘本风）
        //------------------------------------------------------------------

        private static void ConfigureUrpAsset(
            UniversalRenderPipelineAsset asset, System.Text.StringBuilder log)
        {
            // 公开属性直接写，安全且跨小版本稳定。
            asset.renderScale = 1.0f;          // 原生分辨率，水彩笔触不糊
            asset.supportsHDR = true;          // 映界辉光 / 交叉淡入需要 HDR 余量
            asset.supportsCameraDepthTexture = false;  // 2D 排序不依赖深度图，省一次全屏拷贝
            asset.supportsCameraOpaqueTexture = false; // 同图异层走材质参数，不抓屏，省带宽
            asset.useSRPBatcher = true;        // 大量同材质 Sprite 的主要合批手段
            asset.supportsDynamicBatching = false; // 与 SRP Batcher 互斥，保持关闭

            // 内部字段用 SerializedObject 写：找不到就跳过，不会因 URP 小版本差异炸掉。
            var so = new SerializedObject(asset);

            // 让 Inspector 正确显示「2D Renderer」，与 Unity 官方创建结果一致。
            SetIntIfExists(so, "m_RendererType", (int)RendererType._2DRenderer);
            SetIntIfExists(so, "m_DefaultRendererIndex", 0);

            // 2D Sprite 是 Alpha Blend，MSAA 几乎无效却很贵，直接关闭（MsaaQuality.Disabled = 1）。
            SetIntIfExists(so, "m_MSAA", 1);

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            log.AppendLine("· URP Asset 参数已写入（RenderScale=1 / HDR=开 / MSAA=关 / SRPBatcher=开）");
            log.AppendLine("  注：DepthTexture 与 OpaqueTexture 关闭；若后续新增屏幕空间后处理，需手动开启 OpaqueTexture。");
        }

        //------------------------------------------------------------------
        // 4. 指派到 Graphics / Quality
        //------------------------------------------------------------------

        private static void AssignToGraphicsSettings(
            UniversalRenderPipelineAsset asset, System.Text.StringBuilder log)
        {
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = asset;
            log.AppendLine("· GraphicsSettings.defaultRenderPipeline 已指派");
        }

        private static void AssignToAllQualityLevels(
            UniversalRenderPipelineAsset asset, System.Text.StringBuilder log)
        {
            var originalLevel = QualitySettings.GetQualityLevel();
            var names = QualitySettings.names;

            for (var i = 0; i < names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
#pragma warning disable CS0618 // renderPipeline 在部分版本标记为过时，此处仍需逐档写入
                QualitySettings.renderPipeline = asset;
#pragma warning restore CS0618
            }

            QualitySettings.SetQualityLevel(originalLevel, true);
            log.AppendLine("· Quality 全部 " + names.Length + " 个档位已指派（这是最常漏的一步）");
        }

        //------------------------------------------------------------------
        // 5. 工程级设置：色彩空间 + 图集模式
        //------------------------------------------------------------------

        private static void ConfigureProjectSettings(System.Text.StringBuilder log)
        {
            // Linear 是水彩风 + 2D 光照的正确选择：
            // Gamma 下 Light2D 叠加会偏脏，且和 Sprite 的 sRGB 采样不一致。
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                log.AppendLine("· PlayerSettings.colorSpace -> Linear（已修改）");
            }
            else
            {
                log.AppendLine("· PlayerSettings.colorSpace 已是 Linear（无需修改）");
            }

            // Sprite Atlas V2：与 Addressables 协作更好，且是 Unity 6 的主推路径。
            // 注意：切到 V2 会把既有 *.spriteatlas 迁移为 *.spriteatlasv2 并删除旧文件。
            // 本项目尚无图集，此刻迁移零风险；若日后已有 V1 图集，请先备份再执行。
            if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
            {
                EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
                log.AppendLine("· EditorSettings.spritePackerMode -> SpriteAtlasV2（已修改）");
            }
            else
            {
                log.AppendLine("· EditorSettings.spritePackerMode 已是 SpriteAtlasV2（无需修改）");
            }

            log.AppendLine("  UI Toolkit 无需额外配置：com.unity.modules.uielements + com.unity.ugui 已就位，");
            log.AppendLine("  Panel Settings 走 Unity 6 默认（需自建资产时：Create > UI Toolkit > Panel Settings Asset）。");
        }

        //------------------------------------------------------------------
        // 6. URP Global Settings（最佳实践：主动创建，避免控制台刷警告）
        //------------------------------------------------------------------

        private static void EnsureUrpGlobalSettings(System.Text.StringBuilder log)
        {
            try
            {
                var type = typeof(UniversalRenderPipelineAsset).Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalRenderPipelineGlobalSettings");

                var method = type?.GetMethod(
                    "Ensure", BindingFlags.NonPublic | BindingFlags.Static);

                if (method != null)
                {
                    method.Invoke(null, new object[] { true });
                    log.AppendLine("· URP Global Settings 已确保存在");
                }
                else
                {
                    log.AppendLine("· 跳过 URP Global Settings（Ensure 未找到，URP 会在首次渲染时自动创建）");
                }
            }
            catch (Exception e)
            {
                // 非致命：URP 会在首次创建管线时兜底创建。
                log.AppendLine("· URP Global Settings 创建失败（可忽略）：" + e.Message);
            }
        }

        //------------------------------------------------------------------
        // 工具方法
        //------------------------------------------------------------------

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;

            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var name = Path.GetFileName(folder);

            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, name);
        }

        private static void SetIntIfExists(SerializedObject so, string propertyName, int value)
        {
            var prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                Debug.LogWarning("[SetupURP2D] 未找到序列化字段：" + propertyName
                    + "（URP 版本可能已变更，已跳过）");
                return;
            }

            prop.intValue = value;
        }
    }
}
