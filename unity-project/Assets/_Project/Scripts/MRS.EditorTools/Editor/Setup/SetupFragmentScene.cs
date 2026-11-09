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
    /// 一键搭建「碎片世界灰盒场景」（L3：小猪的储蓄罐内部）。
    ///
    /// 【它验证的是什么】
    /// 设计文档 §4 把碎片世界定为单章的"深层记忆副本"，由一段缩小穿越进入。
    /// 本场景把那张"储蓄罐内部"先用色块拼出来：纸原野、纸房子、四个分区
    /// （认识世界 / 环境解谜 / 真相回放 / 共鸣对决），让缩小穿越的目标世界
    /// 第一次可被实机走进去 —— 而不只是代码里的一个字符串。
    ///
    /// 【纪律】与 SetupSandboxScene / SetupLayerScene 一致：不覆盖已有资产、可重复执行；
    /// 方块贴图与 PanelSettings 全部复用工程既有资产。
    ///
    /// 【画面红线】储蓄罐内部是暖棕调，最亮 0.95（记忆回放的暖光）、其余中低明度，
    /// 无纯黑纯白、无高对比闪烁 —— 与整条世界视觉风格一致。
    /// </summary>
    public static class SetupFragmentScene
    {
        private const string ScenesFolder = "Assets/_Project/Scenes";
        private const string ScenePath = ScenesFolder + "/FragmentSandbox.unity";
        private const string ArtFolder = "Assets/_Project/Art/Graybox";

        private const string SquareSpritePath = ArtFolder + "/GrayboxSquare.png";
        // C 段（碎片世界）场景级对话图：2026-11-09 起碎片世界不再吃巨图。
        // 地址与场景里 DialogueRunner 的 graphAddress 必须一致；两者同改，否则
        // DialogueRunner.Awake 会先按旧地址解析成功、静默覆盖 graph 引用。
        private const string GraphPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_c_fragment.asset";
        private const string GraphAddress = "game/dialogue/ch1_c_fragment";
        // DialogueUI 的手动起播入口（autoStart=false，仅调试/兜底用）：C 段首节点。
        private const string Ch1StartNodeId = "c01";
        private const int SpritePixels = 32;

        /// <summary>菜单路径不能有斜杠（会被拆成子菜单），用「与」保持扁平。</summary>
        [MenuItem("MRS/工程配置/创建碎片世界灰盒场景（储蓄罐内部）", priority = 23)]
        public static void CreateFragmentScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SetupDialogueScene.EnsureFolder(ArtFolder);
            SetupDialogueScene.EnsureFolder(ScenesFolder);

            var square = EnsureSquareSprite();
            var soft = GrayboxVisual.EnsureSoftBlockSprite();
            if (square == null)
            {
                EditorUtility.DisplayDialog("创建失败", $"无法生成灰盒方块贴图：{SquareSpritePath}", "好");
                return;
            }

            var panelSettings = SetupDialogueScene.ResolvePanelSettings();
            if (panelSettings == null)
                Debug.LogError("[Setup] 工程内没有任何可用的 PanelSettings，对话 UI 不会渲染。");

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var player = BuildPlayer(soft);
            BuildCamera(player.transform);

            // 过曝遮罩：缩小穿越演出用，挂在 WorldStackDirector 上
            var overexposure = GrayboxVisual.BuildOverexposureOverlay();
            var systems = BuildSystems(overexposure);

            var worldRoot = new GameObject("World").transform;
            BuildFragmentTerrain(soft, worldRoot);
            BuildFragmentExit(soft);

            // 第四区共鸣对决台：走近按 E 触发共鸣对决（维度取自玩家存档）
            BuildFragmentBoss(soft);
            // 共鸣对决 UI：碎片场景里必须存在，Chapter1Director 才能监听胜利并自动开门
            BuildResonanceUi(panelSettings);

            BuildDialogueUi(panelSettings, systems.runner, systems.save);

            // 【P1】存档 UI + 【P3】手账 UI：保证碎片世界里这些系统也在
            SetupSaveUi.Build(panelSettings, "ch1", 1);
            SetupCodexUi.Build(panelSettings);

            // 【P5】任务追踪条 + 按键提示气泡：碎片世界里也要能看到"面对执念"
            SetupHudUi.Build(panelSettings);

            // 【音频】幂等：双层场景若已装配则复用同一个常驻单例（不会重复创建）。
            SetupAudio.Build();

            // 与 SetupDialogueScene 同序：先落盘资产（GUID 稳定），再存引用它们的场景
            SetupDialogueScene.EnsureScenePanelSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            SetupDialogueScene.AddSceneToBuildSettings(ScenePath);

            Selection.activeGameObject = player;

            EditorUtility.DisplayDialog(
                "碎片世界灰盒已就绪",
                $"场景：{ScenePath}\n\n" +
                "点 Play 后（建议先跑「创建双层灰盒场景」再从此处进入）：\n" +
                "· 在映界走到「碎片入口」旁按 E：镜头推近 + 过曝白幕 → 加载本场景\n" +
                "· 本场景镜头为贴脸特写（orthographicSize 3.2）\n" +
                "· 走过四区（认识世界 / 环境解谜 / 真相回放 / 共鸣对决）\n" +
                "· 走到第四区「共鸣对决台」旁按 E：拉起共鸣对决（维度取玩家存档）\n" +
                "· 战斗胜利后，最右侧「回到映界」之门才解锁；未胜则门一直锁着\n" +
                "· 走到「回到映界」旁按 E：镜头拉远 + 白幕 → 回到映界 → 时间跳跃过场\n\n" +
                "验证清单：\n" +
                "1. 进入时画面有约 1.6 秒的推近 + 暖白过曝，不是硬切\n" +
                "2. 一开始「回到映界」门是锁的（无菱形标记），打赢才出现\n" +
                "3. 战斗胜利后门解锁，离开时反向拉远约 1.2 秒\n" +
                "4. 回到映界后自动播放「三个月后」时间跳跃过场\n" +
                "5. 四区地形分散在 x = -5 ~ 11，走动时能依次看到",
                "开始测试");
        }

        // ============ 灰盒贴图 ============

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

            return AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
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

            go.AddComponent<BoxCollider2D>().size = Vector2.one;

            var controller = go.AddComponent<PlayerController>();
            var so = new SerializedObject(controller);
            SetupDialogueScene.SetRef(so, "bodyRenderer",
                go.transform.Find("Body").GetComponent<SpriteRenderer>());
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
            // 碎片世界是贴脸特写：比映界的 8.0 收近到 3.2（规范：缩小穿越落点）
            cam.orthographicSize = 3.2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            // 储蓄罐内部：暖棕调
            cam.backgroundColor = new Color(0.30f, 0.27f, 0.24f);

            // 脚本造相机不带 AudioListener，必须显式补（否则整场静音）。
            go.AddComponent<AudioListener>();

            var follow = go.AddComponent<CameraFollow2D>();
            var so = new SerializedObject(follow);
            SetupDialogueScene.SetRef(so, "target", target);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static FragmentSystems BuildSystems(CanvasGroup overexposure)
        {
            // 【常驻单例必须独占 GameObject —— 不可违反】
            // DontDestroyOnLoad 的作用域是整个 GameObject，会把同一容器上的兄弟组件
            // 一起拖进常驻场景。所以 SaveSystem 与 WorldStateDirector 各占一个物体，
            // 场景级导演（Chapter1Director / WorldStackDirector）单独一个容器。
            var save = new GameObject("SaveSystem").AddComponent<SaveSystem>();
            var world = new GameObject("WorldState").AddComponent<WorldStateDirector>();

            // 场景级系统：不常驻，随场景生灭。
            var systemsGo = new GameObject("Systems");

            // 第一章流程导演：碎片世界里它负责"锁住出口 + 监听共鸣胜利开门"。
            // 同一份配置资产：流程由数据决定，两个场景共用一条流程线。
            var chapter = systemsGo.AddComponent<Chapter1Director>();
            var chapterSo = new SerializedObject(chapter);
            SetupDialogueScene.SetRef(chapterSo, "sequence", SetupChapterSequence.Build());
            chapterSo.ApplyModifiedPropertiesWithoutUndo();

            var stack = systemsGo.AddComponent<WorldStackDirector>();
            var so = new SerializedObject(stack);
            SetupDialogueScene.SetRef(so, "overexposureOverlay", overexposure);
            SetString(so, "defaultReturnScene", "LayerSandbox");
            so.ApplyModifiedPropertiesWithoutUndo();

            var runnerGo = new GameObject("DialogueRunner");
            var runner = runnerGo.AddComponent<DialogueRunner>();

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(GraphPath);
            if (graph == null)
                Debug.LogWarning($"[Setup] 没找到 {GraphPath}。场景已建好，但对话图未接线。");

            so = new SerializedObject(runner);
            SetupDialogueScene.SetRef(so, "graph", graph);
            // 地址也要写：DialogueRunner.Awake 里 graphAddress 优先于 graph 字段，
            // 只写 graph 会让重跑生成器后的场景带着旧地址启动（旧地址解析成功即覆盖新图）。
            SetString(so, "graphAddress", GraphAddress);
            SetupDialogueScene.SetRef(so, "saveSystem", save);
            SetupDialogueScene.SetRef(so, "worldDirector", world);
            so.ApplyModifiedPropertiesWithoutUndo();

            return new FragmentSystems(save, runner);
        }

        private static void BuildFragmentTerrain(Sprite soft, Transform parent)
        {
            // 连续纸原野地面（给玩家一个视觉落脚点；零重力下不参与支撑，只作参照）
            MakeQuad("FragGround", soft, PaperField,
                new Vector2(60f, 1f), new Vector3(2f, -1.6f, 0f), 0, parent)
                .AddComponent<BoxCollider2D>().size = Vector2.one;

            // 第一区：认识世界（入口 + 纸牌提示 + 一座纸房子）
            MakeQuad("Zone1_Sign", soft, Accent,
                new Vector2(1.2f, 1.6f), new Vector3(-5f, -0.8f, 0f), 5, parent);
            GrayboxVisual.MakeProp("Zone1_House", soft, PaperHouse,
                new Vector2(1.4f, 1.4f), new Vector3(-3f, -0.6f, 0f), 4, parent);

            // 第二区：环境解谜（几块纸谜题，隐喻执念的"把信送到到不了的地址"）
            MakeQuad("Zone2_BlockA", soft, PaperHouse,
                new Vector2(0.8f, 0.8f), new Vector3(0f, -1.2f, 0f), 5, parent);
            MakeQuad("Zone2_BlockB", soft, PaperHouse,
                new Vector2(0.8f, 1.2f), new Vector3(1.4f, -1.0f, 0f), 5, parent);
            MakeQuad("Zone2_BlockC", soft, PaperHouse,
                new Vector2(1.0f, 0.6f), new Vector3(2.6f, -1.4f, 0f), 5, parent);

            // 第三区：真相（记忆回放，发光纸框 —— 主角看见主人的记忆残片）
            MakeQuad("Zone3_Memory", soft, MemoryGlow,
                new Vector2(2.4f, 1.8f), new Vector3(5f, -0.6f, 0f), 6, parent);

            // 第四区：共鸣对决 Boss 台（一块更低更暗的台面 + 一座大纸房子作背景）
            MakeQuad("Zone4_Arena", soft, BossFloor,
                new Vector2(6f, 0.4f), new Vector3(9f, -1.9f, 0f), 0, parent);
            GrayboxVisual.MakeProp("Zone4_House", soft, PaperHouse,
                new Vector2(1.6f, 1.8f), new Vector3(8f, -0.4f, 0f), 4, parent);
        }

        /// <summary>碎片出口：走到最右侧按 E，反向拉远离开碎片世界。</summary>
        private static void BuildFragmentExit(Sprite soft)
        {
            var go = GrayboxVisual.MakeProp("FragmentExit_回到映界", soft, Accent,
                new Vector2(0.8f, 1.8f), new Vector3(11f, -0.6f, 0f), 5, null);
            var exit = go.AddComponent<FragmentExitInteractable>();
            var so = new SerializedObject(exit);
            SetString(so, "hintText", "按 E 回到映界");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 第四区共鸣对决台：在 Boss 台放一个交互体，玩家按 E 拉起共鸣对决。
        /// 维度由 FragmentResonanceTrigger 实时从玩家存档取，无需在此接线。
        /// </summary>
        private static void BuildFragmentBoss(Sprite soft)
        {
            var go = GrayboxVisual.MakeProp("FragmentBoss_共鸣对决台", soft, BossFloor,
                new Vector2(1.0f, 1.6f), new Vector3(9f, -0.6f, 0f), 5, null);
            var boss = go.AddComponent<FragmentResonanceTrigger>();
            var so = new SerializedObject(boss);
            SetString(so, "hintText", "按 E 面对执念");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 共鸣对决 UI（战斗界面）。复用工程既有 PanelSettings，
        /// 其 Awake 会自行把界面树建进 UIDocument 的 rootVisualElement。
        /// 不显示时整块隐藏，不影响碎片世界的自由探索。
        /// </summary>
        private static void BuildResonanceUi(PanelSettings panelSettings)
        {
            var go = new GameObject("ResonanceBattleUI");
            var doc = go.AddComponent<UIDocument>();
            if (panelSettings != null && !SetupDialogueScene.AssignPanelSettings(doc, panelSettings))
                Debug.LogWarning("[Setup] ResonanceUI 的 PanelSettings 首次挂载未生效，保存前由最终门禁重试。");
            go.AddComponent<ResonanceUI>();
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
            SetString(so, "startNodeId", Ch1StartNodeId);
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
                    "接线不完整。请同步更新 SetupFragmentScene。");
                return;
            }
            prop.stringValue = value;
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

        private readonly struct FragmentSystems
        {
            public readonly SaveSystem save;
            public readonly DialogueRunner runner;

            public FragmentSystems(SaveSystem save, DialogueRunner runner)
            {
                this.save = save;
                this.runner = runner;
            }
        }

        // ============ 碎片世界调色板（暖棕调，与整条世界视觉同源） ============

        /// <summary>纸原野地面：柔和的纸绿。</summary>
        private static readonly Color PaperField = new Color(0.40f, 0.42f, 0.34f);

        /// <summary>纸房子 / 纸谜题：暖棕。</summary>
        private static readonly Color PaperHouse = new Color(0.62f, 0.54f, 0.42f);

        /// <summary>提示 / 出口 / 招牌：暖金，作为可读的"可交互"信号色。</summary>
        private static readonly Color Accent = new Color(0.80f, 0.74f, 0.52f);

        /// <summary>第三区记忆回放：发光暖白（全场景最亮，但非纯白）。</summary>
        private static readonly Color MemoryGlow = new Color(0.95f, 0.88f, 0.58f);

        /// <summary>第四区共鸣对决台：更暗的底座。</summary>
        private static readonly Color BossFloor = new Color(0.32f, 0.28f, 0.27f);
    }
}
