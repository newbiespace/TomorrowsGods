using System;
using UnityEngine;
using MRS.Core.Controls;
using MRS.Core.Save;
using MRS.Core.UI;

namespace MRS.Core.World
{
    /// <summary>
    /// 心尘数值源。映界探索时随时间累积，满则"自然醒来"回到现实。
    ///
    /// 【它是什么】
    /// 映界不是副本，是一片会呼吸的地方。待得越久，梦境越承不住你 ——
    /// 心尘就是这个"承不住"的读数。它给映界探索一个温柔的节奏：
    /// 不是限时任务，不是倒计时，而是"该回去了"的提示。
    ///
    /// 【它绝不是什么 —— 设计红线】
    /// 满值醒来**不是失败**：不扣任何进度、无 Game Over、无重试成本，
    /// 醒来后心尘清零，玩家想再进去随时可以。
    /// 它只做一件事：让"在映界里待着"这件事有代价感，而这个代价是时间，不是惩罚。
    ///
    /// 【为什么是场景级组件，而不是常驻单例】
    /// 碎片世界里"暂停累积"是设计需求。做成场景级组件后，
    /// 碎片场景不挂它就自然不累积 —— 不需要额外的"是否在碎片内"判断与开关。
    /// 结构即行为，比一个 bool 字段可靠。
    /// </summary>
    public class DustSystem : MonoBehaviour
    {
        public static DustSystem Instance { get; private set; }

        /// <summary>心尘变化。参数：(当前值, 上限)。UI 订阅它即可，不需要每帧轮询。</summary>
        public static event Action<int, int> OnDustChanged;

        /// <summary>心尘满、被送回现实。供剧情/音效挂钩。</summary>
        public static event Action OnForcedAwake;

        [Header("节奏")]
        [Tooltip("心尘上限。与 DialogueUI 的 dustMax 保持一致（玩法系统 §3.3 定为 20）。")]
        [SerializeField, Min(1)] private int dustMax = 20;

        [Tooltip("每秒累积多少点心尘。0.35 → 约 57 秒走满 —— 够走完一趟映界，又不至于让人忘记它的存在。")]
        [SerializeField, Min(0f)] private float dustPerSecond = 0.35f;

        [Header("预警")]
        [Tooltip("到达上限的这个比例时，UI 转为提醒色。")]
        [SerializeField, Range(0f, 1f)] private float warnRatio = 0.75f;

        [Header("醒来")]
        [Tooltip(
            "醒来提示。必须同时说清两件事：发生了什么、以及怎么回去。\n" +
            "只说前半句的后果是玩家站在现实层发呆 —— 他不知道自己还能再沉进去，" +
            "也不知道是按 T。这条提示是「无惩罚」承诺的一部分：醒来不是终点，是换个地方继续。")]
        [TextArea(1, 3)]
        [SerializeField] private string awakeMessage =
            "梦承不住了 —— 你在坡上醒了过来。\n按 T 可以再沉进去。";

        [SerializeField, Min(0.5f)] private float awakeToastSeconds = 2.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            OnDustChanged = null;
            OnForcedAwake = null;
        }

        private float _accumulator;
        private int _dust;
        private bool _awakeTriggered;

        public int Value => _dust;
        public int Max => Mathf.Max(1, dustMax);

        /// <summary>是否处于预警区间（含满值）。</summary>
        public bool IsWarning => _dust >= Mathf.RoundToInt(Max * warnRatio);

        // ============================================================
        //  生命周期
        // ============================================================

        private void Awake()
        {
            // 纪律：每场景一个实例，守卫必须是"本场景实例接管"而非"销毁新来的"。
            if (Instance != null && Instance != this)
            {
                if (Instance.gameObject.scene != gameObject.scene)
                {
                    Destroy(Instance.gameObject);
                }
                else
                {
                    Destroy(this);
                    return;
                }
            }

            Instance = this;
        }

