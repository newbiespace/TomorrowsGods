using System;
using System.Collections.Generic;
using MRS.Core.Assets;
using MRS.Core.Clock;
using UnityEngine;

namespace MRS.Core.Dialogue
{
    /// <summary>
    /// 【方案 A 显式身份】节点在编辑器里的身份。
    /// 取代「地址非空即跳转」的派生判定 —— 让一个还没填地址的跳转节点也能被识别成跳转节点
    /// （并显示「未配置目标地址」警告），而不是退化成普通节点。
    /// </summary>
    public enum NodeKind
    {
        /// <summary>普通台词节点（默认）。可带正文 + 选项 + 图鉴，按本图内流程推进。</summary>
        Talk,
        /// <summary>跨文件跳转节点（T-03）。推进到这里切到另一张对话图。</summary>
        Jump,
        /// <summary>图鉴节点（T-02）。以「添加图鉴节点」明确创建，正文留空、只埋图鉴 id。</summary>
        Collect
    }

    /// <summary>对话节点基类。运行时由 DialogueRunner 解释执行。</summary>
    [Serializable]
    public class DialogueNode
    {
        public string nodeId;
        public string speaker;
        public string text;
        public string portraitId;

        /// <summary>
        /// 【L10N 试点】本地化 Key（可空）。非空时展示文本经 <see cref="MRS.Core.L.Get"/> 查
        /// String Table；为空（全部旧资产默认如此）时直接用 <see cref="text"/> 中文原文，行为不变。
        /// 只影响「显示什么」，不影响剧情逻辑：条件、speaker 判断、日记与存档仍用原始字符串。
        /// </summary>
        public string locKey;

        /// <summary>
        /// 线性续接节点 id。当本节点**没有任何选项**时，玩家点击「继续」会跳到这里。
        /// 这是为长段旁白/记忆回放服务的：脚本里大量连续气泡不应每个都做成选择。
        /// 为空则对话在本节点结束后终止。
        /// </summary>
        public string nextNodeId;

        /// <summary>
        /// 【T-03 跨文件跳转】目标图的 address，例：game/dialogue/ch2_open。
        /// 非空 = 本节点是跳转节点：推进到这里时切到另一张对话图（跨章 / 跨场景叙事）。
        /// 为空 = 本图内推进（nextNodeId / choices）—— 老数据全部留空，行为完全不变。
        ///
        /// 【为什么存 address 字符串，而不是直接持有 DialogueGraph 引用】
        /// 90-技术规范/04 §1 强制：引用必须走字符串 address，严禁 GUID / 工程路径 / Resources.Load。
        /// 直接持有资产引用会在资源移动、重导入、合并冲突时断链，且 Mod 无法扩展。
        /// </summary>
        public string jumpToGraphAddress;

        /// <summary>
        /// 【T-03】目标图内的入口节点 id。
        /// 留空则用目标图的 defaultStartNodeId（再留空则取其第一个有效节点）。
        /// </summary>
        public string jumpToNodeId;

        /// <summary>本节点是否是跨文件跳转节点（运行时语义：有地址才真能跳）。</summary>
        public bool IsJumpNode => !string.IsNullOrWhiteSpace(jumpToGraphAddress);

        /// <summary>
        /// 【方案 A 显式身份】节点在编辑器里的身份。取代「地址非空即跳转」的派生判定，
        /// 让一个还没填地址的跳转节点也能被识别成跳转节点（并显示「未配置目标地址」警告），
        /// 而不是退化成普通节点。默认 <see cref="NodeKind.Talk"/>，旧资产反序列化后该字段为空即 Talk，零迁移。
        /// </summary>
        public NodeKind nodeKind = NodeKind.Talk;

        /// <summary>
        /// 视图选择用的有效身份：新版以 <see cref="nodeKind"/> 为准；
        /// 旧资产（<see cref="nodeKind"/> 默认 Talk）若已填跨图地址，按遗留规则仍视为跳转节点，
        /// 保证 ch1 等历史数据打开即正确显示，无需迁移。
        /// </summary>
        public NodeKind EffectiveKind
        {
            get
            {
                if (nodeKind != NodeKind.Talk) return nodeKind;
                if (!string.IsNullOrWhiteSpace(jumpToGraphAddress)) return NodeKind.Jump;
                return NodeKind.Talk;
            }
        }

