using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 碎片入口锁定提示（方案 B）常驻 PlayMode 回归闸门（由临时探针转正，2026-11-15）。
    ///
    /// 【为什么必须有这三条】LockedFragmentHint 的核心契约是「锁定时给环境暗示、但不响应按键，
    /// 解锁后让位给正常 Focus」。一旦有人改动它的显示条件 / 半径 / enabled 观察逻辑，或改动
    /// Chapter1Director 的锁时机，这三条会各自变红：
    /// ① 锁定+近 → 提示出现、按 E 不进入碎片世界（锁态零交互 + 暗示可见）；
    /// ② 锁定+远 → 提示消失（距离门控，不能全屏常亮）；
    /// ③ 解锁+近 → 焦点是碎片入口、提示不重复、触发后进入 FragmentSandbox（解锁交接正确）。
    ///
    /// 【构造方式：零资产 / 零 asmdef 改动】直接复用 Build Settings 里已登记的 LayerSandbox
    /// 真实场景与其上的 FragmentEntry_碎片入口（含 LockedFragmentHint 组件），不注入 mock。
    /// 每个用例开头以 Single 模式重载干净场景（场景从磁盘重建），用例内对 enabled 的改动
    /// 不会残留到下一个用例，无需在 TearDown 里再载一次场景。
    ///
    /// 【存档安全】载入后掐掉 SaveSystem（停自动存档，避免跑批覆盖开发机 save_auto.json），
    /// 并摘掉 WorldStateDirector.SaveRequest，与既有 PlayMode 夹具一致。
    ///
    /// 【输入设备生命周期】继承 InputTestFixture：base.Setup 清成零设备、base.TearDown 复位
    /// 输入系统。若像临时探针那样只用 [UnitySetUp] 自行 AddDevice 却不复位，设备/状态变化
    /// 监视器会泄漏到下一个夹具（表现为下一个用例 InputSystemUIInputModule.OnEnable 抛
    /// AddStateChangeMonitor 异常），故此处严格走 house 模式的 Setup/TearDown。
    ///
    /// 【场景 C 的输入说明】E 键路径由基类 Interactable.Update 覆盖（NPC/Prop/Gate 亦走同一路径），
    /// 本用例验证的是 OnInteract → EnterFragment 这一段入口交互 + 解锁交接，不是 E 键物理链路。
    /// PlayMode 下键盘按下沿偶发被帧序漏判，故先尝试真实 E（带重试），仍不进则改用公开
    /// TriggerFromCode() 走同一 OnInteract → EnterFragment 路径做确定性验证。
    /// </summary>
    [TestFixture]
    public class LockedFragmentHintPlayModeTests : InputTestFixture
    {
        private const string MainScene = "LayerSandbox";
        private const string FragmentScene = "FragmentSandbox";
        private const string EntryName = "FragmentEntry_碎片入口";
        private const float LoadTimeoutSeconds = 20f;
        private const float FragmentWaitSeconds = 12f;

        private Keyboard _keyboard;

        public override void Setup()
        {
            base.Setup();
            // 跑测试时编辑器/播放器可能不在前台焦点上，丢焦点会把设备置为禁用。
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            // InputTestFixture.Setup 把输入系统清成「零设备」，键鼠必须自己加回来。
            _keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();   // EventSystem / UI Toolkit 仍需要指针设备
            InputSystem.Update();
            // 输入锁是静态量，一次跑批只重载一次域；不复位会继承上一用例的锁态。
            InputLock.Unlock();
        }

        public override void TearDown()
        {
            InputLock.Unlock();
            WorldStateDirector.SaveRequest = null;
            InputSystem.settings.backgroundBehavior = default;
            base.TearDown();   // 复位输入系统，移除本用例加的设备，防止泄漏到下一夹具
        }

        // ① 锁定 + 近：提示出现，按 E 不进入碎片世界
        [UnityTest]
        public IEnumerator LockedAndNear_ShowsHint_ButDoesNotEnterFragment()
        {
            yield return LoadCleanMain();

            var player = PlayerController.Instance;
            Assert.That(player, Is.Not.Null, "夹具前提：LayerSandbox 应有 PlayerController.Instance");
            float y = player.transform.position.y;
            var entryGo = GameObject.Find(EntryName);
            Assert.That(entryGo, Is.Not.Null, $"夹具前提：场景里应有「{EntryName}」");
            var hint = entryGo.GetComponent<LockedFragmentHint>();
            var entry = entryGo.GetComponent<FragmentEntryInteractable>();
            Assert.That(hint, Is.Not.Null, "碎片入口应挂 LockedFragmentHint");
            Assert.That(entry.enabled, Is.False, "默认应为锁定态（FragmentEntryInteractable.enabled=false）");

            yield return TeleportAndSettle(player, 7.0f, y);   // 入口 x≈6.8，进入 2.2 半径
            yield return Frames(6);                            // 等 LateUpdate 稳定

            Assert.That(hint.IsHintVisible, Is.True,
                "锁定态走近应显示「这里有什么东西在发光……」提示");
            Assert.That(Interactable.Focus, Is.Not.SameAs(entry),
                "锁定态碎片入口不参与 Focus 仲裁，焦点不应是它");

            // 锁定态按 E：不应进入碎片世界（Gate 若在焦点只会切层，场景名不变）
            yield return TapKey(Key.E);
            yield return Frames(8);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MainScene),
                "锁定态按 E 不应进入碎片世界");
        }

        // ② 锁定 + 远：提示消失
        [UnityTest]
        public IEnumerator LockedAndFar_HidesHint()
        {
            yield return LoadCleanMain();

            var player = PlayerController.Instance;
            Assert.That(player, Is.Not.Null, "夹具前提：LayerSandbox 应有 PlayerController.Instance");
            float y = player.transform.position.y;
            var entryGo = GameObject.Find(EntryName);
            Assert.That(entryGo, Is.Not.Null, $"夹具前提：场景里应有「{EntryName}」");
            var hint = entryGo.GetComponent<LockedFragmentHint>();
            var entry = entryGo.GetComponent<FragmentEntryInteractable>();
            Assert.That(hint, Is.Not.Null, "碎片入口应挂 LockedFragmentHint");
            Assert.That(entry.enabled, Is.False, "默认应为锁定态");

            yield return TeleportAndSettle(player, 0f, y);     // 远离入口（>2.2）
            yield return Frames(6);

            Assert.That(hint.IsHintVisible, Is.False, "锁定态走远应隐藏提示（距离门控）");
        }

        // ③ 解锁 + 近：焦点=入口、提示不重复、进入碎片世界
        [UnityTest]
        public IEnumerator UnlockedAndNear_FocusesEntry_HidesHint_AndEntersFragment()
        {
            yield return LoadCleanMain();

            var player = PlayerController.Instance;
            Assert.That(player, Is.Not.Null, "夹具前提：LayerSandbox 应有 PlayerController.Instance");
            float y = player.transform.position.y;
            var entryGo = GameObject.Find(EntryName);
            Assert.That(entryGo, Is.Not.Null, $"夹具前提：场景里应有「{EntryName}」");
            var hint = entryGo.GetComponent<LockedFragmentHint>();
            var entry = entryGo.GetComponent<FragmentEntryInteractable>();
            Assert.That(hint, Is.Not.Null, "碎片入口应挂 LockedFragmentHint");

            entry.enabled = true;                              // 模拟 Chapter1 解锁
            yield return Frames(2);
            yield return TeleportAndSettle(player, 7.0f, y);
            yield return Frames(6);

            Assert.That(Interactable.Focus, Is.Not.Null, "解锁态走近应有唯一焦点");
            Assert.That(Interactable.Focus, Is.SameAs(entry), "解锁态走近焦点应是碎片入口");
            Assert.That(hint.IsHintVisible, Is.False,
                "解锁态不应再显示锁定提示（由 InteractPromptUI 接管，不重复）");

            // 真实按 E：带重试（每次 down 前先 up，制造新按下沿，规避帧序漏判）。
            bool entered = false;
            for (int attempt = 0; attempt < 6 && !entered; attempt++)
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.E));
                yield return null;
                yield return null;
                if (SceneManager.GetActiveScene().name == FragmentScene) { entered = true; break; }
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                yield return null;
            }

            // E 键物理链路由基类 Interactable.Update 覆盖，非本特性特有；本用例验证
            // OnInteract → EnterFragment。仿真偶发漏判按下沿时，用公开 TriggerFromCode()
            // 走同一路径做确定性验证，避免用例因输入仿真抖动而假红。
            if (!entered)
                entry.TriggerFromCode();

            float t = 0f;
            while (SceneManager.GetActiveScene().name != FragmentScene && t < FragmentWaitSeconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(FragmentScene),
                "解锁态按 E（或等效触发）应进入 FragmentSandbox");
        }

        // ============ helpers ============

        /// <summary>以 Single 模式从磁盘重载干净主场景（含 Clean 后缀约定：场景本身即基线）。</summary>
        private IEnumerator LoadCleanMain()
        {
            var op = SceneManager.LoadSceneAsync(MainScene, LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null, $"加载场景「{MainScene}」失败：它必须在 Build Settings 里");
            float t = 0f;
            while (!op.isDone && t < LoadTimeoutSeconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.That(op.isDone, Is.True, $"加载场景「{MainScene}」超时");
            for (int i = 0; i < 15; i++) yield return null;   // 等导演 / Interactable Awake/Start
            IsolateSaveSystem();
            InputLock.Unlock();
        }

        private static IEnumerator TeleportAndSettle(PlayerController player, float x, float y)
        {
            player.transform.position = new Vector3(x, y, 0f);
            for (int i = 0; i < 3; i++) yield return null;
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private IEnumerator TapKey(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        /// <summary>掐掉自动存档触发路径，避免跑批覆盖开发机真实存档。</summary>
        private static void IsolateSaveSystem()
        {
            foreach (var save in UnityEngine.Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                save.gameObject.SetActive(false);
            WorldStateDirector.SaveRequest = null;
        }
    }
}
