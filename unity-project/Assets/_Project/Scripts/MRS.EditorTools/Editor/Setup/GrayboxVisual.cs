using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 灰盒视觉辅助（P0 色块关卡升级）。
    ///
    /// 【为什么单独一个文件】
    /// 两个场景生成器（SetupSandboxScene / SetupLayerScene）都要把"灰盒方块"
    /// 升级成"可读的水彩色块"。这些构建逻辑放一处，避免两个脚本各抄一份、
    /// 改色板时漏改其中一个。
    ///
    /// 【设计红线（与 UI-01 §0 / §6 同源）】
    /// - 现实 = 暖中性；映界 = 冷青 + 暖光点。
    /// - 无纯黑描边、无霓虹、无高对比闪烁；色觉友好（不靠红绿区分）。
    /// - 全部零美术资产依赖：柔边精灵与色板都在编辑器里程序生成 / 常量定义。
    /// - 这些是占位，未来由真实美术资产整体替换；替换只需改 <see cref="VisualStyle"/> 一处。
    /// </summary>
    public static class GrayboxVisual
    {
        private const string SoftSpritePath = "Assets/_Project/Art/Graybox/SoftBlock.png";
        private const int SoftSize = 64;

        // ============ 柔边水彩精灵 ============

        /// <summary>
        /// 程序生成一张柔边水彩方块精灵（圆角软边 + 竖直渐变 + 微纸纹）。
        /// 全工程只此一张，幂等。
        ///
        /// 【为什么不直接用原来的硬方块】
        /// 硬方块 = 程序员矩形，一眼假。柔边 + 轻微明暗渐变让同样的色块
        /// 读起来像"水彩晕开的一团"，契合项目的纸纹水彩基调，且仍零资产。
        /// </summary>
        public static Sprite EnsureSoftBlockSprite()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(SoftSpritePath);
            if (existing != null) return existing;

            int s = SoftSize;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            // 固定种子的伪随机：纸纹每次生成一致，不会因为重跑菜单而"抖一下"
            var rnd = new System.Random(1337);

            for (int y = 0; y < s; y++)
            {
                float vy = y / (float)(s - 1);
                // 竖直渐变：顶部更亮，给体积感（颜色由 renderer.color 染色，这里只调亮度）
                float grad = Mathf.Lerp(1.04f, 0.86f, vy);

                for (int x = 0; x < s; x++)
                {
                    float vx = x / (float)(s - 1);
                    // 到中心归一化距离，取 max → 软边矩形（不是圆，保留"色块"语义）
                    float dx = Mathf.Abs(vx - 0.5f) * 2f;
                    float dy = Mathf.Abs(vy - 0.5f) * 2f;
                    float d = Mathf.Max(dx, dy);

                    // 80% 半径内不透明，向外 20% 柔化到全透明
                    float alpha = 1f - Smoothstep(0.80f, 1.0f, d);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, new Color(0f, 0f, 0f, 0f)); continue; }

                    float grain = ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                    float v = Mathf.Clamp01(grad + grain);
                    tex.SetPixel(x, y, new Color(v, v, v, alpha));
                }
            }

            // 第二个参数 makeNoLongerReadable 必须 false：紧接着还要 EncodeToPNG，
            // 传 true 会丢 CPU 侧数据 → "Texture is not readable"（立面贴图踩过的坑）。
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (png == null || png.Length == 0)
            {
                Debug.LogError($"[GrayboxVisual] 柔边精灵编码失败：{SoftSpritePath}");
                return null;
            }

            File.WriteAllBytes(SoftSpritePath, png);
            AssetDatabase.ImportAsset(SoftSpritePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(SoftSpritePath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePivot = new Vector2(0.5f, 0.5f);
                importer.spritePixelsPerUnit = SoftSize;
                importer.filterMode = FilterMode.Bilinear;   // 柔边放大不出现硬色阶
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SoftSpritePath);
            if (sprite == null) Debug.LogError($"[GrayboxVisual] {SoftSpritePath} 没能导入成 Sprite。");
            return sprite;
        }

        // ============ 实体构建器 ============

        /// <summary>
        /// 角色 = 身体 + 头部两段色块，读出"人形"。身体在根下、头在子物体，
        /// 故 bodyRenderer 应指向 Body 子物体（见 Setup 脚本里的 SetRef）。
        /// </summary>
        public static GameObject MakeCharacter(string name, Sprite soft, Color bodyColor, Color headColor,
            Vector2 size, Vector3 position, int sortingOrder, Transform parent)
        {
            var root = new GameObject(name);
            if (parent != null) root.transform.SetParent(parent, false);
            // 【2026-11-15 同类隐患治理】原写 transform.position（世界坐标）。
            // 当前所有调用的 parent 都是 null，故未暴露问题；但和 MakeQuadSoft
            // 是同一个坑，一旦将来把角色挂到有偏移的父级下就会整体漂移。
            root.transform.localPosition = position;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(size.x, size.y, 1f);
            var br = body.AddComponent<SpriteRenderer>();
            br.sprite = soft;
            br.color = bodyColor;
            br.sortingOrder = sortingOrder;

            var head = new GameObject("Head");
            head.transform.SetParent(root.transform, false);
            head.transform.localScale = new Vector3(0.5f, 0.5f, 1f);
            // 根不缩放，localPosition 即世界偏移：头顶略高出身体中线
            head.transform.localPosition = new Vector3(0f, size.y * 0.5f + 0.12f, 0f);
            var hr = head.AddComponent<SpriteRenderer>();
            hr.sprite = soft;
            hr.color = headColor;
            hr.sortingOrder = sortingOrder + 1;

            return root;
        }

        /// <summary>道具 = 单块、偏暗、无头，读作物件。</summary>
        public static GameObject MakeProp(string name, Sprite soft, Color color,
            Vector2 size, Vector3 position, int sortingOrder, Transform parent)
        {
            return MakeQuadSoft(name, soft, color, size, position, sortingOrder, parent);
        }

        /// <summary>
        /// 界域之门 = 两根冷色立柱 + 门楣 + 一道暖光核（通往映界的暗示）。
        /// </summary>
        public static GameObject MakeGate(string name, Sprite soft, Color pillar, Color glow, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.position = position;

            MakeQuadSoft("PillarL", soft, pillar, new Vector2(0.30f, 2.2f), new Vector3(-0.38f, -0.4f, 0f), 8, root.transform);
            MakeQuadSoft("PillarR", soft, pillar, new Vector2(0.30f, 2.2f), new Vector3(0.38f, -0.4f, 0f), 8, root.transform);
            MakeQuadSoft("Lintel", soft, pillar, new Vector2(1.10f, 0.30f), new Vector3(0f, 0.72f, 0f), 8, root.transform);

            var glowGo = MakeQuadSoft("Glow", soft, glow, new Vector2(0.66f, 1.9f), new Vector3(0f, -0.25f, 0f), 7, root.transform);
            // 暖光核半透明，不喧宾夺主
            glowGo.GetComponent<SpriteRenderer>().color = new Color(glow.r, glow.g, glow.b, 0.32f);
            return root;
        }

        /// <summary>
        /// 中景城镇剪影：几块柔边色块，给场景"落地感"，
        /// 避免角色悬浮在纯色雾里。不参与碰撞、不视差（作为近景背景即可）。
        /// </summary>
        public static void BuildTownSilhouette(Sprite soft, Transform parent, Color color)
        {
            MakeQuadSoft("Town_0", soft, color, new Vector2(3.0f, 3.2f), new Vector3(-9f, -0.6f, 0f), 2, parent);
            MakeQuadSoft("Town_1", soft, color, new Vector2(2.4f, 2.4f), new Vector3(-5f, -0.9f, 0f), 3, parent);
            MakeQuadSoft("Town_2", soft, color, new Vector2(2.0f, 1.8f), new Vector3(-1.5f, -1.1f, 0f), 2, parent);
            MakeQuadSoft("Town_3", soft, color, new Vector2(3.4f, 3.0f), new Vector3(3f, -0.7f, 0f), 3, parent);
            MakeQuadSoft("Town_4", soft, color, new Vector2(2.8f, 2.2f), new Vector3(7f, -1.0f, 0f), 2, parent);
            MakeQuadSoft("Town_5", soft, color, new Vector2(3.0f, 2.6f), new Vector3(10f, -0.8f, 0f), 3, parent);
        }

        /// <summary>柔边版 MakeQuad（单精灵、无子物体），供道具 / 门 / 城镇复用。</summary>
        private static GameObject MakeQuadSoft(string name, Sprite sprite, Color color,
            Vector2 size, Vector3 position, int sortingOrder, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            // 【2026-11-15 修复】原写 transform.position（世界坐标）。父级带偏移时，
            // 子物体会被拽回世界原点附近：MakeGate 的 root 在 x=5.5，四个子物体的
            // 局部偏移（±0.38 / 0）被当成世界坐标，视觉门实际画在 x≈0，与
            // LayerSwitchInteractable 的交互点错开 5.5 世界单位。
            // 一律改用 localPosition：parent==null 时等价世界坐标，
            // parent!=null 时才是调用方写下这些偏移量的本意。
            // 影响面复核：BuildTownSilhouette 的 parent 是原点的 World、
            // MakeProp 的全部调用 parent=null，改后行为逐位不变；只有 MakeGate 被修正。
            go.transform.localPosition = position;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.color = color;
            r.sortingOrder = sortingOrder;
            return go;
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // ============ 过曝遮罩（缩小穿越用） ============

        /// <summary>
        /// 生成一张全屏过曝遮罩（Canvas + CanvasGroup + Image）。
        ///
        /// 【为什么不是复用 LayerTransitionDirector 的薄雾】
        /// 薄雾是"世界在变"的柔化层，逻辑挂在 LayerTransitionDirector 上；
        /// 过曝是"缩小穿越"的闪光层，逻辑挂在 WorldStackDirector 上。
        /// 两者可在同一帧共存（薄雾排序 500、过曝 600），互不耦合。
        /// 颜色取暖白而非纯白：纯白在深色场景上会瞬盲式闪烁，违反 UI 规范的"无高对比闪烁"。
        /// </summary>
        public static CanvasGroup BuildOverexposureOverlay(int sortingOrder = 600)
        {
            var go = new GameObject("Overexposure");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var imageGo = new GameObject("OverexposureImage");
            imageGo.transform.SetParent(go.transform, false);
            var image = imageGo.AddComponent<Image>();
            image.color = new Color(0.96f, 0.98f, 1f);
            image.raycastTarget = false;

            var rect = imageGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            return group;
        }
    }

    /// <summary>
    /// 色块阶段的世界调色板。现实暖、映界冷；无纯黑纯白、无霓虹。
    /// 未来接入真实美术时，只改这里（场景由生成菜单重建）。
    /// </summary>
    public static class VisualStyle
    {
        // 摄像机背景
        public static readonly Color CameraBgSurface = new Color(0.17f, 0.16f, 0.22f);
        public static readonly Color CameraBgReflectia = new Color(0.09f, 0.09f, 0.16f);

        // 角色（现实暖调，靠 Hue 区分而非尺寸）
        public static readonly Color PlayerBody = new Color(0.93f, 0.87f, 0.74f); // 暖奶油
        public static readonly Color PlayerHead = new Color(0.97f, 0.93f, 0.86f);
        public static readonly Color NpcBody = new Color(0.80f, 0.71f, 0.88f);    // 藕紫玫瑰
        public static readonly Color NpcHead = new Color(0.88f, 0.83f, 0.94f);

        // 道具 / 场景物件（中性偏暖、偏暗）
        public static readonly Color PropBody = new Color(0.56f, 0.50f, 0.43f);

        // 界域之门（映界冷调 + 暖光核）
        public static readonly Color GatePillar = new Color(0.35f, 0.33f, 0.52f);  // 靛蓝立柱
        public static readonly Color GateGlow = new Color(0.95f, 0.78f, 0.45f);    // 暖光点

        // 城镇剪影（中景可读性）
        public static readonly Color TownFar = new Color(0.30f, 0.28f, 0.36f);
        public static readonly Color TownReflectia = new Color(0.18f, 0.17f, 0.30f);
    }
}
