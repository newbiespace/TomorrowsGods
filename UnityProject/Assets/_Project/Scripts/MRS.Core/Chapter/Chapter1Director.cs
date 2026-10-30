using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using MRS.Core.World;

namespace MRS.Core.Chapter
{
    /// <summary>
    /// 第一章流程导演：把分散的原子能力串成一条"从开始到通关"的真实流程线。
    ///
    /// 【流程线】
    ///   现实便利店对话 →（对话结束事件）→ 切到映界 → 走到碎片入口 →（缩小穿越）→
    ///   碎片世界内触发共鸣对决 →（OnResonated 胜利）→ 解开退出之门 → 退出碎片世界 →
    ///   回到现实 →（时间跳跃过场）→「三个月后」。
    ///
    /// 【跨场景状态怎么保持】
    /// 本类每个场景各有一个实例（不 DontDestroyOnLoad），因为场景切换会销毁旧实例。
    /// 真正的"章节进度"用静态字段 <see cref="s_step"/> 跨场景保留——
    /// 与 WorldStackDirector 用静态 s_pendingArrival 做跨场景交接是同一套思路：
    /// 静态字段在一次游玩会话的多次 LoadScene 之间不会被清掉（只有 Domain Reload 才清，
    /// 那由 SubsystemRegistration 重置），且天然满足"关闭 Domain Reload"的工程设定。
    ///
    /// 【为什么只做"编排"，不放具体演出】
    /// 每个原子能力（对话 / 切层 / 缩小穿越 / 共鸣 / 时间跳跃）各自负责自己的演出与状态机；
    /// 本类只负责"在正确的时刻调用正确的能力"，并监听它们的事件推进章节进度。
    /// </summary>
    public class Chapter1Director : MonoBehaviour
    {
        /// <summary>第一章流程步骤。静态保留以跨场景传递。</summary>
        public enum Step
        {
            /// <summary>现实便利店：需与小满对话。</summary>
            SurfaceChat = 0,

            /// <summary>已切到映界，可走向碎片入口。</summary>
            Reflectia = 1,

            /// <summary>碎片世界内共鸣对决已胜，回到映界后触发时间跳跃。</summary>
            FragmentCleared = 2,

            /// <summary>时间跳跃已播放（终态，防重复触发）。</summary>
            Returned = 3,
        }

        [Header("时间跳跃过场")]
        [Tooltip("过场总时长（秒）：淡入 + 停留（含环境音）+ 淡出。")]
        [SerializeField, Min(0.5f)] private float timeJumpTotal = 4.0f;

        [Tooltip("淡入 / 淡出各占总时长的比例（0~0.45）。")]
        [SerializeField, Range(0f, 0.45f)] private float fadeRatio = 0.35f;

        [Tooltip("可选的过场环境音。留空则只做视觉过场。")]
        [SerializeField] private AudioClip timeJumpAmbient;

        [Tooltip("过场中间显示的大字。")]
        [SerializeField] private string timeJumpTitle = "第二天清晨";

        [Header("章节目标")]
        [Tooltip("各阶段左上角追踪条显示的目标文字。留空则该阶段不显示。")]
        [SerializeField] private string objectiveSurface = "去后山看看小满";
        [SerializeField] private string objectiveReflectia = "寻找碎片入口";
        [SerializeField] private string objectiveFragment = "面对执念";

        [Header("收尾（时间跳跃之后）")]
        [Tooltip("过场结束后玩家被送到的场景锚点 id（猪圈）。")]
        [SerializeField] private string pigstyAnchorId = "pigsty";

        [Tooltip("收尾剧情的起始节点。CSV 里 f01 起是「第二天清晨 → 明天见」。")]
        [SerializeField] private string endingStartNodeId = "f01";

        [Header("Demo 收屏（P6）")]
        [Tooltip("通关 Toast 之后，隔多久弹出「感谢试玩」屏。太短会盖住 Toast，太长玩家已经关窗。")]
        [SerializeField, Min(0f)] private float endScreenDelay = 2.6f;

        [Tooltip("关掉后不再自动弹感谢屏（正式发行版可关）。")]
        [SerializeField] private bool showEndScreen = true;

        // —— 跨场景进度（静态保留）——
        private static Step s_step = Step.SurfaceChat;

        // —— 本场景订阅的对象（用于退订，避免跨场景泄漏）——
        private DialogueRunner _runner;
        private ResonanceUI _resonanceUI;

