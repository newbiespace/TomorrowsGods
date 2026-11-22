using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MRS.Core.Codex;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// L10N-22：阿萤手册（codex_note_animal_2）剧情解锁**端到端**验证（PlayMode）。
    ///
    /// 与 L10N-20 的 API 层夹具不同，本夹具走完整生产链：
    ///   StartDialogueAt("game/dialogue/ch1_intro", "f10")
    ///   → 真实 DialogueGraph_ch1 资源逐节点推进（f10→f11→f12 选择→f13）
    ///   → GoTo 进入 f13 触发 UnlockCodex（T-02，剧情层真实调用）
    ///   → CodexUI.OnCodexUnlocked（真实订阅链）→ ToastUI 真实组件显示
    ///     「解锁新图鉴：手账·动物｜家猪的感官」
    ///   → CodexUI 打开后科普手账页真实渲染本地化标题与正文
    ///   → SaveSystem.Save / Load 正式保存与恢复；重复进入 f13 幂等。
    ///
    /// 【隔离】沿用 L10N-20 的教训：不加载任何场景，最小组件装配；
    /// UIDocument 复用工程正式 PanelSettings 资产（_Project/UI/DialoguePanelSettings）；
    /// TearDown 销毁全部对象并恢复静态事件与存档槽位文件。
    /// 【不覆盖真实存档】使用最高手动槽位（默认 save_2.json），存档前后备份/还原。
    /// 【屏幕可见性】batchmode 无 GUI：本夹具验证到「真实 UI 组件收到事件并写入了
    /// 正确文本」为止；实际屏幕观感标记 GUI_VISUAL_NOT_VERIFIED，不在此虚构。
    /// </summary>
    [TestFixture]
    public class AyingCodexE2EPlayModeTests
    {
        private const string AyingEntryId = "codex_note_animal_2";
        private const string Ch1GraphAddress = "game/dialogue/ch1_intro";
        private const string ExpectedToast = "解锁新图鉴：手账·动物｜家猪的感官";
        private const string ExpectedTitle = "手账·动物｜家猪的感官";
        private const string ExpectedBody =
            "家猪嗅觉发达，嗅觉神经元数量约为人类的数倍；它们对陌生气味与突然的声音反应强烈。" +
            "福利养殖建议提供可躲藏空间与垫料。";
        private const string StopNodeId = "__e2e_stop__";

        private GameObject _systems;
        private DialogueRunner _runner;
        private SaveSystem _saveSystem;
        private GameObject _toastGo;
        private GameObject _codexGo;
        private CodexUI _codex;
        private PanelSettings _panel;
        private Action _saveRequestBefore;
        private byte[] _slot2Backup;
        private bool _slot2Existed;
        private byte[] _autoBackup;
        private bool _autoExisted;

        [SetUp]
        public void SetUp()
        {
            // 防御：清掉前序夹具可能遗留的持久 SaveSystem / ToastUI（OnDestroy 自清静态）
            if (SaveSystem.Instance != null)
                UnityEngine.Object.Destroy(SaveSystem.Instance.gameObject);
            if (ToastUI.Instance != null)
                UnityEngine.Object.Destroy(ToastUI.Instance.gameObject);
            _saveRequestBefore = WorldStateDirector.SaveRequest;

            // 备份测试将写到的存档槽位文件（默认最高手动槽位 2）与自动槽位文件
            _slot2Existed = File.Exists(SlotPath(2));
            _slot2Backup = _slot2Existed ? File.ReadAllBytes(SlotPath(2)) : null;
            _autoExisted = File.Exists(AutoPath());
            _autoBackup = _autoExisted ? File.ReadAllBytes(AutoPath()) : null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_systems != null) UnityEngine.Object.Destroy(_systems);
            if (_toastGo != null) UnityEngine.Object.Destroy(_toastGo);
            if (_codexGo != null) UnityEngine.Object.Destroy(_codexGo);
            if (_panel != null) UnityEngine.Object.Destroy(_panel);
            _systems = null;
            _toastGo = null;
            _codexGo = null;
            _panel = null;
            _runner = null;
            _saveSystem = null;
            _codex = null;
            // 恢复全局挂接：本夹具的 SaveSystem.Awake 把 AutoSave 挂到了静态 SaveRequest
            WorldStateDirector.SaveRequest = _saveRequestBefore;
            // 存档文件还原：测试前存在则写回，测试前不存在则删除测试产物
            RestoreFile(SlotPath(2), _slot2Backup, _slot2Existed);
            RestoreFile(AutoPath(), _autoBackup, _autoExisted);
        }

        // ============ 用例 1：剧情推进 → 解锁 → Toast → 图鉴显示 ============

        [UnityTest]
        public IEnumerator E2E_StoryF10ToF13_UnlockToastAndCodexDisplay()
        {
            yield return Assemble(withUi: true);

            // CodexUI 应已通过 FindFirstObjectByType 真实订阅 runner（Update 链）
            Assert.That(Field(_codex, "_subscribedRunner"), Is.True,
                "CodexUI 应已通过 Update 真实订阅 DialogueRunner.OnCodexUnlocked");
            Assert.That(Field(ToastUI.Instance, "_built"), Is.True,
                "ToastUI 应已完成构建（UIDocument + 测试内 PanelSettings）");

            var save = _saveSystem.Current;
            save.unlockedCodex?.Clear();
            int knowledgeBefore = save.knowledge;

            var visited = new List<string>();
            var unlockedIds = new List<string>();
            string toastTextAtUnlock = null;
            bool toastVisibleAtUnlock = false;
            float toastRemainingAtUnlock = -1f;
            bool dialogueEnded = false;

            _runner.OnNodeChanged += n =>
            {
                if (visited.Count == 0 || visited[visited.Count - 1] != n.nodeId)
                    visited.Add(n.nodeId);
            };
            _runner.OnCodexUnlocked += id =>
            {
                unlockedIds.Add(id);
                // CodexUI 的处理器先注册、先执行 —— 此刻真实 Toast 组件已收到事件并写入文本
                var inst = ToastUI.Instance;
                if (inst != null)
                {
                    var label = Field(inst, "_label") as Label;
                    var box = Field(inst, "_box") as VisualElement;
                    toastTextAtUnlock = label != null ? label.text : null;
                    toastVisibleAtUnlock = box != null
                        && box.style.display.value == DisplayStyle.Flex;
                    toastRemainingAtUnlock = Field(inst, "_remaining") is float f ? f : -1f;
                }
            };
            _runner.OnDialogueEnded += () => dialogueEnded = true;

            // —— 生产入口：从真实剧情图 f10 开始 ——
            _runner.StartDialogueAt(Ch1GraphAddress, "f10");

            bool sawF13 = false;
            int guard = 0;
            while (guard++ < 120)
            {
                yield return null;
                var node = _runner.CurrentNode;
                if (node == null) break; // 对话自然结束
                if (node.nodeId == "f13") sawF13 = true;
                if (sawF13 && node.nodeId == "f14") break; // f13 已执行并进入下一节点
                if (node.choices != null && node.choices.Count > 0) _runner.Choose(0);
                else _runner.Advance();
            }

            Assert.That(sawF13, Is.True, "剧情应真实推进到 f13（阿萤科普手账节点）");
            Assert.That(guard, Is.LessThan(120), "推进循环不应耗尽护栏帧数");
            // 节点顺序符合已提交资源：f10→f11→f12→f13→f14 相对次序成立
            int p10 = visited.IndexOf("f10");
            Assert.That(new[] { "f11", "f12", "f13", "f14" }.Select(id => visited.IndexOf(id)),
                Is.All.GreaterThanOrEqualTo(0).And.All.GreaterThan(p10),
                "f10→f11→f12→f13→f14 应按已提交资源顺序推进（实际：" + string.Join("→", visited) + "）");

            // 用真实推进接口结束对话（GoTo 不存在的节点 → End → 归还输入锁）
            _runner.GoTo(StopNodeId);
            yield return null;
            Assert.That(dialogueEnded, Is.True, "对话应已结束（OnDialogueEnded）");
            Assert.That(InputLock.IsLocked, Is.False, "对话结束后应归还输入锁");

            // —— 解锁证据 ——
            Assert.That(unlockedIds, Is.EqualTo(new[] { AyingEntryId }),
                "整段剧情只应触发一次解锁，且 Codex ID 正确（无其他条目被意外解锁）");
            Assert.That(save.unlockedCodex, Is.EqualTo(new List<string> { AyingEntryId }),
                "SaveData.unlockedCodex 只应包含阿萤手册一条");
            Assert.That(save.knowledge, Is.EqualTo(knowledgeBefore + 1),
                "f12 唯一选择的 knowledge+1 奖励应照常写入（奖励路径不受影响）");

            // —— Toast：真实 UI 组件在事件链上收到并显示拼接文本 ——
            Assert.That(toastTextAtUnlock, Is.EqualTo(ExpectedToast),
                "Toast 文本 = 本地化前缀「解锁新图鉴：」+ 本地化标题");
            Assert.That(toastVisibleAtUnlock, Is.True, "Toast 容器应处于 Flex 显示状态");
            Assert.That(toastRemainingAtUnlock, Is.GreaterThanOrEqualTo(1.7f),
                "Toast 时长应保留既有 1.8s");

            // —— 图鉴 UI 真实渲染 ——
            _codex.Open();
            Assert.That(CodexUI.IsOpen, Is.True, "对话结束后 CodexUI 应可打开");

            // 切到科普手账页签，翻到含阿萤手册的分区（生产私有 SetTab / SetPage，经反射调用）
            var tabType = typeof(CodexUI).GetNestedType("Tab", BindingFlags.NonPublic);
            InvokePrivate(_codex, "SetTab", new[] { Enum.Parse(tabType, "Note") });

            var sections = Field(_codex, "_sections") as IEnumerable;
            int animalPage = -1, index = 0;
            foreach (var sec in sections)
            {
                var entries = (IEnumerable)sec.GetType().GetField("entries").GetValue(sec);
                if (entries.Cast<CodexEntry>().Any(e => e != null && e.id == AyingEntryId))
                {
                    animalPage = index;
                    break;
                }
                index++;
            }
            Assert.That(animalPage, Is.GreaterThanOrEqualTo(0),
                "科普手账目录应包含含阿萤手册的分区");
            InvokePrivate(_codex, "SetPage", new object[] { animalPage });
            yield return null;

            var doc = Field(_codex, "_doc") as UIDocument;
            Assert.That(doc, Is.Not.Null);
            var texts = doc.rootVisualElement.Query<Label>().ToList()
                .Select(l => l.text).ToList();
            Assert.That(texts, Does.Contain(ExpectedTitle), "手账页应真实渲染本地化标题");
            Assert.That(texts, Has.Some.Contains(ExpectedBody), "手账页应真实渲染本地化正文");
            Assert.That(texts, Does.Contain("1 / 2 已解锁"),
                "动物分区进度应为 1/2（既有 codex_note_animal_1 未解锁 + 新条目已解锁）");

            _codex.Close();
            Assert.That(CodexUI.IsOpen, Is.False, "关闭后 IsOpen 应复位");
            Assert.That(Time.timeScale, Is.EqualTo(1f), "关闭后 Time.timeScale 应恢复");
            Assert.That(InputLock.IsLocked, Is.False, "关闭后菜单锁应归还");
        }

        // ============ 用例 2：正式存档恢复 + 重复剧情触发幂等 ============

        [UnityTest]
        public IEnumerator E2E_SaveReload_RepeatStoryTrigger_IsIdempotent()
        {
            yield return Assemble(withUi: false);
            Assert.That(_saveSystem.MaxSlots - 1, Is.EqualTo(2),
                "本夹具按默认 maxSlots=3 备份/还原最高手动槽位 save_2.json；若槽位配置变化，请同步 SetUp 的备份路径");

            var save = _saveSystem.Current;
            save.unlockedCodex?.Clear();
            int slot = _saveSystem.MaxSlots - 1;

            int fired = 0;
            _runner.OnCodexUnlocked += _ => fired++;

            // 首次：真实剧情链进入 f13（GoTo → UnlockCodex）
            _runner.StartDialogueAt(Ch1GraphAddress, "f13");
            yield return null;
            Assert.That(_runner.CurrentNode != null && _runner.CurrentNode.nodeId == "f13",
                Is.True, "应真实进入 f13 节点");
            Assert.That(fired, Is.EqualTo(1), "首次进入 f13 应触发一次解锁事件");
            _runner.GoTo(StopNodeId);
            yield return null;

            // —— 正式保存 ——
            Assert.That(_saveSystem.Save(slot), Is.True, "SaveSystem.Save 应成功");
            Assert.That(File.Exists(SlotPath(slot)), Is.True, "存档文件应已写出");
            Assert.That(File.ReadAllText(SlotPath(slot)), Does.Contain(AyingEntryId),
                "存档文件应包含阿萤手册条目");

            // —— 清空运行时状态，走正式读档恢复 ——
            save.unlockedCodex.Clear();
            Assert.That(_saveSystem.Load(slot), Is.True, "SaveSystem.Load 应成功");
            Assert.That(_saveSystem.Current.unlockedCodex,
                Is.EqualTo(new List<string> { AyingEntryId }),
                "读档恢复后阿萤手册仍应处于已解锁状态");

            // —— 重复触发同一剧情事件：不得再次广播 / 不得重复写入 ——
            _runner.StartDialogueAt(Ch1GraphAddress, "f13");
            yield return null;
            _runner.GoTo(StopNodeId);
            yield return null;
            Assert.That(fired, Is.EqualTo(1), "重复进入 f13 不应再次触发首次解锁事件（幂等）");
            Assert.That(_runner.UnlockCodex(AyingEntryId), Is.False,
                "直接重复调用解锁 API 应幂等返回 false");
            Assert.That(_saveSystem.Current.unlockedCodex.Count, Is.EqualTo(1),
                "存档不得出现重复或多余条目");
            Assert.That(_saveSystem.Current.unlockedCodex[0], Is.EqualTo(AyingEntryId));
        }

        // ============ 装配与工具 ============

        private IEnumerator Assemble(bool withUi)
        {
            yield return null; // 让 SetUp 里可能存在的遗留销毁真正落盘

            _systems = new GameObject("L10N22_Systems");
            _saveSystem = _systems.AddComponent<SaveSystem>();
            _runner = _systems.AddComponent<DialogueRunner>(); // Awake 经 AssetProvider 加载真实 ch1_intro 图
            yield return null;

            if (withUi)
            {
                _toastGo = BuildUiGameObject("L10N22_Toast", typeof(ToastUI));
                yield return null;
                _codexGo = BuildUiGameObject("L10N22_Codex", typeof(CodexUI));
                _codex = _codexGo.GetComponent<CodexUI>();
                yield return null;
            }
        }

        /// <summary>
        /// 按生产场景的装配方式建一个 UIDocument 宿主。
        ///
        /// 【为什么运行时创建 PanelSettings 而非加载工程资产】本程序集 overrideReferences
        /// 且未引用 UnityEditor.dll，PlayMode 测试内用不了 AssetDatabase；而
        /// Resources 目录下也没有 PanelSettings。SetupDialogueScene 的降级路径
        /// （CreateInstance + 告警「UI 能跑但文字可能不渲染」）是工程既有做法 ——
        /// 本夹具只断言 Label.text 与样式状态，不依赖主题渲染。
        /// </summary>
        private GameObject BuildUiGameObject(string name, Type componentType)
        {
            var go = new GameObject(name);
            var doc = go.AddComponent<UIDocument>();
            if (_panel == null)
            {
                _panel = ScriptableObject.CreateInstance<PanelSettings>();
                // 与 SetupDialogueScene 的双端基准一致：1920x1080 居中缩放
                _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _panel.referenceResolution = new Vector2Int(1920, 1080);
                _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                _panel.match = 0.5f;
            }
            doc.panelSettings = _panel;
            go.AddComponent(componentType);
            return go;
        }

        private static string SlotPath(int slot) =>
            Path.Combine(Application.persistentDataPath, $"save_{slot}.json");

        private static string AutoPath() =>
            Path.Combine(Application.persistentDataPath, "save_auto.json");

        private static void RestoreFile(string path, byte[] backup, bool existed)
        {
            try
            {
                if (existed) File.WriteAllBytes(path, backup);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[L10N22] 恢复存档文件失败：{path} — {e.Message}");
            }
        }

        private static object Field(object o, string name) =>
            o != null
                ? o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o)
                : null;

        private static void InvokePrivate(object o, string method, object[] args) =>
            o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(o, args);
    }
}
