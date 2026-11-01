using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.ContentCheck
{
    /// <summary>
    /// 对话文本润色自查表（美术与音频资产快速替换管线 · 其三）。
    ///
    /// 【它解决什么】
    /// 等待美术/音效期间，先扫一遍所有对话 CSV，把两类需要精修的内容打印到 Console：
    ///  1. 长气泡：单条文本超过阈值（默认 45 字）的节点/选项 —— 移动端一行塞不下，建议拆分；
    ///  2. 缺日记的重要节点：叙事（非选项）节点若没有 diaryNote，建议补一篇日记，
    ///     让玩家通关后日记本更丰满。
    ///
    /// 【为什么只查叙事节点】
    /// 选项（有 choiceIndex 的行）本就多数不带日记，全列出来是噪音；
    /// 真正决定「这一天写了什么」的是叙事节点的 diaryNote。
    ///
    /// 【列布局】与 CsvImporter 一致：header 名定位，列含
    /// beat,nodeId,speaker,text,portraitId,nextNodeId,choiceIndex,choiceText,
    /// choiceNext,condition,reward,diaryNote。
    /// </summary>
    public static class DialoguePolishChecker
    {
        private const string MenuRoot = "MRS/内容检查/对话润色自查";
        private const int LongBubbleThreshold = 45;
        private const string CsvFolder = "Assets/_Project/Data/CSV";

        [MenuItem(MenuRoot + "/扫描全部对话 CSV %#p")]
        public static void ScanAll()
        {
            if (!Directory.Exists(CsvFolder))
            {
                Debug.LogError($"[润色自查] 找不到 CSV 文件夹：{CsvFolder}");
                return;
            }

            var files = Directory.GetFiles(CsvFolder, "*.csv", SearchOption.TopDirectoryOnly);
            var longBubbles = new List<string>();
            var missingDiary = new List<string>();

            foreach (var file in files)
                ScanFile(file, longBubbles, missingDiary);

            var sb = new StringBuilder();
            sb.AppendLine("[润色自查] ============================");
            sb.AppendLine($"扫描 {files.Length} 个 CSV 文件。");
            sb.AppendLine($"· 长气泡（>{LongBubbleThreshold} 字）：{longBubbles.Count} 处");
            sb.AppendLine($"· 重要节点缺 diaryNote：{missingDiary.Count} 处");
            sb.AppendLine();

            if (longBubbles.Count == 0 && missingDiary.Count == 0)
            {
                sb.AppendLine("✅ 全部通过，没有需要精修的内容。");
            }
            else
            {
                if (longBubbles.Count > 0)
                {
                    sb.AppendLine("【长气泡（建议拆分 / 精简）】");
                    foreach (var s in longBubbles) sb.AppendLine("  · " + s);
                }

                if (missingDiary.Count > 0)
                {
                    sb.AppendLine("【重要节点缺 diaryNote（建议补一篇日记）】");
                    foreach (var s in missingDiary) sb.AppendLine("  · " + s);
                }
            }

            // 用 Warning 级别，确保结果在 Console 里高亮、不会被 0 报错淹没
            Debug.LogWarning(sb.ToString());
        }

        private static void ScanFile(string path, List<string> longBubbles, List<string> missingDiary)
        {
            string[] lines = File.ReadAllLines(path);
            if (lines.Length < 2) return;

            // 去 UTF-8 BOM，保表头干净
            if (lines[0].Length > 0 && lines[0][0] == '\uFEFF')
                lines[0] = lines[0].Substring(1);

            string[] headers = SplitCsvLine(lines[0]);
            string fileTag = Path.GetFileName(path);

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;

                var fields = SplitCsvLine(lines[i]);
                if (fields.Length < headers.Length)
                    System.Array.Resize(ref fields, headers.Length);

                var map = new Dictionary<string, string>(System.StringComparer.Ordinal);
                for (int c = 0; c < headers.Length; c++)
                    map[headers[c]] = fields[c] ?? "";

                string nodeId = map.ContainsKey("nodeId") ? map["nodeId"] : "";
                if (string.IsNullOrWhiteSpace(nodeId)) continue;

                bool isChoice = !string.IsNullOrWhiteSpace(
                    map.ContainsKey("choiceIndex") ? map["choiceIndex"] : "");
                string diary = (map.ContainsKey("diaryNote") ? map["diaryNote"] : "").Trim();

                if (isChoice)
                {
                    CheckBubble(fileTag, nodeId, "(选项)", map.ContainsKey("choiceText") ? map["choiceText"] : "", longBubbles);
                }
                else
                {
                    string text = map.ContainsKey("text") ? map["text"] : "";
                    CheckBubble(fileTag, nodeId, "", text, longBubbles);

                    // 只有「说了话的叙事节点」才算重要节点：空文本的是分支枢纽，不算
                    if (!string.IsNullOrWhiteSpace(text.Trim()) && string.IsNullOrEmpty(diary))
                        missingDiary.Add($"[{fileTag}] {nodeId}：{Truncate(text)}");
                }
            }
        }

        private static void CheckBubble(string file, string nodeId, string tag, string text, List<string> outList)
        {
            if (string.IsNullOrEmpty(text)) return;
            string t = text.Trim();
            if (t.Length > LongBubbleThreshold)
                outList.Add($"[{file}] {nodeId}{tag}（{t.Length} 字）：{Truncate(t)}");
        }

        private static string Truncate(string s)
        {
            s = s.Trim();
            return s.Length <= 30 ? s : s.Substring(0, 30) + "…";
        }

        /// <summary>
        /// 简易 CSV 解析：支持双引号包裹与内部转义（""），足够解析本项目对话表。
        /// 内部换行（引号内回车）较为罕见，这里按单行处理。
        /// </summary>
        private static string[] SplitCsvLine(string line)
        {
            var result = new List<string>();
            bool inQuotes = false;
            var cur = new StringBuilder();

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else cur.Append(c);
                }
                else
                {
                    if (c == '"') inQuotes = true;
                    else if (c == ',') { result.Add(cur.ToString()); cur.Clear(); }
                    else cur.Append(c);
                }
            }

            result.Add(cur.ToString());
            return result.ToArray();
        }
    }
}
