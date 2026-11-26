using System;
using System.Collections;
using System.IO;
using System.Linq;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// L10N-20：阿萤手册条目（codex_note_animal_2）解锁接线验证（API 层，PlayMode）。
    ///
    /// f13 节点已埋 collectCodexId，DialogueRunner.GoTo 推进到该节点时会调用
    /// <see cref="DialogueRunner.UnlockCodex"/> 写入 SaveData.unlockedCodex 并触发
    /// OnCodexUnlocked（CodexUI 据此弹 Toast）。本夹具只驱动同一条解锁 API，
    /// 验证事件触发、存档写入与幂等性。
    ///
    /// 【为什么不加载 DialogueTest 场景】场景里挂着一串 DontDestroyOnLoad 单例
    /// （WorldStateDirector / SaveSystem 等）。本夹具按字母序最先运行，先加载场景
    /// 会留下持久化状态，干扰后续输入类夹具的指针拾取链路（已实测导致
    /// DialogueInputPlayModeTests 的两个点击用例失败）。最小组件装配 + TearDown
    /// 全量恢复，才能保证跨夹具环境一致。
    /// 【存档隔离】新建的 SaveSystem 带 120s 自动存档定时器，且 Awake 把 AutoSave
    /// 挂到静态 SaveRequest。本夹具把存档根重定向到唯一临时目录（C-14-R2），
    /// 杜绝任何路径触碰真实玩家存档。
    ///
    /// 「真实对话推进到 f13」的端到端观感属人工 Play 验证范围，不在此虚构。
    /// </summary>
    [TestFixture]
    public class AyingCodexUnlockPlayModeTests
    {
        private const string AyingEntryId = "codex_note_animal_2";

        private GameObject _systems;
        private DialogueRunner _runner;
        private SaveSystem _saveSystem;
        private Action _saveRequestBefore;
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            // 防御：清掉前序夹具可能遗留的持久 SaveSystem（销毁时其 OnDestroy 会自清 Instance）
            if (SaveSystem.Instance != null)
                UnityEngine.Object.Destroy(SaveSystem.Instance.gameObject);
            _saveRequestBefore = WorldStateDirector.SaveRequest;

            // 在 SaveSystem 创建前建立唯一临时存档根目录，杜绝自动存档写真实路径。
            _tempRoot = Path.Combine(Path.GetTempPath(),
                "TG_C14R2_UNLOCK_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;
        }

        [UnityTest]
        public IEnumerator UnlockCodex_AyingSwineSense_WritesSaveOnce_AndFiresEvent()
        {
            // 等一帧：让 SetUp 里可能存在的遗留销毁真正落盘，SaveSystem.Instance 归 null
            yield return null;

            // 最小装配：一个容器挂 SaveSystem + DialogueRunner，不加载任何场景
            _systems = new GameObject("L10N20_Systems");
            _saveSystem = _systems.AddComponent<SaveSystem>();
            _runner = _systems.AddComponent<DialogueRunner>();
            Assert.That(SaveSystem.Instance, Is.EqualTo(_saveSystem),
                "SaveSystem 单例应指向本夹具新建的实例");
            yield return null;

            var save = _saveSystem.Current;
            save.unlockedCodex?.Remove(AyingEntryId);
            int baselineCount = save.unlockedCodex?.Count ?? 0;

            string firedId = null;
            int firedCount = 0;
            _runner.OnCodexUnlocked += id => { firedId = id; firedCount++; };

            Assert.That(_runner.UnlockCodex(AyingEntryId), Is.True,
                "首次解锁应返回 true（新解锁）");
            Assert.That(firedId, Is.EqualTo(AyingEntryId), "解锁事件应携带条目 id");
            Assert.That(firedCount, Is.EqualTo(1), "解锁事件应恰好触发一次");
            Assert.That(save.unlockedCodex, Does.Contain(AyingEntryId),
                "存档应记录阿萤手册条目");
            Assert.That(save.unlockedCodex.Count, Is.EqualTo(baselineCount + 1),
                "解锁只应新增这一条记录");

            Assert.That(_runner.UnlockCodex(AyingEntryId), Is.False,
                "重复解锁应幂等返回 false");
            Assert.That(firedCount, Is.EqualTo(1), "重复解锁不应再次触发事件");
            Assert.That(
                save.unlockedCodex.Count(id => id == AyingEntryId), Is.EqualTo(1),
                "存档不得出现重复条目");
        }

        [TearDown]
        public void TearDown()
        {
            if (_systems != null) UnityEngine.Object.Destroy(_systems);
            _systems = null;
            _runner = null;
            _saveSystem = null;
            // 恢复全局挂接：本夹具的 SaveSystem.Awake 把 AutoSave 挂到了静态 SaveRequest
            WorldStateDirector.SaveRequest = _saveRequestBefore;
            // 清理隔离：撤销静态路径覆盖并删除本夹具专属临时目录。
            SaveSystem.SlotRootOverrideForTests = null;
            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 临时目录清理失败不影响用例结果 */ }
            _tempRoot = null;
        }
    }
}
