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
            ImportGeneric<NpcRecord>(
                "npc",
                "NpcRecord",
                (id, fields) => new NpcRecord
                {
                    id = id,
                    displayName = Get(fields, "姓名"),
                    age = GetInt(fields, "年龄"),
                    surfaceDream = Get(fields, "梦想表层"),
                    trueDream = Get(fields, "梦想真实"),
                    regret = Get(fields, "遗憾"),
                    secret = Get(fields, "秘密"),
                    knotId = Get(fields, "心结"),
                    homeArea = Get(fields, "居住区域")
                }            );
        }

        /// <summary>
        /// CSV → DialogueGraph 一键导入（第 1 章）。
        ///
        /// 读取 <c>Assets/_Project/Data/CSV/dialogue_ch1.csv</c>，按 nodeId 分组，
        /// 重建一个 DialogueGraph 资产（保留 guid，覆盖式刷新）。
        ///
        /// CSV 为「长格式」：每个节点至少一行（气泡）；有选项的节点再追加选项行。
        /// 列：beat,nodeId,speaker,text,portraitId,nextNodeId,
        ///     choiceIndex,choiceText,choiceNext,condition,reward,diaryNote
        ///
        /// - 节点级 <c>nextNodeId</c>：无选项节点的线性续接（长段旁白/记忆回放靠它流动）。
        /// - <c>condition</c>：选项的可见门槛，格式 维度:符号:值（如 childlike:ge:2）。
        /// - <c>reward</c>：选项奖励，格式 维度:+值 / 维度:-值（如 childlike:+2），由 DialogueRunner 写入存档。
        /// </summary>
        [MenuItem("MRS/工具/从 CSV 导入对话图（ch1） %#D")]
        public static void ImportDialogueCh1()
        {
            const string fileName = "dialogue_ch1";
            string csvPath = Path.Combine(Application.dataPath, "_Project/Data/CSV", fileName + ".csv");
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
            string assetDir = Path.Combine(Application.dataPath, "_Project/Data/Resources/Dialogue");
            Directory.CreateDirectory(assetDir);
            string assetPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1.asset";

            // 按 nodeId 分组：首行承载气泡文本与节点级信息；choiceIndex 非空的行为选项。
            var nodeGroups = new Dictionary<string, DialogueNodeBuilder>();
            int skipped = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var f = ParseLine(lines[i], headers);
                string nodeId = Get(f, "nodeId");
                if (string.IsNullOrWhiteSpace(nodeId)) { skipped++; continue; }

                if (!nodeGroups.TryGetValue(nodeId, out var b))
                {
                    b = new DialogueNodeBuilder
                    {
                        nodeId = nodeId,
                        speaker = Get(f, "speaker"),
                        text = Get(f, "text"),
                        portraitId = Get(f, "portraitId"),
                        nextNodeId = Get(f, "nextNodeId"),
                    };
                    nodeGroups[nodeId] = b;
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
                        else Debug.LogWarning($"[CSV] 第 {i + 1} 行 reward 格式错误：{reward}");
                    }
                    b.choices.Add(ch);
                }
            }

            var graph = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(assetPath);
            if (graph == null)
            {
                graph = ScriptableObject.CreateInstance<DialogueGraphAsset>();
                AssetDatabase.CreateAsset(graph, assetPath);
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
                    nextNodeId = b.nextNodeId,
                    choices = b.choices,
                });
            }
            graph.authorNote = "第1章《小猪的新房》对话图 · 由 dialogue_ch1.csv 生成";

            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var errs = graph.Validate();
            Debug.Log($"[CSV] 对话图导入完成：{graph.nodes.Count} 个节点" +
                      (skipped > 0 ? $"，跳过 {skipped} 行（缺 id）" : "") +
                      (errs.Count > 0 ? $"，存在 {errs.Count} 处断链请检查" : "，无断链"));
        }

        private class DialogueNodeBuilder
        {
            public string nodeId;
            public string speaker;
            public string text;
            public string portraitId;
            public string nextNodeId;
            public List<DialogueChoice> choices = new List<DialogueChoice>();
        }

        // 必须是泛型委托：T 只有在这层才存在，
        // 写成 delegate T RecordFactory(...) 会让 T 脱离泛型作用域，报 CS0246。
        private delegate T RecordFactory<out T>(string id, Dictionary<string, string> fields);

        private static void ImportGeneric<T>(string fileName, string assetName, RecordFactory<T> factory)
            where T : ScriptableObject
        {
            string csvPath = Path.Combine(Application.dataPath, "_Project/Data/CSV", fileName + ".csv");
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
            string outDir = Path.Combine(Application.dataPath, "_Project/Data/SO");
            Directory.CreateDirectory(outDir);
            AssetDatabase.Refresh();
            string assetDir = "Assets/_Project/Data/SO";

            int success = 0;
            var errors = new List<string>();

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;

                var fields = ParseLine(lines[i], headers);
                string id = Get(fields, "id");

                if (string.IsNullOrWhiteSpace(id))
                {
                    errors.Add($"第 {i + 1} 行：id 为空，已跳过");
                    continue;
                }

                try
                {
                    var record = factory(id, fields);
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
        /// </summary>
        private static List<string> SplitCsvLine(string line)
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
