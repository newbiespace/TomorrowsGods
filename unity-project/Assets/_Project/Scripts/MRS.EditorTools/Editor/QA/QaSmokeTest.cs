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
    /// G3 内容冒烟（docs/60-执行/03 §4.2）：一键扫描对话图 / NpcRecord / 场景锚点，
    /// 报告写 Logs/QA_Smoke_{YYYYMMDD}.md，末行 SUMMARY: PASS/FAIL 供本地门禁与 CI 解析。
    /// 场景锚点走 .unity 文本扫描而非打开场景 —— batchmode 下开场景会把 OnEnable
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
            CheckSceneAnchors(report);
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

        // ---------- 场景锚点（文本扫描，不打开场景） ----------

        private static void CheckSceneAnchors(Report report)
        {
            var scenePaths = AssetDatabase.FindAssets("t:Scene")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.StartsWith("Assets/_Project/Scenes/"))
                .ToList();
            report.Counts["场景"] = scenePaths.Count;

            foreach (var scenePath in scenePaths)
            {
                var seenIds = new HashSet<string>();
                int anchors = 0;
                foreach (var block in EnumerateYamlBlocks(scenePath))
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
                report.Counts[$"锚点·{Path.GetFileNameWithoutExtension(scenePath)}"] = anchors;
            }
        }

        private class YamlBlock
        {
            public Dictionary<string, string> Fields;
        }

        private static IEnumerable<YamlBlock> EnumerateYamlBlocks(string assetPath)
        {
            var full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);
            string docType = null;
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
                            yield return new YamlBlock { Fields = fields };
                        docType = start.Groups[1].Value;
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
                yield return new YamlBlock { Fields = fields };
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