        /// <summary>
        /// 【T-02 图鉴收集】本节点埋的图鉴条目 id，例：<c>codex_plant_dandelion</c>。
        /// 非空 = 玩家推进到本节点时，该条目被写进存档的 <c>unlockedCodex</c>。
        /// 为空 = 普通节点，行为与老数据一字不变。
        ///
        /// 【为什么只存 id 字符串】
        /// 90-技术规范/01 §5.5 存档硬纪律：存 id 而非对象引用 ——
        /// 美术重做图鉴资产、条目改名换图，都不会让老存档失效。
        ///
        /// 【为什么放在节点上而不是单独建一类节点】
        /// 与 T-03 的跳转字段同理：数据层不新增类型，老资产反序列化后该字段为空，
        /// 走原有分支，无需迁移。「埋图鉴」是任意台词节点都能带的一个属性，
        /// 而不是一种排他身份 —— 一句话既能是剧情，也能顺手给出一条图鉴。
        /// </summary>
        public string collectCodexId;

        /// <summary>本节点是否埋了图鉴条目。</summary>
        public bool IsCollectNode => !string.IsNullOrWhiteSpace(collectCodexId);

        /// <summary>
        /// 【P3.5 日记系统】节点级日记文本。非空时，玩家推进到本节点即写入「你的一生」。
        /// 用于没有玩家选项的叙事高光（小满给猪改名、老周的话、明天见 等）——
        /// 这些时刻无法靠 DialogueChoice.diaryNote 记录，只能靠节点级写入。
        /// 与 choices[].diaryNote 互补，二者最终都走 <see cref="DialogueRunner"/> 的同一种日记写入。
        /// CSV 中由「非选项行」的 diaryNote 列填充（见 CsvImporter）。
        /// </summary>
        public string diaryNote;

        /// <summary>选择项。为空则为普通台词节点（靠 nextNodeId 续接）。</summary>
        public List<DialogueChoice> choices;
    }

    [Serializable]
    public class DialogueChoice
    {
        public string text;

        /// <summary>选择后跳转的节点 id。</summary>
        public string nextNodeId;

        /// <summary>
        /// 【T-03 跨文件跳转】选择后要跳到的**另一张对话图**的 address。
        /// 非空时优先于 nextNodeId —— 「选了就跳章」这类分支靠它表达。
        /// 与节点级 jumpToGraphAddress 共用同一套解析逻辑，语义一致。
        /// </summary>
        public string jumpToGraphAddress;

        /// <summary>【T-03】目标图内的入口节点 id。留空则用目标图默认入口。</summary>
        public string jumpToNodeId;

        /// <summary>
        /// 条件表达式（极简语法，由 HeartDimensions 校验）。
        /// 格式：维度:符号:值，符号为 lt/le/gt/ge/eq/ne
        /// 例：courage:ge:20
        /// 为空则始终可选。
        /// </summary>
        public string condition;

        /// <summary>选择后要写入的日记文本（可为空）。</summary>
        public string diaryNote;

        /// <summary>
        /// 选择后要增加的五维属性（极简语法，与 condition 共用维度表）。
        /// 格式：维度:+值 或 维度:-值，例如 childlike:+2。
        /// 为空则不增加。由 DialogueRunner.ApplyReward 在运行时写入存档。
        /// </summary>
        public string rewardDimension;

        /// <summary>奖励数值（正为增加，负为减少）。</summary>
        public int rewardAmount;

        /// <summary>
        /// 【T-02 图鉴收集】选择本项后解锁的图鉴条目 id。
        /// 与节点级 <c>collectCodexId</c> 共用同一套写入逻辑：
        /// 「你蹲下来仔细看那朵野花」→ 解锁蒲公英条目，这类叙事后果靠它表达。
        /// 非空即写入存档 <c>unlockedCodex</c>，为空则无副作用。
        /// </summary>
        public string collectCodexId;
    }

