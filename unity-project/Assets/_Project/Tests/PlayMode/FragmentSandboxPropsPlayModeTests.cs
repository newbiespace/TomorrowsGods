using System.Collections;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// FragmentSandbox 第二批核心物件换皮的运行时验收。
    /// batchmode 无图形上下文时截图不可靠，这里用真实场景 + 真实 SpriteRenderer / 组件
    /// 做确定性断言替代截图：贴图确实换了、世界占位没撑爆、root 位置没动、
    /// 交互组件仍在且距离判定照常工作、FragGround 碰撞体未动而地面有美术瓦片。
    /// </summary>
    [TestFixture]
    public class FragmentSandboxPropsPlayModeTests
    {
        private const string SceneName = "FragmentSandbox";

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

        private IEnumerator LoadFragmentScene()
        {
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
            _loaded = true;
            var scene = SceneManager.GetSceneByName(SceneName);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.True, "FragmentSandbox 未能加载");
        }

        [UnityTest]
        public IEnumerator CoreProps_SwappedSprites_KeepFootprintPositionAndNoDoubleState()
        {
            yield return LoadFragmentScene();

            AssertProp("Zone1_House", "fragment_prop_house", 1.4f, 1.4f,
                new Vector3(-3f, -0.6f, 0f));
            AssertProp("Zone3_Memory", "fragment_prop_memory", 2.4f, 1.8f,
                new Vector3(5f, -0.6f, 0f));

            // 无昼夜：换皮物件不该被挂 SkinAnchor / BlendTint 双态组件。
            foreach (var name in new[] { "Zone1_House", "Zone3_Memory" })
            {
                var go = GameObject.Find(name);
                Assert.That(go.GetComponent<SkinAnchor>(), Is.Null, name + " 不应挂 SkinAnchor");
                Assert.That(go.GetComponent<BlendTint>(), Is.Null, name + " 不应挂 BlendTint");
            }
        }

        [UnityTest]
        public IEnumerator InteractableProps_SwappedSprites_KeepComponentsAndPosition()
        {
            yield return LoadFragmentScene();

            // Boss 台（fit-by-height 之外按占位 contain）
            var bossGo = GameObject.Find("FragmentBoss_共鸣对决台");
            Assert.That(bossGo, Is.Not.Null, "缺少 Boss 台");
            AssertSprite(bossGo, "fragment_prop_boss");
            AssertFootprint(bossGo, 1.0f, 1.6f);
            AssertPosition(bossGo, new Vector3(9f, -0.6f, 0f));
            Assert.That(bossGo.GetComponent<FragmentResonanceTrigger>(), Is.Not.Null,
                "Boss 台换皮后丢了 FragmentResonanceTrigger");

            // 出口纸门
            var exitGo = GameObject.Find("FragmentExit_回到映界");
            Assert.That(exitGo, Is.Not.Null, "缺少出口纸门");
            AssertSprite(exitGo, "fragment_prop_exit");
            AssertPosition(exitGo, new Vector3(11f, -0.6f, 0f));
            var exit = exitGo.GetComponent<FragmentExitInteractable>();
            Assert.That(exit, Is.Not.Null, "出口换皮后丢了 FragmentExitInteractable");
            Assert.That(exit.enabled, Is.True, "出口交互组件被禁用");
            Assert.That(exit.HintText, Is.EqualTo("按 E 回到映界"), "出口提示文案被改");
        }

        [UnityTest]
        public IEnumerator FragGround_KeepsCollider_AndHasArtTiles()
        {
            yield return LoadFragmentScene();

            var frag = GameObject.Find("FragGround");
            Assert.That(frag, Is.Not.Null, "缺少 FragGround");
            var col = frag.GetComponent<BoxCollider2D>();
            Assert.That(col, Is.Not.Null, "FragGround 碰撞体丢失");
            Assert.That(col.size.x, Is.EqualTo(1f).Within(0.01f), "碰撞体 size.x 被改");
            Assert.That(col.size.y, Is.EqualTo(1f).Within(0.01f), "碰撞体 size.y 被改");
            Assert.That(frag.transform.localScale.x, Is.EqualTo(60f).Within(0.01f), "地面 60 宽被改");
            var baseRenderer = frag.GetComponent<SpriteRenderer>();
            Assert.That(baseRenderer, Is.Not.Null, "FragGround 缺少基础 SpriteRenderer");
            Assert.That(baseRenderer.enabled, Is.False, "灰盒地面仍显示，应关掉");

            foreach (var s in new[] { "A", "B", "C" })
            {
                var tile = GameObject.Find("FragGround_Tile_" + s);
                Assert.That(tile, Is.Not.Null, "缺少地面美术瓦片 " + s);
                AssertSprite(tile, "fragment_ground_paper");
            }
        }

        [UnityTest]
        public IEnumerator BackgroundLayer_UnaffectedByPropSkinPass()
        {
            yield return LoadFragmentScene();

            var bg = GameObject.Find("Layer_00_Background");
            Assert.That(bg, Is.Not.Null, "背景层应保留");
            AssertSprite(bg, "fragment_bg_sky_far_S");
            Assert.That(bg.GetComponent<SpriteRenderer>().sortingOrder, Is.EqualTo(-100),
                "背景层排序被改");
        }

        [UnityTest]
        public IEnumerator DecorationProps_SwappedSprites_ActiveOrderAndZone2SharedAspect()
        {
            yield return LoadFragmentScene();

            // 三个新装饰件：active、贴图名、sortingOrder、root 位置全部符合预期
            AssertDecoration("Zone1_Sign", "fragment_prop_sign", 5, new Vector3(-5f, -0.8f, 0f), 1.2f, 1.6f);
            AssertDecoration("Zone4_Arena", "fragment_prop_arena", 0, new Vector3(9f, -1.9f, 0f), 6f, 0.4f);
            AssertDecoration("Zone4_House", "fragment_prop_zone4_house", 4, new Vector3(8f, -0.4f, 0f), 1.6f, 1.8f);

            // Zone2 三块共用 puzzle 图：贴图名一致、各自 active、sortingOrder=5，
            // 且宽高比相等（证明 contain 等比适配而非各自拉伸）
            float arA = AssertZone2Block("Zone2_BlockA", 0.8f, 0.8f);
            float arB = AssertZone2Block("Zone2_BlockB", 0.8f, 1.2f);
            float arC = AssertZone2Block("Zone2_BlockC", 1.0f, 0.6f);
            Assert.That(Mathf.Abs(arA - arB) < 0.02f && Mathf.Abs(arA - arC) < 0.02f, Is.True,
                "Zone2 三块宽高比应一致（同一张图等比 contain）");

            // 无双态组件（碎片世界无昼夜）
            foreach (var name in new[] { "Zone1_Sign", "Zone4_Arena", "Zone4_House",
                                         "Zone2_BlockA", "Zone2_BlockB", "Zone2_BlockC" })
            {
                var go = GameObject.Find(name);
                Assert.That(go.GetComponent<SkinAnchor>(), Is.Null, name + " 不应挂 SkinAnchor");
                Assert.That(go.GetComponent<BlendTint>(), Is.Null, name + " 不应挂 BlendTint");
            }
        }

        // ============ helpers ============

        private static void AssertDecoration(string name, string sprite, int order, Vector3 pos, float footW, float footH)
        {
            var go = GameObject.Find(name);
            Assert.That(go, Is.Not.Null, name + " 应存在");
            Assert.That(go.activeSelf, Is.True, name + " 应 active");
            AssertSprite(go, sprite);
            AssertFootprint(go, footW, footH);
            AssertPosition(go, pos);
            Assert.That(go.GetComponent<SpriteRenderer>().sortingOrder, Is.EqualTo(order),
                name + " sortingOrder 不符");
        }

        private static float AssertZone2Block(string name, float footW, float footH)
        {
            var go = GameObject.Find(name);
            Assert.That(go, Is.Not.Null, name + " 应存在");
            Assert.That(go.activeSelf, Is.True, name + " 应 active");
            AssertSprite(go, "fragment_prop_puzzle");
            AssertFootprint(go, footW, footH);
            var r = go.GetComponent<SpriteRenderer>();
            float ppu = Mathf.Max(1f, r.sprite.pixelsPerUnit);
            return (r.sprite.rect.width / ppu * go.transform.localScale.x) /
                   Mathf.Max(0.01f, r.sprite.rect.height / ppu * go.transform.localScale.y);
        }

        private static void AssertProp(string name, string sprite, float footW, float footH, Vector3 pos)
        {
            var go = GameObject.Find(name);
            Assert.That(go, Is.Not.Null, "缺少物件 " + name);
            AssertSprite(go, sprite);
            AssertFootprint(go, footW, footH);
            AssertPosition(go, pos);
        }

        private static void AssertSprite(GameObject go, string spriteName)
        {
            var r = go.GetComponent<SpriteRenderer>();
            Assert.That(r, Is.Not.Null, go.name + " 缺少 SpriteRenderer");
            Assert.That(r.sprite, Is.Not.Null, go.name + " 没有 Sprite");
            Assert.That(r.sprite.name, Is.EqualTo(spriteName), go.name + " 贴图不是 " + spriteName);
        }

        private static void AssertFootprint(GameObject go, float footW, float footH)
        {
            var r = go.GetComponent<SpriteRenderer>();
            float ppu = Mathf.Max(1f, r.sprite.pixelsPerUnit);
            float w = r.sprite.rect.width / ppu * go.transform.localScale.x;
            float h = r.sprite.rect.height / ppu * go.transform.localScale.y;
            Assert.That(w, Is.LessThanOrEqualTo(footW + 0.05f), go.name + " 世界占位宽超标");
            Assert.That(h, Is.LessThanOrEqualTo(footH + 0.05f), go.name + " 世界占位高超标");
        }

        private static void AssertPosition(GameObject go, Vector3 expected)
        {
            Assert.That(Vector3.Distance(go.transform.position, expected), Is.LessThan(0.01f),
                go.name + " root 位置被改动");
        }
    }
}
