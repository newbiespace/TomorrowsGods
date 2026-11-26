using System;
using System.Collections;
using System.Collections.Generic;
using MRS.Core.Assets;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Clock;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;

namespace MRS.Core.Chapter
{
    /// <summary>
    /// 章节流程导演：读取 <see cref="ChapterSequenceConfig"/> 把原子能力串成一条完整流程线。
    ///
    /// 【它其实是通用引擎，类名为什么还叫 Chapter1】
    /// 本类不再包含任何第一章特有的逻辑——流程完全由配置资产决定。之所以保留旧类名，
    /// 是因为两个场景资产里已经序列化了对它的引用；改名会让所有场景丢失该组件，
    /// 而收益只是"名字更好听"。将来真要复用给第 2 章，重命名是一次性安全操作。
    ///
    /// 【跨场景状态怎么保持】
    /// 每场景一个实例（不 DontDestroyOnLoad），进度用静态字段 <see cref="s_stepId"/> 保留。
    /// 静态字段在一次游玩会话的多次 LoadScene 之间不会被清掉（只有 Domain Reload 才清，
    /// 那由 SubsystemRegistration 重置），且天然满足"关闭 Domain Reload"的工程设定。
    ///
    /// 【推进的唯一闸门】
    /// 一个阶段只允许完成一次（<see cref="_advanced"/>）。异步动作回调、事件触发、
    /// 同步直推这三条路径都可能指向同一次推进，没有闸门就会出现"跳两步"。
    /// </summary>
    public class Chapter1Director : MonoBehaviour
    {
        /// <summary>单次推进链条上限。配置成环时保底，而不是把主线程卡死。</summary>
        private const int MaxChainDepth = 16;

        [Tooltip("章节流程配置的 address（90-技术规范/04）。留空或解析失败才退回下方直接引用。")]
        [SerializeField] private string sequenceAddress = "ch1";

        [Tooltip("章节流程配置直接引用（可选，Inspector 兜底）。address 解析不到时的最后防线；" +
                 "两者都空才会让流程导演停用。")]
        [SerializeField] private ChapterSequenceConfig sequence;

        // —— 跨场景进度（静态保留）——
        private static string s_stepId;

        /// <summary>
        /// 当前步骤 id 的只读快照，供存档桥接层写档时收集（v3）。
        /// 只读、不暴露 setter：步骤变更的唯一入口仍是 <see cref="Advance"/>，
        /// 避免出现"第二套章节状态权威源"。
        /// </summary>
        public static string CurrentStepId => s_stepId;

        /// <summary>
        /// 读档后把章节步骤恢复到存档记录的位置（v3）。
        /// <paramref name="stepId"/> 为空时直接忽略 —— v1/v2 老档没有此字段，
        /// 不得借此把已通关玩家重置回 surface_chat。
        /// 恢复后让当前实例按新步骤重新就位（目标文本、切层、交互体启用状态）。
        /// </summary>
        public static void RestoreStep(string stepId)
        {
            if (string.IsNullOrWhiteSpace(stepId)) return;
            s_stepId = stepId;
            // 导演已启动时立即重新应用；尚未启动时仅设静态字段，Start() 会自然读到它。
            if (s_instance != null) s_instance.ApplyCurrentStep(0);
        }

        // —— 本场景实例状态 ——
        private ChapterSequenceConfig _sequence;
        private ChapterStepConfig _step;
        private bool _advanced;
        private DialogueRunner _runner;
        private ResonanceUI _resonanceUI;

        /// <summary>当前生效的导演实例。用于顶掉被常驻容器捎带过来的陈旧副本。</summary>
        private static Chapter1Director s_instance;

        /// <summary>本次游玩已推进过「新的一天」的阶段 id，防止跨场景重入时重复 +1 天（P3.5）。</summary>
        private static readonly HashSet<string> s_advancedDays = new HashSet<string>();

        // ============ 对话结束推进的图来源白名单 ============