    /// <summary>
    /// 对话图寻址器。跨文件跳转只认「address 字符串」。
    ///
    /// 【为什么要有这个接口，而不是直接在 Core 里调 Addressables】
    /// 90-技术规范/04 要求按 address 引用。Addressables 包虽已安装，
    /// 但工程尚未搭建分组，且 MRS.Core.asmdef 目前只引用 Unity.InputSystem ——
    /// 为一个尚未落地的加载方式提前给 Core 加程序集依赖，属于过度设计。
    /// 所以这里只定义接口：
    ///   · 现在：DialogueRunner 内置的「图库直引」实现（graphLibrary）即可跑通全部流程；
    ///   · 将来：外部注入一个 Addressables 实现即可，调用方与数据结构零改动。
    /// 持久化的键始终是 address 字符串，规范照样满足。
    /// </summary>
    public interface IDialogueGraphProvider
    {
        /// <summary>按 address 取图。取不到返回 null —— 调用方负责降级，不抛异常。</summary>
        DialogueGraph Resolve(string address);
    }

    /// <summary>
    /// 对话运行时。解释执行 DialogueNode 图。
    ///
    /// 【为什么先做运行时、不做可视化编辑器】
    /// 编辑器是锦上添花，先确保对话能跑通、能存档、能影响现实。
    /// GraphView 编辑器是 3-5 天的活，但它服务的对象必须先存在。
    ///
    /// 【T-03】新增跨文件跳转：节点/选项可携带 jumpToGraphAddress，按 address
    /// 切到另一张对话图。寻址走 graphLibrary + 可注入的 IDialogueGraphProvider。
    /// </summary>
    public class DialogueRunner : MonoBehaviour
    {
        /// <summary>
        /// 一次对话内允许的**累计**跳转次数上限（End 时归零）。
        /// 防 A→B→A 这类循环跳转把主线程卡死 —— 内容错误不该变成死机。
        /// </summary>
        private const int MaxJumpChain = 32;

        [Header("数据")]
        [Tooltip("入口对话图 address（90-技术规范/04，例：game/dialogue/ch1_intro）。" +
                 "留空则退回下方 Inspector 直接引用 graph。")]
        [SerializeField] private string graphAddress = "game/dialogue/ch1_intro";

        [Tooltip("入口对话图。留空则由 graphAddress 指定，或由 StartDialogueAt(address, …) 指定。")]
        [SerializeField] private DialogueGraph graph;

        [Tooltip("跨文件跳转的图库：JumpNode 按 address 在这里寻址。" +
                 "Addressables 分组落地后可改为注入 IDialogueGraphProvider。")]
        [SerializeField] private DialogueGraph[] graphLibrary;

        private DialogueGraph _currentGraph;
        private Dictionary<string, DialogueGraph> _graphIndex;
        private IDialogueGraphProvider _externalProvider;
        private int _jumpDepth;

        private DialogueNode _current;

        /// <summary>
        /// 本对话实例内已写入日记的节点 id 集合。防同一节点因跳转 / 回溯被重复写入日记
        /// （例如主线自然推进与章节步骤 startDialogue 都指向 f01 时，只记一次）。
        /// 重开对话由场景重载重建实例，集合自然清空，无需手动 Reset。
        /// </summary>
        private readonly HashSet<string> _diaryNodeWritten = new HashSet<string>();

        /// <summary>当前节点，无数据时为 null。</summary>
        public DialogueNode CurrentNode => _current;

        /// <summary>当前所处的对话图。跨文件跳转后会变。</summary>
        public DialogueGraph CurrentGraph => _currentGraph != null ? _currentGraph : graph;

        /// <summary>节点切换事件。UI 订阅此事件刷新显示。</summary>
        public event Action<DialogueNode> OnNodeChanged;

        /// <summary>对话结束事件。参数为最终写入的日记条目数。</summary>
        public event Action OnDialogueEnded;

        /// <summary>
        /// 跨文件跳转切图事件，参数为跳转后的图。
        /// 章节标题卡、场景切换、BGM 切换都订阅它 —— 这是「时间流动」的机械表达点。
        /// </summary>
        public event Action<DialogueGraph> OnGraphChanged;

        /// <summary>
        /// 跨文件跳转失败事件，参数为没能解析到的 address。
        /// 【红线 II：无惩罚性失败】跳转失败**不抛异常、不中断游戏、不弹失败框**，
        /// 只写告警并降级结束当前对话；订阅方可据此显示一句叙事兜底。
        /// </summary>
        public event Action<string> OnJumpFailed;

        /// <summary>
        /// 【T-02】解锁了一条新的图鉴条目，参数为条目 id。
        /// 图鉴 UI 的「获得条目」提示订阅它 —— 已在存档里的重复到达不会触发。
        /// </summary>
        public event Action<string> OnCodexUnlocked;

