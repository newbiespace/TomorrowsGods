using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using MRS.Core.Chapter;
using MRS.Core.World;

// 【命名空间必须是 MRS.EditorTools.Setup，不能写成 MRS.EditorTools.Editor.Setup】
// 后者会凭空造出一个叫 MRS.EditorTools.Editor 的子命名空间，
// 于是整个 MRS.EditorTools 命名空间里的 "Editor" 这个名字全部被它遮蔽 ——
// 任何 `: Editor` 的自定义检查器都会报 CS0118 "'Editor' is a namespace but is used like a type"。
// 这个坑在本工程踩过两次，改动命名空间前务必确认没有制造新的遮蔽层。
namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 第一章流程配置资产的生成与装配。
    ///
    /// 【这次交付的是"数据结构 + 被第 1 章填满的实例"，不是通用抽象】
    /// 抽象应当从两个以上具体案例中提炼。目前只有第 1 章一个样本，所以本文件的价值是
    /// **实证这套结构能完整表达 ch1 的每一步**。第 2 章进来时若不够用，
    /// 扩展是加字段的增量，不会推翻这里配好的内容。
    /// </summary>
    internal static class SetupChapterSequence
    {
        private const string MenuRoot = "MRS/工具/";
        private const string Dir = "Assets/_Project/Data/Resources/Chapter";

        /// <summary>放在 Resources 下：Inspector 引用万一丢失，运行时能自愈。</summary>
        public const string AssetPath = Dir + "/ch1.asset";

        /// <summary>序章 ch0 流程配置。chapterId=ch0，AssetProvider 按该 address 自动索引。</summary>
        public const string PrologueAssetPath = Dir + "/ch0.asset";

        [MenuItem(MenuRoot + "生成第 1 章流程配置资产", priority = 1050)]
        public static void CreateMenu()
        {
            var asset = Build();
            if (asset == null) return;

            var issues = asset.Validate();
            if (issues.Count > 0)
            {
                Debug.LogError("[Setup] 第 1 章流程配置自检未通过：\n· " + string.Join("\n· ", issues));
                EditorUtility.DisplayDialog(
                    "流程配置自检未通过",
                    "配置已生成，但存在以下问题：\n\n· " + string.Join("\n· ", issues),
                    "知道了");
                return;
            }

            EditorUtility.FocusProjectWindow();
            Selection.activeObject = asset;

            Debug.Log(
                $"[Setup] 第 1 章流程配置：{AssetPath}\n" +
                "七个阶段：\n" +
                "  surface_chat     现实对话 → 映界\n" +
                "  reflectia        映界寻入口 → 进入碎片世界\n" +
                "  fragment         碎片内对决 → 胜利开门\n" +
                "  fragment_c_dialogue 共鸣胜利后 → C 段对话\n" +
                "  fragment_cleared 回到现实 → 时间跳跃\n" +
                "  ending           传送猪圈 → 收尾对话\n" +
                "  finale           通关 Toast → 存档 → 感谢屏\n\n" +
                "改流程不用改代码：直接编辑这份资产即可。");

            EditorUtility.DisplayDialog(
                "第 1 章流程配置已生成",
                "路径：Assets/_Project/Data/Resources/Chapter/ch1.asset\n\n" +
                "流程线（七个阶段）：\n" +
                "1. 去后山看看小满　→ 对话结束\n" +
                "2. 寻找碎片入口　　→ 进入碎片世界\n" +
                "3. 面对执念　　　　→ 共鸣对决胜利（失败不推进，可重来）\n" +
                "4. 碎片世界对话　　→ 共鸣胜利后播出 C 段（e2′）\n" +
                "5. 时间跳跃　　　　→「第二天清晨」\n" +
                "6. 猪圈收尾　　　　→ 播「明天见」\n" +
                "7. 通关　　　　　　→ Toast + 存档 + 感谢屏\n\n" +
                "今后调整主线只需改这份资产，Chapter1Director 不用动。",
                "知道了");
        }

        /// <summary>确保资产存在并填好第一章流程。幂等：已存在则覆盖内容（保留引用）。</summary>
        internal static ChapterSequenceConfig Build()
        {
            EnsureFolder();

            var asset = AssetDatabase.LoadAssetAtPath<ChapterSequenceConfig>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ChapterSequenceConfig>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            FillChapter1(asset);

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(Dir)) return;

            // 逐级创建，避免 Resources 目录本身也不存在时 AssetDatabase.CreateFolder 失败
            var current = "Assets";
            foreach (var part in Dir.Split('/'))
            {
                if (part == "Assets") continue;
                var next = current + "/" + part;
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, part);
                current = next;
            }
        }

        // ============================================================
        //  第 1 章流程线（与 Chapter1Director 的原硬编码行为逐条等价）
        //
        //  【覆盖式写法：这里是流程内容的真源】
        //  本方法把 `c.steps` 整个换成新列表，`Build()` 对已存在的资产同样调用它。
        //  因此**任何只在 ch1.asset 上做的手改，下次点「生成第 1 章流程配置资产」都会被冲掉**，
        //  新字段也不例外：字段值要落在这里，资产只是它的实例化结果。
        //  今后要改流程线（含切换日的 dialogueGraphAddress）请改这里，别只改 Inspector。
        // ============================================================

        private static void FillChapter1(ChapterSequenceConfig c)
        {
            c.chapterId = "ch1";
            c.displayName = "第 1 章 · 小猪的新房";

            c.timeJumpTotal = 4.0f;
            c.timeJumpFadeRatio = 0.35f;
            c.timeJumpTitle = "第二天清晨";
            c.timeJumpAmbient = null;

            c.showEndScreen = true;
            c.endScreenDelay = 2.6f;

            c.steps = new List<ChapterStepConfig>
            {
                // ---- 1. 现实便利店：和小满说话，说完了世界才沉下去 ----
                new ChapterStepConfig
                {
                    stepId = "surface_chat",
                    scene = ChapterSceneFilter.LayerWorld,
                    onEnter = new ChapterStepActions
                    {
                        setObjective = true,
                        objectiveText = "去后山看看小满",
                        // 先锁住碎片入口：没聊过就跳进碎片世界，玩家会不知道自己在干什么
                        setFragmentEntry = true,
                        fragmentEntryEnabled = false,
                    },
                    // 完成瞬间才提示"睡着了"——放在 onEnter 会导致每次重载场景都弹一次
                    onComplete = new ChapterStepActions
                    {
                        showToast = true,
                        toastText = "你伏在柜台上睡着了，世界沉入映界……",
                        toastDuration = 2.2f,
                    },
                    trigger = ChapterTriggerKind.DialogueEnded,
                    nextStepId = "reflectia",
                },

                // ---- 2. 映界：入口放行，走到入口按 E 缩小穿越 ----
                new ChapterStepConfig
                {
                    stepId = "reflectia",
                    scene = ChapterSceneFilter.LayerWorld,
                    onEnter = new ChapterStepActions
                    {
                        setObjective = true,
                        objectiveText = "寻找碎片入口",
                        setFragmentEntry = true,
                        fragmentEntryEnabled = true,
                        // 带过渡演出地切层（layerImmediate = false）
                        setLayer = true,
                        layerValue = (int)WorldLayer.Reflectia,
                        layerImmediate = false,
                        advanceDay = true,
                    },
                    // 本阶段没有"在这里完成"的条件：它的完成条件是玩家进了碎片世界。
                    // 这就是 EnteredScene 的用途——跨场景交接。
                    trigger = ChapterTriggerKind.EnteredScene,
                    triggerScene = ChapterSceneFilter.FragmentWorld,
                    nextStepId = "fragment",
                },

                // ---- 3. 碎片世界：打赢执念才开门 ----
                new ChapterStepConfig
                {
                    stepId = "fragment",
                    scene = ChapterSceneFilter.FragmentWorld,
                    onEnter = new ChapterStepActions
                    {
                        setObjective = true,
                        objectiveText = "面对执念",
                        setFragmentExit = true,
                        fragmentExitEnabled = false,
                    },
                    onComplete = new ChapterStepActions
                    {
                        setFragmentExit = true,
                        fragmentExitEnabled = true,
                        showToast = true,
                        toastText = "心结消解，归途之门在身后开启。",
                        toastDuration = 2.2f,
                    },
                    // 失败（梦境崩塌）不推进：玩家原地重来，无惩罚
                    trigger = ChapterTriggerKind.ResonanceWon,
                    nextStepId = "fragment_c_dialogue",
                },

                // ---- 4. 碎片世界的 C 段对话（e2′ / 2026-11-09）：共鸣胜利后播出 ----
                // 结构与 ending 步同构：trigger=None + startDialogue（hasAsync → :210 不直推），
                // 推进只靠 onComplete 自证来源回调。不能把 startDialogue 塞进 fragment 步：
                // ResonanceWon 胜利瞬间 Advance 同步执行，与 onEnter 起播时序错位且双推进源
                // 会在跨步时重入（_advanced 每进新步就复位）—— 调研结论见 12 号文档。
                new ChapterStepConfig
                {
                    stepId = "fragment_c_dialogue",
                    scene = ChapterSceneFilter.FragmentWorld,
                    onEnter = new ChapterStepActions
                    {
                        startDialogue = true,
                        dialogueNodeId = "c01",
                        // 必须写死图地址，不能留空（同 ending 步的理由）：留空 = 用 DialogueRunner
                        // 的默认图，c01 不在默认图命名空间 → `GoTo` 打「找不到节点」并静默 End。
                        dialogueGraphAddress = "game/dialogue/ch1_c_fragment",
                    },
                    trigger = ChapterTriggerKind.None, // 由对话结束回调推进
                    nextStepId = "fragment_cleared",
                },

                // ---- 5. 回到现实：立刻复位层 + 播时间跳跃 ----
                // 注意 scene 必须是 LayerWorld：这些动作在碎片世界内部执行会掀翻表现层。
                new ChapterStepConfig
                {
                    stepId = "fragment_cleared",
                    scene = ChapterSceneFilter.LayerWorld,
                    onEnter = new ChapterStepActions
                    {
                        // WorldStateDirector 常驻，仍停在映界；这里即时复位，不演过渡
                        setLayer = true,
                        layerValue = (int)WorldLayer.Surface,
                        layerImmediate = true,
                        playTimeJump = true,
                    },
                    trigger = ChapterTriggerKind.None, // 过场放完就走
                    nextStepId = "ending",
                },

                // ---- 6. 猪圈的清晨 ----
                new ChapterStepConfig
                {
                    stepId = "ending",
                    scene = ChapterSceneFilter.LayerWorld,
                    onEnter = new ChapterStepActions
                    {
                        teleportToAnchor = true,
                        anchorId = "pigsty",
                        startDialogue = true,
                        dialogueNodeId = "f01",
                        // 必须写死图地址，不能留空：留空 = 用 DialogueRunner 的默认图，
                        // 而默认图自 3b-1 起已是本场景的场景图（ch1_s1_shop_night），
                        // f01 不在那张图里 → `GoTo` 打「找不到节点」并静默 `End()`，
                        // 章节结尾整段消失且不算错误。
                        // 【方案甲 / 2026-11-09】f01 已迁到独立收尾图 ch1_ending，此处随之改指；
                        // 巨图里的 f01/f29/ch1_to_ch2 旧节点保留作对照，不随本次迁移删除。
                        dialogueGraphAddress = "game/dialogue/ch1_ending",
                        advanceDay = true,
                    },
                    trigger = ChapterTriggerKind.None, // 由对话结束回调推进
                    nextStepId = "finale",
                },

                // ---- 7. 通关：Toast 是这一章的句号，读完再落感谢屏 ----
                new ChapterStepConfig
                {
                    stepId = "finale",
                    scene = ChapterSceneFilter.LayerWorld,
                    onEnter = new ChapterStepActions
                    {
                        showToast = true,
                        toastText = "第 1 章《小猪的新房》· 完",
                        toastDuration = 3f,
                        clearObjective = true,
                        autoSave = true,
                        showEndScreen = true,
                    },
                    trigger = ChapterTriggerKind.None,
                    nextStepId = "", // 终态
                },
            };
        }

        // ============================================================
        //  序章 ch0 流程线（独立序列，不并入 ch1 七步链）
        //
        //  三步对应序章三幕：返乡到镇 / 便利店 / 离体初见映界。
        //  与 ch1 一样采用"覆盖式写法"：FillChapter0 是内容真源，
        //  任何只在 ch0.asset Inspector 上手改的值下次生成都会被冲掉。
        // ============================================================

        [MenuItem(MenuRoot + "生成序章流程配置资产", priority = 1051)]
        public static void CreatePrologueMenu()
        {
            var asset = BuildPrologue();
            if (asset == null) return;

            var issues = asset.Validate();
            if (issues.Count > 0)
            {
                Debug.LogError("[Setup] 序章流程配置自检未通过：\n· " + string.Join("\n· ", issues));
                EditorUtility.DisplayDialog(
                    "流程配置自检未通过",
                    "配置已生成，但存在以下问题：\n\n· " + string.Join("\n· ", issues),
                    "知道了");
                return;
            }

            EditorUtility.FocusProjectWindow();
            Selection.activeObject = asset;
            Debug.Log($"[Setup] 序章流程配置：{PrologueAssetPath}（3 步：prologue_arrive → prologue_shop → prologue_reflectia）");
        }

        /// <summary>确保序章资产存在并填好流程，幂等覆盖。batchmode 也可直接调用（无对话框）。</summary>
        public static ChapterSequenceConfig BuildPrologue()
        {
            EnsureFolder();

            var asset = AssetDatabase.LoadAssetAtPath<ChapterSequenceConfig>(PrologueAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ChapterSequenceConfig>();
                AssetDatabase.CreateAsset(asset, PrologueAssetPath);
            }

            FillChapter0(asset);

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static void FillChapter0(ChapterSequenceConfig c)
        {
            c.chapterId = "ch0";
            c.displayName = "序章 · 回来的人";

            // 序章引子：无时间跳跃过场、无结尾感谢屏、不自动存档。
            // （autoSave 是 ChapterStepActions 的逐阶段字段，三步均不勾选 = 不自动存档。）
            c.timeJumpTitle = "";
            c.timeJumpAmbient = null;
            c.showEndScreen = false;

            c.steps = new List<ChapterStepConfig>
            {
                // ---- 幕① 返乡到镇：p01 起播 ----
                new ChapterStepConfig
                {
                    stepId = "prologue_arrive",
                    scene = ChapterSceneFilter.Any,
                    onEnter = new ChapterStepActions
                    {
                        startDialogue = true,
                        dialogueNodeId = "p01",
                        dialogueGraphAddress = "game/dialogue/prologue",
                    },
                    trigger = ChapterTriggerKind.None, // 由对话结束回调推进
                    nextStepId = "prologue_shop",
                },

                // ---- 幕② 便利店：p30 ----
                new ChapterStepConfig
                {
                    stepId = "prologue_shop",
                    scene = ChapterSceneFilter.Any,
                    onEnter = new ChapterStepActions
                    {
                        startDialogue = true,
                        dialogueNodeId = "p30",
                        dialogueGraphAddress = "game/dialogue/prologue",
                    },
                    trigger = ChapterTriggerKind.None, // 由对话结束回调推进
                    nextStepId = "prologue_reflectia",
                },

                // ---- 幕③ 离体初见映界：切到映界层 + p60 ----
                new ChapterStepConfig
                {
                    stepId = "prologue_reflectia",
                    scene = ChapterSceneFilter.Any,
                    onEnter = new ChapterStepActions
                    {
                        setLayer = true,
                        layerValue = (int)WorldLayer.Reflectia, // 1
                        startDialogue = true,
                        dialogueNodeId = "p60",
                        dialogueGraphAddress = "game/dialogue/prologue",
                    },
                    trigger = ChapterTriggerKind.None, // 由对话结束回调推进
                    nextStepId = "", // 终态
                },
            };
        }
    }
}