        /// <summary>
        /// ① 规则：Chapter1Director 是第一章专用导演，<b>只对第一章主线链图的对话结束</b>
        ///    （OnDialogueEnded → Advance）做出反应。支线 / 测试 / 其他章节的对话结束
        ///    不得推动章节进度 —— 2026-11-08 Play 实测：surface_chat 阶段看一眼窗台支线
        ///    ch1_branch，End 事件就把流程推到 reflectia，目标、天数、层一起被改掉。
        /// ② 新增第一章主线图时<b>必须同步</b>把它的 address 加进本集合，否则那段主线
        ///    对话结束后流程会原地停住。这正是白名单相对黑名单的取舍：新增图默认「不推进」，
        ///    不会像黑名单那样隐含「未来新增的图都是主线」这一不成立的假设。
        /// ③ 支线图（如 game/dialogue/ch1_branch）与测试图（如 game/dialogue/ch2_test）
        ///    <b>不得</b>加入本集合。
        /// </summary>
        private static readonly HashSet<string> s_mainlineGraphAddresses =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "game/dialogue/ch1_intro",
                "game/dialogue/ch1_s1_shop_night",
                "game/dialogue/ch1_s2_pigsty_dusk",
                "game/dialogue/ch1_b_mirror_night",
                // 第一章主线图（规则 ②）：ending 步收尾链
                // f01→f29→ch1_to_ch2，跨图 Jump 到 ch2_test；支线/测试图不入集合。
                "game/dialogue/ch1_ending",
                // 第一章主线图（规则 ②）：fragment_c_dialogue 步 C/D/E 段（e2′ / 2026-11-09）
                // c01→…→e17，e17 终端不跨图；OnDialogueEnded 全局事件兜底推进依赖本项。
                "game/dialogue/ch1_c_fragment",
            };

