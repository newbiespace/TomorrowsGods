using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MRS.Core.Assets;
using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;
using MRS.Data;
using MRS.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-DEV-06 / WP-B：第一章正式运行链路的 EditMode 集成验证。
    ///
    /// 边界：
    /// - 不进入 Play Mode；所有写盘都重定向到 SaveSystem.SlotRootOverrideForTests
    ///   指向的系统临时目录，绝不触碰真实玩家存档。
    /// - 区分「实际调用运行时代码」（NPC 交互起播、Runner 选图/选择/推进、Director 通关存档）
    ///   与「仅静态资产/GUID 验证」（场景序列化引用、正式图整链链接、CSV→SO 初值）。
    /// - UIDocument 渲染、输入按键、协程演出、跨场景交接仍需 Play Mode，本类不宣称已验证。
    /// </summary>
    [TestFixture]
    public class Ch1RuntimeIntegrationEditModeTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/LayerSandbox.unity";
        private const string S1Address = "game/dialogue/ch1_s1_shop_night";
        private const string S1Entry = "s1_01";
        private const string GraphDir = "Assets/_Project/Data/Resources/Dialogue";

        private static readonly string[] FormalAddresses =
        {
            "game/dialogue/ch1_s1_shop_night",
            "game/dialogue/ch1_s2_pigsty_dusk",
            "game/dialogue/ch1_b_mirror_night",
            "game/dialogue/ch1_c_fragment",
            "game/dialogue/ch1_ending",
        };

        private static readonly string[] FormalGraphAssets =
        {
            "DialogueGraph_ch1_s1_shop_night",
            "DialogueGraph_ch1_s2",
            "DialogueGraph_ch1_b_mirror_night",
            "DialogueGraph_ch1_c_fragment",
            "DialogueGraph_ch1_ending",
        };

        private string _tempRoot;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private Scene _scene;
        private bool _openedByTest;

        private UnityEngine.Object _savedAssetProvider;
        private UnityEngine.Object _savedSaveInstance;
        private bool _savedUiReady;

        private const BindingFlags InstanceAll =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticAll =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        [SetUp]
        public void SetUp()
        {
            _savedAssetProvider = GetStaticField(typeof(AssetProvider), "s_instance") as UnityEngine.Object;
            _savedSaveInstance = typeof(SaveSystem).GetProperty("Instance", StaticAll)?.GetValue(null) as UnityEngine.Object;
            _savedUiReady = (bool)typeof(DialogueUI).GetProperty("IsReady", StaticAll).GetValue(null);

            _tempRoot = Path.Combine(Path.GetTempPath(), "TG_DEV06_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            SaveSystem.SlotRootOverrideForTests = _tempRoot;

            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));
            typeof(DialogueUI).GetMethod("ResetReadyFlag", StaticAll)?.Invoke(null, null);
            InputLock.Unlock();

            // EditMode 下 AddComponent 不触发 Awake：用反射注入与生产等价的单例状态，
            // 且不调用含 DontDestroyOnLoad 的 Instance getter（EditMode 禁止该调用）。
            var saveGo = Spawn("AuthoritySave");
            var save = saveGo.AddComponent<SaveSystem>();
            typeof(SaveSystem).GetProperty("Instance", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { save });
            ResetCurrent(save);

            var providerGo = Spawn("TestAssetProvider");
            var provider = providerGo.AddComponent<AssetProvider>();
            SetStaticField(typeof(AssetProvider), "s_instance", provider);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _spawned.Clear();

            InputLock.Unlock();
            SaveSystem.SlotRootOverrideForTests = null;
            InvokeReset(typeof(SaveSystem));
            InvokeReset(typeof(Chapter1Director));
            typeof(DialogueUI).GetMethod("ResetReadyFlag", StaticAll)?.Invoke(null, null);
            InputLock.Unlock();

            SetStaticField(typeof(AssetProvider), "s_instance", _savedAssetProvider);
            if (_savedSaveInstance != null)
                typeof(SaveSystem).GetProperty("Instance", StaticAll)
                    .GetSetMethod(true).Invoke(null, new object[] { _savedSaveInstance });
            typeof(DialogueUI).GetProperty("IsReady", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { _savedUiReady });

            if (_openedByTest && _scene.IsValid())
                EditorSceneManager.CloseScene(_scene, true);

            try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }
            catch { /* 临时目录清理失败不影响用例结果 */ }
        }

        // ---------- 夹具 ----------

        private GameObject Spawn(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        private DialogueRunner NewRunner(DialogueGraph graph = null)
        {
            var runner = Spawn("RunnerProbe").AddComponent<DialogueRunner>();
            if (graph != null) SetField(runner, "graph", graph);
            return runner;
        }

        private static void InvokeReset(Type type)
        {
            type.GetMethod("ResetStatics", StaticAll)?.Invoke(null, null);
        }

        private static object GetStaticField(Type type, string name) =>
            type.GetField(name, StaticAll)?.GetValue(null);

        private static void SetStaticField(Type type, string name, object value) =>
            type.GetField(name, StaticAll)?.SetValue(null, value);

        private static object GetField(object target, string name) =>
            target.GetType().GetField(name, InstanceAll)?.GetValue(target);

        private static void SetField(object target, string name, object value)
        {
            var field = FindField(target.GetType(), name);
            Assert.IsNotNull(field, "测试夹具：找不到字段 " + name);
            field.SetValue(target, value);
        }

        private static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                var f = type.GetField(name, InstanceAll);
                if (f != null) return f;
                type = type.BaseType;
            }
            return null;
        }

        private static void ResetCurrent(SaveSystem save)
        {
            typeof(SaveSystem).GetProperty("Current", InstanceAll)
                .GetSetMethod(true).Invoke(save, new object[] { new SaveData() });
        }

        private static void SetUiReady(bool ready)
        {
            typeof(DialogueUI).GetProperty("IsReady", StaticAll)
                .GetSetMethod(true).Invoke(null, new object[] { ready });
        }

        private static DialogueGraph LoadGraph(string assetName) =>
            Resources.Load<DialogueGraph>("Dialogue/" + assetName);

        private T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private Scene OpenFormalScene()
        {
            _scene = SceneManager.GetSceneByPath(ScenePath);
            if (!_scene.IsValid() || !_scene.isLoaded)
            {
                _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                _openedByTest = true;
            }
            return _scene;
        }

        // ---------- 静态资产/GUID 验证（不宣称运行时已验证） ----------

        [Test]
        public void SceneWiring_LayerSandboxPointsToFormalCh1Graphs()
        {
            var scene = OpenFormalScene();

            var runner = FindInScene<DialogueRunner>(scene);
            var npc = FindInScene<NpcInteractable>(scene);
            var director = FindInScene<Chapter1Director>(scene);
            Assert.IsNotNull(runner, "LayerSandbox 应挂载 DialogueRunner");
            Assert.IsNotNull(npc, "LayerSandbox 应有 NPC_小满交互体");
            Assert.IsNotNull(director, "LayerSandbox 应挂载 Chapter1Director");

            var runnerSo = new SerializedObject(runner);
            Assert.AreEqual(S1Address, runnerSo.FindProperty("graphAddress").stringValue);
            var graph = runnerSo.FindProperty("graph").objectReferenceValue as DialogueGraph;
            Assert.IsNotNull(graph, "Runner 应直接持有正式 s1 图作为兜底");
            Assert.AreEqual(S1Address, graph.GetAddress());
            string s1Path = GraphDir + "/DialogueGraph_ch1_s1_shop_night.asset";
            Assert.AreEqual(s1Path, AssetDatabase.GetAssetPath(graph));
            Assert.AreEqual("4309b5f4aea4f9f44aa83c5936479ddb",
                AssetDatabase.AssetPathToGUID(s1Path));

            var npcSo = new SerializedObject(npc);
            Assert.AreEqual(S1Address, npcSo.FindProperty("graphAddress").stringValue,
                "NPC_小满必须请求正式 s1 图");
            Assert.AreEqual(S1Entry, npcSo.FindProperty("startNodeId").stringValue);

            var directorSo = new SerializedObject(director);
            Assert.AreEqual("ch1", directorSo.FindProperty("sequenceAddress").stringValue);
            var sequence = directorSo.FindProperty("sequence").objectReferenceValue as ChapterSequenceConfig;
            Assert.IsNotNull(sequence, "Director 应持有 ch1 流程配置兜底引用");
            Assert.AreEqual("4bb1b69dba940c6418ee89425a87de56",
                AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sequence)));

            // 历史巨图只服务于 Sandbox / DialogueTest，不得成为 LayerSandbox 的入口图。
            Assert.AreNotEqual("game/dialogue/ch1_intro", runnerSo.FindProperty("graphAddress").stringValue);
            Assert.AreNotEqual("12739a37b5cd7da4ca3d8f8b39461b3f",
                AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(graph)));
        }

        [Test]
        public void FormalGraphs_AllNodeAndChoiceLinksResolveToRealGraphs()
        {
            var byAddress = new Dictionary<string, DialogueGraph>(StringComparer.Ordinal);
            foreach (var g in Resources.LoadAll<DialogueGraph>(""))
            {
                string address = g != null ? g.GetAddress() : null;
                if (!string.IsNullOrWhiteSpace(address) && !byAddress.ContainsKey(address))
                    byAddress[address] = g;
            }

            foreach (string assetName in FormalGraphAssets)
            {
                var graph = LoadGraph(assetName);
                Assert.IsNotNull(graph, "正式图应可从 Resources 加载：" + assetName);
                Assert.IsNotNull(graph.GetNode(graph.GetDefaultStartNodeId()),
                    graph.name + " 的默认入口节点应存在");

                foreach (var node in graph.nodes)
                {
                    Assert.IsNotNull(node, graph.name + " 不应有 null 节点");
                    if (!string.IsNullOrWhiteSpace(node.nextNodeId))
                        Assert.IsNotNull(graph.GetNode(node.nextNodeId),
                            graph.name + "/" + node.nodeId + " 的 nextNodeId 断链");

                    CheckJump(graph, node.jumpToGraphAddress, node.jumpToNodeId, byAddress);

                    if (node.choices == null) continue;
                    foreach (var choice in node.choices)
                    {
                        Assert.IsNotNull(choice, graph.name + "/" + node.nodeId + " 不应有 null 选项");
                        if (!string.IsNullOrWhiteSpace(choice.nextNodeId))
                            Assert.IsNotNull(graph.GetNode(choice.nextNodeId),
                                graph.name + "/" + node.nodeId + " 的选项 nextNodeId 断链");
                        CheckJump(graph, choice.jumpToGraphAddress, choice.jumpToNodeId, byAddress);
                    }
                }
            }
        }

        private static void CheckJump(DialogueGraph from, string address, string nodeId,
            Dictionary<string, DialogueGraph> byAddress)
        {
            if (string.IsNullOrWhiteSpace(address)) return;
            Assert.IsTrue(byAddress.ContainsKey(address),
                from.name + " 的跨图跳转地址无法解析：" + address);
            if (string.IsNullOrWhiteSpace(nodeId)) return;
            Assert.IsNotNull(byAddress[address].GetNode(nodeId),
                from.name + " 的跨图跳转目标节点不存在：" + address + "/" + nodeId);
        }

        [Test]
        public void Director_MainlineWhitelist_AcceptsFormalGraphs_RejectsBranchAndTest()
        {
            var set = GetStaticField(typeof(Chapter1Director), "s_mainlineGraphAddresses")
                as HashSet<string>;
            Assert.IsNotNull(set);

            foreach (string address in FormalAddresses)
                Assert.IsTrue(set.Contains(address), "正式主线图必须进入 Director 白名单：" + address);

            Assert.IsFalse(set.Contains("game/dialogue/ch1_branch"), "支线图不得推进章节");
            Assert.IsFalse(set.Contains("game/dialogue/ch2_test"), "测试图不得推进章节");

            var sequence = Resources.Load<ChapterSequenceConfig>("Chapter/ch1");
            Assert.IsNotNull(sequence);
            foreach (var step in sequence.steps)
            {
                var onEnter = step != null ? step.onEnter : null;
                if (onEnter == null || !onEnter.startDialogue) continue;
                Assert.IsTrue(set.Contains(onEnter.dialogueGraphAddress),
                    "startDialogue 步声明的图必须在白名单：" + onEnter.dialogueGraphAddress);
            }
        }

        [Test]
        public void FormalNpcBinding_InitialHeartsMatchCsv()
        {
            var scene = OpenFormalScene();
            var binding = FindInScene<NpcDialogueBinding>(scene);
            Assert.IsNotNull(binding);

            var records = binding.GetRecords();
            Assert.AreEqual(5, records.Length);
            string[] lines = File.ReadAllLines("Assets/_Project/Data/CSV/npc.csv");
            string[] headers = CsvImporter.SplitCsvLine(lines[0]).ToArray();

            for (int i = 0; i < 5; i++)
            {
                var cells = CsvImporter.SplitCsvLine(lines[i + 1]);
                string expected = CsvImporter.ParseInitialHearts(headers, cells);
                Assert.AreEqual(expected, string.Join(",", records[i].ParseHearts().Select(x => x.ToString())),
                    records[i].id + " 的 SO 初始五维应与正式 CSV 一致");
            }
        }

        [Test]
        public void EndingGraph_TerminalJumpResolvesToExpectedCrossChapterGraph()
        {
            var ending = LoadGraph("DialogueGraph_ch1_ending");
            Assert.IsNotNull(ending);
            var terminal = ending.GetNode("ch1_to_ch2");
            Assert.IsNotNull(terminal, "ending 图的终点节点应存在");
            Assert.AreEqual("game/dialogue/ch2_test", terminal.jumpToGraphAddress);

            var runner = NewRunner();
            var target = runner.ResolveGraph(terminal.jumpToGraphAddress);
            Assert.IsNotNull(target, "终点跨图地址应能由生产寻址器解析（测试图为既定设计）");
        }

        // ---------- 实际调用运行时代码（EditMode 可安全执行的部分） ----------

        [Test]
        public void ResolveGraph_ProductionAddressing_LoadsFormalGraphs()
        {
            var runner = NewRunner();

            var s1 = runner.ResolveGraph(S1Address);
            Assert.IsNotNull(s1, "生产寻址器应解析正式 s1 图");
            Assert.AreEqual(S1Address, s1.GetAddress());
            Assert.AreEqual(LoadGraph("DialogueGraph_ch1_s1_shop_night"), s1);

            var ending = runner.ResolveGraph("game/dialogue/ch1_ending");
            Assert.IsNotNull(ending);
            var giant = runner.ResolveGraph("game/dialogue/ch1_intro");
            Assert.IsNotNull(giant, "历史巨图仍可解析，但不是 LayerSandbox 入口");
            Assert.AreNotSame(s1, giant);
        }

        [Test]
        public void NpcInteractable_OnInteract_StartsFormalGraphAtS1Entry()
        {
            SetUiReady(true);
            var runner = NewRunner();
            var npc = Spawn("NPC_小满_probe").AddComponent<NpcInteractable>();
            SetField(npc, "runner", runner);
            SetField(npc, "graphAddress", S1Address);
            SetField(npc, "startNodeId", S1Entry);
            SetField(npc, "autoFindRunner", false);

            DialogueNode observed = null;
            runner.OnNodeChanged += node => observed = node;

            // 真实调用交互入口，不进 Play Mode、不触发按键。
            npc.GetType().GetMethod("OnInteract", InstanceAll).Invoke(npc, null);

            Assert.IsNotNull(runner.CurrentGraph, "交互应切到正式图");
            Assert.AreEqual(S1Address, runner.CurrentGraph.GetAddress());
            Assert.IsNotNull(runner.CurrentNode);
            Assert.AreEqual(S1Entry, runner.CurrentNode.nodeId);
            Assert.IsNotNull(observed);
            Assert.AreEqual(S1Entry, observed.nodeId);
            Assert.IsTrue(InputLock.IsLocked, "起播后 Dialogue 输入锁应生效");

            runner.GoTo("__tg_dev06_missing_node__");
            Assert.IsNull(runner.CurrentNode, "无效节点应安全结束对话");
            Assert.IsFalse(InputLock.IsLocked, "结束后输入锁必须归还");
        }

        [Test]
        public void Choose_OnFormalChoice_WritesHeartDiaryAndSave()
        {
            var save = SaveSystem.Instance;
            var runner = NewRunner(LoadGraph("DialogueGraph_ch1_s1_shop_night"));
            runner.StartDialogue("s1_04");
            Assert.AreEqual("s1_04", runner.CurrentNode.nodeId);
            Assert.AreEqual(3, runner.CurrentNode.choices.Count);

            // s1_04 的第 2 个选项：knowledge +1，进入 s1_05b。
            runner.Choose(1);

            Assert.IsNotNull(runner.CurrentNode);
            Assert.AreEqual("s1_05b", runner.CurrentNode.nodeId);
            Assert.AreEqual(1, save.Current.knowledge, "选项奖励必须写进权威存档数据");
            Assert.IsTrue(save.Current.diary.Any(d => d.text.Contains("承认睡不着")),
                "选项 diaryNote 应写入正式存档字段");

            Assert.IsTrue(save.Save(0), "隔离根下应可正常存档");
            var peek = save.Peek(0);
            Assert.IsNotNull(peek);
            Assert.AreEqual(1, peek.knowledge);
            Assert.AreEqual(SaveData.CURRENT_SCHEMA_VERSION, peek.schemaVersion);
        }

        [Test]
        public void Choose_ConditionGate_AllowsOnlySatisfiedBranch()
        {
            var graph = ScriptableObject.CreateInstance<DialogueGraph>();
            graph.graphAddress = "game/dialogue/tg_dev06_probe";
            graph.nodes = new List<DialogueNode>
            {
                new DialogueNode
                {
                    nodeId = "n0",
                    choices = new List<DialogueChoice>
                    {
                        new DialogueChoice { condition = "knowledge:ge:5", nextNodeId = "n_pass" },
                        new DialogueChoice { nextNodeId = "n_fail" },
                    },
                },
                new DialogueNode { nodeId = "n_pass", nextNodeId = "" },
                new DialogueNode { nodeId = "n_fail", nextNodeId = "" },
            };

            var runner = NewRunner(graph);
            runner.StartDialogue("n0");

            SaveSystem.Instance.Current.knowledge = 4;
            runner.Choose(0);
            Assert.AreEqual("n0", runner.CurrentNode.nodeId, "条件不满足时不得选中分支");

            SaveSystem.Instance.Current.knowledge = 5;
            runner.Choose(0);
            Assert.AreEqual("n_pass", runner.CurrentNode.nodeId, "条件满足时应进入正确分支");

            runner.Choose(-1);
            runner.Choose(99);
            Assert.AreEqual("n_pass", runner.CurrentNode.nodeId, "越界选项不得改变当前节点");
        }

        [Test]
        public void InvalidNode_EndsDialogueWithoutWritingSaveOrDiary()
        {
            var save = SaveSystem.Instance;
            var runner = NewRunner(LoadGraph("DialogueGraph_ch1_s1_shop_night"));
            runner.StartDialogue(S1Entry);
            int diaryBefore = save.Current.diary.Count;

            runner.GoTo("__tg_dev06_invalid_node__");

            Assert.IsNull(runner.CurrentNode);
            Assert.AreEqual(diaryBefore, save.Current.diary.Count, "无效节点不得写入日记");
            Assert.IsFalse(save.HasSave(0), "异常输入不得触发未授权存档写入");
            Assert.IsFalse(InputLock.IsLocked);
        }

        [Test]
        public void ChapterFlow_FormalChainEndsAtFinale_AndClearedSaveUsesAutoSlot()
        {
            var sequence = Resources.Load<ChapterSequenceConfig>("Chapter/ch1");
            Assert.IsNotNull(sequence);
            Assert.AreEqual("surface_chat", sequence.FirstStep.stepId);

            foreach (var step in sequence.steps)
            {
                if (!string.IsNullOrWhiteSpace(step.nextStepId))
                    Assert.IsNotNull(sequence.FindStep(step.nextStepId),
                        "章节步骤断链：" + step.stepId + " → " + step.nextStepId);
            }

            var ending = sequence.FindStep("ending");
            Assert.AreEqual("game/dialogue/ch1_ending", ending.onEnter.dialogueGraphAddress);
            Assert.AreEqual("f01", ending.onEnter.dialogueNodeId);

            var finale = sequence.FindStep("finale");
            Assert.IsTrue(string.IsNullOrEmpty(finale.nextStepId), "finale 必须是终止步骤");
            Assert.IsTrue(finale.onEnter.autoSave);
            Assert.IsTrue(finale.onEnter.showEndScreen);

            var director = Spawn("DirectorProbe").AddComponent<Chapter1Director>();
            SetField(director, "_sequence", sequence);
            director.GetType().GetMethod("MarkChapterCleared", InstanceAll).Invoke(director, null);

            var save = SaveSystem.Instance;
            Assert.IsTrue(save.HasSave(save.AutoSlotIndex), "通关应写入自动槽");
            Assert.AreEqual("ch1", save.Peek(save.AutoSlotIndex).chapterId);
        }
    }
}
