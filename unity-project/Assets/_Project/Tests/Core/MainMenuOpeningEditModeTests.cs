using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MRS.Core.Chapter;
using MRS.Core.Save;
using MRS.Core.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MRS.Tests.Core
{
    /// <summary>
    /// TG-DEV-09：正式主菜单与开局入口 EditMode 验证。
    ///
    /// 边界：
    /// - 不进入 Play Mode；所有写盘都重定向到 SavePathPolicy 校验过的系统临时目录。
    /// - Application.isPlaying=false 时只记录场景加载请求，不真的切换场景。
    /// - 动态 UI 渲染、真实鼠标点击与跨场景观感仍属 Play Mode / 人工验收，本类不宣称覆盖。
    /// </summary>
    [TestFixture]
    public class MainMenuOpeningEditModeTests
    {
        private const BindingFlags StaticAll =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags InstanceAll =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private string _tempRoot;
        private string _previousRoot;
        private GameObject _saveGo;
        private GameObject _uiGo;
        private GameObject _controllerGo;
        private GameObject _menuGo;
        private SaveSystem _save;
        private PlayerCustomizationUI _ui;
        private GameOpeningController _controller;
        private MainMenuUI _menu;

        private Scene _openedScene;
        private bool _openedByTest;
        private int _requested;
        private readonly List<GameOpeningController.OpeningMode> _completed =
            new List<GameOpeningController.OpeningMode>();
        private readonly List<int> _savedSlots = new List<int>();

        [SetUp]
        public void SetUp()
        {
            _previousRoot = SaveSystem.SlotRootOverrideForTests;
            _tempRoot = Path.Combine(Path.GetTempPath(), "TG_DEV09_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));

            _saveGo = new GameObject("Dev09Save");
            _save = _saveGo.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Instance", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { _save });
            _save.OnSaved += OnSaved;

            _uiGo = new GameObject("Dev09CustomizationUI");
            _ui = _uiGo.AddComponent<PlayerCustomizationUI>();
            _ui.BindSave(_save);

            _controllerGo = new GameObject("Dev09OpeningController");
            _controller = _controllerGo.AddComponent<GameOpeningController>();
            _controller.Bind(_save, _ui);

            _menuGo = new GameObject("Dev09MainMenuUI");
            _menu = _menuGo.AddComponent<MainMenuUI>();
            _menu.Bind(_save, _controller, _ui);

            _controller.CustomizationRequested += () => _requested++;
            _controller.FlowCompleted += mode => _completed.Add(mode);

            _requested = 0;
            _completed.Clear();
            _savedSlots.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            if (_save != null) _save.OnSaved -= OnSaved;
            foreach (var go in new[] { _menuGo, _controllerGo, _uiGo, _saveGo })
                if (go != null) UnityEngine.Object.DestroyImmediate(go);

            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));

            SaveSystem.SlotRootOverrideForTests = null;
            if (!string.IsNullOrEmpty(_previousRoot))
            {
                try { SaveSystem.SlotRootOverrideForTests = _previousRoot; }
                catch { /* 旧覆盖根可能已失效，不影响清理 */ }
            }

            if (_openedByTest && _openedScene.IsValid())
                EditorSceneManager.CloseScene(_openedScene, true);

            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 清理失败不影响用例结果 */ }
        }

        // ---------- 正式入口与 Build Settings ----------

        [Test]
        public void BuildSettings_MainMenuIsStartup_AndPrologueIsEnabled()
        {
            var enabled = EditorBuildSettings.scenes
                .Where(s => s.enabled)
                .Select(s => Path.GetFileNameWithoutExtension(s.path))
                .ToArray();

            Assert.That(enabled, Is.EqualTo(new[]
            {
                "MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox"
            }));
            Assert.That(EditorBuildSettings.scenes[0].path,
                Is.EqualTo(MainMenuUI.MainMenuScenePath));
            Assert.That(GameOpeningController.EntryBindingStatus, Is.EqualTo("BOUND_TO_MAIN_MENU"));
        }

        [Test]
        public void MainMenuScene_HasFormalComponentsAndSerializationReferences()
        {
            var scene = OpenMainMenuScene();

            var menu = FindInScene<MainMenuUI>(scene);
            var opening = FindInScene<GameOpeningController>(scene);
            var ui = FindInScene<PlayerCustomizationUI>(scene);
            var save = FindInScene<SaveSystem>(scene);
            var doc = FindInScene<UIDocument>(scene);
            var eventSystem = FindInScene<EventSystem>(scene);

            Assert.IsNotNull(menu, "MainMenu.unity 应挂载 MainMenuUI");
            Assert.IsNotNull(opening, "MainMenu.unity 应挂载 GameOpeningController");
            Assert.IsNotNull(ui, "MainMenu.unity 应挂载 PlayerCustomizationUI");
            Assert.IsNotNull(save, "MainMenu.unity 应挂载 SaveSystem");
            Assert.IsNotNull(doc, "MainMenu.unity 应挂载 UIDocument");
            Assert.IsNotNull(eventSystem, "UIToolkit 指针事件需要 EventSystem");
            Assert.IsNotNull(doc.panelSettings, "UIDocument 必须引用 PanelSettings");

            var menuSo = new SerializedObject(menu);
            Assert.AreSame(save, menuSo.FindProperty("saveSystem").objectReferenceValue);
            Assert.AreSame(opening, menuSo.FindProperty("openingController").objectReferenceValue);
            Assert.AreSame(ui, menuSo.FindProperty("customizationUI").objectReferenceValue);

            var openingSo = new SerializedObject(opening);
            Assert.AreSame(save, openingSo.FindProperty("saveSystem").objectReferenceValue);
            Assert.AreSame(ui, openingSo.FindProperty("customizationUI").objectReferenceValue);

            var saveSo = new SerializedObject(save);
            Assert.That(saveSo.FindProperty("autoSaveInterval").floatValue, Is.Zero,
                "菜单停留期间不得启用自动存档");

            Assert.That(AssetDatabase.AssetPathToGUID(MainMenuUI.MainMenuScenePath), Is.Not.Empty);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuUI.MainMenuScenePath), Is.Not.Null);
        }

        // ---------- 新游戏与覆盖保护 ----------

        [Test]
        public void NewGame_ClickWithExistingSlot_ShowsOverwritePrompt_NoWriteNoFlow()
        {
            SeedSave("旧角色");
            byte[] before = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            _savedSlots.Clear();

            _menu.OnNewGameClicked();

            Assert.That(_menu.LastMessage, Is.EqualTo(MainMenuUI.OverwriteHint));
            Assert.That(_menu.OverwritePromptRequested, Is.True);
            Assert.That(_menu.OverwriteConfirmed, Is.False);
            Assert.That(_requested, Is.Zero);
            Assert.That(_completed, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(before));
        }

        [Test]
        public void OverwriteConfirmed_CustomizationConfirm_WritesSlot0OnceAndRequestsPrologue()
        {
            SeedSave("旧角色");
            byte[] before = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            _savedSlots.Clear();

            _menu.OnNewGameClicked();
            _menu.ConfirmOverwriteAndStartNewGame();

            Assert.That(_menu.OverwriteConfirmed, Is.True);
            Assert.That(_requested, Is.EqualTo(1));
            Assert.That(_controller.IsFlowActive, Is.True);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(before),
                "仅确认覆盖提示仍未写盘，必须等自定义确认");

            Assert.That(_ui.TrySetName("新角色"), Is.True);
            Assert.That(_ui.Confirm(), Is.True);
            Assert.That(_savedSlots, Is.EqualTo(new[] { 0 }));
            string savedJson = File.ReadAllText(Path.Combine(_tempRoot, "save_0.json"));
            StringAssert.Contains("\"chapterId\": \"ch0\"", savedJson);
            StringAssert.Contains("\"chapterStepId\": \"prologue_arrive\"", savedJson);
            Assert.That(MainMenuUI.ResolveContinueScene(Current), Is.EqualTo(MainMenuUI.PrologueScenePath));
            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.PrologueScenePath));
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
        }

        /// <summary>
        /// TG-DEV-10 重点核对：已有手动槽 0 → 确认覆盖 → 跳过自定义 → 进入序章，
        /// 此路径不得写 slot 0（旧档原样保留），也不得产生任何其它写盘；skip 只回滚草稿并推进流程。
        /// 进入序章后自动槽与手动槽隔离，故跳过不会间接覆盖旧存档。
        /// </summary>
        [Test]
        public void OverwriteConfirmed_CustomizationSkipped_KeepsOldSave_NoWrite()
        {
            SeedSave("旧角色");
            // 整目录快照（文件名 + 完整字节）：捕获任何绕过 SaveSystem 的直写或非 slot 0 文件写入。
            string Snapshot()
            {
                var sb = new System.Text.StringBuilder();
                foreach (var file in Directory.GetFiles(_tempRoot).OrderBy(p => p, StringComparer.Ordinal))
                {
                    sb.Append(Path.GetFileName(file)).Append(':')
                        .Append(Convert.ToBase64String(File.ReadAllBytes(file))).Append('\n');
                }
                return sb.ToString();
            }
            string before = Snapshot();
            _savedSlots.Clear();

            _menu.OnNewGameClicked();
            Assert.That(_menu.OverwritePromptRequested, Is.True);

            _menu.ConfirmOverwriteAndStartNewGame();
            Assert.That(_menu.OverwriteConfirmed, Is.True);
            Assert.That(_controller.IsFlowActive, Is.True);
            Assert.That(Snapshot(), Is.EqualTo(before),
                "确认覆盖提示后仍未写盘，必须等自定义确认才落盘");

            Assert.That(_ui.TrySetName("临时名"), Is.True);
            Assert.That(_ui.Draft.Name, Is.EqualTo("临时名"));
            _ui.Skip();

            Assert.That(_savedSlots, Is.Empty, "跳过自定义不得触发任何写盘");
            Assert.That(Snapshot(), Is.EqualTo(before),
                "跳过自定义进入序章不得间接覆盖旧档 slot 0，也不得写入任何其它文件");
            Assert.That(_ui.Draft.Name, Is.Empty, "skip 必须回滚草稿");
            Assert.That(Current.playerName, Is.Empty, "跳过应保持空值默认显示规则");
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.PrologueScenePath));
        }

        [Test]
        public void OverwriteCancelled_KeepsOldSave_NoFlowNoSceneLoad()
        {
            SeedSave("旧角色");
            byte[] before = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            _savedSlots.Clear();

            _menu.OnNewGameClicked();
            _menu.CancelOverwrite();

            Assert.That(_menu.OverwriteConfirmed, Is.False);
            Assert.That(_menu.LastMessage, Does.Contain("已保留原存档"));
            Assert.That(_requested, Is.Zero);
            Assert.That(_completed, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(before));
        }

        [Test]
        public void NewGameWithoutSave_SkipRequestsPrologue_AndKeepsEmptyDefaults()
        {
            _menu.OnNewGameClicked();

            Assert.That(_menu.IsOverwritePromptVisible, Is.False);
            Assert.That(_requested, Is.EqualTo(1));
            Assert.That(Current.chapterId, Is.EqualTo(GameOpeningController.NewGameChapterId));
            Assert.That(Current.chapterStepId, Is.EqualTo(GameOpeningController.NewGameStepId));
            Assert.That(MainMenuUI.ResolveContinueScene(Current), Is.EqualTo(MainMenuUI.PrologueScenePath));
            Assert.That(_ui.TrySetName("临时名"), Is.True);

            _ui.Skip();

            Assert.That(_ui.Draft.Name, Is.Empty);
            Assert.That(Current.playerName, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.PrologueScenePath));
        }

        [Test]
        public void CustomizationCancel_KeepsFlowActive_NoSceneLoad_AndMenuCanStartAgain()
        {
            _menu.OnNewGameClicked();
            _ui.TrySetName("临时名");

            _ui.Cancel();

            Assert.That(_controller.IsFlowActive, Is.True);
            Assert.That(_completed, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(_menu.LastMessage, Does.Contain("已取消自定义"));
            Assert.That(_ui.Draft.Name, Is.Empty, "取消必须回滚草稿");

            // TG-DEV-14：取消后主菜单必须仍可操作，再次点击开始新游戏要重新进入自定义。
            _menu.OnNewGameClicked();
            Assert.That(_requested, Is.EqualTo(2));
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(_savedSlots, Is.Empty);
        }

        // ---------- 继续游戏 ----------

        [Test]
        public void ContinueGame_LoadsChapter1Save_AndRequestsFormalChapter1Scene()
        {
            Current.playerName = "老玩家";
            Current.chapterId = "ch1";
            Current.chapterStepId = "surface_chat";
            Assert.That(_save.Save(0), Is.True);
            _savedSlots.Clear();
            ResetCurrent(new SaveData());

            _menu.OnContinueClicked();

            Assert.That(Current.playerName, Is.EqualTo("老玩家"));
            Assert.That(_ui.Draft.Name, Is.EqualTo("老玩家"));
            Assert.That(_requested, Is.Zero);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.ContinueGame }));
            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.Chapter1ScenePath));
        }

        [Test]
        public void ContinueGame_ResumesPrologue_WhenSaveChapterIsCh0()
        {
            Current.chapterId = "ch0";
            Current.chapterStepId = "prologue_shop";
            Assert.That(_save.Save(0), Is.True);
            ResetCurrent(new SaveData());

            _menu.OnContinueClicked();

            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.PrologueScenePath));
        }

        [Test]
        public void ContinueGame_WithoutSave_IsUnavailable_AndShowsHint()
        {
            Assert.That(_menu.CanContinue, Is.False);
            Assert.That(_menu.ContinueHint, Is.EqualTo(MainMenuUI.NoSaveHint));

            _menu.OnContinueClicked();

            Assert.That(_menu.LastMessage, Is.EqualTo(MainMenuUI.NoSaveHint));
            Assert.That(_completed, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.False);
        }

        [Test]
        public void ContinueGame_WithCorruptedSave_IsRejectedWithoutWrite()
        {
            string path = Path.Combine(_tempRoot, "save_0.json");
            File.WriteAllText(path, "{not-json");
            byte[] before = File.ReadAllBytes(path);
            LogAssert.Expect(LogType.Error, new Regex("读档失败"));

            _menu.OnContinueClicked();

            Assert.That(_menu.LastMessage, Is.Not.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }

        [Test]
        public void UnsupportedChapterEntry_KeepsProgressWithoutSceneLoad()
        {
            Assert.That(MainMenuUI.ResolveContinueScene(new SaveData { chapterId = "ch2" }), Is.Empty);

            Current.chapterId = "ch2";
            Assert.That(_save.Save(0), Is.True);
            ResetCurrent(new SaveData());

            _menu.OnContinueClicked();

            Assert.That(Current.chapterId, Is.EqualTo("ch2"));
            Assert.That(_menu.LastMessage, Is.EqualTo(MainMenuUI.UnsupportedChapterHint));
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(_menu.SceneTransitionCommitted, Is.False,
                "不支持的章节不得隐藏菜单后停在原地");
        }

        // ---------- 生命周期与安全回归 ----------

        [Test]
        public void RepeatBindAndRepeatClick_DoNotDuplicateFlowOrSceneLoad()
        {
            _menu.Bind(_save, _controller, _ui);
            _menu.Bind(_save, _controller, _ui);

            _menu.OnNewGameClicked();
            _menu.OnNewGameClicked();

            Assert.That(_requested, Is.EqualTo(1));
            _ui.Skip();
            Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
            Assert.That(_completed.Count, Is.EqualTo(1));
        }

        [Test]
        public void RebindToDifferentController_UnsubscribesOldController()
        {
            var secondGo = new GameObject("Dev09SecondController");
            var second = secondGo.AddComponent<GameOpeningController>();
            second.Bind(_save, _ui);
            try
            {
                _menu.Bind(_save, second, _ui);

                _controller.BeginNewGame(true);
                _ui.Skip();
                Assert.That(_menu.SceneLoadRequests, Is.Zero, "旧控制器不应再驱动新菜单转场");

                Assert.That(second.BeginNewGame(true), Is.True);
                _ui.Skip();
                Assert.That(_menu.SceneLoadRequests, Is.EqualTo(1));
                Assert.That(_menu.LastRequestedScene, Is.EqualTo(MainMenuUI.PrologueScenePath));
            }
            finally { UnityEngine.Object.DestroyImmediate(secondGo); }
        }

        [Test]
        public void QuitGame_DoesNotWriteOrLoadScene()
        {
            SeedSave("旧角色");
            byte[] before = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            _savedSlots.Clear();

            _menu.QuitGame();

            Assert.That(_menu.LastMessage, Does.Contain("退出请求"));
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_menu.SceneLoadRequests, Is.Zero);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(before));
        }

        [Test]
        public void ReapplyLoadedStateForScene_NotifiesTargetSceneBridge()
        {
            int applied = 0;
            Action<SaveData> observer = _ => applied++;
            _save.OnAfterLoad += observer;
            try
            {
                _save.ReapplyLoadedStateForScene();
                Assert.That(applied, Is.EqualTo(1));
            }
            finally { _save.OnAfterLoad -= observer; }
        }

        [Test]
        public void SaveSafetyAndTGArt_RemainIntact()
        {
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.EqualTo(_tempRoot));
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(_tempRoot, out _, out _), Is.True);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Path.GetDirectoryName(Application.dataPath), out _, out _), Is.False);

            Type gate = Type.GetType("MRS.EditorTools.TGArt19SaveIsolationGate, MRS.EditorTools");
            Assert.IsNotNull(gate, "TG-ART 门禁类型仍应存在");
            FieldInfo field = gate.GetField(
                "PreEntryCancellationRuntimeVerified", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            Assert.That((bool)field.GetValue(null), Is.False,
                "TG-ART 退出前取消的运行时验证硬阻断不得被解除");
        }

        // ---------- helpers ----------

        private void OnSaved(int slot, bool ok)
        {
            if (ok) _savedSlots.Add(slot);
        }

        private SaveData Current
        {
            get { return _save.Current; }
            set
            {
                typeof(SaveSystem).GetProperty("Current", InstanceAll)
                    .GetSetMethod(true).Invoke(_save, new object[] { value });
            }
        }

        private void SeedSave(string playerName)
        {
            Current.playerName = playerName;
            Assert.That(_save.Save(0), Is.True);
            ResetCurrent(new SaveData());
        }

        private static void ResetCurrent(SaveData data)
        {
            var go = new GameObject("Dev09Reset");
            var tmp = go.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Current", InstanceAll)
                .GetSetMethod(true).Invoke(tmp, new object[] { data });
            UnityEngine.Object.DestroyImmediate(go);
        }

        private static void InvokeReset(Type type)
        {
            type.GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);
        }

        private Scene OpenMainMenuScene()
        {
            _openedScene = SceneManager.GetSceneByPath(MainMenuUI.MainMenuScenePath);
            if (!_openedScene.IsValid() || !_openedScene.isLoaded)
            {
                _openedScene = EditorSceneManager.OpenScene(
                    MainMenuUI.MainMenuScenePath, OpenSceneMode.Additive);
                _openedByTest = true;
            }
            return _openedScene;
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
