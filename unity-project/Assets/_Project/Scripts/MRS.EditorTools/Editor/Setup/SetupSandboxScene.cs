using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键搭建「灰盒可玩场景」（P0）。
    ///
    /// 【为什么必须有它，而不是手搭】
    /// T-01～T-03 完工后，引擎具备了对话图、跨文件跳转、图鉴解锁，
    /// 但世界里**没有任何东西能触发它们**。手搭一次要配：相机正交+跟随、
    /// 玩家刚体三件套、NPC 交互体接线、Runner/UI/Save 三者的互相引用、
    /// 六层视差与各自的系数。漏任何一条的表现都是「按 E 没反应」或「UI 全空白」，
    /// 而这类失败没有报错，只能靠肉眼一条条对。
    /// 生成器的价值不在于省时间，在于**让第一次就配对的那个状态可复现**。
    ///
    /// 【纪律】
    /// 与 SetupDialogueScene 一致：不覆盖已有资产、可重复执行。
    /// PanelSettings / 主题 / 方块贴图全部复用同一批资产，不制造第二份。
    ///
    /// 【画面红线】
    /// 全部配色为中低明度的暮色调，最暗 0.16、最亮 0.60，无纯黑纯白、
    /// 无高对比闪烁 —— 灰盒也要能长时间盯着看。
    /// </summary>
    public static class SetupSandboxScene
    {
        private const string ScenesFolder = "Assets/_Project/Scenes";
        private const string ScenePath = ScenesFolder + "/Sandbox.unity";
        private const string ArtFolder = "Assets/_Project/Art/Graybox";

        /// <summary>灰盒用的白色方块。所有灰盒几何都由它缩放+染色得到，全工程只要一张图。</summary>
        private const string SquareSpritePath = ArtFolder + "/GrayboxSquare.png";

        private const string GraphPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1.asset";
        private const string Ch1StartNodeId = "a01";

        /// <summary>贴图边长。同时设为 PPU，于是「1 个世界单位 = 32 像素」，缩放即尺寸。</summary>
        private const int SpritePixels = 32;

        [MenuItem("MRS/工程配置/创建灰盒测试场景", priority = 21)]
        public static void CreateSandboxScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SetupDialogueScene.EnsureFolder(ArtFolder);
            SetupDialogueScene.EnsureFolder(ScenesFolder);

            var square = EnsureSquareSprite();
            var soft = GrayboxVisual.EnsureSoftBlockSprite();
            if (square == null)
            {
                EditorUtility.DisplayDialog(
                    "创建失败",
                    $"无法生成灰盒方块贴图：{SquareSpritePath}", "好");
                return;
            }

            // 不再自己拼「主题 → PanelSettings」两步：那条链路有过返回 null 的记录。
            // 统一走 ResolvePanelSettings：四条来源逐级兜底，最差也给一个内存实例。
            var panelSettings = SetupDialogueScene.ResolvePanelSettings();
            if (panelSettings == null)
            {
                Debug.LogError(
                    "[Setup] 工程内没有任何可用的 PanelSettings，对话 UI 不会渲染。");
            }

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var player = BuildPlayer(soft);
            BuildCamera(player.transform);

            var systems = BuildSystems();

            var worldRoot = new GameObject("World").transform;
            BuildParallax(square, worldRoot);
            GrayboxVisual.BuildTownSilhouette(soft, worldRoot, VisualStyle.TownFar);

            BuildNpc(soft, systems.runner);
            BuildProp(soft, systems.runner);
            BuildDialogueUi(panelSettings, systems.runner, systems.save);

            // 【P1】存档 UI：菜单 + 右上角提示 + 实时状态桥接
            SetupSaveUi.Build(panelSettings, "ch1", 1);

            // 【P3】手账（Codex）UI：图鉴 + 科普手账，Tab 呼出
            SetupCodexUi.Build(panelSettings);

            // 【P5】任务追踪条 + 按键提示气泡
            SetupHudUi.Build(panelSettings);

            // 与 SetupDialogueScene 同序：先让资产落盘（GUID 稳定），再存引用它们的场景
            SetupDialogueScene.EnsureScenePanelSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            SetupDialogueScene.AddSceneToBuildSettings(ScenePath);

            Selection.activeGameObject = player;

            EditorUtility.DisplayDialog(
                "灰盒场景已就绪",
                $"场景：{ScenePath}\n" +
                $"对话图：{GraphPath}（起始节点 {Ch1StartNodeId}）\n\n" +
                "点 Play 后：\n" +
                "· A/D 或 ←/→：走动（走远了相机会跟）\n" +
                "· 走到 NPC 附近出现菱形标记 → 按 E 或空格：开始对话\n" +
                "· 对话期间移动被锁；对话结束自动解锁\n" +
                "· 空格 / 回车：推进对话；↑↓ 选选项\n\n" +
                "验证清单：\n" +
                "1. 走动时六层背景以不同速度移动（视差）\n" +
                "2. 靠近小满出现提示标记，按 E 弹出对话 UI\n" +
                "3. 走完全章，Console 看是否有图鉴解锁日志",
                "开始测试");
        }

        // ============ 灰盒贴图 ============

        /// <summary>
        /// 生成一张纯白方块贴图并导入为 Sprite（Pivot 居中、Point 过滤、32 PPU）。
        ///
        /// 【为什么全场景只用一张图】
        /// 灰盒阶段不需要美术资产，只需要能看出形状与层次。
        /// 一张白图 + 缩放 + 染色就能表达天空、远山、街道、角色、道具，
        /// 既零美术成本，也不会在 Assets/ 里留下一堆日后要清理的占位图。
        /// </summary>
        private static Sprite EnsureSquareSprite()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
            if (existing != null) return existing;

            var tex = new Texture2D(SpritePixels, SpritePixels, TextureFormat.RGBA32, false);
            var white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < SpritePixels; y++)
                for (int x = 0; x < SpritePixels; x++)
                    tex.SetPixel(x, y, white);

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            if (png == null || png.Length == 0)
            {
                Debug.LogError($"[Setup] 方块贴图编码失败：{SquareSpritePath}");
                return null;
            }

            File.WriteAllBytes(SquareSpritePath, png);
            AssetDatabase.ImportAsset(SquareSpritePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(SquareSpritePath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePivot = new Vector2(0.5f, 0.5f);
                importer.spritePixelsPerUnit = SpritePixels;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
            if (sprite == null)
                Debug.LogError($"[Setup] {SquareSpritePath} 没能导入成 Sprite。");
            return sprite;
        }

        // ============ 场景构件 ============

        private static GameObject BuildPlayer(Sprite soft)
        {
            var go = GrayboxVisual.MakeCharacter("Player", soft,
                VisualStyle.PlayerBody, VisualStyle.PlayerHead,
                new Vector2(0.7f, 1.3f),
                new Vector3(-2f, -0.9f, 0f), 10, null);
            go.tag = "Player";

            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

            // 碰撞盒在局部空间是 1×1，父级缩放 (0.7, 1.3) 会把它一起放大到实际尺寸
            var collider = go.AddComponent<BoxCollider2D>();
            collider.size = Vector2.one;

            var controller = go.AddComponent<PlayerController>();
            var so = new SerializedObject(controller);
            // 身体渲染器在 Body 子物体上（MakeCharacter 的结构），翻转朝向只翻身体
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
            cam.orthographicSize = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = VisualStyle.CameraBgSurface;

            // 脚本造相机不带 AudioListener，必须显式补（否则整场静音）。
            go.AddComponent<AudioListener>();

            var follow = go.AddComponent<CameraFollow2D>();
            var so = new SerializedObject(follow);
            SetupDialogueScene.SetRef(so, "target", target);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SandboxSystems BuildSystems()
        {
            // 【常驻单例必须独占 GameObject —— 不可违反】
            // DontDestroyOnLoad 的作用域是整个 GameObject，会把同一容器上的兄弟组件
            // 一起拖进常驻场景。SaveSystem / WorldStateDirector 因此各占一个物体。
            var save = new GameObject("SaveSystem").AddComponent<SaveSystem>();
            var world = new GameObject("WorldState").AddComponent<WorldStateDirector>();

            var runnerGo = new GameObject("DialogueRunner");
            var runner = runnerGo.AddComponent<DialogueRunner>();

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(GraphPath);
            if (graph == null)
            {
                Debug.LogWarning(
                    $"[Setup] 没找到 {GraphPath}。场景已建好，但对话图未接线 —— " +
                    "请先执行 MRS/工具/从 CSV 导入对话图（ch1），再把资产拖到 Runner 的 graph 字段。");
            }

            var so = new SerializedObject(runner);
            SetupDialogueScene.SetRef(so, "graph", graph);
            SetupDialogueScene.SetRef(so, "saveSystem", save);
            SetupDialogueScene.SetRef(so, "worldDirector", world);
            so.ApplyModifiedPropertiesWithoutUndo();

            return new SandboxSystems(save, world, runner);
        }

        private static void BuildParallax(Sprite square, Transform parent)
        {
            foreach (var def in Layers)
            {
                var go = MakeQuad(def.Name, square, def.Color,
                    new Vector2(def.Width, def.Height),
                    new Vector3(def.X, def.Y, def.Z),
                    def.SortingOrder, parent);

                var layer = go.AddComponent<ParallaxLayer>();
                var so = new SerializedObject(layer);
                SetFloat(so, "surfaceFactor", def.SurfaceFactor);
                SetFloat(so, "reflectiaFactor", def.ReflectiaFactor);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 地面：给玩家一个视觉落脚点。零重力下它不参与支撑，只作参照
            var ground = MakeQuad("Ground", square,
                new Color(0.20f, 0.19f, 0.24f),
                new Vector2(80f, 1f),
                new Vector3(0f, -2.1f, 0f), 0, parent);
            ground.AddComponent<BoxCollider2D>().size = Vector2.one;
        }

        private static void BuildNpc(Sprite soft, DialogueRunner runner)
        {
            var go = GrayboxVisual.MakeCharacter("NPC_小满", soft,
                VisualStyle.NpcBody, VisualStyle.NpcHead,
                new Vector2(0.7f, 1.3f),
                new Vector3(2.2f, -0.9f, 0f), 10, null);

            var npc = go.AddComponent<NpcInteractable>();
            var so = new SerializedObject(npc);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetString(so, "startNodeId", Ch1StartNodeId);
            SetString(so, "graphAddress", string.Empty);
            SetString(so, "npcName", "小满");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildProp(Sprite soft, DialogueRunner runner)
        {
            var go = GrayboxVisual.MakeProp("Prop_窗台", soft,
                VisualStyle.PropBody,
                new Vector2(1f, 0.6f),
                new Vector3(5.2f, -1.3f, 0f), 5, null);

            var prop = go.AddComponent<PropInteractable>();
            var so = new SerializedObject(prop);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetString(so, "propName", "便利店窗台");
            SetString(so, "description", "灰盒占位：这里将来放一段调查文本。");
            SetString(so, "unlockCodexId", string.Empty);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildDialogueUi(
            PanelSettings panelSettings, DialogueRunner runner, SaveSystem save)
        {
            var go = new GameObject("DialogueUI");
            var doc = go.AddComponent<UIDocument>();
            var ui = go.AddComponent<DialogueUI>();

            // 挂 PanelSettings。失败不中断：保存前的最终门禁会重试。
            if (panelSettings != null && !SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
                Debug.LogWarning("[Setup] PanelSettings 首次挂载未生效，保存前由最终门禁重试。");

            var so = new SerializedObject(ui);
            SetupDialogueScene.SetRef(so, "runner", runner);
            SetupDialogueScene.SetRef(so, "saveSystem", save);
            // 运行时兜底引用：即使 UIDocument 的引用没落盘，DialogueUI 也能自己救回来。
            // 这条线是「UI 全空白」的最后一道保险 —— 它出现过两次，根因各不相同，
            // 单点修复不可信，必须让运行时自己有能力恢复。
            SetupDialogueScene.SetRef(so, "fallbackPanelSettings", panelSettings);
            SetString(so, "startNodeId", Ch1StartNodeId);
            // 灰盒里对话由玩家主动触发，不能再一进场景就自动开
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
                    "接线不完整。请同步更新 SetupSandboxScene。");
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

        private readonly struct SandboxSystems
        {
            public readonly SaveSystem save;
            public readonly WorldStateDirector world;
            public readonly DialogueRunner runner;

            public SandboxSystems(
                SaveSystem save, WorldStateDirector world, DialogueRunner runner)
            {
                this.save = save;
                this.world = world;
                this.runner = runner;
            }
        }

        /// <summary>
        /// 六层视差定义。系数按「越远越慢」排，映界系数整体压缩（空间更挤）。
        /// 前景系数 &gt; 1：比角色移动更快，是廉价但有效的景深。
        /// </summary>
        private static readonly LayerDef[] Layers =
        {
            new LayerDef("Layer_00_Sky",        new Color(0.42f, 0.47f, 0.60f), 80f, 24f,  0f,   6f,  9f, -60, 0.05f, 0.02f),
            new LayerDef("Layer_01_FarHills",   new Color(0.36f, 0.40f, 0.51f), 70f, 10f,  0f,   1f,  6f, -50, 0.18f, 0.10f),
            new LayerDef("Layer_02_MidTown",    new Color(0.31f, 0.34f, 0.44f), 60f,  8f,  0f, -0.6f, 4f, -40, 0.38f, 0.24f),
            new LayerDef("Layer_03_NearTown",   new Color(0.26f, 0.28f, 0.36f), 50f,  6f,  0f, -1.6f, 2f, -30, 0.62f, 0.46f),
            new LayerDef("Layer_04_Props",      new Color(0.22f, 0.23f, 0.30f), 44f,  3f,  0f, -2.2f, 1f, -20, 0.85f, 0.70f),
            new LayerDef("Layer_05_Foreground", new Color(0.16f, 0.17f, 0.22f), 40f,  3f,  0f, -3.4f, -4f, 30, 1.15f, 1.00f),
        };

        private readonly struct LayerDef
        {
            public readonly string Name;
            public readonly Color Color;
            public readonly float Width;
            public readonly float Height;
            public readonly float X;
            public readonly float Y;
            public readonly float Z;
            public readonly int SortingOrder;
            public readonly float SurfaceFactor;
            public readonly float ReflectiaFactor;

            public LayerDef(string name, Color color, float width, float height,
                float x, float y, float z, int sortingOrder,
                float surfaceFactor, float reflectiaFactor)
            {
                Name = name;
                Color = color;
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
    }
}
