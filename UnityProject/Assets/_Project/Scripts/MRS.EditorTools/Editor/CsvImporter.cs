using System;
using System.Collections.Generic;
using System.IO;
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
                });
        }

        private delegate T RecordFactory(string id, Dictionary<string, string> fields);

        private static void ImportGeneric<T>(string fileName, string assetName, RecordFactory factory)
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
            for (int i = 0; i < headers.Length && i < cells.Length; i++)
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
