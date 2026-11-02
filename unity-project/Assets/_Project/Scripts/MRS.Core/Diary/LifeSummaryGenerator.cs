using System.Collections.Generic;
using System.Linq;
using MRS.Core.Save;
using UnityEngine;

namespace MRS.Core.Diary
{
    /// <summary>
    /// 日记生成器：把玩家在游戏里写下的所有日记，按天数顺序拼接成一篇长文——「你的一生」。
    /// 通关时由 DemoEndScreen 调用，作为情感收口。【P3.5】
    ///
    /// 【为什么是纯文本拼接，而不是模板引擎】
    /// 日记本身就是玩家自己的话。任何华丽的模板都会稀释「这是你写下的」的真实感。
    /// 直接按天罗列玩家写过的句子，比任何编剧写的结局都更像玩家自己。
    /// </summary>
    public static class LifeSummaryGenerator
    {
        /// <summary>
        /// 生成「你的一生」长文。空日记返回兜底文案（失败也是内容，见设计支柱：无惩罚）。
        /// </summary>
        public static string Build(SaveData save)
        {
            if (save?.diary == null || save.diary.Count == 0)
                return "你这一路，什么也没写下来。\n但有些东西，本来就不需要文字。";

            // 按天升序；同日保持写入顺序（IndexOf 保序；日记量很小，O(n^2) 可接受）
            var ordered = save.diary
                .Select((e, i) => new { e, i })
                .OrderBy(x => x.e.day)
                .ThenBy(x => x.i)
                .Select(x => x.e)
                .ToList();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("—— 你的一生 ——");
            sb.AppendLine();

            int lastDay = int.MinValue;
            foreach (var e in ordered)
            {
                if (e.day != lastDay)
                {
                    lastDay = e.day;
                    sb.AppendLine($"第 {e.day} 天");
                    sb.AppendLine();
                }

                string line = string.IsNullOrWhiteSpace(e.text)
                    ? "（这一天没有留下只字片语。）"
                    : e.text.Trim();
                sb.AppendLine("· " + line);
            }

            sb.AppendLine();
            sb.AppendLine($"你的日记一共 {ordered.Count} 句。这是你的故事。");
            return sb.ToString();
        }

        /// <summary>导出为纯文本文件（持久化目录），返回路径；失败时返回空串。</summary>
        public static string ExportToFile(SaveData save)
        {
            string text = Build(save);
            string path = System.IO.Path.Combine(Application.persistentDataPath, "life_summary.txt");
            try
            {
                System.IO.File.WriteAllText(path, text);
                return path;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Life] 导出「你的一生」失败：" + ex.Message);
                return string.Empty;
            }
        }
    }
}
