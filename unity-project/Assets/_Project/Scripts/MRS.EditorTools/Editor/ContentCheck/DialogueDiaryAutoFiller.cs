using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.ContentCheck
{
    /// <summary>
    /// 自动补全缺失日记（美术与音频资产快速替换管线 · 补漏其一）。
    ///
    /// 【它解决什么】
    /// <see cref="DialoguePolishChecker"/> 扫出 156 个缺 diaryNote 的叙事节点。手写不可能，
    /// 本工具按「说话人 + 文本」模板生成 ≤15 字的短日记占位，直接写回 CSV 最后一列，
    /// 让玩家通关后日记本立刻丰满；文案编辑后续可逐个精修。
    ///
    /// 【生成规则】
    /// 1. 只处理「叙事（非选项）节点」且文本非空、且当前无 diaryNote —— 选项行与分支枢纽不碰；
    ///    已有的手写日记（如 a11/a19/f23…）原样保留，绝不覆盖。
    /// 2. 纯过渡台词（"嗯""啊""沉默"等）跳过，不上日记，避免日记本里塞满废话。
    /// 3. 按 speaker 选前缀模板（小满→"今天听小满说，"、老周→"老周的话让我想起"…），
    ///    取清洗后文本的前若干字作片段，整体掐在 15 字内，超长补"…"。
    ///
    /// 【安全性】
    /// - 回写只改「需要补的」行，未改的行原样保留，且沿用原文件换行符，diff 最小；
    /// - 引号/逗号字段按 CSV 规范重新转义，与 CsvImporter 的解析对称，不会把含逗号的台词拆坏；
    /// - 幂等：再跑一次不会重复生成（已填的不再补）。
    ///
    /// 【列布局】与 CsvImporter 一致：diaryNote 为表头最后一列。
    /// </summary>
    public static class DialogueDiaryAutoFiller
    {
        private const string MenuRoot = "MRS/内容检查/对话润色自查";
        private const string CsvFolder = "Assets/_Project/Data/CSV";
        private const int MaxDiaryLen = 15;

        [MenuItem(MenuRoot + "/自动补全缺失日记（模板生成） %#o")]
        public static void FillAll()
        {
            if (!Directory.Exists(CsvFolder))
            {
                Debug.LogError($"[日记补全] 找不到 CSV 文件夹：{CsvFolder}");
                return;
            }

            var files = Directory.GetFiles(CsvFolder, "*.csv", SearchOption.TopDirectoryOnly);
            int totalFilled = 0, totalSkipped = 0, totalKept = 0;

            foreach (var file in files)
            {
                int filled, skipped, kept;
                ProcessFile(file, out filled, out skipped, out kept);
                totalFilled += filled;
                totalSkipped += skipped;
                totalKept += kept;
            }

            Debug.Log(
                $"[日记补全] 完成：新增模板日记 {totalFilled} 篇，" +
                $"跳过纯过渡 {totalSkipped} 处，保留已有 {totalKept} 篇。\n" +
                "建议紧接着跑一次「从 CSV 导入对话图（ch1）」刷新资产，再扫润色自查确认剩余项。");
        }

        private static void ProcessFile(string path, out int filled, out int skipped, out int kept)
        {
            filled = skipped = kept = 0;

            string raw = File.ReadAllText(path);
            string sep = raw.Contains("\r\n") ? "\r\n" : "\n";
            // 归一化到 \n 再按行处理，写回时统一用原文件的换行符
            var lines = raw.Replace("\r\n", "\n").Split('\n');

            if (lines.Length < 2) return;

            // 去 UTF-8 BOM，保表头干净
            if (lines[0].Length > 0 && lines[0][0] == '\uFEFF')
                lines[0] = lines[0].Substring(1);

            List<string> headers = SplitCsvLine(lines[0]);
            int diaryIdx = headers.IndexOf("diaryNote");
            int speakerIdx = headers.IndexOf("speaker");
            int textIdx = headers.IndexOf("text");
            int choiceIdx = headers.IndexOf("choiceIndex");
            if (diaryIdx < 0 || textIdx < 0) return; // 不是对话表，跳过

            var outLines = new List<string>(lines.Length) { lines[0] };

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) { outLines.Add(line); continue; }

                var cells = SplitCsvLine(line);
                EnsureLength(ref cells, Math.Max(diaryIdx, Math.Max(speakerIdx, textIdx)) + 1);

                bool isChoice = !string.IsNullOrWhiteSpace(cells[choiceIdx]);
                string diary = cells[diaryIdx].Trim();
                string speaker = speakerIdx >= 0 ? cells[speakerIdx].Trim() : "";
                string text = cells[textIdx].Trim();

                if (isChoice || string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(diary))
                {
                    if (!string.IsNullOrEmpty(diary)) kept++;
                    outLines.Add(line); // 原样保留
                    continue;
                }

                // 叙事节点 + 文本非空 + 当前无日记
                if (IsTransitional(text))
                {
                    skipped++;
                    outLines.Add(line); // 纯过渡，跳过
                    continue;
                }

                string generated = GenerateDiary(speaker, text);
                if (string.IsNullOrEmpty(generated))
                {
                    skipped++;
                    outLines.Add(line);
                    continue;
                }

                cells[diaryIdx] = generated;
                outLines.Add(JoinCsvLine(cells));
                filled++;
            }

            File.WriteAllText(path, string.Join(sep, outLines));
        }

        /// <summary>
        /// 按说话人模板 + 文本片段，生成 ≤15 字日记。返回 null 表示应跳过。
        /// </summary>
        private static string GenerateDiary(string speaker, string text)
        {
            string clean = Clean(text);
            if (clean.Length <= 1) return null;            // 纯标点/单字，无意义
            if (TransitionalTokens.Contains(clean)) return null;

            string prefix = PrefixFor(speaker);
            // 预算：前缀 + 片段 + 1 个省略号，总计 ≤15
            int budget = MaxDiaryLen - prefix.Length - 1;
            if (budget < 1) budget = 1;

            string snippet = clean.Length <= budget ? clean : clean.Substring(0, budget);
            string result = prefix + snippet;
            if (clean.Length > budget) result += "…";
            return result;
        }

        private static string PrefixFor(string speaker)
        {
            switch (speaker)
            {
                case "小满": return "今天听小满说，";
                case "老周": return "老周的话让我想起";
                case "小灯": return "小灯说，";
                case "阿萤": return "阿萤说，";
                case "执念藤": return "执念藤说，";
                case "主角": return "我说，";
                case "旁白": return "今天，";
                case "": return "今天，";
                default: return speaker + "说，";
            }
        }

        /// <summary>纯过渡词：一句话带过、不值得写进日记。</summary>
        private static readonly HashSet<string> TransitionalTokens = new HashSet<string>
        {
            "嗯", "啊", "哦", "唔", "哎", "唉", "好", "行", "对", "是", "呀", "哇", "咦",
            "嗯嗯", "啊啊", "好好", "是是", "沉默", "无语", "无言", "……", "....", ".", "！", "？",
        };

        private static bool IsTransitional(string text)
        {
            string clean = Clean(text);
            if (clean.Length <= 1) return true;
            return TransitionalTokens.Contains(clean);
        }

        /// <summary>
        /// 清洗文本：去掉首尾空白、引号、括号、标点，保留内部标点（读起来更自然）。
        /// 用于长度预算与片段截取。
        /// </summary>
        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = s.Trim();
            while (t.Length > 0 && IsQuote(t[0])) t = t.Substring(1);
            while (t.Length > 0 && IsQuote(t[t.Length - 1])) t = t.Substring(0, t.Length - 1);
            while (t.Length > 1 && (t[0] == '（' || t[0] == '(')) t = t.Substring(1);
            while (t.Length > 1 && (t[t.Length - 1] == '）' || t[t.Length - 1] == ')'))
                t = t.Substring(0, t.Length - 1);
            while (t.Length > 0 && IsEdgePunct(t[0])) t = t.Substring(1);
            while (t.Length > 0 && IsEdgePunct(t[t.Length - 1])) t = t.Substring(0, t.Length - 1);
            return t.Trim();
        }

        private static bool IsQuote(char c) =>
            c == '"' || c == '\'' || c == '“' || c == '”' || c == '‘' || c == '’';

        private static bool IsEdgePunct(char c) =>
            c == '。' || c == '，' || c == '！' || c == '？' || c == '、' ||
            c == '…' || c == '·' || c == '—' || c == '-' || c == '~' ||
            c == '!' || c == '?' || c == '.' || c == ',' || c == ':' || c == ';';

        private static void EnsureLength(ref List<string> cells, int need)
        {
            while (cells.Count < need) cells.Add("");
        }

        // ============ CSV 解析/序列化（与 CsvImporter 对称） ============

        private static List<string> SplitCsvLine(string line)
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
            return result;
        }

        private static string JoinCsvLine(List<string> cells)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < cells.Count; i++)
            {
                if (i > 0) sb.Append(',');
                string c = cells[i] ?? "";
                // 仅当含 ASCII 逗号/引号/换行时才加引号（全角逗号不影响 CSV 解析，无需引号）
                if (c.IndexOf(',') >= 0 || c.IndexOf('"') >= 0 ||
                    c.IndexOf('\n') >= 0 || c.IndexOf('\r') >= 0)
                {
                    sb.Append('"');
                    sb.Append(c.Replace("\"", "\"\""));
                    sb.Append('"');
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