        [Header("依赖（自动查找，可留空）")]
        [SerializeField] private MRS.Core.Save.SaveSystem saveSystem;
        [SerializeField] private MRS.Core.World.WorldStateDirector worldDirector;

        private void Awake()
        {
            if (saveSystem == null) saveSystem = MRS.Core.Save.SaveSystem.Instance;
            if (worldDirector == null) worldDirector = MRS.Core.World.WorldStateDirector.Instance;

            // 规范优先：按 address 从 AssetProvider 取默认图（Resources 扫描索引），
            // 覆盖 Inspector 直接引用；graphAddress 为空才退回下方 graph 字段。
            if (!string.IsNullOrWhiteSpace(graphAddress))
            {
                var g = AssetProvider.Instance.LoadAsset<DialogueGraph>(graphAddress);
                if (g != null) graph = g;
            }
        }

        /// <summary>
        /// 存档系统的兜底访问器。
        ///
        /// 【为什么每次都要再兜一次】
        /// Awake 在不同 GameObject 之间的执行顺序是未定义的。若 SaveSystem 的 Awake
        /// 晚于本组件，Awake 里缓存下来的就是 null，之后「选项奖励写入五维」「选择写入日记」
        /// 会全部静默跳过 —— 玩家选了却什么也没发生，且 Console 一声不响。
        /// 所以真正的使用点必须再兜底一次，而不是信任 Awake 时的那次赋值。
        /// </summary>
        private MRS.Core.Save.SaveSystem Save =>
            saveSystem != null ? saveSystem : (saveSystem = MRS.Core.Save.SaveSystem.Instance);

        /// <summary>
        /// 统一的日记写入入口（节点级与选择级共用）。
        /// day 取自 DayClock（当前游戏天数），text 取传入文案，mood 缺省回落 calm。
        /// </summary>
        private void AppendDiary(string text, string mood)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var save = Save;
            if (save == null || save.Current == null) return;

            save.Current.diary.Add(new MRS.Core.Save.SaveData.DiaryEntry
            {
                day = DayClock.CurrentDay,
                text = text.Trim(),
                mood = string.IsNullOrWhiteSpace(mood) ? "calm" : mood,
            });
        }

        /// <summary>
        /// 由节点说话人推导日记心情（节点级日记无 rewardDimension 可用）。
        /// 小满=温柔、老周/执念藤=安心、小灯/阿萤=好奇，其余回落平静。
        /// </summary>
        private static string ResolveNodeMood(string speaker)
        {
            switch (speaker)
            {
                case "小满": return "tender";
                case "老周": return "safe";
                case "小灯": return "curious";
                case "阿萤": return "curious";
                case "执念藤": return "safe";
                default: return "calm";
            }
        }

        /// <summary>从默认图（Inspector 上的 graph）的某个节点开始。</summary>
        public void StartDialogue(string startNodeId, Action onComplete = null)
        {
            StartDialogueAt(null, startNodeId, onComplete);
        }

        /// <summary>
        /// 从指定图开始。graphAddress 为空时退回默认图。
        ///
        /// 【为什么叫 StartDialogueAt 而不是 StartDialogue 的重载】
        /// 若也命名为 StartDialogue，调用 StartDialogue("a01", null) 会在
        /// (string, Action) 与 (string, string, Action) 之间产生二义性，编译不过。
        /// 换个名字零成本，语义还更清楚。
        /// </summary>
        public void StartDialogueAt(string graphAddress, string startNodeId, Action onComplete = null)
        {
            // 【路 2】对话输入锁的生命周期收口到 Runner：NpcInteractable / PropInteractable /
            // Chapter1Director / DebugConsoleUI / DialogueUI.autoStart / Play 七个起播入口
            // 最终都汇聚到本方法，统一在这里上锁，调用方各自挂接时就再也不会漏上。
            // 来源固定 Dialogue：只冻走动，DialogueUI 的空格 / ↑↓ 推进不受它挡（见 InputLockSource）。
            MRS.Core.World.InputLock.Lock(MRS.Core.World.InputLockSource.Dialogue);

            var target = string.IsNullOrWhiteSpace(graphAddress)
                ? graph
                : ResolveGraph(graphAddress);

            if (target == null)
            {
                Debug.LogError(
                    "[Dialogue] 找不到对话图：" +
                    (string.IsNullOrWhiteSpace(graphAddress) ? "(默认图 graph 为空)" : graphAddress));
                // 【路 2 / 硬约束三】这是 StartDialogueAt 唯一不走 End() 的提前返回，
                // 必须就地归还入口刚上的锁。漏了的话，一次 address 拼错就会把玩家
                // 永久钉在原地 —— 不报错弹窗、不崩溃，只是「游戏突然走不动了」。
                MRS.Core.World.InputLock.Unlock(MRS.Core.World.InputLockSource.Dialogue);
                onComplete?.Invoke();
                return;
            }

            _jumpDepth = 0;
            if (!ReferenceEquals(_currentGraph, target))
            {
                _currentGraph = target;
                OnGraphChanged?.Invoke(target);
            }

            _onComplete = onComplete;
            // 跨章跳转 / 控制台 jump 常只给 address、不给具体节点：
            // 此时回落到目标图的默认入口（defaultStartNodeId，再不行取首个节点），
            // 否则 GoTo(null) 会直接「找不到节点」结束对话。
            string entryId = string.IsNullOrWhiteSpace(startNodeId)
                ? target.GetDefaultStartNodeId()
                : startNodeId;
            GoTo(entryId);
        }

