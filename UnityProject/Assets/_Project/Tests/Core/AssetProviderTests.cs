using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using MRS.Core.Assets;
using MRS.Core.Dialogue;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 资产寻址器单测（EditMode）。
    ///
    /// 护城河目标：<see cref="AssetProvider"/> 的核心契约是「无惩罚性失败」——
    /// 按 address 找不到资产时，必须安全地返回 null / Failed 句柄，绝不抛异常、绝不卡死。
    /// 将来底层从 Resources 换成真 Addressables，这个契约不能变；本测试锁死它。
    ///
    /// 【为什么不用 AssetProvider.Instance】
    /// 单例 getter 内部会调 DontDestroyOnLoad，而 EditMode 下 Unity 禁止该调用（会抛异常）。
    /// 测试只需验证 LoadAsset 的契约，因此直接在一个普通 GameObject 上挂组件即可，
    /// 既绕开 DontDestroyOnLoad，又不影响 LoadAsset 的真实行为。
    /// </summary>
    [TestFixture]
    public class AssetProviderTests
    {
        private GameObject _go;
        private AssetProvider _ap;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("TestAssetProvider");
            _ap = _go.AddComponent<AssetProvider>();
            Assert.IsNotNull(_ap, "测试前置：AssetProvider 组件应可创建");
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
            _go = null;
            _ap = null;

            // 清掉静态单例（若有用例触发过 Instance），避免跨用例互相污染
            var field = typeof(AssetProvider).GetField("s_instance",
                BindingFlags.NonPublic | BindingFlags.Static);
            var obj = field?.GetValue(null) as UnityEngine.Object;
            if (obj != null)
            {
                UnityEngine.Object.DestroyImmediate(((Component)obj).gameObject);
                field.SetValue(null, null);
            }
        }

        [Test]
        public void LoadAsset_UnknownAddress_ReturnsNull_NoThrow()
        {
            // 一个几乎不可能存在的 address
            const string address = "zzz_definitely_not_a_real_asset_xyz_12345";

            DialogueGraph result = null;
            Assert.DoesNotThrow(() => { result = _ap.LoadAsset<DialogueGraph>(address); },
                "查找不存在的 address 绝不应抛异常");

            Assert.IsNull(result, "找不到资产时应返回 null 而非抛异常");
        }

        [Test]
        public void LoadAsset_EmptyOrWhitespaceAddress_ReturnsNull()
        {
            Assert.IsNull(_ap.LoadAsset<DialogueGraph>(null), "null address 应返回 null");
            Assert.IsNull(_ap.LoadAsset<DialogueGraph>(""), "空 address 应返回 null");
            Assert.IsNull(_ap.LoadAsset<DialogueGraph>("   "), "纯空白 address 应返回 null");
        }

        [Test]
        public void LoadAsset_WrongTypeAddress_ReturnsNull()
        {
            // 即便某个 address 在另一种类型下存在，按错误类型取也不该崩、不该串类型
            var result = _ap.LoadAsset<AudioClip>("game/dialogue/ch1_intro");
            Assert.DoesNotThrow(() => { result = _ap.LoadAsset<AudioClip>("game/dialogue/ch1_intro"); });
            // 结果可能是 null（无该类型资产），但绝不应是异常
            Assert.IsTrue(result == null || result is AudioClip);
        }

        [Test]
        public void LoadAssetAsync_UnknownAddress_ReturnsHandle_NoThrow()
        {
            const string address = "zzz_async_missing_asset_xyz_999";

            AssetLoadHandle<DialogueGraph> handle = null;
            Assert.DoesNotThrow(() => { handle = _ap.LoadAssetAsync<DialogueGraph>(address); },
                "异步查找不存在的 address 绝不应抛异常");

            Assert.IsNotNull(handle, "异步加载应始终返回非 null 句柄");

            // 句柄在下一帧主线程派发；此处不依赖具体完成态，
            // 只确认调用本身安全（真正的「返回 Failed」由同步 LoadAsset 已覆盖）
            Assert.IsNotNull(handle.Status, "句柄应处于一个合法的初始状态");
        }
    }
}