        private ChapterSequenceConfig Sequence
        {
            get
            {
                if (_sequence != null) return _sequence;

                // 规范优先：按 address 从 AssetProvider 取（Resources 扫描索引，不依赖 GUID / 路径）。
                _sequence = AssetProvider.Instance.LoadAsset<ChapterSequenceConfig>(sequenceAddress);
                if (_sequence != null) return _sequence;

                // 最后防线：Inspector 直接引用（老场景序列化遗留）。
                if (sequence != null)
                {
                    _sequence = sequence;
                    return _sequence;
                }

                Debug.LogWarning(
                    $"[Chapter] address「{sequenceAddress}」与 Inspector 引用都没能解析到流程配置，" +
                    "流程导演已停用（场景仍可自由探索，但主线不会推进）。" +
                    "请跑「MRS/工具/生成第 1 章流程配置资产」并确认 ch1 配置在 Resources 下、address 为 ch1。");
                return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_stepId = null;
            s_instance = null;
            s_advancedDays.Clear();
        }

        /// <summary>
        /// 重置章节进度（供「再玩一次」调用）。
        ///
        /// 【为什么必须显式提供这个方法】
        /// 进度在静态字段里，重载场景不会清掉它。没有这个方法，
        /// 感谢屏上的「再玩一次」会把玩家送进一个已经通关的世界——故事不会重来。
        /// </summary>
        public static void ResetProgress()
        {
            s_stepId = null;
            s_advancedDays.Clear();
            DayClock.Reset();
            QuestTrackerUI.Clear();
        }

        /// <summary>
        /// 供配置了 <c>trigger = Manual</c> 的阶段由外部推进（交互体、拾取物、自定义逻辑）。
        /// 找不到当前实例时静默无效。
        /// </summary>
        public static void AdvanceManual() => s_instance?.Advance(0);

        private void Start()
        {
            if (Sequence == null)
            {
                Debug.LogError(
                    "[Chapter] 没有章节流程配置，流程导演已停用（场景仍可自由探索，但主线不会推进）。" +
                    "请跑「MRS/工具/生成第 1 章流程配置资产」并把资产挂到本组件的 Sequence 字段。", this);
                enabled = false;
                return;
            }

            // 与 WorldStackDirector 同因：DontDestroyOnLoad 的容器会把上一场景的副本
            // 捎带到本场景。副本对本场景一无所知却还挂着旧场景的事件订阅，
            // 因此本场景的实例接管，陈旧副本退场。
            if (s_instance != null && s_instance != this)
            {
                if (s_instance.gameObject.scene != gameObject.scene) Destroy(s_instance);
                else
                {
                    Destroy(this);
                    return;
                }
            }

            s_instance = this;
            ApplyCurrentStep(0);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (s_instance == this) s_instance = null;
        }

        // ============ 流程推进 ============

        private void ApplyCurrentStep(int depth)
        {
            var seq = Sequence;
            if (seq == null) return;

            _step = string.IsNullOrEmpty(s_stepId) ? seq.FirstStep : seq.FindStep(s_stepId);
            if (_step == null)
            {
                Debug.LogError(
                    $"[Chapter] 配置 \"{seq.chapterId}\" 里找不到阶段 \"{s_stepId}\"，流程停在原地。", this);
                return;
            }

            s_stepId = _step.stepId;
            _advanced = false;

            // 跨场景交接：本阶段的动作不在这个场景执行，但"到达这里"就是它的完成条件。
            // 例如「映界寻找碎片入口」的完成条件是「玩家进入了碎片世界」。
            if (_step.trigger == ChapterTriggerKind.EnteredScene && SceneMatches(_step.triggerScene))
            {
                Advance(depth + 1);
                return;
            }

            if (!SceneMatches(_step.scene)) return; // 不在本场景执行：等回到正确的场景

            bool hasAsync = RunActions(_step.onEnter);

            // P3.5 日记系统：进入标记为「新的一天」的阶段，推进游戏天数（每阶段只计一次）
            if (_step.onEnter != null && _step.onEnter.advanceDay && !s_advancedDays.Contains(_step.stepId))
            {
                s_advancedDays.Add(_step.stepId);
                DayClock.AdvanceDay();
            }

            SubscribeTrigger();

            // 没有任何等待理由就立刻推进：纯过渡阶段不必停在原地。
            if (_step.trigger == ChapterTriggerKind.None && !hasAsync) Advance(depth + 1);
        }

        private void Advance(int depth)
        {
            if (_advanced) return; // 一次性闸门：三条推进路径只允许命中一次
            _advanced = true;

            if (depth > MaxChainDepth)
            {
                Debug.LogError(
                    $"[Chapter] 单次推进链条超过 {MaxChainDepth} 层，疑似配置成环（nextStepId 指回了自己），已中止。", this);
                return;
            }

            Unsubscribe();
            RunActions(_step.onComplete);

            if (_step == null || string.IsNullOrWhiteSpace(_step.nextStepId)) return; // 终态
            s_stepId = _step.nextStepId;
            ApplyCurrentStep(depth + 1);
        }

        // ============ 动作执行 ============

        /// <summary>执行一组动作。返回是否启动了异步动作（异步动作未完成时不能推进）。</summary>
        private bool RunActions(ChapterStepActions a)
        {
            if (a == null) return false;
            bool async = false;

            if (a.setObjective)
            {
                if (string.IsNullOrEmpty(a.objectiveText)) QuestTrackerUI.Clear();
                else QuestTrackerUI.SetObjective(L.Get(a.objectiveLocKey, a.objectiveText));
            }

            if (a.clearObjective) QuestTrackerUI.Clear();

            if (a.setFragmentEntry) SetEnabled<FragmentEntryInteractable>(a.fragmentEntryEnabled);
            if (a.setFragmentExit) SetEnabled<FragmentExitInteractable>(a.fragmentExitEnabled);

            if (a.setLayer) ApplyLayer((WorldLayer)a.layerValue, a.layerImmediate);

            if (a.teleportToAnchor) TeleportToAnchor(a.anchorId);

            if (a.showToast && !string.IsNullOrEmpty(a.toastText))
                ToastUI.Show(L.Get(a.toastLocKey, a.toastText), a.toastDuration);

            if (a.autoSave) MarkChapterCleared();

            if (a.startDialogue && !string.IsNullOrEmpty(a.dialogueNodeId))
            {
                StartDialogue(a.dialogueNodeId, a.dialogueGraphAddress);
                async = true;
            }

            if (a.playTimeJump)
            {
                StartCoroutine(PlayTimeJumpThen(() => Advance(0)));
                async = true;
            }

            if (a.showEndScreen && Sequence.showEndScreen)
            {
                StartCoroutine(ShowEndScreenThen(() => Advance(0)));
                async = true;
            }

            return async;
        }

        private static void SetEnabled<T>(bool enabled) where T : MonoBehaviour
        {
            var target = FindAny<T>();
            if (target != null && target.enabled != enabled) target.enabled = enabled;
        }

        /// <summary>
        /// 找任意一个 T，<b>包含未激活的物体与被禁用的组件</b>。
        ///
        /// 【为什么不能用 FindFirstObjectByType 的默认参数】
        /// 退出之门被锁住的方式是 <c>enabled = false</c>。若检索把它排除掉，
        /// 解锁时就再也找不到它 —— 门永远打不开，玩家直接卡死在碎片世界里。
        /// 场景类型判定同理：锁门的那一刻若判定不到"这是碎片世界"，整个流程线就断了。
        /// 这里多花一次宽检索，买的是"绝不会因为一个组件被禁用而整章报废"。
        /// </summary>
        private static T FindAny<T>() where T : MonoBehaviour
        {
            var found = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            return found != null && found.Length > 0 ? found[0] : null;
        }

        private static void ApplyLayer(WorldLayer target, bool immediate)
        {
            var world = WorldStateDirector.Instance;
            if (world == null) return;

            // 幂等：已在目标层就不再切。onEnter 在跨场景接管时会重复执行，
            // 没有这道判断，玩家读档或重载场景就会白看一次切层演出。
            if (world.CurrentLayer == target) return;

            if (immediate) world.ApplyLayerImmediate(target);
            else if (target == WorldLayer.Reflectia) world.EnterReflectia();
            else world.EnterSurface();
        }

        /// <summary>
        /// 把玩家送到锚点。
        ///
        /// 【为什么用锚点而不是写死坐标】
        /// 猪圈的位置属于场景，不属于剧情。写成常量后，美术一挪猪圈，
        /// 过场结束就会把人传到空气里 —— 而且这种 bug 只在整章通关那一刻才暴露。
        /// </summary>
        private static void TeleportToAnchor(string anchorId)
        {
            if (string.IsNullOrEmpty(anchorId)) return;

            var position = SceneAnchor.FindPosition(anchorId);
            if (position == null)
            {
                Debug.LogWarning(
                    $"[Chapter] 场景里找不到锚点 \"{anchorId}\"，玩家留在原地。" +
                    "请确认跑过最新版的「创建双层灰盒场景」。");
                return;
            }

            var player = PlayerController.Instance;
            if (player == null)
            {
                Debug.LogWarning("[Chapter] 场景里没有玩家控制器，无法传送。");
                return;
            }

            player.Teleport(position.Value);
        }

        /// <summary>
        /// 播放流程配置指定的对话。
        ///
        /// 【为什么直接走 StartDialogueAt 而不判断分支】
        /// `DialogueRunner.StartDialogue(id, cb)` 本身就是 `StartDialogueAt(null, id, cb)`
        /// （DialogueRunner.cs:321-324），而 `StartDialogueAt` 对空地址的处置正是「取默认图」
        /// （:336-338）。所以**空地址时这里等价于 StartDialogue，勿在此加 if 分支** ——
        /// 少一个分支就少一处会和 DialogueRunner 行为漂移的地方；DialogueRunner 若改了空地址
        /// 语义，本方法自动跟上，不会出现两处判断打架。地址非空时按地址进图；若地址解析不到，
        /// DialogueRunner 会 LogError 后**照样回调 onComplete**，流程继续推进而不是死锁。
        ///
        /// 【路 3 / 子项 A：onComplete 走「自证来源」，不走白名单】
        /// 本步声明的 dialogueGraphAddress 是这次推进的可信凭据；回调里与
        /// runner.CurrentGraph.GetAddress() 核对，区分「声明匹配 / 声明为空回落默认图 /
        /// 解析失败或地址漂移」三种情况，但**三种都推进**。白名单只服务 OnDialogueEnded
        /// （见 :423 方法注释），两条路径判据独立、不互相调用。
        /// </summary>
        private void StartDialogue(string nodeId, string graphAddress = "")
        {
            var runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                // 找不到对话系统时选择"推进"而不是"卡住"：少播一段剧情，
                // 玩家还能继续玩；流程死锁则是整章报废。
                // 【路 3 / 红线】这里必须保持无条件 Advance(0)：连 Runner 都没有，
                // 没有任何「来源」可供自证；加判据只会把整章流程钉死。
                Debug.LogWarning($"[Chapter] 找不到 DialogueRunner，节点 \"{nodeId}\" 无法播放，直接推进。");
                Advance(0);
                return;
            }

            _runner = runner;
            // 【路 3 / 子项 A：自证来源】本步声明的 dialogueGraphAddress 就是这次推进的
            // 可信凭据：回调里把它和 runner.CurrentGraph.GetAddress() 核对，判明「结束的是
            // 不是本步自己起的那段对话」。判据只用于区分「正常完成 / 默认图放宽 / 降级」，
            // **三条分支一律推进** —— 这里不套 c595596 白名单，理由：
            //   · 白名单服务的是 OnDialogueEnded（全局事件，任何支线/测试图结束都会触发），
            //     必须过滤来源；而本回调是本步自己 StartDialogueAt 发起的，来源由配置声明；
            //   · ending 与 fragment_c_dialogue 步（ch1.asset 仅有的两个 startDialogue:1 的步）
            //     都是 trigger=0 +
            //     RunActions 返回 hasAsync=true（:210 不直推）+ 没有其它订阅，推进只靠这个
            //     回调。一旦按白名单 return，流程会永久停在对话结束处，后续步 / 感谢屏 /
            //     autoSave 全不触发，而且没有任何报错 —— 比误推进更难排查。
            //   · 图解析失败时 StartDialogueAt 会 LogError 后照样回调 onComplete（见方法注释），
            //     此刻 CurrentGraph 可能还是上一张图或 null；若因此不推进，同样卡死。
            // 所以：核对归核对，推进归推进，绝不因核对不通过而 return。
            runner.StartDialogueAt(graphAddress, nodeId, () =>
            {
                // End() 只清 _current、不清 _currentGraph（c595596 白名单依赖它），
                // 所以这里读到的仍是刚结束那段对话所在的图；解析失败时可能是上一张图或 null。
                var graph = runner.CurrentGraph;
                string current = graph != null ? graph.GetAddress() : null;

                if (string.IsNullOrWhiteSpace(graphAddress))
                {
                    // 空地址 = 回落 Runner 默认图（StartDialogueAt 既有语义）。本步没有声明
                    // 可核对的地址，按默认图放宽，正常推进。
                    Debug.Log("[Chapter] 自证来源：本步未声明图地址（回落默认图），按默认图语义推进。");
                }
                else if (current != null &&
                         string.Equals(current.Trim(), graphAddress.Trim(), StringComparison.Ordinal))
                {
                    // 声明地址与刚结束的图一致：本步自己发起的对话正常完成。
                    Debug.Log($"[Chapter] 自证来源：图 {graphAddress} 与结束图一致，正常推进。");
                }
                else
                {
                    // 图解析失败 / 地址漂移：按既有降级推进，不卡死 ending 步。
                    Debug.LogWarning(
                        $"[Chapter] 自证来源：声明图 {graphAddress} 与结束图 " +
                        $"{(string.IsNullOrWhiteSpace(current) ? "(null)" : current)} 不一致，" +
                        "仍按既有降级推进（不卡死 ending 步）。");
                }

                Advance(0);
            });
        }