        private System.Action _onComplete;

        public void GoTo(string nodeId)
        {
            var node = CurrentGraph?.GetNode(nodeId);
            if (node == null)
            {
                Debug.LogWarning($"[Dialogue] 找不到节点：{nodeId}，结束对话");
                End();
                return;
            }

            // 【T-02】推进到本节点即解锁它埋的图鉴条目。
            // 必须放在透明传送门判定**之前**：否则挂在透明跳转节点上的条目会被静默吞掉 ——
            // 玩家永远拿不到，Console 还一声不响。收集是内容层，不该有这种无声丢失。
            UnlockCodex(node.collectCodexId);

            // 透明传送门：跳转节点若既没正文也没选项，就当作纯中转，玩家看不到它，
            // 直接被送走。这样「旁白收尾 → 下一章」不必硬塞一句空台词。
            if (IsTransparentJump(node))
            {
                PerformJump(node.jumpToGraphAddress, node.jumpToNodeId);
                return;
            }

            _current = node;
            OnNodeChanged?.Invoke(node);

            // 【P3.5】节点级日记：旁白/角色台词也能写进「你的一生」
            // （小满命名、老周的话、明天见 等没有玩家选项的高光时刻）。
            // 用 nodeId 去重，避免同一节点因跳转/回溯被重复写入。
            if (!string.IsNullOrWhiteSpace(node.diaryNote) && !_diaryNodeWritten.Contains(node.nodeId))
            {
                _diaryNodeWritten.Add(node.nodeId);
                AppendDiary(node.diaryNote, ResolveNodeMood(node.speaker));
            }
        }

        /// <summary>选择某个选项。</summary>
        public void Choose(int choiceIndex)
        {
            if (_current?.choices == null) return;
            if (choiceIndex < 0 || choiceIndex >= _current.choices.Count) return;

            var choice = _current.choices[choiceIndex];
            if (choice == null)
            {
                Debug.LogWarning($"[Dialogue] 选项 {choiceIndex} 为 null，已忽略；请修复对话图数据。");
                return;
            }

            if (!CheckCondition(choice.condition))
            {
                Debug.Log($"[Dialogue] 选项不满足条件：{choice.condition}");
                return;
            }

            // 选项奖励：把选择写进五维属性（「你蹲下来」→ 童心+2 这类叙事后果）。
            ApplyReward(choice);

            // 关键：把选择写入日记。这是「你的日记就是玩家的一生」的机械表达。
            if (!string.IsNullOrWhiteSpace(choice.diaryNote))
            {
                AppendDiary(choice.diaryNote, ResolveDiaryMood(choice));
            }

            // 【T-02】选了就解锁：与节点级共用 UnlockCodex（幂等，重复选不叠加）。
            UnlockCodex(choice.collectCodexId);

            // 跨文件跳转优先于本图内续接：「选了就跳章」的分支靠它表达。
            if (!string.IsNullOrWhiteSpace(choice.jumpToGraphAddress))
            {
                PerformJump(choice.jumpToGraphAddress, choice.jumpToNodeId);
                return;
            }

            if (string.IsNullOrEmpty(choice.nextNodeId)) End();
            else GoTo(choice.nextNodeId);
        }