        private void OnEnable()
        {
            WorldStateDirector.OnLayerChanged += OnLayerChanged;

            // 读档恢复：心尘是存档字段，中途退出不该白攒。
            var save = SaveSystem.Instance;
            if (save?.Current != null) _dust = Mathf.Clamp(save.Current.dust, 0, Max);

            PushChanged();
        }

        private void OnDisable()
        {
            WorldStateDirector.OnLayerChanged -= OnLayerChanged;
        }

        private void Update()
        {
            var wd = WorldStateDirector.Instance;
            if (wd == null) return;
            if (wd.CurrentLayer != WorldLayer.Reflectia) return;

            // 【为什么用 InputLock 而不是"是否在对话中"】
            // 过渡演出、对话、共鸣对决、暂停 —— 这些时刻玩家都无法操作。
            // 在玩家读一句台词时被强制送回现实，是最令人反感的设计：
            // 他会觉得游戏在抢他的时间。演出期间时间不该对玩家不利。
            // InputLock 是这些状态的最小公共判据，不需要每个系统各自上报。
            if (InputLock.IsLocked) return;
            if (_awakeTriggered) return;
            if (dustPerSecond <= 0f) return;

            _accumulator += Time.deltaTime * dustPerSecond;
            if (_accumulator < 1f) return;

            int whole = Mathf.FloorToInt(_accumulator);
            _accumulator -= whole;
            Add(whole);
        }

        // ============================================================
        //  数值操作
        // ============================================================

        /// <summary>增减心尘（剧情、道具可用）。自动夹在 [0, Max]。</summary>
        public void Add(int delta)
        {
            if (delta == 0) return;

            int next = Mathf.Clamp(_dust + delta, 0, Max);
            if (next == _dust) return;

            _dust = next;
            Persist();

            if (_dust >= Max && !_awakeTriggered) ForceAwake();
            else PushChanged();
        }

        /// <summary>清零。醒来后与现实层常态都走这里。</summary>
        public void Clear()
        {
            if (_dust == 0)
            {
                PushChanged();
                return;
            }

            _dust = 0;
            _accumulator = 0f;
            _awakeTriggered = false;
            Persist();
            PushChanged();
        }

        // ============================================================
        //  醒来
        // ============================================================

        private void ForceAwake()
        {
            _awakeTriggered = true;
            _accumulator = 0f;
            PushChanged();

            // 走正常的切层演出（薄雾 + 输入锁），不要瞬移。
            // 瞬移会让玩家以为程序出错；有过渡他才知道"我醒过来了"。
            var wd = WorldStateDirector.Instance;
            if (wd != null) wd.SetLayer(WorldLayer.Surface);
            else Clear(); // 没有世界层系统时至少别卡在满值

            if (!string.IsNullOrWhiteSpace(awakeMessage))
                ToastUI.Show(GameInput.LocalizeKeyHint(awakeMessage), awakeToastSeconds);

            OnForcedAwake?.Invoke();

            // 醒来是"一次失去（中断探索）+ 一次得到（带着见闻回到现实）"，
            // 落一次自动存档，让这次中断不会因意外退出而丢失。
            SaveSystem.Instance?.AutoSave();
        }

        private void OnLayerChanged(WorldLayer layer)
        {
            // 回到现实即尘埃散尽。不衰减、不保留 ——
            // 如果保留残值，玩家第二次进映界会立刻又满，节奏变成连续的打断。
            if (layer == WorldLayer.Surface) Clear();
            else PushChanged();
        }

        // ============================================================
        //  持久化与通知
        // ============================================================

        /// <summary>
        /// 只更新内存里的存档对象，不触发写盘。
        /// 心尘每秒变几次，每变一次就落盘是无谓的 IO；
        /// 真正写盘交给既有时机（切层、交互、醒来）。
        /// </summary>
        private void Persist()
        {
            var save = SaveSystem.Instance;
            if (save?.Current != null) save.Current.dust = _dust;
        }

        private void PushChanged() => OnDustChanged?.Invoke(_dust, Max);
    }
}