        private void MarkChapterCleared()
        {
            var save = SaveSystem.Instance;
            if (save?.Current == null) return;
            save.Current.chapterId = Sequence.chapterId;
            save.AutoSave();
        }

        /// <summary>
        /// 把已解决的心结 id 记入正式存档（v3），供共鸣胜利与测试共用同一条入口。
        /// 用 Contains 去重：重复事件（结算面板重入、OnResolved 多次触发）不会写入重复记录。
        /// 写入的是权威单例的 Current，Save 时由 SaveSystem.Save 序列化落盘。
        /// </summary>
        public static void MarkKnotResolved(string knotId)
        {
            if (string.IsNullOrEmpty(knotId)) return;
            var save = SaveSystem.Instance;
            if (save == null || save.Current == null) return;
            if (!save.Current.resolvedKnots.Contains(knotId))
            {
                save.Current.resolvedKnots.Add(knotId);
                Debug.Log($"[Chapter] 已记录共鸣心结：{knotId}");
            }
        }

        // ============ 触发器 ============

        private void SubscribeTrigger()
        {
            switch (_step.trigger)
            {
                case ChapterTriggerKind.DialogueEnded:
                    _runner = FindFirstObjectByType<DialogueRunner>();
                    if (_runner != null) _runner.OnDialogueEnded += OnDialogueEnded;
                    break;

                case ChapterTriggerKind.ResonanceWon:
                    _resonanceUI = FindFirstObjectByType<ResonanceUI>();
                    if (_resonanceUI != null) _resonanceUI.OnResolved += OnResonanceResolved;
                    else
                        Debug.LogWarning(
                            "[Chapter] 本场景没有 ResonanceUI，共鸣胜利无法自动推进流程。" +
                            "请确认碎片场景已挂 ResonanceUI。");
                    break;
            }
        }