        /// <summary>推进到下一个节点（无选项的普通台词）。</summary>
        public void Advance()
        {
            if (_current == null) return;
            // 有选项的节点：玩家必须做选择，Advance 不替他决定。
            if (_current.choices != null && _current.choices.Count > 0) return;

            // 跨文件跳转：带正文的跳转节点先把这句说完，玩家点「继续」时才真正跳走。
            // 不带正文的已在 GoTo 里被当作透明传送门提前处理。
            if (_current.IsJumpNode)
            {
                PerformJump(_current.jumpToGraphAddress, _current.jumpToNodeId);
                return;
            }

            // 无选项但有续接节点：线性推进（长段旁白/记忆回放靠它流动）。
            if (!string.IsNullOrEmpty(_current.nextNodeId))
            {
                GoTo(_current.nextNodeId);
                return;
            }
            End();
        }

        /// <summary>
        /// 【T-02】解锁一条图鉴条目，写入 <c>SaveSystem.Current.unlockedCodex</c>。
        ///
        /// <para>【幂等】同一 id 只写一次，重复到达不会堆重复条目 ——
        /// 对话里反复经过同一节点是常态，图鉴不该被刷成一长串。</para>
        ///
        /// <para>【红线 II：无惩罚性失败】存档系统缺失时**不抛异常、不中断对话**，
        /// 只写一条告警并继续。图鉴是锦上添花的内容层，绝不能因为它把对话卡住。</para>
        ///
        /// <returns>是否**新**解锁（已在列表里则返回 false，用于判断要不要弹提示）。</returns>
        /// </summary>
        public bool UnlockCodex(string codexId)
        {
            if (string.IsNullOrWhiteSpace(codexId)) return false;
            string id = codexId.Trim();

            var save = Save;
            if (save?.Current == null)
            {
                Debug.LogWarning(
                    $"[Dialogue] 图鉴「{id}」未能写入：SaveSystem 未就绪。" +
                    "已跳过，对话继续（图鉴缺失不影响流程）。");
                return false;
            }

            // JsonUtility.FromJson 遇到存档里缺失该字段时不会补默认值，
            // 反序列化后可能是 null —— 这里显式兜底，否则 Add 直接空引用崩溃。
            var list = save.Current.unlockedCodex;
            if (list == null)
            {
                list = new List<string>();
                save.Current.unlockedCodex = list;
            }

            if (list.Contains(id)) return false;

            list.Add(id);
            OnCodexUnlocked?.Invoke(id);
            return true;
        }

        /// <summary>
        /// 把选项的五维奖励写入存档。维度表与 CheckCondition 一致：
        /// courage / tenderness / knowledge / protection / childlike。
        /// </summary>
        private void ApplyReward(DialogueChoice choice)
        {
            var save = Save;
            if (save == null) return;
            if (string.IsNullOrWhiteSpace(choice.rewardDimension) || choice.rewardAmount == 0) return;

            int dimIndex = choice.rewardDimension switch
            {
                "courage" => 0,
                "tenderness" => 1,
                "knowledge" => 2,
                "protection" => 3,
                "childlike" => 4,
                _ => -1
            };
            if (dimIndex < 0) return;

            save.Current.AddHeartDimension(dimIndex, choice.rewardAmount);
        }

        /// <summary>
        /// 由选项推导当日心境（P3.5）。奖励维度即这次选择带来的情绪位移：
        /// 选「蹲下来看野花」→ 童心 +2 → 童心；无奖励则平静。
        /// 这样日记的「心情图标」始终有语义，且无需为每条对话额外配心情字段。
        /// </summary>
        private static string ResolveDiaryMood(DialogueChoice choice)
        {
            if (choice == null || string.IsNullOrWhiteSpace(choice.rewardDimension)) return "calm";
            return choice.rewardDimension switch
            {
                "courage" => "brave",
                "tenderness" => "tender",
                "knowledge" => "curious",
                "protection" => "safe",
                "childlike" => "playful",
                _ => "calm"
            };
        }

