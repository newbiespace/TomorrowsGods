using System;
using System.Collections.Generic;
using MRS.Core.Assets;
using UnityEngine;

namespace MRS.Core.Chapter
{
    /// <summary>
    /// 章节流程在哪些场景里执行动作。
    ///
    /// 【为什么需要它，而不是只靠"组件在不在"】
    /// 大多数编排动作天然幂等：场景里没有碎片入口，锁它就什么都不做——这已经能覆盖
    /// 大部分跨场景复用。但**切层是个例外**：WorldStateDirector 是常驻单例，碎片世界里
    /// 也存在。若无场景过滤，"回到现实"这个动作会在碎片世界内部把表现层掀翻，
    /// 而它看上去完全合法。所以必须有一个显式的场景维度。
    ///
    /// 【判定方式】
    /// 用"场景里是否存在碎片出口"区分，而不是场景名字符串——重命名场景不会让配置失效。
    /// </summary>
    public enum ChapterSceneFilter
    {
        Any = 0,
        LayerWorld = 1,
        FragmentWorld = 2,
    }

    /// <summary>
    /// 一个阶段怎样算"完成"。
    ///
    /// 【哪些属于引擎能力，哪些属于章节内容】
    /// 触发器是**引擎能力**（任何时候都通用的事件源），枚举成员可以先于章节内容实现，
    /// 不会返工；而步骤的编排顺序是**章节内容**，必须由真实章节验证。
    /// 这正是本次只做配置结构、不做通用抽象的原因。
    /// </summary>
    public enum ChapterTriggerKind
    {
        /// <summary>终态：不推进。动作执行完就停在这里。</summary>
        None = 0,

        /// <summary>本场景的对话结束。</summary>
        DialogueEnded = 1,

        /// <summary>本场景的共鸣对决胜利（失败不推进，玩家可重来）。</summary>
        ResonanceWon = 2,

        /// <summary>
        /// 玩家进入了某类场景。用于跨场景交接：本步骤的动作不在这个场景执行，
        /// 但"到达这里"本身就是它的完成条件。
        /// </summary>
        EnteredScene = 3,

        /// <summary>由外部代码显式调用 <c>Chapter1Director.Advance()</c> 推进。</summary>
        Manual = 4,
    }

    /// <summary>
    /// 一组编排动作。全部是"声明式意图"：目标不存在时静默跳过，绝不报错中断流程。
    ///
    /// 【为什么用"开关 + 参数"而不是通用 kind+object 槽位】
    /// 通用槽位（<c>kind</c> + <c>stringParam/floatParam/intParam</c>）表达力强，但在
    /// Inspector 里会退化成三个看不出用途的裸字段，配错时没有任何提示。
    /// 开关式写法的代价是"新增动作要加字段"，而这个代价是**向后兼容的增量**：
    /// 旧资产的新字段取默认值，不会失效。可读性优先。
    /// </summary>
    [Serializable]
    public class ChapterStepActions
    {
        [Header("目标追踪")]
        public bool setObjective;
        [Tooltip("追踪条文案。留空等于清空。")]
        public string objectiveText = "";
        [Tooltip("目标文案的本地化 Key。留空或查表失败时显示 objectiveText 原文，不改变流程逻辑。")]
        public string objectiveLocKey = "";
        public bool clearObjective;

        [Header("门控")]
        public bool setFragmentEntry;
        public bool fragmentEntryEnabled;
        public bool setFragmentExit;
        public bool fragmentExitEnabled;

        [Header("切层")]
        public bool setLayer;
        [Tooltip("0 = 现实 Surface，1 = 映界 Reflectia。存 int 而非枚举，避免枚举值变动破坏资产。")]
        public int layerValue;
        [Tooltip("true = 立即生效（不演过渡）；false = 播放过渡演出。")]
        public bool layerImmediate;

        [Header("位置与剧情")]
        public bool teleportToAnchor;
        [Tooltip("场景锚点 id。位置属于场景不属于剧情，写死坐标迟早穿帮。")]
        public string anchorId = "";

        public bool startDialogue;
        public string dialogueNodeId = "";

        [Tooltip("起始对话图的 address（例：game/dialogue/ch1_s1_shop_night）。" +
                 "留空 = 沿用 DialogueRunner 的默认图，行为与本字段加入前完全一致；" +
                 "非空 = 按地址进图，节点 id 在**那张图**里查。切换日用它把流程从巨图指向场景图。")]
        public string dialogueGraphAddress = "";

        [Header("演出")]
        public bool playTimeJump;

        public bool showToast;
        public string toastText = "";
        [Tooltip("Toast 文案的本地化 Key。留空或查表失败时显示 toastText 原文，显示时长不受影响。")]
        public string toastLocKey = "";
        public float toastDuration = 2.2f;

        public bool autoSave;

        public bool showEndScreen;

        [Tooltip("勾选表示「进入本阶段即新的一天」：Chapter1Director 据此把游戏天数 +1。日记按天分页依赖它（P3.5）。")]
        public bool advanceDay;

        /// <summary>是否存在"结束时间不确定"的动作。有异步动作时不能立刻推进下一步。</summary>
        public bool HasAsync => playTimeJump || startDialogue || showEndScreen;
    }

    /// <summary>章节流程中的一个阶段。</summary>
    [Serializable]
    public class ChapterStepConfig
    {
        [Tooltip("阶段 id。全局唯一，nextStepId 引用它。")]
        public string stepId = "";