        private void Unsubscribe()
        {
            if (_runner != null) { _runner.OnDialogueEnded -= OnDialogueEnded; _runner = null; }
            if (_resonanceUI != null) { _resonanceUI.OnResolved -= OnResonanceResolved; _resonanceUI = null; }
        }

        /// <summary>
        /// 对话结束 → 推进章节，但只对第一章主线链图推进。
        ///
        /// 【为什么过滤放在这里，而不是改 DialogueRunner.End()】
        /// End() 是全体对话共用的运行时事件，支线 / 测试 / 跨章对话结束都会触发它。
        /// 在那里分流会把「第一章的流程策略」渗进通用对话系统；放在本章导演里是局部改动，
        /// 回滚只需撤掉本方法与白名单字段，DialogueRunner 与既有 PlayMode 断言一字不动。
        ///
        /// 【为什么读 CurrentGraph 而不是改事件签名】
        /// OnDialogueEnded 是无参事件，不动它的签名以免牵动所有订阅方。
        /// DialogueRunner.End() 只把 CurrentNode 置空、不清 CurrentGraph，
        /// 所以此刻拿到的正是刚结束那段对话所在的图（跨图跳转后也已是最后落点的图）。
        ///
        /// 【路 3 / 子项 A：两条推进路径判据独立，不要强行共用】
        /// ① 本方法（trigger=DialogueEnded，SubscribeTrigger 订阅）：OnDialogueEnded 是
        ///    全局事件，支线 / 测试 / 跨章任何一段对话结束都会打进来，**必须用白名单过滤来源**，
        ///    否则 2026-11-08 实测的「看一眼窗台支线就把主线推到 reflectia」会复发。
        /// ② StartDialogue 的 onComplete（配置 startDialogue:1 的步）：来源是本步自己声明的
        ///    图地址，走「自证来源」核对；且必须无条件推进到底，否则 ending 步卡死。
        /// 两者来源性质不同（外来事件 vs 自发起回调），故白名单集合只在本方法里读，
        /// :371 的闭包不读它、也不抽取成共用判据。未来若某步同时配置两个触发条件，
        /// 由 Advance:215 的 _advanced 一次性闸门兜底防「跳两步」。
        /// </summary>
        private void OnDialogueEnded()
        {
            // 保守：拿不到 runner（另一条推进路径已 Unsubscribe 把它置空）、拿不到当前图、
            // 或地址为空时，一律不推进。
            // 宁可漏推（玩家重开一次对话即可继续），也不能让来路不明的对话把章节误推进：
            // 误推进会切层、改目标、+1 天并写存档，代价远大于漏推。
            var graph = _runner != null ? _runner.CurrentGraph : null;
            string address = graph != null ? graph.GetAddress() : null;
            if (string.IsNullOrWhiteSpace(address) || !s_mainlineGraphAddresses.Contains(address.Trim()))
                return;

            Advance(0);
        }

