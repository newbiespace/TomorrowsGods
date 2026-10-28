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

        [Header("自动挂接")]
        [SerializeField] private bool subscribeOnEnable = true;

        private Coroutine _running;

        private void OnEnable()
        {
            if (!subscribeOnEnable) return;
            if (TryGetComponent(out WorldStateDirector director))
                WorldStateDirector.OnTransitionStateChanged += OnTransitionStateChanged;
        }

        private void OnDisable()
        {
            WorldStateDirector.OnTransitionStateChanged -= OnTransitionStateChanged;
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

            if (mistOverlay != null)
            {
                mistOverlay.blocksRaycasts = true;
                yield return FadeMist(0f, 0.25f, mistInDuration);
                yield return new WaitForSeconds(mistHoldDuration);
                yield return FadeMist(0.25f, 0f, mistOutDuration);
                mistOverlay.blocksRaycasts = false;
            }
            else
            {
                // 没有薄雾时，至少要等过渡主体走完
                yield return new WaitForSeconds(
                    mistInDuration + mistHoldDuration + mistOutDuration);
            }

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
