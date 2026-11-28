using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MRS.Data;
using MRS.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-WB-NPC-04：NPC CSV → ScriptableObject 的 AssetDatabase 端到端隔离验证（EditMode）。
    ///
    /// 与 NpcCsvImportEditModeTests 的分工：前者只验纯函数，这里调用真实的
    /// CsvImporter.ImportNpc(csvPath, assetDir) 重载，走同一个 ImportGeneric/AssetDatabase
    /// 写入链路；CSV 用真实 npc.csv，输出目录为一次性临时目录，绝不触碰正式 Data/SO。
    ///
    /// 每个用例在 SetUp 创建唯一 Run_ 目录，TearDown 只删除本用例自己创建的资产与目录；
    /// 不按通配符清理，防止误删既有资源。临时目录名带随机后缀，创建后不可能被既有资产引用。
    /// </summary>
    [TestFixture]
    public class NpcAssetImportEndToEndEditModeTests
    {
        private const string RealCsvAssetPath = "Assets/_Project/Data/CSV/npc.csv";
        private const string FormalOutDir = "Assets/_Project/Data/SO";
        private const string TempRoot = "Assets/_Project/Tests/Temp/TG-WB-NPC-04";

        private string _outDir;
        private bool _createdTempRoot;
        private bool _createdTestsTemp;
        private readonly List<string> _createdAssets = new List<string>();

        private sealed class ExpectedNpc
        {
            public string Id;
            public string DisplayName;
            public int Age;
            public string HomeArea;
            public string SurfaceDream;
            public string TrueDream;
            public string Regret;
            public string Secret;
            public string KnotId;
            public string Hearts;
            public string PortraitId;
        }

        // 权威值直接取自当前 npc.csv 的 5 行；CSV 变化导致这里失败是预期的。
        private static readonly ExpectedNpc[] Expected =
        {
            new ExpectedNpc
            {
                Id = "npc_xiaoman", DisplayName = "小满", Age = 11, HomeArea = "oldstreet",
                SurfaceDream = "让\"小猪\"住进自己钉的小屋", TrueDream = "想让妈妈回来住一次",
                Regret = "妈妈生病后，她没敢问\"你什么时候回来\"",
                Secret = "储蓄罐里的钱不是零花钱，是她攒的\"妈妈回来的次数\"",
                KnotId = "knot_obsession", Hearts = "5,5,10,10,20", PortraitId = "xiaoman"
            },
            new ExpectedNpc
            {
                Id = "npc_liuyi", DisplayName = "刘姨", Age = 52, HomeArea = "oldstreet",
                SurfaceDream = "想安静地生活", TrueDream = "想被年轻时的自己认回来",
                Regret = "年轻时离开了青禾镇再没回来",
                Secret = "她一直在存钱买一张回程车票但总差一点",
                KnotId = "knot_regret", Hearts = "10,40,20,30,5", PortraitId = "liuyi"
            },
            new ExpectedNpc
            {
                Id = "npc_laoyi", DisplayName = "老周", Age = 68, HomeArea = "oldstreet",
                SurfaceDream = "想修好一台旧收音机", TrueDream = "想再听一次妻子的声音",
                Regret = "妻子走了三年了",
                Secret = "收音机里藏着他录给妻子的最后一段话他从没敢听完",
                KnotId = "knot_obsession", Hearts = "20,30,40,20,5", PortraitId = "laoyi"
            },
            new ExpectedNpc
            {
                Id = "npc_xiaomu", DisplayName = "小穆", Age = 15, HomeArea = "school",
                SurfaceDream = "想成为 esports 选手", TrueDream = "想被同学认可",
                Regret = "总在被人比较里长大",
                Secret = "他偷偷录下过自己被人嘲笑的那段话留着提醒自己别变",
                KnotId = "knot_jealousy", Hearts = "30,10,15,10,15", PortraitId = "xiaomu"
            },
            new ExpectedNpc
            {
                Id = "npc_chenjiayi", DisplayName = "陈阿姨", Age = 45, HomeArea = "market",
                SurfaceDream = "想让生意好起来", TrueDream = "想有个女儿",
                Regret = "年轻时独自带大两个孩子",
                Secret = "她抽屉里收着女儿小时候的画一直没舍得扔",
                KnotId = "knot_regret", Hearts = "10,50,15,35,10", PortraitId = "chenjiayi"
            }
        };

        [SetUp]
        public void SetUp()
        {
            // 记录父目录是否本用例创建，TearDown 只在“自己建的且仍为空”时回收。
            _createdTestsTemp = !AssetDatabase.IsValidFolder("Assets/_Project/Tests/Temp");
            _createdTempRoot = !AssetDatabase.IsValidFolder(TempRoot);
            EnsureFolder(TempRoot);
            _outDir = TempRoot + "/Run_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            EnsureFolder(_outDir);
            _createdAssets.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            // 只删本用例登记过的精确路径；不递归清理 TempRoot，不碰未知文件。
            foreach (var path in _createdAssets.OrderByDescending(p => p.Length))
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                    AssetDatabase.DeleteAsset(path);
            }
            if (AssetDatabase.IsValidFolder(_outDir))
                AssetDatabase.DeleteAsset(_outDir);

            const string testsTemp = "Assets/_Project/Tests/Temp";
            if (_createdTempRoot && AssetDatabase.IsValidFolder(TempRoot) &&
                AssetDatabase.FindAssets("", new[] { TempRoot }).Length == 0)
                AssetDatabase.DeleteAsset(TempRoot);
            if (_createdTestsTemp && AssetDatabase.IsValidFolder(testsTemp) &&
                AssetDatabase.FindAssets("", new[] { testsTemp }).Length == 0)
                AssetDatabase.DeleteAsset(testsTemp);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            _createdAssets.Clear();
        }

        // ===== 1. 真实 npc.csv：数量、字段、GUID、正式目录不受影响 =====
        [Test]
        public void ImportNpc_RealCsv_GeneratesAllAssetsWithVerifiedFieldsAndGuids()
        {
            int formalBefore = CountFormalNpcAssets();
            foreach (var e in Expected)
            {
                string path = AssetPathFor(e.Id);
                _createdAssets.Add(path);
                Assert.IsNull(AssetDatabase.LoadAssetAtPath<NpcRecord>(path),
                    $"隔离目录不得预置资产：{path}");
            }

            string csvPath = ToFileSystemPath(RealCsvAssetPath);
            Assert.IsTrue(File.Exists(csvPath), "真实 npc.csv 必须存在");

            CsvImporter.ImportNpc(csvPath, _outDir);

            var generated = FindGeneratedNpcPaths();
            Assert.AreEqual(Expected.Length, generated.Count,
                "生成资产数量必须与 npc.csv 有效行数一致");
            CollectionAssert.AreEquivalent(
                Expected.Select(e => AssetPathFor(e.Id)).ToList(), generated,
                "生成文件名必须由权威 NPC ID 一一确定");

            var allGuids = Expected
                .Select(e => VerifyAsset(e, AssetPathFor(e.Id)))
                .ToList();
            Assert.AreEqual(allGuids.Count, allGuids.Distinct().Count(),
                "各 NPC 资产 GUID 必须互异");

            Assert.AreEqual(formalBefore, CountFormalNpcAssets(),
                "隔离导入不得写入正式 NPC 资产目录");
        }

        // ===== 2. 非法行：跳过该行，不留部分资产，也不污染已生成的合法资产 =====
        [Test]
        public void ImportNpc_InvalidRow_SkipsItWithoutPartialAsset()
        {
            int formalBefore = CountFormalNpcAssets();
            foreach (var e in Expected)
                _createdAssets.Add(AssetPathFor(e.Id));
            string invalidPath = AssetPathFor("npc_invalid");
            _createdAssets.Add(invalidPath);

            string fixtureAssetPath = _outDir + "/npc_invalid_fixture.csv";
            _createdAssets.Add(fixtureAssetPath);
            var lines = File.ReadAllLines(ToFileSystemPath(RealCsvAssetPath)).ToList();
            // 与真实 npc.csv 完全相同的 15 列结构，仅第 3 个五维值越界。
            lines.Add("npc_invalid,坏数据,10,oldstreet,表层,真实,遗憾,秘密,knot_obsession,5,6,101,8,9,bad_portrait");
            string fixturePath = ToFileSystemPath(fixtureAssetPath);
            File.WriteAllLines(fixturePath, lines, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(fixtureAssetPath, ImportAssetOptions.ForceUpdate);

            CsvImporter.ImportNpc(fixturePath, _outDir);

            Assert.IsNull(AssetDatabase.LoadAssetAtPath<NpcRecord>(invalidPath),
                "非法行不得留下任何资产（含部分写入）");
            var generated = FindGeneratedNpcPaths();
            Assert.AreEqual(Expected.Length, generated.Count,
                "非法行只应被跳过，合法行仍须全部生成");
            CollectionAssert.AreEquivalent(
                Expected.Select(e => AssetPathFor(e.Id)).ToList(), generated,
                "非法行不得改变合法行的文件名集合");

            foreach (var e in Expected)
            {
                var record = AssetDatabase.LoadAssetAtPath<NpcRecord>(AssetPathFor(e.Id));
                Assert.IsNotNull(record, $"合法资产缺失：{e.Id}");
                Assert.AreEqual(e.Hearts, record.initialHearts, $"{e.Id} 五维不得被非法行污染");
                Assert.AreEqual(e.PortraitId, record.portraitId, $"{e.Id} 头像不得被非法行污染");
                var issue = record.Validate();
                Assert.IsNull(issue, $"{e.Id} Validate 未通过：{issue}");
            }

            Assert.AreEqual(formalBefore, CountFormalNpcAssets(),
                "非法行验证同样不得写入正式 NPC 资产目录");
        }

        private string AssetPathFor(string id) => $"{_outDir}/NpcRecord_{id}.asset";

        private List<string> FindGeneratedNpcPaths()
            => AssetDatabase.FindAssets("t:NpcRecord", new[] { _outDir })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.StartsWith(_outDir + "/", StringComparison.Ordinal))
                .Distinct()
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

        private static int CountFormalNpcAssets()
            => AssetDatabase.FindAssets("t:NpcRecord", new[] { FormalOutDir }).Length;

        private static string VerifyAsset(ExpectedNpc e, string path)
        {
            // 强制重新导入后再 Load，确认 Unity 能正常反序列化，而非只拿到内存中的临时对象。
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var record = AssetDatabase.LoadAssetAtPath<NpcRecord>(path);
            Assert.IsNotNull(record, $"Unity 无法加载资产：{path}");
            Assert.AreEqual(typeof(NpcRecord), record.GetType(), $"资产类型错误：{path}");

            Assert.AreEqual(e.Id, record.id, $"{path} id");
            Assert.AreEqual(e.DisplayName, record.displayName, $"{path} displayName");
            Assert.AreEqual(e.Age, record.age, $"{path} age");
            Assert.AreEqual(e.HomeArea, record.homeArea, $"{path} homeArea");
            Assert.AreEqual(e.SurfaceDream, record.surfaceDream, $"{path} surfaceDream");
            Assert.AreEqual(e.TrueDream, record.trueDream, $"{path} trueDream");
            Assert.AreEqual(e.Regret, record.regret, $"{path} regret");
            Assert.AreEqual(e.Secret, record.secret, $"{path} secret");
            Assert.AreEqual(e.KnotId, record.knotId, $"{path} knotId");
            Assert.AreEqual(e.Hearts, record.initialHearts, $"{path} initialHearts");
            Assert.AreEqual(e.PortraitId, record.portraitId, $"{path} portraitId");
            Assert.AreEqual("", record.authorNote, $"{path} authorNote");

            var expectedHearts = e.Hearts.Split(',').Select(int.Parse).ToArray();
            CollectionAssert.AreEqual(expectedHearts, record.ParseHearts(), $"{path} ParseHearts");
            var issue = record.Validate();
            Assert.IsNull(issue, $"{path} Validate 未通过：{issue}");

            string guid = AssetDatabase.AssetPathToGUID(path);
            Assert.IsNotEmpty(guid, $"{path} 缺少 GUID");
            Debug.Log($"[TG-WB-NPC-04] {path} guid={guid} id={record.id} " +
                      $"hearts={record.initialHearts} portrait={record.portraitId}");
            return guid;
        }

        private static string ToFileSystemPath(string assetPath)
            => Path.Combine(Application.dataPath,
                assetPath.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar));

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            int slash = assetPath.LastIndexOf('/');
            Assert.That(slash, Is.GreaterThan(0), $"非法 Unity 目录路径：{assetPath}");
            string parent = assetPath.Substring(0, slash);
            string leaf = assetPath.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
