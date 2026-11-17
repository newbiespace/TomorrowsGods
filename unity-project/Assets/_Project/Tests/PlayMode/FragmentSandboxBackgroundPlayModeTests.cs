using System.Collections;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// FragmentSandbox 第一批背景层（Sky + 远景基底）的运行时验收。
    /// batchmode 无图形上下文时截图不可靠，因此这里用 PlayMode 下的真实场景、
    /// 真实 SpriteRenderer.bounds 与相机视锥做确定性断言，替代截图证据。
    /// </summary>
    [TestFixture]
    public class FragmentSandboxBackgroundPlayModeTests
    {
        private const string SceneName = "FragmentSandbox";
        private const string BackgroundName = "Layer_00_Background";
        private const string ExpectedSprite = "fragment_bg_sky_far_S";

        private Scene _originalScene;
        private bool _loaded;

        [SetUp]
        public void SetUp()
        {
            _originalScene = SceneManager.GetActiveScene();
            _loaded = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (!_loaded) return;
            if (_originalScene.IsValid()) SceneManager.SetActiveScene(_originalScene);
            SceneManager.UnloadSceneAsync(SceneName);
            _loaded = false;
        }

        [UnityTest]
        public IEnumerator BackgroundLayer_CoversCamera_AndStaysBehindWorld()
        {
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
            _loaded = true;

            var scene = SceneManager.GetSceneByName(SceneName);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.True, "FragmentSandbox 未能加载");

            var go = GameObject.Find(BackgroundName);
            Assert.That(go, Is.Not.Null, "FragmentSandbox 缺少 Layer_00_Background");
            Assert.That(go.activeInHierarchy, Is.True, "背景层被停用");

            var renderer = go.GetComponent<SpriteRenderer>();
            Assert.That(renderer, Is.Not.Null, "背景层缺少 SpriteRenderer");
            Assert.That(renderer.sprite, Is.Not.Null, "背景层没有 Sprite");
            Assert.That(renderer.sprite.name, Is.EqualTo(ExpectedSprite),
                "背景层仍不是手绘定稿贴图");
            Assert.That(renderer.sprite.texture.width, Is.EqualTo(2048), "背景宽度不是 2048");
            Assert.That(renderer.sprite.texture.height, Is.EqualTo(1024), "背景高度不是 1024");

            // 罐内空间不做老街式六层视差；背景层也不该被昼夜系统染色。
            Assert.That(go.GetComponent<ParallaxLayer>(), Is.Null,
                "背景层不应挂 ParallaxLayer，碎片世界不是老街天穹");
            Assert.That(go.GetComponent<SkinAnchor>(), Is.Null,
                "背景层不应挂 SkinAnchor，碎片世界当前没有双态切换");

            var ground = GameObject.Find("FragGround");
            Assert.That(ground, Is.Not.Null, "FragGround 丢失");
            Assert.That(renderer.sortingOrder, Is.LessThan(
                    ground.GetComponent<SpriteRenderer>().sortingOrder),
                "背景层必须排在 FragGround 之后");

            var cam = Camera.main;
            Assert.That(cam, Is.Not.Null, "场景缺少 Main Camera");
            Assert.That(cam.orthographic, Is.True, "碎片场景相机应为正交");

            yield return null; // 让 CameraFollow2D 的 LateUpdate 跑一帧

            float halfH = cam.orthographicSize;
            float halfW = halfH * Mathf.Max(0.1f, cam.aspect);
            var center = cam.transform.position;
            var bounds = renderer.bounds;

            Assert.That(bounds.min.x, Is.LessThanOrEqualTo(center.x - halfW),
                "背景左边界没有覆盖相机视锥");
            Assert.That(bounds.max.x, Is.GreaterThanOrEqualTo(center.x + halfW),
                "背景右边界没有覆盖相机视锥");
            Assert.That(bounds.min.y, Is.LessThanOrEqualTo(center.y - halfH),
                "背景下边界没有覆盖相机视锥");
            Assert.That(bounds.max.y, Is.GreaterThanOrEqualTo(center.y + halfH),
                "背景上边界没有覆盖相机视锥");
        }
    }
}