        /// <summary>当前生效的导演实例。用于顶掉被常驻容器捎带过来的陈旧副本。</summary>
        private static Chapter1Director s_instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_step = Step.SurfaceChat;
            s_instance = null;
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
            s_step = Step.SurfaceChat;
            QuestTrackerUI.Clear();
        }

        private void Start()
        {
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

            // 用"场景里是否存在碎片出口"区分双层场景与碎片场景，而不是靠场景名字符串。
            bool isFragment = FindFirstObjectByType<FragmentExitInteractable>() != null;
            if (isFragment) ConfigureFragmentScene();
            else ConfigureLayerScene();
        }

        private void OnDestroy()
        {
            if (_runner != null) _runner.OnDialogueEnded -= OnDialogueEnded;
            if (_resonanceUI != null) _resonanceUI.OnResolved -= OnResonanceResolved;
        }

        // ============ 双层场景（现实 / 映界）编排 ============

        private void ConfigureLayerScene()
        {
            if (s_step == Step.SurfaceChat)
            {
                // 现实便利店：先锁住碎片入口，等对话结束再放行。
                SetFragmentEntryEnabled(false);
                QuestTrackerUI.SetObjective(objectiveSurface);
                _runner = FindFirstObjectByType<DialogueRunner>();
                if (_runner != null) _runner.OnDialogueEnded += OnDialogueEnded;
            }
            else if (s_step == Step.Reflectia)
            {
                // 已切到映界：碎片入口放行，自由走向入口。
                SetFragmentEntryEnabled(true);
                QuestTrackerUI.SetObjective(objectiveReflectia);
            }
            else if (s_step == Step.FragmentCleared)
            {
                // 从碎片世界回来：先回到现实层（WorldStateDirector 是 DontDestroyOnLoad，
                // 仍停在映界，这里即时复位，不演过渡），再只播一次时间跳跃。
                s_step = Step.Returned;
                WorldStateDirector.Instance?.ApplyLayerImmediate(WorldLayer.Surface);
                StartCoroutine(PlayTimeJump());
            }
            else // Returned：终态，确保可自由探索。
            {
                SetFragmentEntryEnabled(true);
                QuestTrackerUI.Clear();
            }
        }

        /// <summary>对话结束事件：现实便利店对话收尾 → 切到映界，并打开碎片入口。</summary>
        private void OnDialogueEnded()
        {
            if (s_step != Step.SurfaceChat) return; // 只对第一章主线对话生效一次
            WorldStateDirector.Instance?.EnterReflectia();
            s_step = Step.Reflectia;
            SetFragmentEntryEnabled(true);
            ToastUI.Show("你伏在柜台上睡着了，世界沉入映界……", 2.2f);
        }

        private void SetFragmentEntryEnabled(bool enabled)
        {
            var entry = FindFirstObjectByType<FragmentEntryInteractable>();
            if (entry != null && entry.enabled != enabled) entry.enabled = enabled;
        }

        // ============ 碎片世界编排 ============

        private void ConfigureFragmentScene()
        {
            // 进入碎片世界：先锁住退出之门，打赢共鸣对决才开。
            var exit = FindFirstObjectByType<FragmentExitInteractable>();
            if (exit != null) exit.enabled = false;

            QuestTrackerUI.SetObjective(objectiveFragment);

            _resonanceUI = FindFirstObjectByType<ResonanceUI>();
            if (_resonanceUI != null) _resonanceUI.OnResolved += OnResonanceResolved;
            else
                Debug.LogWarning(
                    "[Chapter1] 碎片世界里没有 ResonanceUI，共鸣对决胜利后无法自动开门。" +
                    "请确认碎片场景已挂 ResonanceUI。");
        }

        /// <summary>共鸣对决结束事件：胜利 → 解开退出之门并推进章节。</summary>
        private void OnResonanceResolved(bool resonated)
        {
            if (!resonated) return; // 梦境崩塌（失败）不解锁，玩家可重来
            s_step = Step.FragmentCleared;
            var exit = FindFirstObjectByType<FragmentExitInteractable>();
            if (exit != null) exit.enabled = true;
            ToastUI.Show("心结消解，归途之门在身后开启。", 2.2f);
        }

        // ============ 时间跳跃过场 ============

