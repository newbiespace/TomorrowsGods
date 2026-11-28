// 别名优先于普通 using（C# 要求）：本文件位于 MRS.EditorTools 命名空间，
// 其下存在子命名空间 MRS.EditorTools.DialogueGraph（DialogueGraphViewModel 等所在），
// 会与资产类 MRS.Core.Dialogue.DialogueGraph 同名撞车，导致 CS0118。
// 故用别名消歧 —— 与 DialogueGraphViewModel.cs 的既有约定保持一致。
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;
using System;
using System.Collections.Generic;
using System.IO;
using MRS.Core.Dialogue;
using MRS.Data;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// CSV → ScriptableObject 一键导入。
    ///
    /// 【这条链路的价值】
    /// 「改内容不必改代码」不是口号，是具体省下的时间：
    /// 改一个 NPC 设定，从「打开 Unity 改 Inspector 序列化字段」
    /// 变成「改 Excel 保存」。个人开发一天下来能省下可观时间。
    ///
    /// 【为什么这个工具值得交给智能体写】
    /// 规则明确、可测试、出错范围小。典型的 AI 协作高收益场景。
    ///
    /// CSV 格式（第一行为表头）：
    ///   id,姓名,年龄,梦想表层,梦想真实,遗憾,秘密
    ///   npc_xiaoman,小满,11,想养兔子,想被妈妈陪着,妈妈走了,她不知道妈妈为什么走
    /// </summary>
    public static class CsvImporter
    {
        [MenuItem("MRS/工具/从 CSV 导入 NPC 数据 %#I")]
        public static void ImportNpc()
        {
            ImportNpc(
                Path.Combine(Application.dataPath, "_Project/Data/CSV/npc.csv"),
                "Assets/_Project/Data/SO/Npc/");
        }

        /// <summary>
        /// 可测试入口：把 CSV 源路径与资产输出目录显式化，供隔离端到端验证调用。
        /// 菜单入口仍走默认正式参数；本重载与菜单入口共用同一个 ImportGeneric/AssetDatabase
        /// 写入链路，不为测试复制一份逻辑。assetDir 必须是 Assets/ 下的 Unity 工程相对路径。
        /// </summary>
        public static void ImportNpc(string csvPath, string assetDir)
        {
            ImportGeneric<NpcRecord>(
                csvPath,
                "NpcRecord",
                (id, fields, headers, cells) =>
                {
                    // 先解析再创建：非法行在 CreateInstance 之前抛出，连临时对象都不留；
                    // ScriptableObject 必须用 CreateInstance，new 会触发 Unity 警告且对象不完整。
                    string hearts = ParseInitialHearts(headers, cells);
                    string portrait = ParsePortraitId(headers, cells);
                    var record = ScriptableObject.CreateInstance<NpcRecord>();
                    record.id = id;
                    record.displayName = Get(fields, "姓名");
                    record.age = GetInt(fields, "年龄");
                    record.surfaceDream = Get(fields, "梦想表层");
                    record.trueDream = Get(fields, "梦想真实");
                    record.regret = Get(fields, "遗憾");
                    record.secret = Get(fields, "秘密");
                    record.knotId = Get(fields, "心结");
                    record.homeArea = Get(fields, "居住区域");
                    record.initialHearts = hearts;
                    record.portraitId = portrait;
                    return record;
                },
                assetDir);
        }

        /// <summary>
        /// 按表头名定位列 index；不存在返回 -1。
        /// 供 NPC 五维与头像解析共用同一套定位基准，避免两套互相冲突的列偏移逻辑。
        /// </summary>
        private static int FindHeaderIndex(string[] headers, string column)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                if (string.Equals((headers[i] ?? "").Trim(), column, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// 从 npc.csv 的一行完整单元格解析 NPC 初始五维，返回 NpcRecord.initialHearts 的字符串格式。
        ///
        /// 【为什么必须单独解析】表头「初始五维」只占 1 列，但数据实际是连续 5 个整数
        /// （勇气,温柔,知识,守护,童心），其后才是「头像」。通用 ParseLine 按表头一一对应取单列，
        /// 只会读到第一个维度、其余串列丢失。故按表头名定位起始列，连续取 5 格，恰好不吞头像。
        ///
        /// 【错误处理】遵循 ImportGeneric 既有政策：非法/缺列/越界一律抛异常，
        /// 由上层捕获并跳过该行（不写资产、不留部分写入）；不做静默归零或 clamp，
        /// 因为那会改变数据含义。有效值域 [0,100] 与 SaveData.AddHeartDimension 一致。
        /// 本函数为纯函数，不访问 Unity 资产数据库，可直接单元测试。
        /// </summary>
        public static string ParseInitialHearts(string[] headers, List<string> cells)
        {
            const string column = "初始五维";
            const int count = 5;
            const int max = 100;

            if (headers == null) throw new ArgumentNullException(nameof(headers));
            if (cells == null) throw new ArgumentNullException(nameof(cells));

            int start = FindHeaderIndex(headers, column);
            if (start < 0)
                throw new InvalidDataException($"NPC CSV 缺少「{column}」列，无法解析初始五维");

            if (start + count > cells.Count)
                throw new InvalidDataException(
                    $"NPC 初始五维缺列：从列 {start} 起需 {count} 个值，实际只有 {cells.Count} 列");

            var values = new int[count];
            for (int k = 0; k < count; k++)
            {
                string raw = (cells[start + k] ?? "").Trim();
                if (raw.Length == 0 || !int.TryParse(raw, out values[k]))
                    throw new FormatException(
                        $"NPC 初始五维第 {k + 1} 项非法：'{(raw.Length == 0 ? "<空>" : raw)}'");
                if (values[k] < 0 || values[k] > max)
                    throw new ArgumentOutOfRangeException(nameof(cells), values[k],
                        $"NPC 初始五维第 {k + 1} 项越界 [0,{max}]：{values[k]}");
            }
            return string.Join(",", values);
        }

        /// <summary>
        /// 从 npc.csv 的一行完整单元格解析 NPC 头像 id，写入 NpcRecord.portraitId。
        ///
        /// 【为什么必须按五维起点推算，而不是按「头像」表头列号直取】
        /// 表头「初始五维」只占 1 列（index 9），「头像」表头紧随其后（index 10）；
        /// 但数据行里「初始五维」实际占连续 5 格（index 9~13），头像值落在第 6 格（index 14）。
        /// 若按表头列号取 cells[10]，会误读到五维第 2 项；正确位置是「初始五维」起点 + 5。
        /// 本函数与 <see cref="ParseInitialHearts"/> 共用 <see cref="FindHeaderIndex"/> 定位基准，
        /// 不引入第二套列偏移逻辑；表头前置字段变化时仍能按列名定位。
        /// 但「头像」表头必须紧随「初始五维」表头，且数据格数须等于表头数 +4（五维 1 列展开为 5 格），
        /// 否则按偏移读取会静默串列，属于非法 CSV 结构。
        ///
        /// 【错误处理】遵循 ImportGeneric 既有政策：缺「初始五维」/「头像」表头、列结构不符、
        /// 数据格数不足或多余一律抛异常，由上层捕获并跳过该行（不写资产、不留部分写入）；
        /// 不静默填默认头像 id。
        /// 空头像是合法值（NpcRecord.portraitId 默认 ""、Validate 不校验），原样返回空串。
        /// 本函数为纯函数，不访问 Unity 资产数据库，可直接单元测试。
        /// </summary>
        public static string ParsePortraitId(string[] headers, List<string> cells)
        {
            const string heartsColumn = "初始五维";
            const string portraitColumn = "头像";
            const int heartsCount = 5;

            if (headers == null) throw new ArgumentNullException(nameof(headers));
            if (cells == null) throw new ArgumentNullException(nameof(cells));

            int heartsStart = FindHeaderIndex(headers, heartsColumn);
            if (heartsStart < 0)
                throw new InvalidDataException($"NPC CSV 缺少「{heartsColumn}」列，无法定位头像位置");

            int portraitHeader = FindHeaderIndex(headers, portraitColumn);
            if (portraitHeader < 0)
                throw new InvalidDataException($"NPC CSV 缺少「{portraitColumn}」列，无法解析头像");

            // 列位置契约：「头像」表头必须紧随「初始五维」表头。
            // 数据行里「初始五维」由 1 个表头格展开为 5 个数值格，因此「头像」表头
            // 的下一列正好对应五维之后的第 6 格。若两者之间插入额外列，按固定偏移
            // 读取会静默取到错误字段，必须显式报错并让上层跳过该行。
            if (portraitHeader != heartsStart + 1)
                throw new InvalidDataException(
                    $"NPC CSV 列结构不符：「{portraitColumn}」表头应在「{heartsColumn}」之后一列（列 {heartsStart + 1}），" +
                    $"实际在列 {portraitHeader}；不得在五维与头像之间插入额外列");

            // 数据格数必须与表头一一对应，唯一例外是「初始五维」1 列展开为 5 格（+4）。
            // 该约束同时挡住「只在数据行插入额外列」与「缺列」两类静默串列。
            int expectedCells = headers.Length + heartsCount - 1;
            if (cells.Count != expectedCells)
                throw new InvalidDataException(
                    $"NPC CSV 列数与表头不一致：表头 {headers.Length} 列，「{heartsColumn}」展开 {heartsCount} 格后" +
                    $"应为 {expectedCells} 格数据，实际 {cells.Count} 格");

            // 头像值位于五维 5 格之后；表头关系已校验，这里只做防御性越界检查。
            int portraitCell = heartsStart + heartsCount;
            if (portraitCell >= cells.Count)
                throw new InvalidDataException(
                    $"NPC 头像缺列：五维之后应有头像值（列 {portraitCell}），实际只有 {cells.Count} 列");

            return (cells[portraitCell] ?? "").Trim();
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章）。
        ///
        /// 读取 <c>Assets/_Project/Data/CSV/dialogue_ch1.csv</c>（主图，必存在），
        /// 并可选合并 <c>dialogue_ch1_branch.csv</c>（支线）与 <c>dialogue_ch1_jump.csv</c>（跳转节点）。
        /// 三者合并进同一个 DialogueGraph 资产 —— 支线 / 跳转节点与主图共享同一节点命名空间，
        /// 因此「主图 ↔ 支线 ↔ 跳转」的跨文件跳转也必须各自解析成功，否则一并算断链。
        ///
        /// CSV 为「长格式」：每个节点至少一行（气泡）；有选项的节点再追加选项行。
        /// 列：beat,nodeId,speaker,text,portraitId,nextNodeId,
        ///     choiceIndex,choiceText,choiceNext,condition,reward,diaryNote,
        ///     jumpToAddress,jumpToNodeId,nodeKind
        ///
        /// - 节点级 <c>nextNodeId</c>：无选项节点的线性续接（长段旁白/记忆回放靠它流动）。
        /// - <c>condition</c>：选项的可见门槛，格式 维度:符号:值（如 childlike:ge:2）。
        /// - <c>reward</c>：选项奖励，格式 维度:+值 / 维度:-值（如 childlike:+2），由 DialogueRunner 写入存档。
        /// - <c>jumpToAddress</c>：跨文件跳转的目标图 address（例：game/dialogue/ch2_test）。
        ///   非空即把该节点标记为跳转节点（nodeKind 强制 Jump），推进到它时切到另一张对话图。
        /// - <c>jumpToNodeId</c>：目标图内的入口节点 id，留空用目标图默认入口。
        /// - <c>nodeKind</c>：talk / jump / collect。跳过了 jumpToAddress 时以 nodeKind 为准；
        ///   填了 jumpToAddress 则强制 Jump（二者不一致以地址为准，保证运行期语义正确）。
        ///
        /// 导入完成后会显式校验文件间链接完整性（见 <see cref="ReportCrossFileLinks"/>），
        /// 并调用 <see cref="DialogueGraph.Validate"/> 兜底。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1） %#D")]
        public static void ImportDialogueCh1()
        {
            const string mainFileName = "dialogue_ch1";
            const string assetName = "DialogueGraph_ch1";
            const string authorNote =
                "第1章《小猪的新房》对话图 · 由 dialogue_ch1.csv (+ dialogue_ch1_branch.csv + dialogue_ch1_jump.csv) 生成";
            // graphAddress 留空：不覆盖 ch1 资产既有地址（与现有运行期解析保持一致）。
            // 支线仍照旧合并进来：2026-11-07 裁决「巨图长期保留作历史稿与测试夹具，不退役」，
            // 所以这里的 extra 实参**故意不摘** —— 摘了就意味着下次点本菜单会静默删掉巨图里
            // 27 个 br_* 节点，制造「生成器与资产不一致」。运行期真源已迁到下面那张支线图。
            ImportDialogue(mainFileName, assetName, authorNote, "",
                "dialogue_ch1_branch", "dialogue_ch1_jump");
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 2 章 · 压力测试用）。
        ///
        /// 读取 <c>Assets/_Project/Data/CSV/dialogue_ch2_test.csv</c>，生成
        /// <c>DialogueGraph_ch2_test.asset</c>，并显式写入 address=<c>game/dialogue/ch2_test</c>。
        /// 这样控制台的 <c>jump game/dialogue/ch2_test</c>（或简写 <c>jump ch2_test</c>）即可跨章命中。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch2 测试）")]
        public static void ImportDialogueCh2Test()
        {
            const string mainFileName = "dialogue_ch2_test";
            const string assetName = "DialogueGraph_ch2_test";
            const string graphAddress = "game/dialogue/ch2_test";
            const string authorNote =
                "第2章《想飞的狐狸》A段日常 · 压力测试 · 由 dialogue_ch2_test.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 §2.2 猪圈黄昏 · 场景级铺图第二张）。
        ///
        /// 【定位】前身是 A1 样例图（粒度/文风校准用），2026-11-06 裁决将其定为全章
        /// 「按场景一张图」组织模板，故本图即 §2.2 的场景级正式图；文件名与入口不再带 sample，
        /// 图地址 game/dialogue/ch1_s2_pigsty_dusk 与入口 s2_01 一字未改（寻址靠 graphAddress 字段，与文件名无关）。
        /// 与整章单巨图 <see cref="ImportDialogueCh1"/> 并存，运行期仍走巨图。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 s2 猪圈黄昏）")]
        public static void ImportDialogueCh1S2()
        {
            const string mainFileName = "dialogue_ch1_s2";
            const string assetName = "DialogueGraph_ch1_s2";
            const string graphAddress = "game/dialogue/ch1_s2_pigsty_dusk";
            const string authorNote =
                "第1章§2.2《小猪的新房》猪圈黄昏 · 场景级铺图（A1 样例转正，粒度/文风模板）· 由 dialogue_ch1_s2.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 §3 B 段·异常 现实→夜晚→映界 · 场景级铺图第三张）。
        ///
        /// 【并存期定位】与前两张场景图同法：运行期入口仍走巨图 game/dialogue/ch1_intro，
        /// 本图是内容组织产物，暂不被任何场景/序列接线引用，切换日再统一布线。
        /// 覆盖巨图 b01–b17（共 17 节点，实测无 b18–b22）；台词照巨图现文抄录，
        /// 与剧本 v0.1 的六处分歧（D1–D6）逐条登记不擅自统一。
        /// b17 为终端节点：巨图原文接 c01（C 段不在本图命名空间，照抄即断链），切换日改 jumpToAddress。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 b 映界夜）")]
        public static void ImportDialogueCh1BMirrorNight()
        {
            const string mainFileName = "dialogue_ch1_b_mirror_night";
            const string assetName = "DialogueGraph_ch1_b_mirror_night";
            const string graphAddress = "game/dialogue/ch1_b_mirror_night";
            const string authorNote =
                "第1章§3《小猪的新房》B段·异常（现实→夜晚→映界）· 场景级图（内容组织产物，运行期暂不接线）· 由 dialogue_ch1_b_mirror_night.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 §2.1 便利店·傍晚 · 场景级铺图第一张）。
        ///
        /// 【并存期定位】运行期入口仍走巨图 game/dialogue/ch1_intro（裁决选项 1），
        /// 本图是内容组织产物：暂不被任何场景/序列接线引用，切换日再统一改接线。
        /// 老周支线（s1_31–s1_36）按裁决 ① 照搬进图内，回汇 s1_08，零跨图依赖；
        /// s1_08 为终端节点（巨图原文接 a08，§2.2 内容已在 s2 样例图中，切换日改 jumpToAddress）。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 s1 便利店夜班）")]
        public static void ImportDialogueCh1S1ShopNight()
        {
            const string mainFileName = "dialogue_ch1_s1_shop_night";
            const string assetName = "DialogueGraph_ch1_s1_shop_night";
            const string graphAddress = "game/dialogue/ch1_s1_shop_night";
            const string authorNote =
                "第1章§2.1《便利店·傍晚》店铺夜班 · 场景级图（内容组织产物，运行期暂不接线）· 由 dialogue_ch1_s1_shop_night.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 · 便利店/木工/油漆三条支线 · 切换日 3b-2-lite 独立成图）。
        ///
        /// 【为什么现在单独成图】支线节点 br_* 原先只存在于「支线 CSV 合并进巨图」的那个命名空间里，
        /// 于是 LayerSandbox 切到 s1 场景图后，窗台仍得显式指回巨图才能播 br_shelf_01。
        /// 2026-11-07 裁决：支线自包含成图（地址 game/dialogue/ch1_branch，入口 br_shelf_01），
        /// 窗台改指本图；三条链各自的 *_08 是终端，**不加 jump 回汇** —— 回主线由玩家再次交互触发。
        ///
        /// 【与巨图并存，不是迁移】巨图长期保留作历史稿与输入层测试夹具：依赖开场白门槛的 PlayMode
        /// 10 例 / 3 文件（DialogueInput 8 + Npc 1 + Prop 1）绑巨图 a*/f* 命名空间，故 ImportDialogueCh1 的 extra 实参不摘，巨图里的 br_* 副本原样留着。
        /// 同一批节点因此存在于两张图：地址不同、节点 id 按图隔离，运行期各走各的，互不寻址。
        /// **本图是支线的运行期真源**，改支线内容改这份 CSV 后重跑本菜单；巨图那份是历史稿。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 支线）")]
        public static void ImportDialogueCh1Branch()
        {
            const string mainFileName = "dialogue_ch1_branch";
            const string assetName = "DialogueGraph_ch1_branch";
            const string graphAddress = "game/dialogue/ch1_branch";
            const string authorNote =
                "第1章《小猪的新房》三条支线（货架/木工/油漆）· 独立场景级图（自包含，*_08 终端不回汇）· 由 dialogue_ch1_branch.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 · ending 收尾链 · 方案甲新建场景图）。
        ///
        /// 【定位】把巨图里 f01→f29→ch1_to_ch2 的 31 逻辑节点连同跨章 Jump 节点
        /// 迁到独立场景图 <c>game/dialogue/ch1_ending</c>，入口 f01。ending 步改指本图后，
        /// 巨图里的 f01 / f29 / ch1_to_ch2 旧节点**保留作对照**（不删），等巨图退役批一并处理。
        /// 自证来源闭包仍走「声明图 ch1_ending / 结束图 ch2_test」第三支 Warning + Advance(0)，
        /// 与迁移前完全一致，属预期误报（见 12 号文档 §6）。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 ending 收尾链）")]
        public static void ImportDialogueCh1Ending()
        {
            const string mainFileName = "dialogue_ch1_ending";
            const string assetName = "DialogueGraph_ch1_ending";
            const string graphAddress = "game/dialogue/ch1_ending";
            const string authorNote =
                "第1章《小猪的新房》ending 收尾链（f01→f29→ch1_to_ch2）· 独立场景级图 · 由 dialogue_ch1_ending.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);

            // 默认入口显式钉死为 f01：通用导入只在字段为空时取 nodes[0]，而 nodes 由
            // Dictionary 迭代生成，顺序不构成契约。ending 步的 dialogueNodeId 写死 "f01"，
            // 两边必须一字不差，不能依赖容器顺序（生成器是这里的真源）。
            string assetPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_ending.asset";
            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(assetPath);
            if (graph != null && !string.Equals(graph.defaultStartNodeId, "f01", StringComparison.Ordinal))
            {
                graph.defaultStartNodeId = "f01";
                EditorUtility.SetDirty(graph);
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（序章 · 回来的人）。
        ///
        /// 【定位】序章独立 ch0 的数据层：三幕 69 节点，三段各自以 End 收束，
        /// 由 ch0 的三步分别起播（p01 / p30 / p60，见 SetupChapterSequence.FillChapter0）。
        /// 图地址 game/dialogue/prologue；序章无 condition / reward / diaryNote
        /// （引子，不写日记、不给五维获得），立绘走 speaker 中文名解析。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（序章）")]
        public static void ImportDialoguePrologue()
        {
            const string mainFileName = "dialogue_prologue";
            const string assetName = "DialogueGraph_prologue";
            const string graphAddress = "game/dialogue/prologue";
            const string authorNote =
                "序章《回来的人》三幕对话图（p01→p79）· 独立图 · 由 dialogue_prologue.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);

            // 默认入口显式钉死为 p01：通用导入只在字段为空时取 nodes[0]，而 nodes 由
            // Dictionary 迭代生成，顺序不构成契约。prologue_arrive 步的 dialogueNodeId
            // 写死 "p01"，两边必须一字不差（同 ending / c_fragment 步的处理）。
            string assetPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_prologue.asset";
            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(assetPath);
            if (graph != null && !string.Equals(graph.defaultStartNodeId, "p01", StringComparison.Ordinal))
            {
                graph.defaultStartNodeId = "p01";
                EditorUtility.SetDirty(graph);
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章 · C/D/E 段 碎片世界 · e2′ 章节步配套场景图）。
        ///
        /// 【定位】把巨图里 c01→…→e17 的 38 逻辑节点（C 9 + D 12 + E 17，4 选项节点 / 6 选项行 /
        /// 0 condition）迁到独立场景图 <c>game/dialogue/ch1_c_fragment</c>，入口 c01。
        /// 共鸣胜利后由章节步 fragment_c_dialogue 起播（e2′，见 SetupChapterSequence）；
        /// b 图 b17 保持终端不桥接（2026-11-09 裁决 e2′ + a1 + b3，b 图零改动）。
        /// 【e17 终端化】巨图里 e17.nextNodeId=f01，但 f01 已在 ch1_ending 图命名空间，
        /// 照搬即断链；本图内 e17 为终端节点（全段 0 跨图引用，Validate 必过）。
        /// 巨图里的 C/D/E 段旧节点保留作对照（不删），等巨图退役批一并处理。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1 C 段 碎片世界）")]
        public static void ImportDialogueCh1CFragment()
        {
            const string mainFileName = "dialogue_ch1_c_fragment";
            const string assetName = "DialogueGraph_ch1_c_fragment";
            const string graphAddress = "game/dialogue/ch1_c_fragment";
            const string authorNote =
                "第1章《小猪的新房》C/D/E 段（碎片世界·执念藤）· 独立场景级图（e2′ 章节步配套）· 由 dialogue_ch1_c_fragment.csv 生成";
            ImportDialogue(mainFileName, assetName, authorNote, graphAddress);

            // 默认入口显式钉死为 c01：通用导入只在字段为空时取 nodes[0]，而 nodes 由
            // Dictionary 迭代生成，顺序不构成契约。fragment_c_dialogue 步的 dialogueNodeId
            // 写死 "c01"，两边必须一字不差，不能依赖容器顺序（生成器是这里的真源）。
            string assetPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1_c_fragment.asset";
            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(assetPath);
            if (graph != null && !string.Equals(graph.defaultStartNodeId, "c01", StringComparison.Ordinal))
            {
                graph.defaultStartNodeId = "c01";
                EditorUtility.SetDirty(graph);
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// 通用对话图导入：主文件 + 任意数量的额外文件（支线 / 跳转节点等），
        /// 全部合并进同一张图资产（覆盖式刷新，保留 guid）。列格式同 <see cref="ImportDialogueCh1"/> 注释。
        ///
        /// 【为什么支线/跳转单独成文件、却进同一张图】
        /// 用户要求支线 CSV 不并入主 CSV（内容独立、便于审阅与迭代），
        /// 但运行期需要主图与支线/跳转共享一个节点命名空间 —— 跨文件跳转才能互相寻址。
        /// 故导入期合并，而非运行期各自加载。
        /// </summary>
        private static void ImportDialogue(string mainFileName, string assetName,
            string authorNote, string graphAddress, params string[] extraFileNames)
        {
            string mainCsv = Path.Combine(Application.dataPath, "_Project/Data/CSV", mainFileName + ".csv");
            if (!File.Exists(mainCsv))
            {
                Debug.LogError($"[CSV] 找不到主文件：{mainCsv}");
                return;
            }

            // 节点分组（按 nodeId），并记录每个 nodeId 来自哪个文件，供跨文件校验使用。
            var nodeGroups = new Dictionary<string, DialogueNodeBuilder>();
            var nodeSource = new Dictionary<string, string>();
            var collisions = new List<string>();

            int mainSkipped = ReadNodes(mainCsv, nodeGroups, nodeSource, mainFileName, collisions);

            // 额外文件（支线 / 跳转节点）：不存在则跳过（保证"只改主图"也能跑）。
            int extraSkipped = 0;
            foreach (var extra in extraFileNames)
            {
                string p = Path.Combine(Application.dataPath, "_Project/Data/CSV", extra + ".csv");
                if (File.Exists(p)) extraSkipped += ReadNodes(p, nodeGroups, nodeSource, extra, collisions);
            }

            string assetDir = Path.Combine(Application.dataPath, "_Project/Data/Resources/Dialogue");
            Directory.CreateDirectory(assetDir);
            string assetPath = $"Assets/_Project/Data/Resources/Dialogue/{assetName}.asset";

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(assetPath);
            if (graph == null)
            {
                graph = ScriptableObject.CreateInstance<DialogueGraphAsset>();
                AssetDatabase.CreateAsset(graph, assetPath);
            }

            // 【L10N 试点】CSV 不含 locKey 列，但资产上已批准的 Key（如 a19 的
            // DLG_CH1_XIAOMAN_008）必须在后续正常重导入时保留，不能依赖一次性脚本或临时映射。
            // 按 nodeId 从当前资产读取旧值，只回填同名节点的 locKey；不新增 Key、不改 CSV 结构。
            var preservedLocKeys = new Dictionary<string, string>();
            if (graph.nodes != null)
            {
                foreach (var old in graph.nodes)
                {
                    if (old == null || string.IsNullOrWhiteSpace(old.nodeId) ||
                        string.IsNullOrWhiteSpace(old.locKey)) continue;
                    preservedLocKeys[old.nodeId] = old.locKey;
                }
            }

            graph.nodes = new List<DialogueNode>();
            foreach (var kv in nodeGroups)
            {
                var b = kv.Value;
                graph.nodes.Add(new DialogueNode
                {
                    nodeId = b.nodeId,
                    speaker = b.speaker,
                    text = b.text,
                    portraitId = b.portraitId,
                    locKey = preservedLocKeys.TryGetValue(b.nodeId, out var locKey) ? locKey : "",
                    nextNodeId = b.nextNodeId,
                    jumpToGraphAddress = string.IsNullOrWhiteSpace(b.jumpToAddress)
                        ? "" : b.jumpToAddress.Trim(),
                    jumpToNodeId = string.IsNullOrWhiteSpace(b.jumpToNodeId)
                        ? "" : b.jumpToNodeId.Trim(),
                    nodeKind = ParseNodeKind(b.nodeKind, b.jumpToAddress),
                    diaryNote = b.diaryNote,
                    choices = b.choices,
                });
            }
            graph.authorNote = authorNote;

            // 显式写入 address：让跨文件跳转 / 控制台 jump 能按规范地址命中本图。
            if (!string.IsNullOrWhiteSpace(graphAddress))
                graph.graphAddress = graphAddress.Trim();
            // 默认入口：没配就取第一个节点（ch2 测试图的 a01 即首个，符合预期）。
            if (graph.nodes.Count > 0 && string.IsNullOrWhiteSpace(graph.defaultStartNodeId))
                graph.defaultStartNodeId = graph.nodes[0].nodeId;

            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // —— 文件间链接校验（用户明确要求）——
            ReportCrossFileLinks(nodeGroups, nodeSource, collisions);

            // —— 既有兜底校验（节点 id 重复 / 任意断链 / 跨文件跳转地址规范）——
            var errs = graph.Validate();

            int skipped = mainSkipped + extraSkipped;
            Debug.Log($"[CSV] 对话图导入完成：{graph.nodes.Count} 个节点" +
                      (skipped > 0 ? $"，跳过 {skipped} 行（缺 id）" : "") +
                      (errs.Count > 0 ? $"，存在 {errs.Count} 处断链/异常请检查" : "，无断链"));
        }

        /// <summary>解析节点身份：填了跨图地址强制 Jump；否则按 nodeKind 字符串解析，未知/空→Talk。</summary>
        private static NodeKind ParseNodeKind(string kind, string jumpAddress)
        {
            if (!string.IsNullOrWhiteSpace(jumpAddress)) return NodeKind.Jump;
            if (string.IsNullOrWhiteSpace(kind)) return NodeKind.Talk;
            return System.Enum.TryParse<NodeKind>(kind.Trim(), true, out var k) ? k : NodeKind.Talk;
        }

        /// <summary>
        /// 从单个 CSV 文件把节点读入 <paramref name="groups"/>（按 nodeId 分组），
        /// 并把每个 nodeId 来源写入 <paramref name="source"/>。
        /// 同一 nodeId 同时出现于两个文件记为「文件碰撞」，写入 <paramref name="collisions"/>。
        /// 返回跳过的行数（缺 nodeId 的行）。
        /// </summary>
        private static int ReadNodes(string csvPath, Dictionary<string, DialogueNodeBuilder> groups,
            Dictionary<string, string> source, string fileTag, List<string> collisions)
        {
            string[] lines = File.ReadAllLines(csvPath);
            if (lines.Length > 0) lines[0] = lines[0].TrimStart('\uFEFF'); // 去 UTF-8 BOM，保表头干净
            if (lines.Length < 2)
            {
                Debug.LogWarning($"[CSV] 文件行数不足（仅表头或无数据）：{csvPath}");
                return 0;
            }

            string[] headers = lines[0].Split(',');
            int skipped = 0;
            var columnErrors = new List<string>();
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                // —— 列数断言：少/多一个逗号会让数据串列并被静默吞（s1_08、s2_15 实测踩过）——
                // 引号感知拆分后列数必须与表头一致；不一致宁可中止导入，也不写回字段错位的资产。
                var cells = SplitCsvLine(lines[i]);
                if (cells.Count != headers.Length)
                {
                    columnErrors.Add($"{Path.GetFileName(csvPath)} 第 {i + 1} 行：" +
                                     $"期望 {headers.Length} 列，实际 {cells.Count} 列");
                    continue;
                }
                var f = ParseLine(lines[i], headers);
                string nodeId = Get(f, "nodeId");
                if (string.IsNullOrWhiteSpace(nodeId)) { skipped++; continue; }

                if (groups.TryGetValue(nodeId, out var b))
                {
                    // 已有同 id 的节点：可能是同文件的多行（选项行），也可能是跨文件碰撞。
                    if (source.TryGetValue(nodeId, out var prevTag) && prevTag != fileTag)
                    {
                        if (!collisions.Contains(nodeId))
                            collisions.Add($"{nodeId}（同时定义于「{prevTag}」与「{fileTag}」）");
                    }
                }
                else
                {
                    b = new DialogueNodeBuilder
                    {
                        nodeId = nodeId,
                        speaker = Get(f, "speaker"),
                        text = Get(f, "text"),
                        portraitId = Get(f, "portraitId"),
                        nextNodeId = Get(f, "nextNodeId"),
                        jumpToAddress = Get(f, "jumpToAddress"),
                        jumpToNodeId = Get(f, "jumpToNodeId"),
                        nodeKind = Get(f, "nodeKind"),
                        // 节点级日记：仅「非选项行」（即本节点的首行/叙事行）才写入节点，
                        // 避免与选项行的 diaryNote（属于 DialogueChoice）冲突导致重复写入。
                        diaryNote = Get(f, "diaryNote"),
                    };
                    groups[nodeId] = b;
                    source[nodeId] = fileTag;
                }

                string choiceIndex = Get(f, "choiceIndex");
                if (!string.IsNullOrWhiteSpace(choiceIndex))
                {
                    var ch = new DialogueChoice
                    {
                        text = Get(f, "choiceText"),
                        nextNodeId = Get(f, "choiceNext"),
                        condition = Get(f, "condition"),
                        diaryNote = Get(f, "diaryNote"),
                    };
                    string reward = Get(f, "reward");
                    if (!string.IsNullOrWhiteSpace(reward))
                    {
                        var rp = reward.Split(':');
                        if (rp.Length == 2 && int.TryParse(rp[1], out int amount))
                        {
                            ch.rewardDimension = rp[0].Trim();
                            ch.rewardAmount = amount;
                        }
                        else Debug.LogWarning(
                            $"[CSV] {Path.GetFileName(csvPath)} 第 {i + 1} 行 reward 格式错误：{reward}");
                    }
                    b.choices.Add(ch);
                }
            }
            if (columnErrors.Count > 0)
            {
                foreach (var e in columnErrors) Debug.LogError($"[CSV] 列数断言失败：{e}");
                throw new System.IO.InvalidDataException(
                    $"[CSV] {Path.GetFileName(csvPath)}：{columnErrors.Count} 行列数与表头不符，导入中止（不写资产）");
            }
            return skipped;
        }

        /// <summary>
        /// 显式校验「文件间」链接完整性（主图 ↔ 支线 ↔ 跳转节点）：
        ///  · 文件碰撞（同一 nodeId 在两个文件都定义）→ 必须修，否则谁覆盖谁不可控；
        ///  · 任意 nextNodeId / choiceNext 指向【另一文件】的节点，必须存在（断链即报错）；
        ///  · 汇总各文件节点计数与跨文件引用数量，给出一眼可判的总结。
        /// 纯日志，不改变导入结果；真正的「断链拦截」仍由 <see cref="DialogueGraph.Validate"/> 兜底。
        /// </summary>
        private static void ReportCrossFileLinks(
            Dictionary<string, DialogueNodeBuilder> groups,
            Dictionary<string, string> source,
            List<string> collisions)
        {
            var mergedIds = new HashSet<string>(groups.Keys);
            int crossRefs = 0;
            var broken = new List<string>();

            foreach (var kv in groups)
            {
                string srcId = kv.Key;
                var b = kv.Value;
                string srcTag = source.TryGetValue(srcId, out var t) ? t : "?";

                CheckRef(srcId, srcTag, b.nextNodeId, source, mergedIds, ref crossRefs, broken);
                if (b.choices == null) continue;
                foreach (var c in b.choices)
                    CheckRef(srcId, srcTag, c.nextNodeId, source, mergedIds, ref crossRefs, broken);
            }

            if (collisions.Count > 0)
            {
                Debug.LogError($"[CSV] 文件间存在 {collisions.Count} 处 nodeId 碰撞（同 id 多文件都定义）：");
                foreach (var c in collisions) Debug.LogError($"  · {c}");
            }

            if (broken.Count > 0)
            {
                Debug.LogError($"[CSV] 文件间存在 {broken.Count} 处断链（引用了另一文件不存在的节点）：");
                foreach (var b in broken) Debug.LogError($"  · {b}");
            }

            // 各文件节点计数
            var counts = new Dictionary<string, int>();
            foreach (var tag in source.Values)
                if (!counts.ContainsKey(tag)) counts[tag] = 0; else counts[tag]++;

            string summary = "[CSV] 跨文件链接校验：";
            bool first = true;
            foreach (var kv in counts)
            {
                summary += (first ? "" : " / ") + $"{TagLabel(kv.Key)} {kv.Value} 节点";
                first = false;
            }
            summary += $"，跨文件引用 {crossRefs} 处";
            summary += (collisions.Count == 0 && broken.Count == 0)
                ? "，无断链、无碰撞 ✅"
                : $"，碰撞 {collisions.Count} 处 / 断链 {broken.Count} 处 ❌";
            Debug.Log(summary);

            // 多文件但彼此零引用时，提示它们靠场景交互 / 跳转节点启动。
            if (counts.Count > 1 && crossRefs == 0 && broken.Count == 0)
                Debug.Log("[CSV] 提示：各文件为自包含子对话，未直接互相引用，" +
                          "需由场景中对应「调查」交互（Interactable）或跳转节点启动，导入后请确认入口已接线。");
        }

        /// <summary>文件名后缀 → 中文标签，仅用于日志可读性。</summary>
        private static string TagLabel(string tag)
        {
            switch (tag)
            {
                case "main": return "主图";
                case "branch": return "支线";
                case "jump": return "跳转";
                default: return tag;
            }
        }

        /// <summary>
        /// 判定单个跳转引用是否跨文件且解析成功。跨文件（来源文件 ≠ 目标文件）计数 <paramref name="crossRefs"/>；
        /// 目标不存在则计入 <paramref name="broken"/>。
        /// </summary>
        private static void CheckRef(string srcId, string srcTag, string targetId,
            Dictionary<string, string> source, HashSet<string> mergedIds,
            ref int crossRefs, List<string> broken)
        {
            if (string.IsNullOrWhiteSpace(targetId)) return;
            if (!mergedIds.Contains(targetId))
            {
                broken.Add($"节点「{srcId}」（{srcTag}）指向不存在的「{targetId}」");
                return;
            }
            if (source.TryGetValue(targetId, out var tgtTag) && tgtTag != srcTag)
                crossRefs++;
        }

        private class DialogueNodeBuilder
        {
            public string nodeId;
            public string speaker;
            public string text;
            public string portraitId;
            public string nextNodeId;
            public string jumpToAddress;
            public string jumpToNodeId;
            public string nodeKind;
            public string diaryNote;
            public List<DialogueChoice> choices = new List<DialogueChoice>();
        }

        // 必须是泛型委托：T 只有在这层才存在，
        // 写成 delegate T RecordFactory(...) 会让 T 脱离泛型作用域，报 CS0246。
        // headers/cells 一并提供给 factory：某些列（如 NPC 初始五维）表头占 1 列、
        // 数据占多格，fields 按表头一一对应会串列，需用完整 cells 另行解析。
        private delegate T RecordFactory<out T>(string id, Dictionary<string, string> fields,
            string[] headers, List<string> cells);

        private static void ImportGeneric<T>(string csvPath, string assetName,
            RecordFactory<T> factory, string assetDir)
            where T : ScriptableObject
        {
            if (string.IsNullOrWhiteSpace(csvPath))
                throw new ArgumentException("CSV 路径不能为空", nameof(csvPath));
            if (string.IsNullOrWhiteSpace(assetDir))
                throw new ArgumentException("资产目录不能为空", nameof(assetDir));

            assetDir = assetDir.Replace('\\', '/').TrimEnd('/');
            if (!assetDir.StartsWith("Assets/", StringComparison.Ordinal))
                throw new ArgumentException("资产目录必须是 Assets/ 下的 Unity 工程相对路径", nameof(assetDir));

            if (!File.Exists(csvPath))
            {
                Debug.LogError($"[CSV] 找不到文件：{csvPath}");
                return;
            }

            string[] lines = File.ReadAllLines(csvPath);
            if (lines.Length < 2)
            {
                Debug.LogError($"[CSV] 文件为空或只有表头：{csvPath}");
                return;
            }

            string[] headers = lines[0].Split(',');
            string outDir = Path.Combine(Application.dataPath, assetDir.Substring("Assets/".Length));
            Directory.CreateDirectory(outDir);
            AssetDatabase.Refresh();

            int success = 0;
            var errors = new List<string>();

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;

                var cells = SplitCsvLine(lines[i]);
                var fields = ParseLine(lines[i], headers);
                string id = Get(fields, "id");

                if (string.IsNullOrWhiteSpace(id))
                {
                    errors.Add($"第 {i + 1} 行：id 为空，已跳过");
                    continue;
                }

                try
                {
                    var record = factory(id, fields, headers, cells);
                    string assetPath = $"{assetDir}/{assetName}_{id}.asset";

                    var existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
                    if (existing != null)
                    {
                        // 覆盖而非新建：保留 guid，引用它的其他资产不会断
                        EditorUtility.CopySerialized(record, existing);
                        EditorUtility.SetDirty(existing);
                    }
                    else
                    {
                        AssetDatabase.CreateAsset(record, assetPath);
                    }
                    success++;
                }
                catch (Exception e)
                {
                    errors.Add($"第 {i + 1} 行（id={id}）：{e.Message}");
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[CSV] 导入完成：成功 {success} 条" +
                      (errors.Count > 0 ? $"，失败 {errors.Count} 条" : ""));
            foreach (var e in errors) Debug.LogWarning($"  · {e}");
        }

        private static Dictionary<string, string> ParseLine(string line, string[] headers)
        {
            var result = new Dictionary<string, string>();
            var cells = SplitCsvLine(line);
            for (int i = 0; i < headers.Length && i < cells.Count; i++)
                result[headers[i].Trim()] = cells[i].Trim();
            return result;
        }

        /// <summary>
        /// 拆分 CSV 行，支持带引号的字段与字段内逗号。
        /// 比直接 Split(',') 正确得多 —— NPC 台词里经常有逗号。
        /// public 化仅为让隔离测试能用真实引号行构造 cells；纯函数，生产逻辑不变。
        /// </summary>
        public static List<string> SplitCsvLine(string line)
        {
            var cells = new List<string>();
            var current = new System.Text.StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else inQuotes = !inQuotes;
                }
                else if (c == ',' && !inQuotes)
                {
                    cells.Add(current.ToString());
                    current.Clear();
                }
                else current.Append(c);
            }
            cells.Add(current.ToString());
            return cells;
        }

        private static string Get(Dictionary<string, string> fields, string key)
            => fields.TryGetValue(key, out var v) ? v : "";

        private static int GetInt(Dictionary<string, string> fields, string key)
            => int.TryParse(Get(fields, key), out var v) ? v : 0;
    }
}
