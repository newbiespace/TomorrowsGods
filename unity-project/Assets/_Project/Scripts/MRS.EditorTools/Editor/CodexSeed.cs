using UnityEditor;
using UnityEngine;
using MRS.Core.Codex;
using MRS.Core.Dialogue;
using MRS.EditorTools.Setup;

namespace MRS.EditorTools
{
    /// <summary>
    /// 图鉴种子生成器。【P3 · 一次性内容】
    ///
    /// 工程里此前没有任何 <see cref="CodexEntry"/> 资产，ch1 全部 <c>collectCodexId</c> 也为空——
    /// 所以即便手账 UI 做完，玩 ch1 也收集不到任何东西。本菜单幂等地产出：
    ///   · 5 条 CodexEntry 资产（1 个 NPC 的表层/真实/遗憾 + 2 条科普），放在 Resources/Codex；
    ///   · 把其中 3 条 id 接通 ch1 的 a04a / a07 / a10 节点（仅当 collectCodexId 为空时，不覆盖作者后续填写）。
    ///
    /// 真实章节能有上百分支，这里只是「让闭环开箱即玩」的最小演示内容；
    /// 其余条目由文案在 Inspector 里批量填，本脚本可重复执行、绝不重复创建。
    /// </summary>
    public static class CodexSeed
    {
        private const string CodexFolder = "Assets/_Project/Data/Resources/Codex";
        private const string GraphPath = "Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1.asset";

        [MenuItem("MRS/工程配置/生成图鉴种子条目", priority = 23)]
        public static void Generate()
        {
            SetupDialogueScene.EnsureFolder(CodexFolder);
            AssetDatabase.SaveAssets();

            int created = 0;
            created += CreateEntry("Codex_Ledger_LinSurface.asset", e =>
            {
                e.id = "codex_lin_surface";
                e.category = CodexCategory.Ledger;
                e.title = "林阿婆的表层愿望";
                e.body = "她说，最大的心愿是能再给孙女做一顿桂花糕。";
                e.npcId = "npc_lin";
                e.npcName = "林阿婆";
                e.ledgerKind = LedgerKind.SurfaceDream;
                e.unlockHint = "";
            });
            created += CreateEntry("Codex_Ledger_LinTrue.asset", e =>
            {
                e.id = "codex_lin_true";
                e.category = CodexCategory.Ledger;
                e.title = "林阿婆的真实梦想";
                e.body = "其实她真正想要的，是在自己还认得所有人的时候，好好说一次再见。";
                e.npcId = "npc_lin";
                e.npcName = "林阿婆";
                e.ledgerKind = LedgerKind.TrueDream;
                e.unlockHint = "与林阿婆完成共鸣对决后揭晓。";
            });
            created += CreateEntry("Codex_Ledger_LinRegret.asset", e =>
            {
                e.id = "codex_lin_regret";
                e.category = CodexCategory.Ledger;
                e.title = "林阿婆的遗憾";
                e.body = "那年冬天，她把孙女最爱的红围巾弄丢了，至今没敢告诉她。";
                e.npcId = "npc_lin";
                e.npcName = "林阿婆";
                e.ledgerKind = LedgerKind.Regret;
                e.unlockHint = "在映界触及她的遗憾后揭晓。";
            });
            created += CreateEntry("Codex_Note_Life_1.asset", e =>
            {
                e.id = "codex_note_life_1";
                e.category = CodexCategory.Note;
                e.title = "衰老与记忆";
                e.body = "海马体随年龄萎缩，记忆会先褪去最近的、再褪去最远的——" +
                         "所以老人常记得年少，却忘了早饭。";
                e.noteCategory = NoteCategory.Life;
                e.unlockHint = "";
            });
            created += CreateEntry("Codex_Note_Animal_1.asset", e =>
            {
                e.id = "codex_note_animal_1";
                e.category = CodexCategory.Note;
                e.title = "渡鸦的礼物";
                e.body = "渡鸦会把闪亮的东西藏起来当‘礼物’。它们能记住上百个藏食点长达数月。";
                e.noteCategory = NoteCategory.Animal;
                e.unlockHint = "";
            });

            int wired = WireChapterOne();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "图鉴种子已生成",
                $"新创建条目：{created} 条（已存在则跳过）\n" +
                $"接通 ch1 节点：{wired} 个\n\n" +
                "资产位置：Assets/_Project/Data/Resources/Codex\n\n" +
                "现在重新执行一次『创建灰盒测试场景』（手账 UI 会随场景一起装配），\n" +
                "进入游戏后按 Tab 即可翻看手账。",
                "好");
        }

        private static int CreateEntry(string fileName, System.Action<CodexEntry> configure)
        {
            string path = $"{CodexFolder}/{fileName}";
            var existing = AssetDatabase.LoadAssetAtPath<CodexEntry>(path);
            if (existing != null) return 0;

            var entry = ScriptableObject.CreateInstance<CodexEntry>();
            configure(entry);
            if (string.IsNullOrWhiteSpace(entry.id))
                entry.id = System.IO.Path.GetFileNameWithoutExtension(fileName);

            AssetDatabase.CreateAsset(entry, path);
            return 1;
        }

        /// <summary>把种子 id 接通 ch1 的若干节点。仅当节点 collectCodexId 为空时写入，避免覆盖作者内容。</summary>
        private static int WireChapterOne()
        {
            var graph = AssetDatabase.LoadAssetAtPath<MRS.Core.Dialogue.DialogueGraph>(GraphPath);
            if (graph == null)
            {
                Debug.LogWarning($"[CodexSeed] 没找到 {GraphPath}，跳过 ch1 接通。");
                return 0;
            }

            var map = new System.Collections.Generic.Dictionary<string, string>
            {
                { "a04a", "codex_lin_surface" },
                { "a07", "codex_note_life_1" },
                { "a10", "codex_note_animal_1" },
            };

            int wired = 0;
            bool changed = false;
            foreach (var kv in map)
            {
                var node = graph.GetNode(kv.Key);
                if (node == null)
                {
                    Debug.LogWarning($"[CodexSeed] ch1 节点 {kv.Key} 不存在，跳过接通。");
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(node.collectCodexId)) continue; // 不覆盖
                node.collectCodexId = kv.Value;
                changed = true;
                wired++;
            }

            if (changed)
            {
                EditorUtility.SetDirty(graph);
                AssetDatabase.SaveAssets();
            }
            return wired;
        }
    }
}