        /// <summary>
        /// 全屏淡入淡出过场：屏幕渐黑 → 显示大字「三个月后」→ 渐亮，期间锁输入、播放可选环境音。
        /// </summary>
        private IEnumerator PlayTimeJump()
        {
            InputLock.Lock();

            // 先等缩小穿越的白幕散尽，再起黑幕，避免白→黑瞬间交叠。
            yield return new WaitForSecondsRealtime(0.6f);

            var overlay = BuildTimeJumpOverlay();
            if (overlay == null)
            {
                InputLock.Unlock();
                yield break;
            }

            float fade = timeJumpTotal * fadeRatio;
            float hold = Mathf.Max(0.1f, timeJumpTotal - fade * 2f);

            // 淡入
            float t = 0f;
            while (t < fade)
            {
                t += Time.unscaledDeltaTime;
                overlay.style.opacity = Mathf.Lerp(0f, 1f, Mathf.Clamp01(t / fade));
                yield return null;
            }
            overlay.style.opacity = 1f;

            // 停留（含可选环境音）
            if (timeJumpAmbient != null && Camera.main != null)
                AudioSource.PlayClipAtPoint(timeJumpAmbient, Camera.main.transform.position);
            yield return new WaitForSecondsRealtime(hold);

            // 淡出
            t = 0f;
            while (t < fade)
            {
                t += Time.unscaledDeltaTime;
                overlay.style.opacity = Mathf.Lerp(1f, 0f, Mathf.Clamp01(t / fade));
                yield return null;
            }
            overlay.style.opacity = 0f;

            overlay.RemoveFromHierarchy();
            InputLock.Unlock();

            // 过场落幕 = 新的一天开始：把玩家送到猪圈，接上"明天见"的收尾剧情。
            // 顺序不能反：先解锁再开对话，否则对话自己上的锁会和这里的解锁打架。
            TeleportToPigsty();
            StartEndingDialogue();
        }

        /// <summary>
        /// 把玩家送到猪圈。
        ///
        /// 【为什么用锚点而不是写死坐标】
        /// 猪圈的位置属于场景，不属于剧情。写成常量后，美术一挪猪圈，
        /// 过场结束就会把人传到空气里 —— 而且这种 bug 只在整章通关那一刻才暴露。
        /// </summary>
        private void TeleportToPigsty()
        {
            var position = SceneAnchor.FindPosition(pigstyAnchorId);
            if (position == null)
            {
                Debug.LogWarning(
                    $"[Chapter1] 场景里找不到锚点 \"{pigstyAnchorId}\"，玩家留在原地。" +
                    "请确认跑过最新版的「创建双层灰盒场景」。");
                return;
            }

            var player = PlayerController.Instance;
            if (player == null)
            {
                Debug.LogWarning("[Chapter1] 场景里没有玩家控制器，无法传送到猪圈。");
                return;
            }

            player.Teleport(position.Value);
        }

        /// <summary>播放收尾剧情（第二天猪圈 → 明天见）。</summary>
        private void StartEndingDialogue()
        {
            if (string.IsNullOrEmpty(endingStartNodeId)) return;

            var runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                Debug.LogWarning("[Chapter1] 找不到 DialogueRunner，收尾剧情无法播放。");
                return;
            }

            _runner = runner;
            runner.StartDialogue(endingStartNodeId, OnEndingDialogueEnded);
        }

        /// <summary>收尾剧情播完：第一章真正结束，落一次自动存档。</summary>
        private void OnEndingDialogueEnded()
        {
            ToastUI.Show("第 1 章《小猪的新房》· 完", 3f);
            QuestTrackerUI.Clear();

            // 标记第一章已通关到存档（自动槽），让"最小可交付作品"留下进度痕迹。
            var save = SaveSystem.Instance;
            if (save?.Current != null)
            {
                save.Current.chapterId = "ch1";
                save.AutoSave();
            }

            if (showEndScreen) StartCoroutine(ShowEndScreenAfterToast());
        }

        /// <summary>
        /// 先让通关 Toast 读完，再落感谢屏。
        ///
        /// 【为什么隔开而不是立刻弹】
        /// Toast「第 1 章·完」是这一章的最后一句话，它是情绪的句号。
        /// 感谢屏盖在它上面，玩家会以为程序出错了；隔 2.6 秒，两句话各自说完。
        /// </summary>
        private IEnumerator ShowEndScreenAfterToast()
        {
            yield return new WaitForSecondsRealtime(endScreenDelay);
            DemoEndScreen.Show();
        }

        private VisualElement BuildTimeJumpOverlay()
        {
            var doc = FindFirstObjectByType<UIDocument>();
            if (doc == null || doc.rootVisualElement == null)
            {
                Debug.LogWarning(
                    "[Chapter1] 时间跳跃过场找不到 UIDocument，无法显示文字。");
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

            var label = new Label(timeJumpTitle);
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
