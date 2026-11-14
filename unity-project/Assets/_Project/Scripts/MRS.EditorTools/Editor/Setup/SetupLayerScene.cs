using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using MRS.Core.Chapter;
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键搭建「双层灰盒场景」（P2：同图异层实机验证）。
    ///
    /// 【为什么单独建一个脚本，而不是改 SetupSandboxScene】
    /// 旧脚本生成的 Sandbox.unity 已经跑通并入库，改它等于拿已知正确的东西去冒险。
    /// 本脚本生成独立的 <c>LayerSandbox.unity</c>，两套场景互不干扰：
    /// 一个验基础闭环，一个验同图异层，谁坏了都影响不到另一个。
    ///
    /// 【它验证的是什么】
    /// 同图异层的全部赌注压在一句话上：
    /// 「同一个场景、同一套碰撞体，只在视觉层交叉淡入，玩家就会相信世界变了。」
    /// 这句话不验证就是假设。本场景让它在 0.8 秒内真实发生一次 ——
    /// 天空、远山、地面、四栋建筑、窗户的光，全部同步从白天的青禾镇滑向映界。
    ///
    /// 【纪律】与 SetupDialogueScene 一致：不覆盖已有资产、可重复执行。
    ///
    /// 【画面红线】配色为中低明度暮色调，最暗 0.10、最亮 0.60，
    /// 无纯黑纯白、无高对比闪烁 —— 过渡本身必须能直视。
    /// </summary>
    public static class SetupLayerScene
    {
        private const string ScenesFolder = "Assets/_Project/Scenes";
        private const string ScenePath = ScenesFolder + "/LayerSandbox.unity";
        private const string ArtFolder = "Assets/_Project/Art/Graybox";

        /// <summary>灰盒通用方块（视差层、角色、道具都用它）。</summary>
        private const string SquareSpritePath = ArtFolder + "/GrayboxSquare.png";

        /// <summary>现实层立面贴图。</summary>
        private const string SurfaceSpritePath = ArtFolder + "/Facade_Surface.png";

        /// <summary>映界层立面贴图。</summary>
        private const string ReflectiaSpritePath = ArtFolder + "/Facade_Reflectia.png";

        private const string SkinMaterialPath = ArtFolder + "/SkinAnchor.mat";
        private const string SkinShaderName = "MRS/SkinAnchor";

        // ---- 对话接线（切换日 3b-1：LayerSandbox 播自己的场景图，不再吃整章巨图）----
        // 路径、地址、入口节点三处必须同时改：地址是运行期寻址真源，路径只是编辑器里取引用的键，
        // 入口 id 换了图就不存在，任何一处漏改都是「进图后找不到节点」的静默哑火。
        private const string GraphPath =
            "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_s1_shop_night.asset";
        private const string GraphAddress = "game/dialogue/ch1_s1_shop_night";
        private const string SceneStartNodeId = "s1_01";

        /// <summary>
        /// 支线图地址：三条支线（br_shelf_ / br_wood_ / br_paint_）自 3b-2-lite 起独立成图
        /// （入口 <c>CsvImporter.ImportDialogueCh1Branch</c>，默认入口 br_shelf_01，*_08 终端不回汇）。
        /// 窗台必须显式指它：留空 = 走 runner 默认图 = s1 场景图，那里没有 br_* 命名空间。
        /// 巨图里的 br_* 副本按 2026-11-07 裁决保留作历史稿，**不再是运行期真源**，
        /// 所以 ImportDialogueCh1 的 extra 实参故意不摘（摘了会在下次重导时静默删掉那 27 个节点）。
        /// </summary>
        private const string BranchGraphAddress = "game/dialogue/ch1_branch";

        /// <summary>立面贴图边长。PPU 取同值，于是精灵正好是 1×1 世界单位，缩放即尺寸。</summary>
        private const int FacadePixels = 64;

        /// <summary>世界层过渡时长。与 WorldStateDirector 的推荐值一致。</summary>
        private const float TransitionDuration = 0.8f;

        // 【菜单路径不能有斜杠】MenuItem 把 "/" 当层级分隔符 ——
        // 早先写成「（现实/映界）」被拆成了两级子菜单。改用「与」字，路径保持扁平。
        [MenuItem("MRS/工程配置/创建双层灰盒场景（现实与映界）", priority = 22)]
        public static void CreateLayerScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SetupDialogueScene.EnsureFolder(ArtFolder);
            SetupDialogueScene.EnsureFolder(ScenesFolder);

            var square = EnsureSquareSprite();
            var surface = EnsureFacadeSprite(SurfaceSpritePath, SurfacePalette);
            var reflectia = EnsureFacadeSprite(ReflectiaSpritePath, ReflectiaPalette);
            var soft = GrayboxVisual.EnsureSoftBlockSprite();

            if (square == null || surface == null || reflectia == null)
            {
                EditorUtility.DisplayDialog(
                    "创建失败",
                    "无法生成灰盒贴图。请检查 Assets/_Project/Art/Graybox 是否可写。", "好");
                return;
            }

            var skinMaterial = EnsureSkinMaterial();

            // 与 SetupSandboxScene 同策略：不自己拼「主题 → PanelSettings」两步，
            // 那条链路有过返回 null 的记录，统一走四条来源逐级兜底的 ResolvePanelSettings。
            var panelSettings = SetupDialogueScene.ResolvePanelSettings();
            if (panelSettings == null)
                Debug.LogError("[Setup] 工程内没有任何可用的 PanelSettings，对话 UI 不会渲染。");

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var player = BuildPlayer(soft);
            BuildCamera(player.transform);

            var worldRoot = new GameObject("World").transform;
            BuildParallax(square, worldRoot);
            BuildGround(square, worldRoot);
            GrayboxVisual.BuildTownSilhouette(soft, worldRoot, VisualStyle.TownReflectia);
            BuildAnchors(surface, reflectia, skinMaterial, worldRoot);

            var mist = BuildMist(square);
            var overexposure = GrayboxVisual.BuildOverexposureOverlay();
            var systems = BuildSystems(mist, overexposure);

            BuildNpc(soft, systems.runner);
            BuildProp(soft, systems.runner);
            BuildGate(soft);
            BuildFragmentEntry(soft);
            // 猪圈：时间跳跃过场结束后，玩家被送到这里，接上"明天见"的收尾剧情。
            BuildPigsty(soft, surface, reflectia, skinMaterial);
            BuildDialogueUi(panelSettings, systems.runner, systems.save);

            // 【P1】存档 UI：菜单 + 右上角提示 + 实时状态桥接
            SetupSaveUi.Build(panelSettings, "ch1", 1);

            // 【P3】手账（Codex）UI：图鉴 + 科普手账，Tab 呼出
            SetupCodexUi.Build(panelSettings);

            // 【P5】任务追踪条（左上角目标）+ 按键提示气泡（靠近时"按 E …"）
            SetupHudUi.Build(panelSettings);

            // 【音频】常驻单例，独占「Audio」物体。启动即播 bgm.surface（当前为合成占位音），
            // 切层时听觉自动跟随变闷。
            SetupAudio.Build();

            // 与 SetupDialogueScene 同序：先让资产落盘（GUID 稳定），再存引用它们的场景
            SetupDialogueScene.EnsureScenePanelSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            SetupDialogueScene.AddSceneToBuildSettings(ScenePath);

            Selection.activeGameObject = player;

            EditorUtility.DisplayDialog(
                "双层灰盒场景已就绪",
                $"场景：{ScenePath}\n\n" +
                "点 Play 后（这是第一章主流程场景）：\n" +
                "· A/D 或 ←/→：走动\n" +
                "· 走到小满旁按 E：开始便利店对话；**对话结束会自动沉入映界**并解锁碎片入口\n" +
                "  （按 T 切层仍可手动调试，但主线请走对话 → 映界）\n" +
                "· 走到「碎片入口」旁按 E：镜头推近 + 过曝 → 进入碎片世界\n" +
                "· 在碎片世界打赢共鸣对决 → 门解锁 → 回到映界 → 触发「三个月后」过场\n" +
                "· 走到「界域之门」旁按 E：也可手动切层（调试用）\n" +
                "· 通关后会自动弹出「感谢试玩」屏；问卷链接填在场景物体 DemoEndScreen 上\n\n" +
                "验证清单：\n" +
                "1. 完成小满对话后画面自动沉入映界（薄雾 0.8 秒）\n" +
                "2. 对话前碎片入口是锁的（无标记），对话后才出现\n" +
                "3. 四栋建筑的立面与窗光交叉淡入（锚点生效）\n" +
                "4. 连按 T 不会出现画面抽搐（过渡中被忽略）",
                "开始测试");
        }

        // ============ 灰盒贴图 ============

        /// <summary>
        /// 通用白方块。复用 SetupSandboxScene 已生成的那张，不制造第二份。
        /// 若旧场景尚未生成过，则现场补一张，保证本脚本可独立执行。
        /// </summary>
        private static Sprite EnsureSquareSprite()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
            if (existing != null) return existing;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, Color.white);

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            File.WriteAllBytes(SquareSpritePath, png);
            AssetDatabase.ImportAsset(SquareSpritePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(SquareSpritePath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePivot = new Vector2(0.5f, 0.5f);
                importer.spritePixelsPerUnit = size;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
        }

        /// <summary>
        /// 生成一张程序化的建筑立面贴图（渐变底 + 深色边框 + 3×2 窗格）。
        ///
        /// 【为什么画成"有窗户的楼"而不是纯色块】
        /// 纯色块的交叉淡入只表现为"颜色变了一下"，很难判断是否真的在过渡；
        /// 而窗格是有结构的图案，现实与映界的窗光差异（冷反射 → 暖灯火）
        /// 让"同一个东西换了一副样子"这件事一眼可见。
        /// 成本仍是零美术资产 —— 几十行像素填充而已。
        /// </summary>
        private static Sprite EnsureFacadeSprite(string path, FacadePalette palette)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing != null) return existing;

            int size = FacadePixels;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);

            const int border = 3;
            int[] winX = { 9, 35 };
            int[] winY = { 11, 27, 43 };
            const int winW = 14;
            const int winH = 11;

            for (int y = 0; y < size; y++)
            {
                float t = y / (float)(size - 1);
                Color row = Color.Lerp(palette.Bottom, palette.Top, t);

                for (int x = 0; x < size; x++)
                {
                    Color c = row;

                    bool isBorder =
                        x < border || x >= size - border || y < border || y >= size - border;
                    if (isBorder) c = Color.Lerp(palette.Frame, row, 0.3f);

                    for (int r = 0; r < winY.Length; r++)
                    {
                        if (y < winY[r] || y >= winY[r] + winH) continue;
                        for (int col = 0; col < winX.Length; col++)
                        {
                            if (x >= winX[col] && x < winX[col] + winW) c = palette.Glass;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            // 第二个参数是 makeNoLongerReadable —— 传 true 会丢弃 CPU 侧像素数据，
            // 紧接着的 EncodeToPNG 就报 "Texture is not readable"。
            // 这里还要编码落盘，必须保留可读。
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            if (png == null || png.Length == 0)
            {
                Debug.LogError($"[Setup] 立面贴图编码失败：{path}");
                return null;
            }

            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePivot = new Vector2(0.5f, 0.5f);
                importer.spritePixelsPerUnit = FacadePixels;
                // 立面带渐变，用 Bilinear；Point 会在放大后出现明显色阶
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) Debug.LogError($"[Setup] {path} 没能导入成 Sprite。");
            return sprite;
        }

        /// <summary>
        /// 锚点共用材质。
        ///
        /// 【为什么必须落一个资产，而不是让运行时兜底】
        /// SkinAnchor 只写 PropertyBlock，从不指定材质；若渲染器挂的是默认材质，
        /// 那几个属性根本不存在 —— 贴图传了、_Blend 传了、画面一动不动，且没有任何报错。
        /// 落一份资产至少保证"第一次就对"；运行时自检仍保留，作为第二道防线。
        /// </summary>
        private static Material EnsureSkinMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath);
            if (existing != null) return existing;

            var shader = Shader.Find(SkinShaderName);
            if (shader == null)
            {
                Debug.LogError(
                    $"[Setup] 找不到着色器 {SkinShaderName}（应在 {ArtFolder}/Shaders/SkinAnchor.shader）。" +
                    "锚点不会有交叉淡入效果，但场景其余部分仍可运行。");
                return null;
            }

            var material = new Material(shader) { name = "SkinAnchor" };
            AssetDatabase.CreateAsset(material, SkinMaterialPath);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath);
        }

        // ============ 场景构件 ============

        private static GameObject BuildPlayer(Sprite soft)
        {
            var go = GrayboxVisual.MakeCharacter("Player", soft,
                VisualStyle.PlayerBody, VisualStyle.PlayerHead,
                new Vector2(0.7f, 1.3f),
                new Vector3(-3f, -0.9f, 0f), 10, null);
            go.tag = "Player";

            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

            go.AddComponent<BoxCollider2D>().size = Vector2.one;

            var controller = go.AddComponent<PlayerController>();
            var so = new SerializedObject(controller);
            SetupDialogueScene.SetRef(so, "bodyRenderer", go.transform.Find("Body").GetComponent<SpriteRenderer>());
            so.ApplyModifiedPropertiesWithoutUndo();

            return go;
        }

        private static void BuildCamera(Transform target)
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            go.transform.position = new Vector3(target.position.x, target.position.y + 1f, -10f);

            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            // 映界相机的基准正交尺寸 = 8.0（规范：缩小穿越从这里 8.0 → 碎片 3.2）
            cam.orthographicSize = 8f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.15f, 0.19f);

            // 脚本造相机不会自带 AudioListener（「Create > Camera」菜单才会）。
            // 少了它，所有 AudioSource 静默无声，只在 Console 留一句告警。
            go.AddComponent<AudioListener>();

            var follow = go.AddComponent<CameraFollow2D>();
            var so = new SerializedObject(follow);
            SetupDialogueScene.SetRef(so, "target", target);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 摄像机背景跟着 blend 走：白天青灰 → 映界深靛。
            // 这是最便宜也最有效的「天黑了」信号，成本只有一个 Color.Lerp。
            var tint = go.AddComponent<BlendTint>();
            so = new SerializedObject(tint);
            SetColor(so, "surfaceBackground", VisualStyle.CameraBgSurface);
            SetColor(so, "reflectiaBackground", VisualStyle.CameraBgReflectia);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildParallax(Sprite square, Transform parent)
        {
            foreach (var def in Layers)
            {
                var go = MakeQuad(def.Name, square, def.SurfaceColor,
                    new Vector2(def.Width, def.Height),
                    new Vector3(def.X, def.Y, def.Z),
                    def.SortingOrder, parent);

                go.AddComponent<ParallaxLayer>();
                var so = new SerializedObject(go.GetComponent<ParallaxLayer>());
                SetFloat(so, "surfaceFactor", def.SurfaceFactor);
                SetFloat(so, "reflectiaFactor", def.ReflectiaFactor);
                so.ApplyModifiedPropertiesWithoutUndo();

                var tint = go.AddComponent<BlendTint>();
                so = new SerializedObject(tint);
                SetColor(so, "surfaceColor", def.SurfaceColor);
                SetColor(so, "reflectiaColor", def.ReflectiaColor);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BuildGround(Sprite square, Transform parent)
        {
            var ground = MakeQuad("Ground", square,
                new Color(0.21f, 0.20f, 0.25f),
                new Vector2(80f, 1f),
                new Vector3(0f, -2.1f, 0f), 0, parent);
            ground.AddComponent<BoxCollider2D>().size = Vector2.one;

            var tint = ground.AddComponent<BlendTint>();
            var so = new SerializedObject(tint);
            SetColor(so, "surfaceColor", new Color(0.21f, 0.20f, 0.25f));
            SetColor(so, "reflectiaColor", new Color(0.12f, 0.11f, 0.21f));
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildAnchors(
            Sprite surface, Sprite reflectia, Material skinMaterial, Transform parent)
        {
            foreach (var def in Anchors)
            {
                var go = MakeQuad(def.Name, surface, Color.white,
                    def.Size, def.Position, def.SortingOrder, parent);

                // 先停用再加组件：AddComponent 会立刻触发 OnEnable，
                // 那时 anchorId 还是空的，呼吸相位偏移会算成 0 ——
                // 结果是所有锚点同步呼吸，看起来非常假。
                // 停用 → 填字段 → 启用，OnEnable 就能拿到正确的 id。
                go.SetActive(false);

                if (skinMaterial != null)
                    go.GetComponent<SpriteRenderer>().sharedMaterial = skinMaterial;

                if (def.SurfaceExtra != ExtraKind.None)
                    BuildExtra(go, def.SurfaceExtra, surface, def.SortingOrder + 1);
                if (def.ReflectiaExtra != ExtraKind.None)
                    BuildExtra(go, def.ReflectiaExtra, reflectia, def.SortingOrder + 1);

                var anchor = go.AddComponent<SkinAnchor>();
                anchor.anchorId = def.AnchorId;
                anchor.kind = def.Kind;
                anchor.surfaceSprite = surface;
                anchor.reflectiaSprite = reflectia;
                anchor.breatheEnabled = true;
                anchor.breatheAmplitude = def.BreatheAmplitude;
                anchor.breatheSpeed = 0.35f;
                anchor.parallaxFactor = def.ParallaxFactor;
                anchor.surfaceExtra = def.SurfaceExtra != ExtraKind.None
                    ? go.transform.Find("Extra_Surface")?.gameObject
                    : null;
                anchor.reflectiaExtra = def.ReflectiaExtra != ExtraKind.None
                    ? go.transform.Find("Extra_Reflectia")?.gameObject
                    : null;

                go.SetActive(true);
            }
        }

        /// <summary>锚点的附加物：现实专属 / 映界专属，由 SkinAnchor 交叉显隐。</summary>
        private static void BuildExtra(
            GameObject parent, ExtraKind kind, Sprite sprite, int sortingOrder)
        {
            bool isReflectia = kind == ExtraKind.Reflectia;
            string childName = isReflectia ? "Extra_Reflectia" : "Extra_Surface";

            var go = MakeQuad(childName, sprite,
                isReflectia ? new Color(0.58f, 0.48f, 0.30f) : new Color(0.35f, 0.30f, 0.26f),
                isReflectia ? new Vector2(0.3f, 0.3f) : new Vector2(0.12f, 0.5f),
                Vector3.zero, sortingOrder, parent.transform);

            go.transform.localPosition = isReflectia
                ? new Vector3(0.85f, 1.1f, -0.05f)
                : new Vector3(-0.8f, 0.95f, -0.05f);
        }

        /// <summary>
        /// 薄雾遮罩：一层 Canvas + CanvasGroup。
        ///
        /// 【为什么用 UGUI Canvas 而不是 UI Toolkit】
        /// LayerTransitionDirector 的字段类型就是 CanvasGroup（既有设计，不推翻）；
        /// 而且它只需要一块会变透明的全屏色块，UGUI 的 Image 正好是最省的实现。
        /// 它渲染在摄像机之上、对话 UI 之下 —— 遮住世界但不遮住对话，正是想要的分层。
        /// </summary>
        private static CanvasGroup BuildMist(Sprite square)
        {
            var go = new GameObject("Mist");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var imageGo = new GameObject("MistImage");
            imageGo.transform.SetParent(go.transform, false);

            // Image 必须写全称：UnityEngine.UI 与 UnityEngine.UIElements 各有一个 Image，
            // 而本文件两个 using 都要（PanelSettings 来自 UI Toolkit），
            // 光写 Image 就是 CS0104 二义性。这里要的是 UGUI 那个。
            var image = imageGo.AddComponent<UnityEngine.UI.Image>();
            image.sprite = square;
            // 淡暖白，不是纯白：纯白在深色场景上会闪
            image.color = new Color(0.82f, 0.86f, 0.98f);
            image.raycastTarget = false;

            var rect = imageGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            return group;
        }

        private static LayerSystems BuildSystems(CanvasGroup mist, CanvasGroup overexposure)
        {
            // 【常驻单例必须独占 GameObject —— 不可违反】
            // DontDestroyOnLoad 的作用域是整个 GameObject。若某个常驻单例与别的系统
            // 共用容器，它常驻时会把同一容器上的兄弟组件（WorldStackDirector /
            // Chapter1Director / LayerSwitchInput）一起拖进常驻场景。
            // 后果是新场景里那些系统的新实例会被各自的单例守卫销毁，
            // 留下上一场景的陈旧实例 —— 表现为「进了新场景，画面正常，人却一动不动」。
            // 所以每一个 DontDestroyOnLoad 的单例都独占一个物体，绝不与他人共享容器。
            var saveGo = new GameObject("SaveSystem");
            var save = saveGo.AddComponent<SaveSystem>();

            var worldGo = new GameObject("WorldState");
            var world = worldGo.AddComponent<WorldStateDirector>();

            var so = new SerializedObject(world);
            SetFloat(so, "transitionDuration", TransitionDuration);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 场景级系统：不常驻，随场景生灭。
            var go = new GameObject("Systems");

            // 层间过渡演出（薄雾）。它引用的是**本场景**的薄雾遮罩，所以必须是场景级
            // 组件；挂在常驻物体上会随 DontDestroyOnLoad 存活到下一场景，那时 mistOverlay
            // 指向的物体已被销毁，薄雾静默失效（不报错，只是演出缺一块）。
            // 它只向 WorldStateDirector 问一个过渡时长，无需同体（已去掉 RequireComponent）。
            var transition = go.AddComponent<LayerTransitionDirector>();
            so = new SerializedObject(transition);
            SetupDialogueScene.SetRef(so, "mistOverlay", mist);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 缩小穿越演出（L3 碎片世界）：过曝遮罩由 WorldStackDirector 驱动，
            // 与 LayerTransitionDirector 的薄雾互不耦合（排序 600 > 500）。
            var stack = go.AddComponent<WorldStackDirector>();
            so = new SerializedObject(stack);
            SetupDialogueScene.SetRef(so, "overexposureOverlay", overexposure);
            so.ApplyModifiedPropertiesWithoutUndo();

            go.AddComponent<LayerSwitchInput>();

            // 【心尘数值源】只在映界场景挂。
            // 碎片世界（FragmentSandbox）刻意不挂 —— 那里暂停累积。
            // 用"有没有这个组件"表达"这里积不累积"，比一个 isInsideFragment 开关可靠：
            // 开关会忘设，组件不会。
            go.AddComponent<DustSystem>();

            // 第一章流程导演：串起"对话 → 切映界 → 碎片 → 共鸣 → 退出 → 时间跳跃"。
            // 【数据驱动】流程不再写死在代码里，而是读 ChapterSequenceConfig 资产。
            // 改主线只需编辑那份资产，本组件不用动。
            var chapter = go.AddComponent<Chapter1Director>();
            var chapterSo = new SerializedObject(chapter);
            SetupDialogueScene.SetRef(chapterSo, "sequence", SetupChapterSequence.Build());
            chapterSo.ApplyModifiedPropertiesWithoutUndo();

            var runnerGo = new GameObject("DialogueRunner");
            var runner = runnerGo.AddComponent<DialogueRunner>();

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(GraphPath);
            if (graph == null)
            {
                Debug.LogWarning(
                    $"[Setup] 没找到 {GraphPath}。场景已建好，但对话图未接线 —— " +
                    "请把资产拖到 Runner 的 graph 字段。");
            }

            so = new SerializedObject(runner);
            // 地址与引用必须成对写：AddComponent 只会带上 DialogueRunner 代码里的默认地址（巨图），
            // 而 Awake 是「地址解析成功才覆盖引用、失败则静默沿用引用」—— 只改一边就会留下
            // 「看着像切好了，其实还在播巨图」的回落路径。两边都指同一张图，回落才在数据上不存在。
            SetString(so, "graphAddress", GraphAddress);
            SetupDialogueScene.SetRef(so, "graph", graph);
            SetupDialogueScene.SetRef(so, "saveSystem", save);
            SetupDialogueScene.SetRef(so, "worldDirector", world);
            so.ApplyModifiedPropertiesWithoutUndo();

            return new LayerSystems(save, world, runner);
        }

        private static void BuildNpc(Sprite soft, DialogueRunner runner)
        {
            var go = GrayboxVisual.MakeCharacter("NPC_小满", soft,
                VisualStyle.NpcBody, VisualStyle.NpcHead,
                new Vector2(0.7f, 1.3f),
                new Vector3(0.5f, -0.9f, 0f), 10, null);

            var npc = go.AddComponent<NpcInteractable>();
            var so = new SerializedObject(npc);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetString(so, "startNodeId", SceneStartNodeId);
            SetString(so, "graphAddress", GraphAddress);
            SetString(so, "npcName", "小满");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildProp(Sprite soft, DialogueRunner runner)
        {
            var go = GrayboxVisual.MakeProp("Prop_窗台", soft,
                VisualStyle.PropBody,
                new Vector2(1f, 0.6f),
                new Vector3(2.8f, -1.3f, 0f), 5, null);

            var prop = go.AddComponent<PropInteractable>();
            var so = new SerializedObject(prop);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetString(so, "propName", "便利店窗台");
            SetString(so, "description", "灰盒占位：这里将来放一段调查文本。");
            SetString(so, "hintText", "按 E 查看");
            SetString(so, "unlockCodexId", string.Empty);
            // 窗台 = 便利店支线的入口。地址必须显式写：留空 = 走 runner 默认图 = s1 场景图，
            // 那里没有 br_* → GoTo 打「找不到节点」并静默 End()，玩家侧只是调查文本没后续，
            // Console 一行警告，很容易当成没接线。
            // 这两行此前只存在于场景 YAML（重跑本菜单会静默清掉），3b-1 起收进生成器；
            // 3b-2-lite 起目标从巨图换成独立支线图（巨图那份 br_* 是历史稿，不再接线）。
            SetString(so, "startNodeId", "br_shelf_01");
            SetString(so, "graphAddress", BranchGraphAddress);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>界域之门：走到这里按 E 也能切层（比按 T 更像玩法）。</summary>
        private static void BuildGate(Sprite soft)
        {
            var go = GrayboxVisual.MakeGate("Gate_界域之门", soft,
                VisualStyle.GatePillar, VisualStyle.GateGlow,
                new Vector3(5.5f, -0.4f, 0f));

            go.AddComponent<LayerSwitchInteractable>();
            var so = new SerializedObject(go.GetComponent<LayerSwitchInteractable>());
            SetString(so, "pointName", "界域之门");
            SetString(so, "hintText", "按 E 穿越");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>碎片入口：走到这里按 E 触发缩小穿越，进入小猪的储蓄罐内部。</summary>
        private static void BuildFragmentEntry(Sprite soft)
        {
            var go = GrayboxVisual.MakeProp("FragmentEntry_碎片入口", soft,
                new Color(0.80f, 0.74f, 0.52f),  // 暖金提示色，与界域之门区分
                new Vector2(0.8f, 2.0f),
                new Vector3(6.8f, -0.4f, 0f), 5, null);

            var entry = go.AddComponent<FragmentEntryInteractable>();
            var so = new SerializedObject(entry);
            SetString(so, "fragmentSceneName", "FragmentSandbox");
            SetString(so, "returnSceneName", "LayerSandbox");
            SetString(so, "hintText", "按 E 进入碎片世界");
            SetBool(so, "requestSave", true);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 猪圈（后山）：时间跳跃过场结束后，玩家被传送到这里。
        ///
        /// 【为什么要有实体，而不是全靠对话交代】
        /// 过场把人凭空放到一片空地上，玩家第一反应是"我是不是卡了"。
        /// 一个看得见的猪圈 + 一头小猪，让「第二天清晨」这一跳有个落脚点。
        /// 收尾对话由 Chapter1Director 自动触发，所以这里不需要 NPC 交互体。
        ///
        /// 【传送落点用锚点而不是坐标常量】
        /// 见 <see cref="SceneAnchor"/>：位置属于场景，剧情只按 id 取。
        ///
        /// 【为什么视觉体是子物体 Pigsty_Skin，而不是 Anchor_猪圈 自己挂贴图】
        /// Anchor_猪圈.transform.position 是剧情「传送落点」（Chapter1Director 按 id 取位置）。
        /// 视觉体的 pivot 要另行对齐地面线，两者挤在同一个 transform 上，
        /// 往后挪一次美术就会把玩家传送到空气里 —— 这类 bug 只在过场结束后才暴露。
        ///
        /// 【为什么猪圈 + 纸板屋 + 小猪合成一张图】
        /// 剧本 §2.2 的镜头是「夕阳斜穿木栅栏 / 稻草上一个小小的纸板屋 / 一头小猪趴在门口」，
        /// 三个元素共享同一束光和同一组投影，拆开换皮会先得到三套互不匹配的光影。
        /// 代价是小猪不再是独立对象：若后续要给小猪做动画或交互，
        /// 再把它拆成独立的 Character 锚点（已登记在 07 交接卡）。
        /// </summary>
        private static void BuildPigsty(
            Sprite soft, Sprite surface, Sprite reflectia, Material skinMaterial)
        {
            var anchorGo = new GameObject("Anchor_猪圈");
            anchorGo.transform.position = new Vector3(10f, -0.9f, 0f);
            var anchor = anchorGo.AddComponent<SceneAnchor>();
            var so = new SerializedObject(anchor);
            SetString(so, "anchorId", "pigsty");
            so.ApplyModifiedPropertiesWithoutUndo();

            var skinGo = new GameObject("Pigsty_Skin");
            skinGo.transform.SetParent(anchorGo.transform, false);
            skinGo.transform.localPosition = Vector3.zero;

            // 先停用再加组件：AddComponent 立刻触发 OnEnable，那时 anchorId 还是空的，
            // 呼吸相位会算成 0 —— 与 BuildAnchors 同一个坑。
            skinGo.SetActive(false);

            var sr = skinGo.AddComponent<SpriteRenderer>();
            sr.sprite = surface;
            sr.sortingOrder = 6;
            if (skinMaterial != null) sr.sharedMaterial = skinMaterial;

            var skin = skinGo.AddComponent<SkinAnchor>();
            skin.anchorId = "oldstreet_pigsty";
            skin.kind = AnchorKind.Prop;
            skin.surfaceSprite = surface;
            skin.reflectiaSprite = reflectia;
            skin.breatheEnabled = true;
            skin.breatheAmplitude = 0.010f;   // 静物：只给一丝呼吸，幅度大了像晃动
            skin.breatheSpeed = 0.30f;
            skin.parallaxFactor = 1f;

            skinGo.SetActive(true);

            // 灰盒四件保留但停用 —— 真图未接入时把 Pigsty_Skin 停用、这四件启用即可回退。
            var fence = new Color(0.52f, 0.45f, 0.36f);      // 旧木栅栏
            var pigBody = new Color(0.78f, 0.64f, 0.60f);    // 小猪：低饱和暖粉
            var pigHead = new Color(0.86f, 0.73f, 0.68f);

            GrayboxVisual.MakeProp("Pigsty_Post1", soft, fence,
                new Vector2(0.16f, 1.2f), new Vector3(8.8f, -1.3f, 0f), 5, null).SetActive(false);
            GrayboxVisual.MakeProp("Pigsty_Post2", soft, fence,
                new Vector2(0.16f, 1.2f), new Vector3(11.2f, -1.3f, 0f), 5, null).SetActive(false);
            GrayboxVisual.MakeProp("Pigsty_Rail", soft, fence,
                new Vector2(2.6f, 0.14f), new Vector3(10f, -0.78f, 0f), 5, null).SetActive(false);

            GrayboxVisual.MakeCharacter("Pig_新房", soft, pigBody, pigHead,
                new Vector2(0.9f, 0.6f), new Vector3(10.4f, -1.35f, 0f), 10, null).SetActive(false);
        }

        private static void BuildDialogueUi(
            PanelSettings panelSettings, DialogueRunner runner, SaveSystem save)
        {
            var go = new GameObject("DialogueUI");
            var doc = go.AddComponent<UIDocument>();
            var ui = go.AddComponent<DialogueUI>();

            if (panelSettings != null && !SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
                Debug.LogWarning("[Setup] PanelSettings 首次挂载未生效，保存前由最终门禁重试。");

            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetupDialogueScene.SetRef(so, "saveSystem", save);
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            // 与 NPC_小满 同一个入口（s1_01）：DialogueUI 没有图地址字段（批次 3b-1 裁决 A 选路 2
            // —— 不加字段，改触发方数据），它只会播 runner 的默认图，所以这里的 id 必须落在
            // GraphAddress 那张图里。下面 autoStart=false，本行今天不会自动触发，
            // 只是把「万一有人手动调 StartDialogueManually」的路径也指到同一张图。
            SetString(so, "startNodeId", SceneStartNodeId);
            SetBool(so, "autoStart", false);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ============ 工具 ============

        private static GameObject MakeQuad(string name, Sprite sprite, Color color,
            Vector2 size, Vector3 position, int sortingOrder, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = sortingOrder;
            return go;
        }

        private static void SetString(SerializedObject so, string fieldName, string value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogError(
                    $"[Setup] {so.targetObject.GetType().Name} 上找不到字段 {fieldName}，" +
                    "接线不完整。请同步更新 SetupLayerScene。");
                return;
            }
            prop.stringValue = value;
        }

        private static void SetFloat(SerializedObject so, string fieldName, float value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogError(
                    $"[Setup] {so.targetObject.GetType().Name} 上找不到字段 {fieldName}。");
                return;
            }
            prop.floatValue = value;
        }

        private static void SetBool(SerializedObject so, string fieldName, bool value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogError(
                    $"[Setup] {so.targetObject.GetType().Name} 上找不到字段 {fieldName}。");
                return;
            }
            prop.boolValue = value;
        }

        private static void SetColor(SerializedObject so, string fieldName, Color value)
        {
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogError(
                    $"[Setup] {so.targetObject.GetType().Name} 上找不到字段 {fieldName}。");
                return;
            }
            prop.colorValue = value;
        }

        // ============ 数据 ============

        private readonly struct LayerSystems
        {
            public readonly SaveSystem save;
            public readonly WorldStateDirector world;
            public readonly DialogueRunner runner;

            public LayerSystems(SaveSystem save, WorldStateDirector world, DialogueRunner runner)
            {
                this.save = save;
                this.world = world;
                this.runner = runner;
            }
        }

        private readonly struct FacadePalette
        {
            public readonly Color Top;
            public readonly Color Bottom;
            public readonly Color Frame;
            public readonly Color Glass;

            public FacadePalette(Color top, Color bottom, Color frame, Color glass)
            {
                Top = top;
                Bottom = bottom;
                Frame = frame;
                Glass = glass;
            }
        }

        /// <summary>现实层立面：暖灰石墙，窗户是冷色反射（白天看不见室内）。</summary>
        private static readonly FacadePalette SurfacePalette = new FacadePalette(
            new Color(0.52f, 0.49f, 0.45f),
            new Color(0.36f, 0.34f, 0.32f),
            new Color(0.26f, 0.24f, 0.23f),
            new Color(0.33f, 0.36f, 0.42f));

        /// <summary>映界层立面：靛蓝墙体，窗户透出暖灯火 —— 结构相同、气质全变。</summary>
        private static readonly FacadePalette ReflectiaPalette = new FacadePalette(
            new Color(0.30f, 0.28f, 0.48f),
            new Color(0.16f, 0.15f, 0.28f),
            new Color(0.11f, 0.10f, 0.20f),
            new Color(0.58f, 0.48f, 0.30f));

        private enum ExtraKind
        {
            None,
            Surface,
            Reflectia,
        }

        /// <summary>
        /// 六层视差。每层的映界色都比现实色更暗更蓝，
        /// 于是"整个世界沉进梦里"是六层一起发生的，而不是某一层单独变。
        /// </summary>
        private static readonly LayerDef[] Layers =
        {
            new LayerDef("Layer_00_Sky",
                new Color(0.46f, 0.50f, 0.60f), new Color(0.20f, 0.18f, 0.36f),
                80f, 24f, 0f, 6f, 9f, -60, 0.05f, 0.02f),
            new LayerDef("Layer_01_FarHills",
                new Color(0.38f, 0.41f, 0.50f), new Color(0.18f, 0.16f, 0.32f),
                70f, 10f, 0f, 1f, 6f, -50, 0.18f, 0.10f),
            new LayerDef("Layer_02_MidTown",
                new Color(0.32f, 0.34f, 0.42f), new Color(0.16f, 0.15f, 0.29f),
                60f, 8f, 0f, -0.6f, 4f, -40, 0.38f, 0.24f),
            new LayerDef("Layer_03_NearTown",
                new Color(0.27f, 0.28f, 0.36f), new Color(0.14f, 0.13f, 0.26f),
                50f, 6f, 0f, -1.6f, 2f, -30, 0.62f, 0.46f),
            new LayerDef("Layer_04_Props",
                new Color(0.23f, 0.24f, 0.31f), new Color(0.13f, 0.12f, 0.24f),
                44f, 3f, 0f, -2.2f, 1f, -20, 0.85f, 0.70f),
            new LayerDef("Layer_05_Foreground",
                new Color(0.17f, 0.18f, 0.23f), new Color(0.11f, 0.10f, 0.21f),
                40f, 3f, 0f, -3.4f, -4f, 30, 1.15f, 1.00f),
        };

        private readonly struct LayerDef
        {
            public readonly string Name;
            public readonly Color SurfaceColor;
            public readonly Color ReflectiaColor;
            public readonly float Width;
            public readonly float Height;
            public readonly float X;
            public readonly float Y;
            public readonly float Z;
            public readonly int SortingOrder;
            public readonly float SurfaceFactor;
            public readonly float ReflectiaFactor;

            public LayerDef(string name, Color surfaceColor, Color reflectiaColor,
                float width, float height, float x, float y, float z, int sortingOrder,
                float surfaceFactor, float reflectiaFactor)
            {
                Name = name;
                SurfaceColor = surfaceColor;
                ReflectiaColor = reflectiaColor;
                Width = width;
                Height = height;
                X = x;
                Y = y;
                Z = z;
                SortingOrder = sortingOrder;
                SurfaceFactor = surfaceFactor;
                ReflectiaFactor = reflectiaFactor;
            }
        }

        /// <summary>
        /// 四栋建筑锚点。刻意分散在 x = -7 ~ 8，
        /// 这样走动时它们依次进入视野，过渡能被"分段看到"而不是一屏全变。
        /// 呼吸幅度各不相同：同步呼吸是最廉价的假。
        /// </summary>
        private static readonly AnchorDef[] Anchors =
        {
            new AnchorDef("Anchor_便利店", "oldstreet_shopA", AnchorKind.Building,
                new Vector2(3.2f, 2.6f), new Vector3(-6.5f, -0.2f, 0f), 5,
                0.9f, 0.012f, ExtraKind.Surface, ExtraKind.None),
            new AnchorDef("Anchor_老槐树", "oldstreet_tree", AnchorKind.Plant,
                new Vector2(1.4f, 3.4f), new Vector3(-1.5f, 0.1f, 0f), 6,
                0.95f, 0.018f, ExtraKind.None, ExtraKind.Reflectia),
            new AnchorDef("Anchor_电话亭", "oldstreet_booth", AnchorKind.Prop,
                new Vector2(1.0f, 2.0f), new Vector3(3.6f, -0.5f, 0f), 7,
                1.0f, 0.010f, ExtraKind.None, ExtraKind.None),
            new AnchorDef("Anchor_神社", "oldstreet_shrine", AnchorKind.Building,
                new Vector2(2.6f, 3.0f), new Vector3(8.2f, -0.1f, 0f), 5,
                0.88f, 0.014f, ExtraKind.Surface, ExtraKind.Reflectia),
        };

        private readonly struct AnchorDef
        {
            public readonly string Name;
            public readonly string AnchorId;
            public readonly AnchorKind Kind;
            public readonly Vector2 Size;
            public readonly Vector3 Position;
            public readonly int SortingOrder;
            public readonly float ParallaxFactor;
            public readonly float BreatheAmplitude;
            public readonly ExtraKind SurfaceExtra;
            public readonly ExtraKind ReflectiaExtra;

            public AnchorDef(string name, string anchorId, AnchorKind kind,
                Vector2 size, Vector3 position, int sortingOrder,
                float parallaxFactor, float breatheAmplitude,
                ExtraKind surfaceExtra, ExtraKind reflectiaExtra)
            {
                Name = name;
                AnchorId = anchorId;
                Kind = kind;
                Size = size;
                Position = position;
                SortingOrder = sortingOrder;
                ParallaxFactor = parallaxFactor;
                BreatheAmplitude = breatheAmplitude;
                SurfaceExtra = surfaceExtra;
                ReflectiaExtra = reflectiaExtra;
            }
        }
    }
}