        [Tooltip("onEnter 动作在哪些场景执行。")]
        public ChapterSceneFilter scene = ChapterSceneFilter.Any;

        [Header("进入本阶段时执行")]
        [Tooltip("幂等：每次进入该阶段、以及跨场景重新接管时都会执行。")]
        public ChapterStepActions onEnter = new ChapterStepActions();

        [Header("完成本阶段瞬间执行")]
        [Tooltip("一次性：只在推进的那一刻于当前场景执行。只支持同步动作。")]
        public ChapterStepActions onComplete = new ChapterStepActions();

        [Header("完成条件与跳转")]
        public ChapterTriggerKind trigger = ChapterTriggerKind.None;

        [Tooltip("仅 EnteredScene 有效：进入哪类场景算完成。")]
        public ChapterSceneFilter triggerScene = ChapterSceneFilter.Any;

        [Tooltip("下一阶段的 stepId。留空表示终态。")]
        public string nextStepId = "";
    }

    /// <summary>
    /// 章节流程配置。一份资产 = 一章的完整流程线。
    ///
    /// 【这次只做结构，不做通用抽象】
    /// 抽象应当从两个以上具体案例中提炼。目前只有第 1 章一个样本，所以本次交付的是
    /// **数据结构 + 用第 1 章填满它**——验证的是"这套结构能不能表达 ch1"，有实证。
    /// 第 2 章进来时若不够用，扩展是加字段的增量，不会推翻已有配置。
    /// </summary>
    [CreateAssetMenu(menuName = "MRS/章节流程配置", fileName = "chapter_sequence")]
    public class ChapterSequenceConfig : ScriptableObject, IAddressableAsset
    {
        [Header("身份")]
        [Tooltip("写入存档的章节 id，也是本配置的索引键。")]
        public string chapterId = "ch1";

        /// <summary><see cref="IAddressableAsset"/> 桥接：章节流程 address 即 chapterId。</summary>
        public string AssetAddress => chapterId;

        public string displayName = "第 1 章 · 小猪的新房";

        [Header("时间跳跃过场")]
        [Tooltip("过场总时长（秒）：淡入 + 停留 + 淡出。")]
        [Min(0.5f)] public float timeJumpTotal = 4.0f;

        [Tooltip("淡入 / 淡出各占总时长的比例（0~0.45）。")]
        [Range(0f, 0.45f)] public float timeJumpFadeRatio = 0.35f;

        public string timeJumpTitle = "第二天清晨";

        [Tooltip("过场标题的本地化 Key。留空或查表失败时显示 timeJumpTitle 原文。")]
        public string timeJumpTitleLocKey = "";

        [Tooltip("可选的过场环境音。留空则只做视觉过场。")]
        public AudioClip timeJumpAmbient;

        [Header("Demo 收屏")]
        public bool showEndScreen = true;

        [Tooltip("通关 Toast 之后隔多久弹感谢屏。太短盖住 Toast，太长玩家已关窗。")]
        [Min(0f)] public float endScreenDelay = 2.6f;

        [Header("流程")]
        [Tooltip("第一个阶段即流程起点。")]
        public List<ChapterStepConfig> steps = new List<ChapterStepConfig>();

        public ChapterStepConfig FirstStep => steps != null && steps.Count > 0 ? steps[0] : null;

        public ChapterStepConfig FindStep(string stepId)
        {
            if (steps == null || string.IsNullOrEmpty(stepId)) return null;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s != null && string.Equals(s.stepId, stepId, StringComparison.Ordinal)) return s;
            }
            return null;
        }

        /// <summary>
        /// 自检：第 2 章配错时能立刻知道，而不是玩到一半发现流程断了。
        /// 只报问题不改数据——编辑器菜单里调用，构建前也会跑一次。
        /// </summary>
        public List<string> Validate()
        {
            var issues = new List<string>();
            if (steps == null || steps.Count == 0)
            {
                issues.Add("流程为空：至少要有一个阶段。");
                return issues;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in steps)
            {
                if (s == null) { issues.Add("存在 null 阶段。"); continue; }
                if (string.IsNullOrWhiteSpace(s.stepId))
                {
                    issues.Add("存在没有 stepId 的阶段。");
                    continue;
                }
                if (!ids.Add(s.stepId))
                    issues.Add($"stepId 重复：\"{s.stepId}\"。跳转会指向错误的那一个。");
            }

            foreach (var s in steps)
            {
                if (s == null || string.IsNullOrWhiteSpace(s.stepId)) continue;
                if (string.IsNullOrWhiteSpace(s.nextStepId)) continue;
                if (!ids.Contains(s.nextStepId))
                    issues.Add($"阶段 \"{s.stepId}\" 的 nextStepId \"{s.nextStepId}\" 不存在。");
            }

            foreach (var s in steps)
            {
                if (s == null) continue;
                if (s.trigger == ChapterTriggerKind.EnteredScene && s.scene == s.triggerScene)
                {
                    issues.Add(
                        $"阶段 \"{s.stepId}\" 的 scene 与 triggerScene 相同（{s.scene}）：" +
                        "一到场景就会立刻完成，onEnter 动作来不及执行。EnteredScene 用于跨场景交接。");
                }
                if (s.onComplete != null && s.onComplete.HasAsync)
                    issues.Add($"阶段 \"{s.stepId}\" 的 onComplete 含异步动作，不受支持（只处理同步）。");
            }

            return issues;
        }
    }
}