        private void End()
        {
            _current = null;
            _jumpDepth = 0;

            // 【路 2】End() 是所有正常 / 降级结束路径的唯一出口（GoTo 找不到节点、
            // Choose 无续接、Advance 到底、PerformJump 各失败分支都汇到这里），
            // 在这里统一归还入口上的 Dialogue 锁。
            // 位置紧贴 _onComplete 之前：改动前由交互体在 _onComplete 内部解锁，
            // 净效果是 OnDialogueEnded 触发时锁已归还；这里保持同样的锁状态，
            // 并严格不动「先 _onComplete 再 OnDialogueEnded」的先后顺序（c595596 白名单依赖它）。
            // 【红线】只清 _current，绝不清 _currentGraph —— 白名单要读 CurrentGraph.GetAddress()。
            // 【2026-11-17 修】必须先存 cb → 清空 _onComplete → 再调 cb：
            // cb 里可能启动新对话（如 ch0 的 startDialogue 步），StartDialogueAt 会设置新的
            // _onComplete；若等 cb 返回后再清空，新回调会被 End() 一并抹掉，下一段对话
            // 结束时 Director 收不到完成通知，流程静默停住（ch0 幕②→幕③即此症状）。
            // OnDialogueEnded 仍在 cb 之后触发，白名单步（如 ch1 surface_chat 的
            // trigger=DialogueEnded）不启动新对话，CurrentGraph 不会被覆盖，判断不受影响。
            MRS.Core.World.InputLock.Unlock(MRS.Core.World.InputLockSource.Dialogue);
            var cb = _onComplete;
            _onComplete = null;
            cb?.Invoke();
            OnDialogueEnded?.Invoke();
        }

        // ===== 跨文件跳转（T-03） =====

        /// <summary>
        /// 执行跨文件跳转：切到目标图，落到它的入口节点。
        ///
        /// 【红线 II：无惩罚性失败】
        /// 目标图 / 目标节点找不到时，不抛异常、不 Game Over、不停在原地干等，
        /// 而是写一条告警、触发 OnJumpFailed，然后降级结束当前对话。
        /// 内容错误必须暴露在 Console，但绝不能把玩家卡死或弹出失败框。
        /// </summary>
        private void PerformJump(string targetAddress, string targetNodeId)
        {
            if (++_jumpDepth > MaxJumpChain)
            {
                Debug.LogError(
                    $"[Dialogue] 跨文件跳转链超过 {MaxJumpChain} 次，" +
                    "疑似循环跳转（例如 A→B→A），已终止。");
                _jumpDepth = 0;
                End();
                return;
            }

            var target = ResolveGraph(targetAddress);
            if (target == null)
            {
                Debug.LogWarning(
                    $"[Dialogue] 跨文件跳转失败：找不到 address「{targetAddress}」对应的对话图。" +
                    "降级：结束对话。请把目标图加进 DialogueRunner 的 graphLibrary，或注入 Provider。");
                OnJumpFailed?.Invoke(targetAddress);
                End();
                return;
            }

            if (!ReferenceEquals(_currentGraph, target))
            {
                _currentGraph = target;
                OnGraphChanged?.Invoke(target);
            }

            var entryId = string.IsNullOrWhiteSpace(targetNodeId)
                ? target.GetDefaultStartNodeId()
                : targetNodeId;

            var entry = target.GetNode(entryId);
            if (entry == null)
            {
                Debug.LogWarning(
                    $"[Dialogue] 跨文件跳转失败：图「{targetAddress}」里找不到节点「{entryId}」。" +
                    "降级：结束对话。");
                OnJumpFailed?.Invoke(targetAddress);
                End();
                return;
            }

            // 落点交给 GoTo 统一处理：图鉴收集、透明传送门续跳都在那里。
            // 【为什么不再自己写一遍 _current = entry】
            // 绕过 GoTo 会漏掉落点节点上的 collectCodexId —— 跳进新章的第一个节点
            // 恰恰最该给图鉴（新场景的科普条目）。重复实现等于埋一条静默丢失的路径。
            // 深度仍由 MaxJumpChain 兜住：GoTo 遇到透明传送门会回调 PerformJump。
            GoTo(entryId);
        }

