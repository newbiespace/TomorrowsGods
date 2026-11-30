using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MRS.Core.Chapter;
using MRS.Core.Save;
using MRS.Core.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.Core
{
    /// <summary>
    /// TG-DEV-08：开局流程控制与 Save(0) 写盘安全 EditMode 验证。
    ///
    /// 不进入 Play Mode；不读真实玩家存档；所有写盘走 SavePathPolicy 校验的临时隔离目录。
    /// 本类验证的是控制器与数据/事件契约，不宣称实际 UI 动态体验通过。
    /// </summary>
    [TestFixture]
    public class OpeningFlowEditModeTests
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
        private SaveSystem _save;
        private PlayerCustomizationUI _ui;
        private GameOpeningController _controller;

        private int _requested;
        private readonly List<GameOpeningController.OpeningMode> _completed =
            new List<GameOpeningController.OpeningMode>();
        private readonly List<int> _savedSlots = new List<int>();

        [SetUp]
        public void SetUp()
        {
            _previousRoot = SaveSystem.SlotRootOverrideForTests;
            _tempRoot = Path.Combine(Path.GetTempPath(), "TG_DEV08_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            typeof(SaveSystem).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);
            typeof(Chapter1Director).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);

            _saveGo = new GameObject("Dev08Save");
            _save = _saveGo.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Instance", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { _save });
            _save.OnSaved += OnSaved;

            _uiGo = new GameObject("Dev08CustomizationUI");
            _ui = _uiGo.AddComponent<PlayerCustomizationUI>();
            _ui.BindSave(_save);

            _controllerGo = new GameObject("Dev08OpeningController");
            _controller = _controllerGo.AddComponent<GameOpeningController>();
            _controller.Bind(_save, _ui);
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
            if (_controllerGo != null) UnityEngine.Object.DestroyImmediate(_controllerGo);
            if (_uiGo != null) UnityEngine.Object.DestroyImmediate(_uiGo);
            if (_saveGo != null) UnityEngine.Object.DestroyImmediate(_saveGo);

            typeof(SaveSystem).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);
            typeof(Chapter1Director).GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);

            SaveSystem.SlotRootOverrideForTests = null;
            if (!string.IsNullOrEmpty(_previousRoot))
            {
                try { SaveSystem.SlotRootOverrideForTests = _previousRoot; }
                catch { /* 旧覆盖根可能已失效，不影响清理 */ }
            }
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 清理失败不影响用例结果 */ }
        }

        // ---------- 入口契约 ----------

        [Test]
        public void EntryContract_IsBoundToMainMenu_AndBuildSettingsUseIt()
        {
            Assert.That(GameOpeningController.EntryBindingStatus, Is.EqualTo("BOUND_TO_MAIN_MENU"));
            Assert.That(GameOpeningController.FormalEntryScene,
                Is.EqualTo("Assets/_Project/Scenes/MainMenu.unity"));
            Assert.That(GameOpeningController.PrologueEntryScene,
                Is.EqualTo("Assets/_Project/Scenes/PrologueScene.unity"));
            Assert.That(GameOpeningController.Chapter1EntryScene,
                Is.EqualTo("Assets/_Project/Scenes/LayerSandbox.unity"));
            Assert.That(EditorBuildSettings.scenes.Length, Is.GreaterThan(0));
            Assert.That(EditorBuildSettings.scenes[0].path,
                Is.EqualTo(GameOpeningController.FormalEntryScene));
        }

        [Test]
        public void Chapter1Entry_HasNoApprovedCustomizationTriggerYet()
        {
            // 控制器本身不加载场景、不改 Build Settings，也不自行推进章节；入口挂载由 MainMenuUI 负责。
            Assert.That(_controller.CurrentMode, Is.EqualTo(GameOpeningController.OpeningMode.None));
            Assert.That(Chapter1Director.CurrentStepId, Is.Null.Or.Empty);
        }

        // ---------- 新游戏 ----------

        [Test]
        public void BeginNewGame_ResetsMemoryOnly_AndDoesNotOverwriteExistingSlot0()
        {
            Current.playerName = "旧角色";
            Current.playerPronoun = "she";
            Current.avatarId = "chr_player_c";
            Assert.That(_save.Save(0), Is.True);
            byte[] before = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            _savedSlots.Clear();

            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(Current.playerName, Is.Empty);
            Assert.That(Current.playerPronoun, Is.Empty);
            Assert.That(Current.avatarId, Is.Empty);
            Assert.That(_requested, Is.EqualTo(1));
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(before));
        }

        [Test]
        public void BeginNewGame_WithoutUiRequest_CompletesOnce()
        {
            Assert.That(_controller.BeginNewGame(false), Is.True);
            Assert.That(_requested, Is.Zero);
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
            Assert.That(_controller.IsFlowActive, Is.False);
        }

        [Test]
        public void ExistingCustomization_IsEchoedToDraftOnContinueGame()
        {
            // 新游戏会重置内存状态，因此「已有自定义回显」属于继续游戏/编辑既有配置语义。
            Current.playerName = "小雨";
            Current.playerPronoun = "he";
            Current.avatarId = "chr_player_b";
            Assert.That(_save.Save(0), Is.True);
            ResetCurrent(new SaveData());

            Assert.That(_controller.BeginContinueGame(), Is.True);
            Assert.That(_ui.Draft.Name, Is.EqualTo("小雨"));
            Assert.That(_ui.Draft.Pronoun, Is.EqualTo("he"));
            Assert.That(_ui.Draft.AvatarId, Is.EqualTo("chr_player_b"));
        }

        [Test]
        public void UnconfirmedInput_IsNotPersisted()
        {
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.TrySetName("临时名"), Is.True);
            Assert.That(_ui.TrySetPronoun("她"), Is.True);

            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.False);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_controller.IsFlowActive, Is.True);
        }

        // ---------- 确认 / 取消 / 跳过 ----------

        [Test]
        public void Confirm_WritesSlot0AndCompletesFlowOnce()
        {
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.TrySetName("小雨"), Is.True);
            Assert.That(_ui.TrySetPronoun("她"), Is.True);
            Assert.That(_ui.TrySetAvatarId("chr_player_b"), Is.True);

            Assert.That(_ui.Confirm(), Is.True);
            Assert.That(_savedSlots, Is.EqualTo(new[] { 0 }));
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
            Assert.That(_controller.IsFlowActive, Is.False);

            byte[] first = File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json"));
            Assert.That(_ui.Confirm(), Is.True);
            Assert.That(File.ReadAllBytes(Path.Combine(_tempRoot, "save_0.json")), Is.EqualTo(first));
            Assert.That(_completed.Count, Is.EqualTo(1), "重复确认不得重复推进开局流程");
        }

        [Test]
        public void Cancel_RollsBackDraft_NoWrite_NoFlowCompletion()
        {
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.TrySetName("临时名"), Is.True);
            _ui.Cancel();

            Assert.That(_ui.Draft.Name, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_completed, Is.Empty);
            Assert.That(_controller.IsFlowActive, Is.True);
        }

        [Test]
        public void Skip_CompletesWithoutWrite_AndKeepsDefaults()
        {
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.TrySetName("临时名"), Is.True);
            _ui.Skip();

            Assert.That(_ui.Draft.Name, Is.Empty);
            Assert.That(Current.playerName, Is.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
            Assert.That(_controller.IsFlowActive, Is.False);
        }

        [Test]
        public void InvalidField_DoesNotWriteInvalidValue()
        {
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.TrySetName("阿😀"), Is.False);
            Assert.That(_ui.Confirm(), Is.True);

            string json = File.ReadAllText(Path.Combine(_tempRoot, "save_0.json"));
            Assert.That(json, Does.Not.Contain("阿😀"));
            Assert.That(Current.playerName, Is.Empty);
        }

        // ---------- 继续游戏 / 槽位语义 ----------

        [Test]
        public void ContinueGame_LoadsExistingData_WithoutWriteOrUiRequest()
        {
            Current.playerName = "已有角色";
            Current.playerPronoun = "she";
            Current.avatarId = "chr_player_d";
            Assert.That(_save.Save(0), Is.True);
            _savedSlots.Clear();
            ResetCurrent(new SaveData());

            Assert.That(_controller.BeginContinueGame(), Is.True);
            Assert.That(Current.playerName, Is.EqualTo("已有角色"));
            Assert.That(Current.playerPronoun, Is.EqualTo("she"));
            Assert.That(Current.avatarId, Is.EqualTo("chr_player_d"));
            Assert.That(_requested, Is.Zero);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.ContinueGame }));
        }

        [Test]
        public void ContinueGame_WithoutSave_FailsWithoutWrite()
        {
            Assert.That(_controller.BeginContinueGame(), Is.False);
            Assert.That(_controller.LastError, Is.Not.Empty);
            Assert.That(_savedSlots, Is.Empty);
            Assert.That(_completed, Is.Empty);
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.False);
        }

        [Test]
        public void Slot0Semantics_ConfirmWritesManualSlotNotAutoSlot()
        {
            Assert.That(_save.MaxSlots, Is.EqualTo(3));
            Assert.That(_save.AutoSlotIndex, Is.EqualTo(3));
            Assert.That(_controller.BeginNewGame(), Is.True);
            Assert.That(_ui.Confirm(), Is.True);

            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_0.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempRoot, "save_auto.json")), Is.False);
            Assert.That(_savedSlots, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void SavePathPolicy_StillGovernsIsolationRoot()
        {
            Assert.That(SaveSystem.SlotRootOverrideForTests, Is.EqualTo(_tempRoot));
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(_tempRoot, out _, out _), Is.True);
            Assert.That(SavePathPolicy.TryValidateIsolationRoot(
                Path.GetDirectoryName(Application.dataPath), out _, out _), Is.False);
        }

        // ---------- 生命周期 ----------

        [Test]
        public void RepeatBind_DoesNotDuplicateFlowEvents()
        {
            _controller.Bind(_save, _ui);
            _controller.Bind(_save, _ui);
            Assert.That(_controller.BeginNewGame(false), Is.True);
            Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
        }

        [Test]
        public void RebindToDifferentUi_DoesNotLeaveOldSubscription()
        {
            var oldUi = _ui;
            var newGo = new GameObject("Dev08SecondUI");
            var newUi = newGo.AddComponent<PlayerCustomizationUI>();
            newUi.BindSave(_save);
            try
            {
                _controller.Bind(_save, newUi);
                Assert.That(_controller.BeginNewGame(false), Is.True);
                oldUi.Skip(); // 旧 UI 已退订，不得推进已经完成的流程
                Assert.That(_completed, Is.EqualTo(new[] { GameOpeningController.OpeningMode.NewGame }));
            }
            finally { UnityEngine.Object.DestroyImmediate(newGo); }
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
                typeof(SaveSystem).GetProperty("Current", BindingFlags.Instance | BindingFlags.Public)
                    .GetSetMethod(true).Invoke(_save, new object[] { value });
            }
        }

        private void ResetCurrent(SaveData data)
        {
            var go = new GameObject("Dev08Reset");
            var tmp = go.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Current", BindingFlags.Instance | BindingFlags.Public)
                .GetSetMethod(true).Invoke(tmp, new object[] { data });
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
