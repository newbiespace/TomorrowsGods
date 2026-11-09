using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MRS.Core.Dialogue;
using DialogueGraphAsset = global::MRS.Core.Dialogue.DialogueGraph;
using MRS.Data;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.QualityAssurance
{
    /// <summary>
    /// G3 内容冒烟（docs/60-执行/03 §4.2）：一键扫描对话图 / NpcRecord / 场景锚点 / 场景对话接线，
    /// 报告写 Logs/QA_Smoke_{YYYYMMDD}.md，末行 SUMMARY: PASS/FAIL 供本地门禁与 CI 解析。
    /// 场景侧一律走 .unity 文本扫描而非打开场景 —— batchmode 下开场景会把 OnEnable
    /// 副作用（材质、灯光、DontDestroyOnLoad 系统）带进门禁进程，且四个场景轮开很慢。
    /// </summary>
    public static class QaSmokeTest
    {
        private const string MenuRoot = "MRS/QA/冒烟测试";
        private static readonly string[] Dimensions =
            { "courage", "tenderness", "knowledge", "protection", "childlike" };
        private static readonly string[] Operators = { "ge", "gt", "le", "lt", "eq", "ne" };

        private static readonly Regex SceneDocStart = new Regex(@"^--- !u!(\d+) &(\d+)$");
        private static readonly Regex FieldLine = new Regex(@"^  ([A-Za-z_][A-Za-z0-9_]*): (.*)$");

        /// <summary>
        /// 对话图分桶口径（切换日的安全阀）：按 **graphAddress** 归桶，不按资产名 ——
        /// 地址是运行期寻址真源（AssetProvider 按它建索引、跨图跳转按它校验），
        /// 资产名会随重命名漂移（`…_s2_sample` → `…_s2` 当天刚发生过），拿它分类等于把
        /// 门禁挂在一个会变的键上。
        ///
        /// 四类：巨图（整章单图，slug 以 `_intro` 结尾）/ 场景图（其余带地址的图）/
        /// 测试图（slug 以 `_test` 结尾）/ 未归类（地址为空，靠资产名兜底的那批）。
        /// 不设「样例」桶：A1 样例已按 2026-11-06 裁决转正为 §2.2 正式场景图，样例态为空集。
        /// 只统计，不参与判据：SUMMARY 仍只看 Errors。
        ///
        /// 【边界：新图会不会静默消失】（2026-11-07 review 追问）
        /// 不会丢计数，但会被错分。「未归类」只收**空地址**；凡地址非空且不匹配 `_intro`/`_test`
        /// 的一律落进「场景图」——将来出现 `_sample`、`_boss` 之类新后缀时，图照常计入总数，
        /// 却被当成正式场景图，且没有任何报错。要按新类型分桶必须同时改两处：
        /// GraphBuckets 加桶名 + ClassifyGraph 加判定。只加桶名不改判定 → 该桶恒为 0（看得见，无害）；
        /// 只改判定返回陌生桶名 → `bucketCount[...]++` 抛 KeyNotFoundException，冒烟直接红（炸得响）。
        /// 每加载成功一张图必进且只进一个桶，加载失败会同时记 Error → FAIL，
        /// 所以「各桶之和 == 对话图总数」恒成立；不成立时说明有图加载失败，那行 Error 就是原因。
        /// </summary>
        private static readonly string[] GraphBuckets = { "巨图", "场景图", "测试图", "未归类" };

        private static readonly string SkinAnchorGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/World/SkinAnchor.cs");
        private static readonly string SceneAnchorGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/World/SceneAnchor.cs");

        // 对话接线四件套（3b-2-lite 笔二）。用 AssetPathToGUID 而非硬编码 guid：
        // 脚本搬家/重导入时 guid 不变但路径变，硬编码会在搬家那天静默失配（Contains("") 恒真更糟）。
        private static readonly string DialogueRunnerGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/Dialogue/DialogueRunner.cs");
        private static readonly string NpcInteractableGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/World/NpcInteractable.cs");
        private static readonly string DialogueUiGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/UI/DialogueUI.cs");
        private static readonly string PropInteractableGuid =
            AssetDatabase.AssetPathToGUID(
                "Assets/_Project/Scripts/MRS.Core/World/PropInteractable.cs");

        /// <summary>
        /// 接线校验豁免名单（2026-11-07 裁决，**按场景名精确匹配，不是前缀/通配**）。
        ///
        /// 【为什么豁免】这两个场景按裁决永久留在巨图 `game/dialogue/ch1_intro` 上，不随切换日迁移：
        /// · `DialogueTest` —— 输入层回归夹具，依赖开场白门槛的 PlayMode 10 例 / 3 文件（DialogueInput 8 + Npc 1 + Prop 1）绑巨图 a*/f* 节点 id 与原文
        ///   （裁决 ④「不切换，10 例断言不动」）。给它换图等于把存量回归一起改掉。
        /// · `Sandbox` —— 旧灰盒沙盒，已在 `BuildScript.ExcludedSceneNames` 里，不进 Demo 包。
        ///
        /// 【2026-11-09 移出】`FragmentSandbox` 已从本名单移除：它自 `4ac57c0` 起改指自己的场景图
        /// `game/dialogue/ch1_c_fragment`（runner 的 graphAddress 与 graph 直接引用同改，DialogueUI
        /// 的 `c01` 也存在于该图），不再吃巨图，故按「新场景默认不豁免」的边界回归受检。
        /// 移除前已只读取证三项：地址在图库、双份接线同指一图、入口节点存在。
        ///
        /// 【豁免的范围】只豁免**对话接线**校验；SkinAnchor / SceneAnchor 那套照常跑，
        /// 锚点计数与既有判据一字不变。豁免场景在报告里记 `接线·{名}：0`，并计入 `接线豁免场景`，
        /// 所以「名单真的生效了」在报告上看得见，不是靠猜。
        ///
        /// 【边界】新场景**默认不豁免**，一律受检；要把某场景加进本名单必须有明确裁决，
        /// 不能因为「它现在跑红了」就顺手加进来 —— 那正是本项校验要防的事。
        /// 失败一律记 Error（跑红），不降级为 Warning。
        /// </summary>
        private static readonly HashSet<string> WiringExemptScenes =
            new HashSet<string> { "Sandbox", "DialogueTest" };

        private static readonly Regex GuidRef = new Regex(@"guid: ([0-9a-f]{32})");
        private static readonly Regex FileIdRef = new Regex(@"fileID: (-?\d+)");

        private class Report
        {
            public readonly List<string> Errors = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        }

        [MenuItem(MenuRoot)]
        public static void MenuRun()
        {
            var report = Run();
            WriteReport(report);
            Debug.Log($"[冒烟] 完成：{report.Errors.Count} 个错误、{report.Warnings.Count} 个警告。" +
                      "报告见 Logs/。");
        }

        /// <summary>CI 入口：-executeMethod MRS.EditorTools.QualityAssurance.QaSmokeTest.RunBatchSmoke -quit。</summary>
        public static void RunBatchSmoke()
        {
            var report = Run();
            var path = WriteReport(report);
            Debug.Log($"[冒烟] SUMMARY: {(report.Errors.Count == 0 ? "PASS" : "FAIL")}（{path}）");
            EditorApplication.Exit(report.Errors.Count == 0 ? 0 : 1);
        }

        private static Report Run()
        {
            var report = new Report();
            var graphs = CheckDialogueGraphs(report);
            CheckNpcRecords(report);
            CheckSceneAnchors(graphs, report);
            CheckCrossGraphJumps(graphs, report);
            return report;
        }

        // ---------- 对话图 ----------

        private static Dictionary<string, DialogueGraphAsset> CheckDialogueGraphs(Report report)
        {
            var byAddress = new Dictionary<string, DialogueGraphAsset>();
            var guids = AssetDatabase.FindAssets("t:DialogueGraph");
            report.Counts["对话图"] = guids.Length;

            var bucketCount = new Dictionary<string, int>();
            foreach (var b in GraphBuckets) bucketCount[b] = 0;

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(path);
                if (graph == null)
                {
                    report.Errors.Add($"{path}: 无法加载为 DialogueGraph");
                    continue;
                }

                bucketCount[ClassifyGraph(graph.graphAddress)]++;

                foreach (var e in graph.Validate())
                    report.Errors.Add($"{path}: {e}");

                if (string.IsNullOrWhiteSpace(graph.graphAddress))
                {
                    report.Warnings.Add($"{path}（{graph.name}）: graphAddress 未填，靠资产名兜底");
                }
                else if (byAddress.TryGetValue(graph.graphAddress, out var other))
                {
                    report.Errors.Add($"{path}: graphAddress「{graph.graphAddress}」与 {other.name} 重复");
                }
                else
                {
                    byAddress[graph.graphAddress] = graph;
                }

                CheckGraphFields(graph, path, report);
            }

            // 分类行紧跟总数：切换日后总数若从 5 掉到 4，桶行会直接指出少的是哪一类，
            // 而不是只有一个「对话图：4」的 PASS。
            foreach (var b in GraphBuckets)
                report.Counts[$"对话图·{b}"] = bucketCount[b];

            return byAddress;
        }

        /// <summary>
        /// 按 graphAddress 归桶。地址为空者进「未归类」，与「靠资产名兜底」那条警告同批暴露；
        /// 后缀不认识的（含未来的 `_sample` 等）兜底进「场景图」，详见 <see cref="GraphBuckets"/> 的边界说明。
        /// </summary>
        private static string ClassifyGraph(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return "未归类";
            var slug = address.Substring(address.LastIndexOf('/') + 1);
            if (slug.EndsWith("_intro")) return "巨图";
            if (slug.EndsWith("_test")) return "测试图";
            return "场景图";
        }

        private static void CheckGraphFields(DialogueGraphAsset graph, string path, Report report)
        {
            var ids = new HashSet<string>(
                graph.nodes.Where(n => n != null && !string.IsNullOrEmpty(n.nodeId))
                           .Select(n => n.nodeId));

            if (!string.IsNullOrWhiteSpace(graph.defaultStartNodeId)
                && !ids.Contains(graph.defaultStartNodeId))
                report.Errors.Add($"{path}: defaultStartNodeId「{graph.defaultStartNodeId}」不存在");

            foreach (var n in graph.nodes)
            {
                if (n == null) continue;
                var where = $"{path} 节点「{n.nodeId}」";

                if (n.choices == null) continue;
                foreach (var c in n.choices)
                {
                    if (c == null) continue;
                    CheckCondition($"{where} 选项「{Trim(c.text)}」条件", c.condition, report);

                    if (!string.IsNullOrWhiteSpace(c.rewardDimension)
                        && !Dimensions.Contains(c.rewardDimension))
                        report.Errors.Add(
                            $"{where} 选项「{Trim(c.text)}」: rewardDimension「{c.rewardDimension}」" +
                            "不在五维白名单（courage/tenderness/knowledge/protection/childlike）");
                }
            }
        }

        private static void CheckCondition(string label, string condition, Report report)
        {
            if (string.IsNullOrWhiteSpace(condition)) return;
            var parts = condition.Split(':');
            if (parts.Length != 3 || !Dimensions.Contains(parts[0]) || !Operators.Contains(parts[1])
                || !int.TryParse(parts[2], out _))
            {
                report.Errors.Add(
                    $"{label}「{condition}」不合法（应为 维度:符号:整数，维度限五维白名单）");
            }
        }

        /// <summary>图库级跨文件跳转检查：单图 Validate() 只能查地址格式，存在性在这里补。</summary>
        private static void CheckCrossGraphJumps(Dictionary<string, DialogueGraphAsset> graphs, Report report)
        {
            foreach (var pair in graphs)
            {
                var path = AssetDatabase.GetAssetPath(pair.Value);
                foreach (var n in pair.Value.nodes)
                {
                    if (n == null) continue;
                    CheckJumpTarget($"{path} 节点「{n.nodeId}」", n.jumpToGraphAddress,
                        n.jumpToNodeId, graphs, report);
                    if (n.choices == null) continue;
                    foreach (var c in n.choices)
                    {
                        if (c == null) continue;
                        CheckJumpTarget($"{path} 节点「{n.nodeId}」选项「{Trim(c.text)}」",
                            c.jumpToGraphAddress, c.jumpToNodeId, graphs, report);
                    }
                }
            }
        }

        private static void CheckJumpTarget(string label, string address, string nodeId,
            Dictionary<string, DialogueGraphAsset> graphs, Report report)
        {
            if (string.IsNullOrWhiteSpace(address)) return;
            if (!DialogueGraphAsset.IsValidAddress(address)) return; // 格式错误已由 Validate() 报
            if (!graphs.TryGetValue(address, out var target))
            {
                report.Errors.Add($"{label}: 跨图跳转目标「{address}」不存在于图库");
                return;
            }
            if (!string.IsNullOrWhiteSpace(nodeId) && target.GetNode(nodeId) == null)
                report.Errors.Add($"{label}: 跨图跳转节点「{nodeId}」在目标图「{address}」中不存在");
        }

        // ---------- NpcRecord ----------

        private static void CheckNpcRecords(Report report)
        {
            var guids = AssetDatabase.FindAssets("t:NpcRecord");
            report.Counts["NPC 档案"] = guids.Length;
            var seenIds = new HashSet<string>();

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var npc = AssetDatabase.LoadAssetAtPath<NpcRecord>(path);
                if (npc == null)
                {
                    report.Errors.Add($"{path}: 无法加载为 NpcRecord");
                    continue;
                }
                var issue = npc.Validate();
                if (issue != null) report.Errors.Add($"{path}: {issue}");
                if (!string.IsNullOrWhiteSpace(npc.id) && !seenIds.Add(npc.id))
                    report.Errors.Add($"{path}: NPC id「{npc.id}」重复");
            }
        }

        // ---------- 场景锚点与对话接线（文本扫描，不打开场景） ----------

        private static void CheckSceneAnchors(Dictionary<string, DialogueGraphAsset> graphs, Report report)
        {
            var scenePaths = AssetDatabase.FindAssets("t:Scene")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.StartsWith("Assets/_Project/Scenes/"))
                .ToList();
            report.Counts["场景"] = scenePaths.Count;
            report.Counts["接线豁免场景"] = 0;

            // 接线校验要按 guid 反查「runner 的 graph 直接引用指向哪张图」，
            // 而 CheckDialogueGraphs 返回的是按地址索引，故这里补一份 guid 索引。
            var byGuid = new Dictionary<string, DialogueGraphAsset>();
            foreach (var pair in graphs)
            {
                var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pair.Value));
                if (!string.IsNullOrEmpty(guid)) byGuid[guid] = pair.Value;
            }

            foreach (var scenePath in scenePaths)
            {
                var sceneName = Path.GetFileNameWithoutExtension(scenePath);
                // 一次收全：runner 在 YAML 里的位置可能排在消费者之后（LayerSandbox 就是
                // DialogueUI:250 → Prop:1813 → NPC:1929 → runner:3616），边扫边查会漏掉回落地址。
                var blocks = EnumerateYamlBlocks(scenePath).ToList();

                var seenIds = new HashSet<string>();
                int anchors = 0;
                foreach (var block in blocks)
                {
                    if (!block.Fields.TryGetValue("m_Script", out var scriptRef)) continue;
                    if (scriptRef.Contains(SkinAnchorGuid))
                    {
                        anchors++;
                        CheckSkinAnchor(scenePath, block, seenIds, report);
                    }
                    else if (scriptRef.Contains(SceneAnchorGuid))
                    {
                        anchors++;
                        CheckSceneAnchor(scenePath, block, report);
                    }
                }
                report.Counts[$"锚点·{sceneName}"] = anchors;

                if (WiringExemptScenes.Contains(sceneName))
                {
                    report.Counts["接线豁免场景"]++;
                    report.Counts[$"接线·{sceneName}"] = 0;
                    continue;
                }
                report.Counts[$"接线·{sceneName}"] =
                    CheckSceneDialogueWiring(scenePath, blocks, graphs, byGuid, report);
            }
        }

        /// <summary>
        /// 场景对话接线校验（3b-2-lite 笔二，裁决 ⑤）。补的正是 3b-1 交付文档 §5 那条覆盖边界：
        /// 「门禁绿证明不了场景真的切到了 s1」—— 图本身合法、跨图跳转合法，但场景里的
        /// graphAddress / startNodeId / graph 直接引用此前无人校验，接错了只会运行期静默 End()。
        /// 全部记 Error（跑红），不降级 Warning。返回受检组件数（含 runner 自己）。
        /// </summary>
        private static int CheckSceneDialogueWiring(string scene, List<YamlBlock> blocks,
            Dictionary<string, DialogueGraphAsset> graphs,
            Dictionary<string, DialogueGraphAsset> byGuid, Report report)
        {
            var runners = new Dictionary<string, YamlBlock>();
            foreach (var b in blocks)
                if (IsScript(b, DialogueRunnerGuid) && b.FileId != null)
                    runners[b.FileId] = b;

            var runnerGraphs = new Dictionary<string, DialogueGraphAsset>();
            foreach (var pair in runners)
            {
                var g = ResolveRunnerGraph(scene, pair.Value, graphs, byGuid, report);
                if (g != null) runnerGraphs[pair.Key] = g;
            }

            int inspected = 0;
            foreach (var b in blocks)
            {
                string kind = null;
                if (IsScript(b, DialogueRunnerGuid)) kind = "DialogueRunner";
                else if (IsScript(b, NpcInteractableGuid)) kind = "NpcInteractable";
                else if (IsScript(b, DialogueUiGuid)) kind = "DialogueUI";
                else if (IsScript(b, PropInteractableGuid)) kind = "PropInteractable";
                if (kind == null) continue;

                inspected++;
                if (kind == "DialogueRunner") continue;   // 上面已按 runner 校验过
                CheckDialogueConsumer(scene, kind, b, runners, runnerGraphs, graphs, report);
            }
            return inspected;
        }

        /// <summary>
        /// runner 的入口图：地址优先，地址为空才退回 graph 直接引用 —— 与 DialogueRunner.Awake
        /// （`:265-269`）逐字同序。两处都填时还要求指向同一张图：Awake 只在地址**解析成功**时
        /// 覆盖 graph，解析失败就静默沿用后者，于是「Inspector 看着对、跑起来是另一张图」。
        /// 3b-1 手工双改 runner 地址 + guid 就是为了消灭这条静默回落，这里把它变成门禁判据。
        /// </summary>
        private static DialogueGraphAsset ResolveRunnerGraph(string scene, YamlBlock runner,
            Dictionary<string, DialogueGraphAsset> graphs,
            Dictionary<string, DialogueGraphAsset> byGuid, Report report)
        {
            var label = $"{scene} DialogueRunner（fileID {runner.FileId}）";
            var address = Clean(Field(runner, "graphAddress"));

            DialogueGraphAsset byAddress = null;
            if (address.Length > 0 && !graphs.TryGetValue(address, out byAddress))
                report.Errors.Add($"{label}: graphAddress「{address}」不存在于图库");

            DialogueGraphAsset byRef = null;
            if (!IsZeroRef(runner, "graph"))
            {
                var m = GuidRef.Match(Field(runner, "graph"));
                var guid = m.Success ? m.Groups[1].Value : null;
                if (guid == null || !byGuid.TryGetValue(guid, out byRef))
                    report.Errors.Add(
                        $"{label}: graph 直接引用的 guid「{guid ?? "(解析失败)"}」不是图库里的 DialogueGraph");
            }

            if (byAddress != null && byRef != null && byAddress != byRef)
                report.Errors.Add(
                    $"{label}: 双份接线不一致 —— graphAddress「{address}」与 graph 直接引用「{byRef.name}」" +
                    "指向两张图；地址解析失败时 Awake 会静默用后者");

            var effective = byAddress ?? byRef;
            if (effective == null)
                report.Errors.Add(
                    $"{label}: 既无可解析的 graphAddress 也无 graph 直接引用，任何 StartDialogue 都会立即结束");
            return effective;
        }

        /// <summary>
        /// 消费者（NPC / 调查物 / 对话 UI）的接线：先定「实际会吃哪张图」，再验入口节点存在。
        /// 地址回落顺序照运行期：自己的 graphAddress 非空就用它（PropInteractable.OnInteract /
        /// NpcInteractable.OnInteract 都是这个三元），否则用 runner 的当前图
        /// （DialogueUI 没有 graphAddress 字段，永远走这条）。
        /// </summary>
        private static void CheckDialogueConsumer(string scene, string kind, YamlBlock block,
            Dictionary<string, YamlBlock> runners,
            Dictionary<string, DialogueGraphAsset> runnerGraphs,
            Dictionary<string, DialogueGraphAsset> graphs, Report report)
        {
            var nodeId = Clean(Field(block, "startNodeId"));
            var ownAddress = Clean(Field(block, "graphAddress"));

            // 调查物留空 startNodeId = 只显示调查文本（PropInteractable.OnInteract 的 else 分支），合法。
            if (nodeId.Length == 0 && kind == "PropInteractable") return;

            var who = Clean(Field(block, "npcName"));
            if (who.Length == 0) who = Clean(Field(block, "propName"));
            var label = $"{scene} {kind}{(who.Length > 0 ? $"「{who}」" : "")}（fileID {block.FileId}）";

            DialogueGraphAsset graph;
            if (ownAddress.Length > 0)
            {
                if (!graphs.TryGetValue(ownAddress, out graph))
                {
                    report.Errors.Add($"{label}: graphAddress「{ownAddress}」不存在于图库");
                    return;
                }
            }
            else
            {
                var runner = ResolveRunnerBlock(block, runners);
                if (runner == null)
                {
                    // DialogueUI 的 autoStart 还要求 runner != null（`:256`），没有 runner 就整段不触发。
                    report.Errors.Add(
                        $"{label}: graphAddress 留空却找不到可回落的 DialogueRunner" +
                        "（显式引用为空/指向不存在的 fileID，且自动查找被关或场景里有多个 runner）");
                    return;
                }
                if (!runnerGraphs.TryGetValue(runner.FileId, out graph)) return;   // runner 自身已记 Error
            }

            if (nodeId.Length == 0)
            {
                // DialogueUI 留空 = autoStart 条件不成立，压根不自动播（合法）。
                if (kind == "DialogueUI") return;
                // NPC 留空 startNodeId（路 2）：空值不再在交互体里预解析，而是透传给
                // StartDialogueAt，由它按 graphAddress 目标图取默认入口
                // （DialogueRunner.cs:360-362）；graphAddress 也留空时才就地取 runner 当前图的
                // 入口（NpcInteractable.cs:61-73）。上面的 graph 已解析成「实际会吃的那张图」，
                // 所以判据就是校验它的默认入口存在，与运行期取入口的对象同源。
                var entryOwner = ownAddress.Length > 0
                    ? $"graphAddress 目标图「{ownAddress}」"
                    : $"回落的 Runner 当前图「{graph.graphAddress}」";
                if (string.IsNullOrWhiteSpace(graph.GetDefaultStartNodeId()))
                    report.Errors.Add(
                        $"{label}: startNodeId 留空且{entryOwner}没有默认入口，交互会静默失效");
                return;
            }

            if (graph.GetNode(nodeId) == null)
                report.Errors.Add(
                    $"{label}: startNodeId「{nodeId}」在图「{graph.graphAddress}」里不存在" +
                    "（运行期只打一行警告就静默 End()，玩家侧表现为「按了没反应」）");
        }

        /// <summary>显式 runner 引用优先；否则照 autoFindRunner 的语义回落到场景里唯一那个。</summary>
        private static YamlBlock ResolveRunnerBlock(YamlBlock consumer, Dictionary<string, YamlBlock> runners)
        {
            var m = FileIdRef.Match(Field(consumer, "runner"));
            if (m.Success && m.Groups[1].Value != "0"
                && runners.TryGetValue(m.Groups[1].Value, out var explicitRunner))
                return explicitRunner;

            if (Clean(Field(consumer, "autoFindRunner")) == "0") return null;
            return runners.Count == 1 ? runners.Values.First() : null;
        }

        private static bool IsScript(YamlBlock block, string guid) =>
            guid.Length > 0 && block.Fields.TryGetValue("m_Script", out var r) && r.Contains(guid);

        private static string Field(YamlBlock block, string name) =>
            block.Fields.TryGetValue(name, out var v) ? v : "";

        private class YamlBlock
        {
            public string FileId;
            public Dictionary<string, string> Fields;
        }

        private static IEnumerable<YamlBlock> EnumerateYamlBlocks(string assetPath)
        {
            var full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);
            string docType = null;
            string fileId = null;
            Dictionary<string, string> fields = null;

            using (var reader = new StreamReader(full))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var start = SceneDocStart.Match(line);
                    if (start.Success)
                    {
                        if (docType == "114" && fields != null)
                            yield return new YamlBlock { FileId = fileId, Fields = fields };
                        docType = start.Groups[1].Value;
                        fileId = start.Groups[2].Value;
                        fields = docType == "114" ? new Dictionary<string, string>() : null;
                        continue;
                    }
                    if (fields == null) continue;

                    var f = FieldLine.Match(line);
                    if (f.Success && !fields.ContainsKey(f.Groups[1].Value))
                        fields[f.Groups[1].Value] = f.Groups[2].Value.Trim();
                }
            }
            if (docType == "114" && fields != null)
                yield return new YamlBlock { FileId = fileId, Fields = fields };
        }

        private static void CheckSkinAnchor(string scene, YamlBlock block,
            HashSet<string> seenIds, Report report)
        {
            block.Fields.TryGetValue("anchorId", out var id);
            id = Clean(id);
            var label = $"{scene} 锚点「{(id.Length == 0 ? "(空)" : id)}」";

            if (id.Length == 0)
                report.Errors.Add($"{label}: anchorId 为空");
            else if (!seenIds.Add(id))
                report.Errors.Add($"{label}: anchorId 在同场景内重复");

            if (IsZeroRef(block, "surfaceSprite"))
                report.Errors.Add($"{label}: 缺少现实贴图（surfaceSprite 未引用）");
            if (IsZeroRef(block, "reflectiaSprite"))
                report.Errors.Add($"{label}: 缺少映界贴图（reflectiaSprite 未引用）");
        }

        private static void CheckSceneAnchor(string scene, YamlBlock block, Report report)
        {
            block.Fields.TryGetValue("anchorId", out var id);
            id = Clean(id);
            if (id.Length == 0)
                report.Errors.Add($"{scene}: 存在 anchorId 为空的 SceneAnchor");
        }

        private static bool IsZeroRef(YamlBlock block, string field)
        {
            if (!block.Fields.TryGetValue(field, out var v)) return true;
            return !v.Contains("guid") && (v.Trim() == "0" || v.StartsWith("{fileID: 0}"));
        }

        private static string Clean(string yamlValue)
        {
            if (string.IsNullOrEmpty(yamlValue)) return "";
            var v = yamlValue.Trim();
            if (v.StartsWith("\"") && v.EndsWith("\"") && v.Length >= 2)
            {
                try { v = System.Text.RegularExpressions.Regex.Unescape(v.Substring(1, v.Length - 2)); }
                catch { /* 保留原文 */ }
            }
            return v == "''" ? "" : v;
        }

        private static string Trim(string s) =>
            string.IsNullOrEmpty(s) ? "" : (s.Length > 12 ? s.Substring(0, 12) + "…" : s);

        // ---------- 报告 ----------

        private static string WriteReport(Report report)
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var logDir = Path.Combine(projectRoot, "Logs");
            Directory.CreateDirectory(logDir);
            var path = Path.Combine(logDir, $"QA_Smoke_{System.DateTime.Now:yyyyMMdd}.md");

            var sb = new StringBuilder();
            sb.AppendLine("# QA 冒烟报告（G3）");
            sb.AppendLine();
            sb.AppendLine($"- 生成时间：{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"- 规范：docs/60-执行/03-测试与QA规范.md §4.2");
            sb.AppendLine();
            sb.AppendLine("## 扫描范围");
            foreach (var c in report.Counts)
                sb.AppendLine($"- {c.Key}：{c.Value}");
            sb.AppendLine();
            sb.AppendLine($"## 错误（{report.Errors.Count}）");
            if (report.Errors.Count == 0) sb.AppendLine("- 无");
            foreach (var e in report.Errors) sb.AppendLine($"- ❌ {e}");
            sb.AppendLine();
            sb.AppendLine($"## 警告（{report.Warnings.Count}）");
            if (report.Warnings.Count == 0) sb.AppendLine("- 无");
            foreach (var w in report.Warnings) sb.AppendLine($"- ⚠️ {w}");
            sb.AppendLine();
            sb.Append(report.Errors.Count == 0 ? "SUMMARY: PASS" : "SUMMARY: FAIL");
            sb.AppendLine();

            // LF 起步（项目惯例：首行 CRLF 声明由入库文件维护，报告是运行产物不入库）
            File.WriteAllText(path, sb.ToString().Replace("\r\n", "\n"));
            return path;
        }
    }
}
