using System;
using System.Collections.Generic;
using MRS.Core.Dialogue;
using MRS.Core.UI;
using MRS.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-WB-NPC-08：第一章真实入口场景（LayerSandbox）的 NPC 序列化引用与注入闭环验证。
    ///
    /// 只读打开场景（已打开则复用，不主动关闭别人的场景），验证：
    /// - DialogueUI GameObject 上的绑定组件持有五个 NPC-06 正式资产，GUID 精确匹配；
    /// - autoStart=0，注入在首次渲染前完成；
    /// - Install 后解析器索引五条记录，名称 / 头像标识按 NPC 数据解析；
    /// - 缺失引用、重复 ID、未知 speaker 安全降级；重复 Install 不二次初始化。
    ///
    /// EditMode-only；不进入 Play Mode，不修改场景、资产、存档。
    /// 真实 Game View 渲染与手柄交互 NOT_VERIFIED。
    /// </summary>
    [TestFixture]
    public class NpcSceneBindingEditModeTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string FormalNpcDir = "Assets/_Project/Data/SO/Npc";

        private static readonly string[] Ids =
        {
            "npc_xiaoman", "npc_liuyi", "npc_laoyi", "npc_xiaomu", "npc_chenjiayi"
        };
        private static readonly string[] Guids =
        {
            "5e389f3de087ef148be42b870ccded1e",
            "01afeb87a8936594989d3117db313e7a",
            "50ab87e066e56a24991632b6073d5f9d",
            "0990a6582a84a404eb73822696fa4ef9",
            "b63c58842b26cd547961024edb3d8ad9"
        };
        private static readonly string[] Names = { "小满", "刘姨", "老周", "小穆", "陈阿姨" };
        private static readonly string[] Portraits =
        {
            "xiaoman", "liuyi", "laoyi", "xiaomu", "chenjiayi"
        };

        private Func<string, string, string> _savedNameResolver;
        private Func<string, string, string> _savedPortraitKeyResolver;
        private Scene _scene;
        private bool _openedByTest;

        [SetUp]
        public void SetUp()
        {
            _savedNameResolver = DialogueUI.NpcNameResolver;
            _savedPortraitKeyResolver = DialogueUI.NpcPortraitKeyResolver;
            DialogueUI.NpcNameResolver = null;
            DialogueUI.NpcPortraitKeyResolver = null;
            _openedByTest = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (_openedByTest && _scene.IsValid())
                EditorSceneManager.CloseScene(_scene, true);

            DialogueUI.NpcNameResolver = _savedNameResolver;
            DialogueUI.NpcPortraitKeyResolver = _savedPortraitKeyResolver;
        }

        /// <summary>复用已打开场景；未打开才 Additive 打开，并在 TearDown 精确关闭。</summary>
        private NpcDialogueBinding FindBinding()
        {
            _scene = SceneManager.GetSceneByPath(ScenePath);
            if (!_scene.IsValid() || !_scene.isLoaded)
            {
                _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                _openedByTest = true;
            }

            foreach (GameObject root in _scene.GetRootGameObjects())
            {
                NpcDialogueBinding binding = root.GetComponentInChildren<NpcDialogueBinding>(true);
                if (binding != null) return binding;
            }
            return null;
        }

        private static NpcRecord MakeRecord(string id, string name, string portrait)
        {
            var r = ScriptableObject.CreateInstance<NpcRecord>();
            r.id = id;
            r.displayName = name;
            r.portraitId = portrait;
            r.initialHearts = "5,5,10,10,20";
            return r;
        }

        // ---------- 场景序列化引用 ----------

        [Test]
        public void SceneBinding_HoldsFiveFormalAssetsWithExactGuids()
        {
            NpcDialogueBinding binding = FindBinding();
            Assert.IsNotNull(binding, "LayerSandbox 的 DialogueUI 上应存在 NPC 绑定组件");

            NpcRecord[] records = binding.GetRecords();
            Assert.AreEqual(5, records.Length, "场景应序列化引用五个正式 NPC 资产");

            var seenGuids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Ids.Length; i++)
            {
                Assert.IsNotNull(records[i], "第 " + i + " 个引用不应为空");
                string path = AssetDatabase.GetAssetPath(records[i]);
                Assert.AreEqual(FormalNpcDir + "/NpcRecord_" + Ids[i] + ".asset", path);
                Assert.AreEqual(Ids[i], records[i].id);
                Assert.AreEqual(Names[i], records[i].displayName);
                Assert.AreEqual(Portraits[i], records[i].portraitId);

                string guid = AssetDatabase.AssetPathToGUID(path);
                Assert.AreEqual(Guids[i], guid, "GUID 必须是 NPC-06 已提交资产的 GUID");
                Assert.IsTrue(seenGuids.Add(guid), "五个资产 GUID 必须互异");
            }
            Assert.AreEqual(5, seenGuids.Count);
        }

        [Test]
        public void SceneBinding_AutoStartDisabled_NoDialogueRenderBeforeAwakeInjection()
        {
            FindBinding();
            DialogueUI ui = null;
            foreach (GameObject root in _scene.GetRootGameObjects())
            {
                ui = root.GetComponentInChildren<DialogueUI>(true);
                if (ui != null) break;
            }
            Assert.IsNotNull(ui, "LayerSandbox 应挂载 DialogueUI");

            var so = new SerializedObject(ui);
            SerializedProperty autoStart = so.FindProperty("autoStart");
            Assert.IsNotNull(autoStart);
            Assert.IsFalse(autoStart.boolValue,
                "LayerSandbox 的 DialogueUI autoStart 必须为 0，首段对话不在 Start 渲染");

            // 绑定组件使用 Awake 注入；所有 Awake 均早于 Chapter1Director.Start / 玩家交互。
            Assert.IsNotNull(typeof(NpcDialogueBinding).GetMethod("Awake",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
        }

        // ---------- 安装与注入 ----------

        [Test]
        public void SceneBinding_InstallBuildsResolverAndInjectsNamesAndPortraits()
        {
            NpcDialogueBinding binding = FindBinding();
            Assert.IsNotNull(binding);

            binding.Install();
            Assert.AreEqual(5, binding.ResolvedCount, "应建立包含五个 NPC 的解析器");
            Assert.AreEqual(0, binding.DuplicateIds.Count);
            Assert.IsNotNull(DialogueUI.NpcNameResolver);
            Assert.IsNotNull(DialogueUI.NpcPortraitKeyResolver);

            for (int i = 0; i < Ids.Length; i++)
            {
                Assert.AreEqual(Names[i], DialogueUI.ResolveDisplayName(Ids[i], Ids[i]));
                Assert.AreEqual(Portraits[i], DialogueUI.ResolvePortraitKey(Ids[i], Ids[i]),
                    "头像标识必须来自 NpcRecord.portraitId，而非 npc id");
                // speaker 已是显示名时不被覆盖（保本地化 / 现有正确文本）
                Assert.AreEqual(Names[i], DialogueUI.ResolveDisplayName(Names[i], Ids[i]));
                Assert.AreEqual(Portraits[i], DialogueUI.ResolvePortraitKey(Names[i], Ids[i]));
            }

            Assert.AreEqual("旁白", DialogueUI.ResolveDisplayName("旁白", ""));
            Assert.AreEqual("旁白", DialogueUI.ResolvePortraitKey("旁白", ""));

            binding.Uninstall();
            Assert.IsNull(DialogueUI.NpcNameResolver);
            Assert.IsNull(DialogueUI.NpcPortraitKeyResolver);
            Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("小满", "npc_xiaoman"),
                "卸载后恢复既有 speaker 原文行为");
        }

        // ---------- 异常与安全降级 ----------

        [Test]
        public void MissingReferences_DegradeToExistingBehavior()
        {
            var go = new GameObject("npc-binding-missing-test");
            try
            {
                NpcDialogueBinding binding = go.AddComponent<NpcDialogueBinding>();
                var so = new SerializedObject(binding);
                SerializedProperty prop = so.FindProperty("npcRecords");
                prop.ClearArray();
                so.ApplyModifiedPropertiesWithoutUndo();

                binding.Install();
                Assert.AreEqual(0, binding.RecordCount);
                Assert.AreEqual(0, binding.ResolvedCount);
                Assert.IsNotNull(DialogueUI.NpcNameResolver);
                Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("小满", "npc_xiaoman"));
                Assert.AreEqual("小满", DialogueUI.ResolvePortraitKey("小满", "npc_xiaoman"));
                Assert.AreEqual("旁白", DialogueUI.ResolveDisplayName("旁白", ""));
                binding.Uninstall();
            }
            finally
            {
                DialogueUI.NpcNameResolver = null;
                DialogueUI.NpcPortraitKeyResolver = null;
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DuplicateIds_FirstWinsAndUnknownSpeakerFallsBack()
        {
            var go = new GameObject("npc-binding-duplicate-test");
            NpcRecord first = MakeRecord("npc_dup", "先到", "p_first");
            NpcRecord second = MakeRecord("npc_dup", "后到", "p_second");
            try
            {
                NpcDialogueBinding binding = go.AddComponent<NpcDialogueBinding>();
                var so = new SerializedObject(binding);
                SerializedProperty prop = so.FindProperty("npcRecords");
                prop.arraySize = 2;
                prop.GetArrayElementAtIndex(0).objectReferenceValue = first;
                prop.GetArrayElementAtIndex(1).objectReferenceValue = second;
                so.ApplyModifiedPropertiesWithoutUndo();

                binding.Install();
                Assert.AreEqual(1, binding.ResolvedCount);
                Assert.AreEqual(1, binding.DuplicateIds.Count);
                Assert.AreEqual("npc_dup", binding.DuplicateIds[0]);
                Assert.AreEqual("先到", DialogueUI.ResolveDisplayName("npc_dup", "npc_dup"));
                Assert.AreEqual("p_first", DialogueUI.ResolvePortraitKey("npc_dup", "npc_dup"));
                Assert.AreEqual("路人", DialogueUI.ResolveDisplayName("路人", "no_such"));
                Assert.AreEqual("路人", DialogueUI.ResolvePortraitKey("路人", "no_such"));
                binding.Uninstall();
            }
            finally
            {
                DialogueUI.NpcNameResolver = null;
                DialogueUI.NpcPortraitKeyResolver = null;
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void Install_IsIdempotent_UninstallRespectsExternalDelegate()
        {
            var go = new GameObject("npc-binding-idempotent-test");
            try
            {
                NpcDialogueBinding binding = go.AddComponent<NpcDialogueBinding>();
                binding.Install();
                Func<string, string, string> first = DialogueUI.NpcNameResolver;
                Assert.IsNotNull(first);
                binding.Install();
                Assert.AreSame(first, DialogueUI.NpcNameResolver, "重复 Install 不得二次初始化");

                Func<string, string, string> external = (s, p) => "external";
                DialogueUI.NpcNameResolver = external;
                binding.Uninstall();
                Assert.AreSame(external, DialogueUI.NpcNameResolver,
                    "Uninstall 不得清除后来者装入的委托");
                binding.Uninstall();
                Assert.AreSame(external, DialogueUI.NpcNameResolver);
            }
            finally
            {
                DialogueUI.NpcNameResolver = null;
                DialogueUI.NpcPortraitKeyResolver = null;
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