        /// <summary>共鸣对决结束：只有胜利推进。梦境崩塌（失败）原地重来，这是无惩罚红线的一部分。</summary>
        private void OnResonanceResolved(bool resonated)
        {
            if (resonated)
            {
                // ① 先把已解决的心结写进正式存档（v3）。必须在 Advance 之前：
                //    Advance 会把流程推进到 fragment_c_dialogue 并可能触发自动存档，
                //    若记录晚于它，存档可能停在"步骤已前进但心结未记"的中间态。
                if (_resonanceUI != null) MarkKnotResolved(_resonanceUI.CurrentKnotId);

                // 预留：打赢第一章共鸣对决 → 解锁 Steam 成就（未接入 Steamworks 时仅 Log）。
                SteamManager.UnlockAchievement("CH1_RESONATED");
                Advance(0);
            }
        }

        private bool SceneMatches(ChapterSceneFilter filter)
        {
            if (filter == ChapterSceneFilter.Any) return true;

            // 用"场景里是否存在碎片出口"区分，而不是场景名字符串——重命名场景不会让配置失效。
            // 检索必须包含被禁用的组件：门被锁住时正是流程最需要这个判据的时刻。
            bool isFragment = FindAny<FragmentExitInteractable>() != null;
            return filter == ChapterSceneFilter.FragmentWorld ? isFragment : !isFragment;
        }

