using System;
using System.Collections;
using MRS.Core.World;
using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 输入锁定。层间过渡期间必须锁输入，否则玩家能触发对话打断演出。
    ///
    /// 【实现原则】
    /// 用全局静态标志而不是逐个控件禁用：
    /// 对话、调查、交互系统都订阅 InputLock 的事件，
    /// 比在每个系统里写 if (locked) return 更容易维护。
    /// </summary>
    public static class InputLock
    {
        public static bool IsLocked { get; private set; }

        /// <summary>锁定状态变化。参数为是否已锁定。</summary>
        public static event Action<bool> OnLockChanged;

        public static void Set(bool locked)
        {
            if (IsLocked == locked) return;
            IsLocked = locked;
            OnLockChanged?.Invoke(locked);
        }

        public static void Lock() => Set(true);
        public static void Unlock() => Set(false);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsLocked = false;
            OnLockChanged = null;
        }
    }

    /// <summary>
    /// 层间过渡演出。
    ///
    /// 时序设计（总长 0.8 秒）：
    ///   0.00  锁定输入 + 触发存档
    ///   0.00  淡入薄雾（遮住贴图跳变）
    ///   0.05  贴图交叉淡入（由 SkinAnchor 的着色器处理）
    ///   0.10  光照插值（世界层系统处理）
    ///   0.45  薄雾淡出 + 解锁输入
    ///
    /// 【为什么需要薄雾】
    /// 贴图切换的瞬间（blend 跨过 0.5，附加物切换显隐）会有可见跳变。
    /// 一层薄雾能盖住它，让过渡读起来像「世界在变」而不是「画面在闪」。
    /// </summary>
    [RequireComponent(typeof(WorldStateDirector))]
    public class LayerTransitionDirector : MonoBehaviour
    {
        [Header("薄雾")]
        [Tooltip("过渡时覆盖全屏的遮罩。留空则不显示薄雾")]
        [SerializeField] private CanvasGroup mistOverlay;

        [Header("时序")]
        [SerializeField, Range(0f, 0.3f)] private float mistInDuration = 0.12f;
        [SerializeField, Range(0.2f, 0.6f)] private float mistHoldDuration = 0.28f;
        [SerializeField, Range(0.1f, 0.5f)] private float mistOutDuration = 0.18f;

        [Tooltip("薄雾峰值不透明度。0.25 足够盖住贴图跳变，再高就成了黑屏")]
        [SerializeField, Range(0f, 1f)] private float mistPeakAlpha = 0.25f;

        [Header("输入锁")]
        [Tooltip("最短锁定时长（秒）。优先取 WorldStateDirector 的过渡时长；场景里没有它时用这个值。")]
        [SerializeField, Min(0f)] private float fallbackLockDuration = 0.8f;

        [Tooltip("最长锁定时长（秒）。无论演出卡在哪一步，到点必须解锁 —— 这是一道硬上限。")]
        [SerializeField, Min(0.1f)] private float maxLockDuration = 5f;

        [Header("自动挂接")]
        [SerializeField] private bool subscribeOnEnable = true;

        private Coroutine _running;
        private WorldStateDirector _director;

        private void OnEnable()
        {
            // 不管订不订阅都缓存导演：锁定时长要问它要过渡时长
            TryGetComponent(out _director);
            if (!subscribeOnEnable) return;
            WorldStateDirector.OnTransitionStateChanged += OnTransitionStateChanged;
        }

        private void OnDisable()
        {
            WorldStateDirector.OnTransitionStateChanged -= OnTransitionStateChanged;

            // 谁锁的谁解。过渡没走完就被禁用（切场景、被剧情移除）时，
            // 绝不能把输入永久留在锁定态 —— 那是「游戏没崩，但玩家动不了」的最坏形态。
            if (_running == null) return;
            StopCoroutine(_running);
            _running = null;
            InputLock.Unlock();
        }

        private void OnTransitionStateChanged(bool transitioning)
        {
            if (!transitioning) return;
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(PlayMist());
        }

        private IEnumerator PlayMist()
        {
            InputLock.Lock();

            // 用 unscaledTime 计时：若过场撞上 timeScale=0 的暂停，计时不该跟着停 ——
            // 否则解锁会被无限推迟，玩家解除暂停后依然动不了。
            float start = Time.unscaledTime;

            if (mistOverlay != null)
            {
                mistOverlay.blocksRaycasts = true;
                yield return FadeMist(0f, mistPeakAlpha, mistInDuration);
                yield return new WaitForSeconds(mistHoldDuration);
                yield return FadeMist(mistPeakAlpha, 0f, mistOutDuration);
                mistOverlay.blocksRaycasts = false;
            }
            else
            {
                // 没有薄雾时，至少要等过渡主体走完
                yield return new WaitForSeconds(
                    mistInDuration + mistHoldDuration + mistOutDuration);
            }

            // 薄雾演出（约 0.58s）比世界层混合（0.8s）短。
            // 雾散了但贴图还在渐变时解锁，玩家能打断一次尚未完成的演出，
            // 表现为「画面还在变，人却已经能走了」。这里把差额补足。
            float minLock = _director != null
                ? _director.TransitionDuration
                : fallbackLockDuration;

            while (Time.unscaledTime - start < minLock
                   && Time.unscaledTime - start < maxLockDuration)
                yield return null;

            InputLock.Unlock();
            _running = null;
        }

        private IEnumerator FadeMist(float from, float to, float duration)
        {
            if (mistOverlay == null) yield break;

            mistOverlay.alpha = from;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                mistOverlay.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
                yield return null;
            }
            mistOverlay.alpha = to;
        }

        /// <summary>玩家点击「跳过」时调用：立刻结束过渡。</summary>
        public void SkipTransition()
        {
            if (_running != null) StopCoroutine(_running);
            if (mistOverlay != null)
            {
                mistOverlay.alpha = 0f;
                mistOverlay.blocksRaycasts = false;
            }
            InputLock.Unlock();
            _running = null;
        }
    }
}