        /// <summary>
        /// 按 address 解析对话图。顺序：入口图 → 图库 → 外部注入的 Provider → <see cref="AssetProvider"/>。
        /// 索引懒构建，缓存命中后不再重复扫描。
        /// </summary>
        public DialogueGraph ResolveGraph(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return null;

            EnsureGraphIndex();
            string key = address.Trim();

            if (_graphIndex.TryGetValue(key, out var found) && found != null) return found;

            var external = _externalProvider?.Resolve(key);
            if (external != null)
            {
                _graphIndex[key] = external;   // 缓存，避免同一 address 反复走 Provider
                return external;
            }

            // 新：经 AssetProvider 按 address 解析（Resources 扫描索引，覆盖第 2 章等扩展图）。
            // 这是 90-技术规范/04 要求的统一寻址入口，将来切 Addressables 时本行内部替换即可。
            var viaProvider = AssetProvider.Instance?.LoadAsset<DialogueGraph>(key);
            if (viaProvider != null)
            {
                _graphIndex[key] = viaProvider;
                return viaProvider;
            }
            return null;
        }

        /// <summary>
        /// 注入外部寻址器（Addressables 实现将来的落点）。传 null 可撤销。
        /// MRS.Core 因此**不必**引用 Unity.Addressables 程序集，依赖边界保持干净。
        /// </summary>
        public void SetGraphProvider(IDialogueGraphProvider provider)
        {
            _externalProvider = provider;
            _graphIndex = null;
        }

        /// <summary>运行时改过 graphLibrary 后调用，让索引失效重建。</summary>
        public void InvalidateGraphIndex()
        {
            _graphIndex = null;
        }

        private void EnsureGraphIndex()
        {
            if (_graphIndex != null) return;

            int capacity = (graph != null ? 1 : 0)
                           + (graphLibrary != null ? graphLibrary.Length : 0);
            _graphIndex = new Dictionary<string, DialogueGraph>(Math.Max(capacity, 1));

            AddToIndex(graph);
            if (graphLibrary == null) return;
            foreach (var g in graphLibrary) AddToIndex(g);
        }

        private void AddToIndex(DialogueGraph g)
        {
            if (g == null) return;

            var addr = g.GetAddress();
            if (string.IsNullOrWhiteSpace(addr)) return;

            if (_graphIndex.TryGetValue(addr, out var existing) && existing != null)
            {
                Debug.LogWarning(
                    $"[Dialogue] 图库里 address 重复：「{addr}」（{g.name} 与 {existing.name}），" +
                    "后者被忽略。跨文件跳转会跳到先入索引的那张图。");
                return;
            }
            _graphIndex[addr] = g;
        }

        /// <summary>
        /// 是否是「透明传送门」：跳转节点中既无正文也无选项的那种。
        /// 它对玩家不可见 —— GoTo 到它就立刻被送走，不必硬塞一句空台词。
        /// </summary>
        private static bool IsTransparentJump(DialogueNode node)
        {
            return node != null
                   && node.IsJumpNode
                   && string.IsNullOrWhiteSpace(node.text)
                   && (node.choices == null || node.choices.Count == 0);
        }

        /// <summary>Inspector 里改过图库后让索引失效，下次 Resolve 自动重建。</summary>
        private void OnValidate()
        {
            _graphIndex = null;
        }

        /// <summary>
        /// 极简条件校验：格式为 维度:符号:值
        /// 例：courage:ge:20
        /// 空白字符约定：不做显式 Trim（与 DialogueUI.TryParseCondition / DialogueGraph.ClassifyChoice 一致）。
        /// 维度/符号位必须精确匹配；数值位沿用 int.TryParse 对空白的既有宽容。
        /// 维度或符号带空格、未知符号一律按未知条件处理并放行。
        /// </summary>
        private bool CheckCondition(string condition)
        {
            if (string.IsNullOrWhiteSpace(condition)) return true;
            var save = Save;
            if (save == null) return true;

            var parts = condition.Split(':');
            if (parts.Length != 3)
            {
                Debug.LogWarning($"[Dialogue] 条件格式错误：{condition}");
                return true;
            }

            int dimIndex = parts[0] switch
            {
                "courage" => 0,
                "tenderness" => 1,
                "knowledge" => 2,
                "protection" => 3,
                "childlike" => 4,
                _ => -1
            };

            if (dimIndex < 0) return true;
            if (!int.TryParse(parts[2], out int target)) return true;

            int value = save.Current.GetHeartDimension(dimIndex);
            return parts[1] switch
            {
                "ge" => value >= target,
                "gt" => value > target,
                "le" => value <= target,
                "lt" => value < target,
                "eq" => value == target,
                "ne" => value != target,
                _ => true
            };
        }
    }
}