        // ============ 演出 ============

        /// <summary>
        /// 全屏淡入淡出过场：屏幕渐暗 → 显示大字 → 渐亮，期间锁输入、播放可选环境音。
        /// </summary>
        private IEnumerator PlayTimeJumpThen(Action onDone)
        {
            // 【路 3 / 子项 B】本过场 1 锁对 2 出口（overlay 构建失败早退 / 正常结束），
            // 两个出口都按 Cutscene 归还、与入口同源；不用无参 Unlock() 全清，
            // 避免过场结束时连带解掉同时存在的 Dialogue 锁。
            InputLock.Lock(InputLockSource.Cutscene);

            // 先等缩小穿越的白幕散尽，再起黑幕，避免白→黑瞬间交叠。
            yield return new WaitForSecondsRealtime(0.6f);

            var overlay = BuildTimeJumpOverlay();
            if (overlay == null)
            {
                InputLock.Unlock(InputLockSource.Cutscene);
                onDone?.Invoke();
                yield break;
            }

            float fade = Sequence.timeJumpTotal * Sequence.timeJumpFadeRatio;
            float hold = Mathf.Max(0.1f, Sequence.timeJumpTotal - fade * 2f);

            float t = 0f;
            while (t < fade)
            {
                t += Time.unscaledDeltaTime;
                overlay.style.opacity = Mathf.Lerp(0f, 1f, Mathf.Clamp01(t / fade));
                yield return null;
            }
            overlay.style.opacity = 1f;

            if (Sequence.timeJumpAmbient != null && Camera.main != null)
                AudioSource.PlayClipAtPoint(Sequence.timeJumpAmbient, Camera.main.transform.position);
            yield return new WaitForSecondsRealtime(hold);

            t = 0f;
            while (t < fade)
            {
                t += Time.unscaledDeltaTime;
                overlay.style.opacity = Mathf.Lerp(1f, 0f, Mathf.Clamp01(t / fade));
                yield return null;
            }
            overlay.style.opacity = 0f;

            overlay.RemoveFromHierarchy();
            InputLock.Unlock(InputLockSource.Cutscene);

            onDone?.Invoke();
        }

        /// <summary>
        /// 先让通关 Toast 读完，再落感谢屏。
        ///
        /// 【为什么隔开而不是立刻弹】
        /// Toast「第 1 章·完」是这一章的最后一句话，它是情绪的句号。
        /// 感谢屏盖在它上面，玩家会以为程序出错了。
        /// </summary>
        private IEnumerator ShowEndScreenThen(Action onDone)
        {
            yield return new WaitForSecondsRealtime(Sequence.endScreenDelay);
            DemoEndScreen.Show();
            onDone?.Invoke();
        }

        private VisualElement BuildTimeJumpOverlay()
        {
            var doc = FindFirstObjectByType<UIDocument>();
            if (doc == null || doc.rootVisualElement == null)
            {
                Debug.LogWarning("[Chapter] 时间跳跃过场找不到 UIDocument，无法显示文字。");
                return null;
            }

            var root = doc.rootVisualElement;
            var overlay = new VisualElement();
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0f; overlay.style.right = 0f;
            overlay.style.top = 0f; overlay.style.bottom = 0f;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.alignItems = Align.Center;
            // 取暖黑而非纯黑：UI 规范禁高对比闪烁，过渡本身必须能直视。
            overlay.style.backgroundColor = new Color(0.04f, 0.04f, 0.06f, 1f);
            overlay.style.opacity = 0f;
            overlay.pickingMode = PickingMode.Ignore;

            var label = new Label(L.Get(Sequence.timeJumpTitleLocKey, Sequence.timeJumpTitle));
            label.style.fontSize = 84f;
            label.style.color = new Color(0.95f, 0.93f, 0.88f, 1f);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.whiteSpace = WhiteSpace.Normal;
            overlay.Add(label);

            root.Add(overlay);
            return overlay;
        }
    }
}
