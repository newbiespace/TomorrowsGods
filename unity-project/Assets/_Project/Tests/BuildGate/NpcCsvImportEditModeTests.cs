using System;
using System.Collections.Generic;
using System.IO;
using MRS.EditorTools;
using NUnit.Framework;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// NPC CSV 初始五维导入的隔离单元测试（EditMode）。
    ///
    /// 直接调用 <see cref="CsvImporter.ParseInitialHearts"/> 纯函数：headers/cells 全在内存构造，
    /// 不读取 npc.csv、不访问 Unity 资产数据库、不生成或覆盖任何 NPC 资产。
    ///
    /// 覆盖 TG-WB-NPC-01 要求：五维正常值逐字段、全 0/全 100、五维各异防列错位、
    /// 空值/缺列/非法数字/越界按既有政策抛异常（上层跳过该行、不留部分写入）。
    /// 覆盖 TG-WB-NPC-02 要求：头像按五维起点顺延定位、与五维同时映射、头像不串入五维、
    /// 表头前置字段变化按名定位、空头像/缺头像列处理、有效引号 CSV 行、其他字段不错位。
    /// 注意：这些均为纯函数级验证，不等同于 ImportNpc() 资产导入链路的端到端验证。
    /// </summary>
    [TestFixture]
    public class NpcCsvImportEditModeTests
    {
        // 与 npc.csv 完全一致的真实表头（11 列），「初始五维」在第 9 位（index 9）。
        private static readonly string[] Headers =
        {
            "id", "姓名", "年龄", "居住区域", "梦想表层", "梦想真实", "遗憾", "秘密", "心结", "初始五维", "头像"
        };

        /// <summary>按真实 npc.csv 行布局构造 cells：9 个前置列 + 5 个五维 + 头像。</summary>
        private static List<string> Row(params string[] hearts)
        {
            var cells = new List<string>
            {
                "npc_test", "测试NPC", "10", "oldstreet",
                "表层", "真实", "遗憾", "秘密", "knot_obsession"
            };
            cells.AddRange(hearts);
            cells.Add("portrait_x"); // 头像列：不得被五维解析吞入
            return cells;
        }

        // ===== 1. 五维正常值逐字段正确映射 =====
        [Test]
        public void ParseInitialHearts_NormalValues_MappedInDimensionOrder()
        {
            var result = CsvImporter.ParseInitialHearts(Headers, Row("5", "10", "20", "30", "40"));
            Assert.AreEqual("5,10,20,30,40", result,
                "顺序必须是 勇气,温柔,知识,守护,童心，逐字段一一对应");
        }

        // ===== 2. 全 0 =====
        [Test]
        public void ParseInitialHearts_AllZero_Mapped()
        {
            Assert.AreEqual("0,0,0,0,0", CsvImporter.ParseInitialHearts(Headers, Row("0", "0", "0", "0", "0")));
        }

        // ===== 3. 全 100（值域上界）=====
        [Test]
        public void ParseInitialHearts_AllHundred_Mapped()
        {
            Assert.AreEqual("100,100,100,100,100",
                CsvImporter.ParseInitialHearts(Headers, Row("100", "100", "100", "100", "100")));
        }

        // ===== 4. 五个维度使用不同数值，防止列错位 =====
        [Test]
        public void ParseInitialHearts_DistinctValues_NoColumnShift()
        {
            // 五维各不同，且头像是明显不同的值；若实现按表头单列取值或吞入头像，必然断言失败。
            var result = CsvImporter.ParseInitialHearts(Headers, Row("1", "2", "3", "4", "5"));
            Assert.AreEqual("1,2,3,4,5", result, "五格必须全部来自五维列，不得串列或吞入头像");
        }

        // ===== 5. 真实 npc.csv 首行五维值（小满 5,5,10,10,20）=====
        [Test]
        public void ParseInitialHearts_RealNpcRow_Mapped()
        {
            var result = CsvImporter.ParseInitialHearts(Headers, Row("5", "5", "10", "10", "20"));
            Assert.AreEqual("5,5,10,10,20", result);
        }

        // ===== 6. 前导/尾随空白被裁剪 =====
        [Test]
        public void ParseInitialHearts_WhitespaceTrimmed()
        {
            var result = CsvImporter.ParseInitialHearts(Headers, Row(" 5 ", " 6", "7 ", " 8 ", "9"));
            Assert.AreEqual("5,6,7,8,9", result);
        }

        // ===== 7. 空值 → 抛异常（不留部分写入）=====
        [Test]
        public void ParseInitialHearts_EmptyValue_Throws()
        {
            Assert.Throws<FormatException>(() =>
                CsvImporter.ParseInitialHearts(Headers, Row("5", "", "7", "8", "9")),
                "空值必须抛异常，由 ImportGeneric 跳过该行，不得静默归零");
        }

        // ===== 8. 非法数字 → 抛异常 =====
        [Test]
        public void ParseInitialHearts_NonNumeric_Throws()
        {
            Assert.Throws<FormatException>(() =>
                CsvImporter.ParseInitialHearts(Headers, Row("5", "abc", "7", "8", "9")));
        }

        // ===== 9. 越界：>100 → 抛异常（不静默 clamp）=====
        [Test]
        public void ParseInitialHearts_AboveMax_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CsvImporter.ParseInitialHearts(Headers, Row("5", "6", "101", "8", "9")));
        }

        // ===== 10. 越界：<0 → 抛异常 =====
        [Test]
        public void ParseInitialHearts_Negative_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CsvImporter.ParseInitialHearts(Headers, Row("5", "6", "-1", "8", "9")));
        }

        // ===== 11. 缺列：五维只给 4 格 → 抛异常 =====
        [Test]
        public void ParseInitialHearts_TooFewCells_Throws()
        {
            // 前置 9 列 + 仅 4 个五维值（无头像），从 index 9 起不足 5 格
            var cells = new List<string>
            {
                "npc_test", "测试NPC", "10", "oldstreet", "表层", "真实", "遗憾", "秘密", "knot_obsession",
                "1", "2", "3", "4"
            };
            Assert.Throws<InvalidDataException>(() => CsvImporter.ParseInitialHearts(Headers, cells));
        }

        // ===== 12. 缺失「初始五维」列 → 抛异常 =====
        [Test]
        public void ParseInitialHearts_MissingColumn_Throws()
        {
            var noHeartsHeader = new[]
            {
                "id", "姓名", "年龄", "居住区域", "梦想表层", "梦想真实", "遗憾", "秘密", "心结", "头像"
            };
            var cells = Row("1", "2", "3", "4", "5");
            Assert.Throws<InvalidDataException>(() =>
                CsvImporter.ParseInitialHearts(noHeartsHeader, cells),
                "缺列必须抛异常，不得猜测默认 0 值");
        }

        // ===== 13. 表头顺序变化仍能按列名定位（防列错位）=====
        [Test]
        public void ParseInitialHearts_ReorderedHeaders_LocatesByColumnName()
        {
            // 把「初始五维」移到最前，其余列顺序打乱；只要按列名定位即可正确解析。
            var reordered = new[] { "初始五维", "id", "姓名", "头像" };
            var cells = new List<string> { "7", "8", "9", "10", "11", "npc_test", "测试NPC", "portrait_x" };
            Assert.AreEqual("7,8,9,10,11", CsvImporter.ParseInitialHearts(reordered, cells));
        }

        // ===== 14. null 参数 → 抛异常 =====
        [Test]
        public void ParseInitialHearts_NullArgs_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                CsvImporter.ParseInitialHearts(null, Row("1", "2", "3", "4", "5")));
            Assert.Throws<ArgumentNullException>(() =>
                CsvImporter.ParseInitialHearts(Headers, null));
        }

        // ========== TG-WB-NPC-02：头像字段映射（与五维共用定位基准）==========

        // ===== 15. 正常五维 + 头像同时正确映射 =====
        [Test]
        public void ParsePortraitId_NormalValue_MappedTogetherWithHearts()
        {
            var cells = Row("5", "10", "20", "30", "40");
            Assert.AreEqual("5,10,20,30,40", CsvImporter.ParseInitialHearts(Headers, cells));
            Assert.AreEqual("portrait_x", CsvImporter.ParsePortraitId(Headers, cells),
                "头像须为五维之后第 6 格（列 14），不得按表头列号误取 cells[10]（五维第 2 项）");
        }

        // ===== 16. 五维数值全部不同，防串列 =====
        [Test]
        public void ParsePortraitId_DistinctHearts_NoColumnShift()
        {
            var cells = Row("11", "22", "33", "44", "55");
            Assert.AreEqual("11,22,33,44,55", CsvImporter.ParseInitialHearts(Headers, cells));
            Assert.AreEqual("portrait_x", CsvImporter.ParsePortraitId(Headers, cells),
                "头像不得串入五维，五维数值也不得串入头像");
        }

        // ===== 17. 头像值不会落入 initialHearts（即使头像看起来像数字）=====
        [Test]
        public void ParsePortraitId_NumericLookingValue_NotInHearts()
        {
            var cells = Row("1", "2", "3", "4", "5");
            cells[14] = "999"; // 头像换成纯数字样字符串
            Assert.AreEqual("1,2,3,4,5", CsvImporter.ParseInitialHearts(Headers, cells),
                "头像即便为数字样式也不得被吞入 initialHearts（当成第六维）");
            Assert.AreEqual("999", CsvImporter.ParsePortraitId(Headers, cells));
        }

        // ===== 18. 表头前置字段变化时仍能按列名定位五维与头像 =====
        [Test]
        public void ParsePortraitId_ChangedPrefixHeaders_LocatesByName()
        {
            var headers = new[] { "姓名", "年龄", "初始五维", "头像" };
            var cells = new List<string> { "测试NPC", "10", "7", "8", "9", "10", "11", "portrait_y" };
            Assert.AreEqual("7,8,9,10,11", CsvImporter.ParseInitialHearts(headers, cells));
            Assert.AreEqual("portrait_y", CsvImporter.ParsePortraitId(headers, cells),
                "五维起点随表头变化，头像须按同一基准顺延，不得依赖固定列号");
        }

        // ===== 19. 空头像：合法，返回空串（不发明默认头像 id）=====
        [Test]
        public void ParsePortraitId_EmptyValue_ReturnsEmpty()
        {
            var cells = Row("1", "2", "3", "4", "5");
            cells[14] = "";
            Assert.AreEqual("", CsvImporter.ParsePortraitId(Headers, cells),
                "portraitId 默认 \"\"、Validate 不校验；空头像原样返回，不猜测默认 id");
        }

        // ===== 20. 缺失「头像」表头 → 抛异常 =====
        [Test]
        public void ParsePortraitId_MissingPortraitColumn_Throws()
        {
            var noPortraitHeader = new[]
            {
                "id", "姓名", "年龄", "居住区域", "梦想表层", "梦想真实", "遗憾", "秘密", "心结", "初始五维"
            };
            Assert.Throws<InvalidDataException>(() =>
                CsvImporter.ParsePortraitId(noPortraitHeader, Row("1", "2", "3", "4", "5")));
        }

        // ===== 21. 五维之后缺头像数据格 → 抛异常 =====
        [Test]
        public void ParsePortraitId_MissingPortraitCell_Throws()
        {
            var cells = new List<string>
            {
                "npc_test", "测试NPC", "10", "oldstreet", "表层", "真实", "遗憾", "秘密", "knot_obsession",
                "1", "2", "3", "4", "5" // 仅 14 格：五维齐全但无头像格
            };
            Assert.Throws<InvalidDataException>(() => CsvImporter.ParsePortraitId(Headers, cells));
        }

        // ===== 22. 有效引号 CSV 行：真实 npc.csv 首行拆分后五维与头像正确 =====
        [Test]
        public void ParsePortraitId_QuotedCsvLine_MappedCorrectly()
        {
            var cells = CsvImporter.SplitCsvLine(RealXiaomanLine);
            Assert.AreEqual(15, cells.Count, "引号内逗号不得被拆成多列");
            Assert.AreEqual("5,5,10,10,20", CsvImporter.ParseInitialHearts(Headers, cells));
            Assert.AreEqual("xiaoman", CsvImporter.ParsePortraitId(Headers, cells));
        }

        // ===== 23. 引号拆分后 NPC 其他字段不错位 =====
        [Test]
        public void ParsePortraitId_QuotedLine_OtherFieldsNotShifted()
        {
            var cells = CsvImporter.SplitCsvLine(RealXiaomanLine);
            Assert.AreEqual("npc_xiaoman", cells[0], "id 不错位");
            Assert.AreEqual("小满", cells[1], "姓名不错位");
            Assert.AreEqual("11", cells[2], "年龄不错位");
            Assert.AreEqual("oldstreet", cells[3], "居住区域不错位");
            Assert.AreEqual("让\"小猪\"住进自己钉的小屋", cells[4], "带引号与逗号的梦想表层完整保留");
            Assert.AreEqual("knot_obsession", cells[8], "心结不错位");
        }

        // ===== 24. null 参数 → 抛异常 =====
        [Test]
        public void ParsePortraitId_NullArgs_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                CsvImporter.ParsePortraitId(null, Row("1", "2", "3", "4", "5")));
            Assert.Throws<ArgumentNullException>(() =>
                CsvImporter.ParsePortraitId(Headers, null));
        }

        // ========== TG-WB-DEV-03：头像列位置契约（表头与真实读取位置必须一致）==========

        // ===== 25. 当前合法 npc.csv 布局满足契约 =====
        [Test]
        public void ParsePortraitId_RealCsvLayout_ContractSatisfied()
        {
            var cells = Row("5", "10", "20", "30", "40");
            Assert.AreEqual(9, Array.IndexOf(Headers, "初始五维"));
            Assert.AreEqual(10, Array.IndexOf(Headers, "头像"), "表头「头像」必须紧随「初始五维」");
            Assert.AreEqual(Headers.Length + 4, cells.Count, "五维 1 列展开为 5 格，数据应比表头多 4 格");
            Assert.AreEqual("portrait_x", CsvImporter.ParsePortraitId(Headers, cells));
        }

        // ===== 26. 头像表头被移动（五维与头像之间新增表头列）→ 抛异常 =====
        [Test]
        public void ParsePortraitId_PortraitHeaderMoved_Throws()
        {
            var headers = new[] { "id", "姓名", "初始五维", "备注", "头像" };
            var cells = new List<string>
            {
                "npc_test", "测试NPC", "1", "2", "3", "4", "5", "额外值", "portrait_y"
            };
            Assert.Throws<InvalidDataException>(() =>
                CsvImporter.ParsePortraitId(headers, cells),
                "五维与头像之间插入表头列时，固定偏移会误读「额外值」，必须显式报错");
        }

        // ===== 27. 仅在数据行五维与头像之间插入额外格 → 抛异常 =====
        [Test]
        public void ParsePortraitId_ExtraDataCellBetweenHeartsAndPortrait_Throws()
        {
            var cells = Row("1", "2", "3", "4", "5");
            cells.Insert(14, "意外列"); // 表头不变，只在数据里多一格
            Assert.Throws<InvalidDataException>(() =>
                CsvImporter.ParsePortraitId(Headers, cells),
                "数据格数与表头展开规则不一致时不得静默读取错误头像");
        }

        // ===== 28. 头像之后追加新列（表头与数据同步）→ 合法，仍按五维顺延取值 =====
        [Test]
        public void ParsePortraitId_TrailingColumnAfterPortrait_StillParses()
        {
            var headers = new List<string>(Headers) { "备注" };
            var cells = Row("1", "2", "3", "4", "5");
            cells.Add("新列值");
            Assert.AreEqual("portrait_x", CsvImporter.ParsePortraitId(headers.ToArray(), cells),
                "新增列在头像之后不改变头像位置，不应被误判为非法结构");
        }

        // ===== 29. 既有五名 NPC 的初始五维与头像不回归 =====
        [TestCase("npc_xiaoman", "5,5,10,10,20", "xiaoman")]
        [TestCase("npc_liuyi", "10,40,20,30,5", "liuyi")]
        [TestCase("npc_laoyi", "20,30,40,20,5", "laoyi")]
        [TestCase("npc_xiaomu", "30,10,15,10,15", "xiaomu")]
        [TestCase("npc_chenjiayi", "10,50,15,35,10", "chenjiayi")]
        public void ParsePortraitId_KnownFiveNpcs_NoRegression(string id, string hearts, string portrait)
        {
            var cells = Row(hearts.Split(','));
            cells[0] = id;
            cells[14] = portrait;
            Assert.AreEqual(hearts, CsvImporter.ParseInitialHearts(Headers, cells));
            Assert.AreEqual(portrait, CsvImporter.ParsePortraitId(Headers, cells));
        }

        /// <summary>npc.csv 小满行原文，含被双引号包裹且带转义引号/逗号的台词字段。</summary>
        private const string RealXiaomanLine =
            "npc_xiaoman,小满,11,oldstreet,\"让\"\"小猪\"\"住进自己钉的小屋\",想让妈妈回来住一次," +
            "\"妈妈生病后，她没敢问\"\"你什么时候回来\"\"\"," +
            "\"储蓄罐里的钱不是零花钱，是她攒的\"\"妈妈回来的次数\"\"\"," +
            "knot_obsession,5,5,10,10,20,xiaoman";
    }
}
