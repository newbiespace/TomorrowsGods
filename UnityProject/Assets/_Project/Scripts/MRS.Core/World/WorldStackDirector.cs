using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MRS.Core.World
{
    /// <summary>
    /// 世界层深度。现实 / 映界之外，碎片世界是第三级（L3）。
    /// 数值仅用于状态呈现，不参与运算。
    /// </summary>
    public enum WorldDepth
    {
        /// <summary>现实（白天青禾镇）。</summary>
        Surface = 0,

        /// <summary>映界（与现实同坐标的梦境层）。</summary>
        Reflectia = 1,

        /// <summary>碎片世界（缩小穿越进入的记忆内部）。</summary>
        Fragment = 2,
    }

    /// <summary>
    /// L3 世界栈：管理「现实 / 映界 / 碎片世界」三级场景的进出与"缩小穿越"演出。
    ///
    /// 【架构约束 — 与 WorldStateDirector 一致】
    /// 1. 本类是碎片进出的"单一状态源"。任何系统不得自行保存"当前在哪个世界"的副本，
    ///    必须订阅 <see cref="OnDepthChanged"/>。
    /// 2. 进入/离开都是一次性 Apply：锁输入 → 镜头缩放 + 过曝 → 加载场景，中途不拆成碎片写入。
    ///
    /// 【为什么用镜头穿越 + 场景交接，而不是真缩放玩家】
    /// 见 30-技术/02-技术原型方案-同图异层 §3.1：真实缩放带来物理/碰撞/动画比例失真，
    /// 收益远小于成本。这里只用正交相机的 orthographicSize 做"推近感"，
    /// 规范节拍：映界 8.0 → 碎片 3.2（进入），反向拉远（离开）。
    ///
    /// 【跨场景交接怎么做到】
    /// 本组件不 DontDestroyOnLoad——每个场景各有一个实例。
    /// 加载前把"待到达"信息写进静态字段 s_pendingArrival，新场景的实例在 Start 里读它、
    /// 把全白遮罩淡出、回交控制权。两次 LoadScene 之间屏幕始终被遮罩盖住，切换无闪。
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldStackDirector : MonoBehaviour
    {
        [Header("镜头")]
        [Tooltip("留空则自动取 Camera.main。进入碎片时镜头正交尺寸收到此值（贴脸特写）。")]
        [SerializeField] private Camera mainCamera;

        [Tooltip("进入 / 离开碎片的镜头正交尺寸目标。规范：映界 8.0 → 碎片 3.2。")]
        [SerializeField] private float zoomSizeFragment = 3.2f;

        [SerializeField] private float zoomSizeSurface = 8.0f;

        [Header("过曝遮罩")]
        [Tooltip("穿越时盖全屏的过曝遮罩（CanvasGroup）。留空则无闪光，仅缩放。")]
        [SerializeField] private CanvasGroup overexposureOverlay;

        [SerializeField, Range(0f, 1f)] private float exposurePeak = 0.9f;

        [Header("时长")]
        [SerializeField, Min(0.4f)] private float enterDuration = 1.6f;
        [SerializeField, Min(0.4f)] private float exitDuration = 1.2f;
        [SerializeField, Min(0.1f)] private float arrivalFadeDuration = 0.5f;

        [Header("兜底")]
        [Tooltip("返回栈为空时（例如直接 Play 碎片场景）回退到的场景名。")]
        [SerializeField] private string defaultReturnScene = "LayerSandbox";

        // ---- 运行时状态 ----
        private Coroutine _crossing;
        private CanvasGroup _overlay;
        private readonly Stack<string> _returnStack = new Stack<string>();

        /// <summary>是否正在穿越演出中。交互系统据此拒绝触发。</summary>
        public bool IsTransitioning { get; private set; }

        /// <summary>当前世界深度（进入碎片后变 Fragment，返回变 Reflectia）。</summary>
        public WorldDepth CurrentDepth { get; private set; } = WorldDepth.Surface;

        /// <summary>深度变化事件（仅在到达新世界时触发一次）。</summary>
        public static event Action<WorldDepth> OnDepthChanged;

        public static WorldStackDirector Instance { get; private set; }

        // 跨场景交接：旧场景在加载前写入，新场景 Start 读取后清除
        private static bool s_pendingArrival;
        private static float s_arrivalSize;
        private static WorldDepth s_arrivalDepth;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            OnDepthChanged = null;
            s_pendingArrival = false;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning(
                    "[WorldStack] 场景中存在多个实例，销毁后来的一个。本类必须全局唯一。", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _overlay = overexposureOverlay;
        }

        private void Start()
        {
            // 经由缩小穿越到达本场景：把全白遮罩淡出、回交控制权
            if (s_pendingArrival) ArriveFade();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ============ 外部入口 ============

        /// <summary>进入碎片世界：锁定输入、镜头推近、过曝、加载目标场景。</summary>
        /// <param name="fragmentScene">目标碎片场景名（需在 Build Settings 中）。</param>
        /// <param name="returnScene">离开时回到的场景名（压入返回栈）。</param>
        /// <param name="requestSave">是否在穿越前自动存档。</param>
        public void EnterFragment(string fragmentScene, string returnScene, bool requestSave = true)
        {
            if (IsTransitioning) return;
            if (string.IsNullOrEmpty(fragmentScene))
            {
                Debug.LogWarning("[WorldStack] EnterFragment：目标碎片场景名为空。");
                return;
            }

            _returnStack.Push(returnScene);
            BeginCrossing(zoomSizeFragment, fragmentScene, WorldDepth.Fragment, enterDuration, requestSave);
        }

        /// <summary>离开碎片世界：从返回栈弹出场景名，镜头拉远、过曝、加载回去。</summary>
        public void ExitFragment()
        {
            if (IsTransitioning) return;

            string returnScene;
            if (_returnStack.Count == 0)
            {
                if (string.IsNullOrEmpty(defaultReturnScene))
                {
                    Debug.LogWarning("[WorldStack] ExitFragment：返回栈与兜底场景均为空，无法离开。");
                    return;
                }
                Debug.LogWarning("[WorldStack] 返回栈为空，回退到 defaultReturnScene。");
                returnScene = defaultReturnScene;
            }
            else
            {
                returnScene = _returnStack.Pop();
            }

            BeginCrossing(zoomSizeSurface, returnScene, WorldDepth.Reflectia, exitDuration, true);
        }

        // ============ 穿越演出 ============

        private void BeginCrossing(float zoomSize, string loadName, WorldDepth depth,
            float duration, bool requestSave)
        {
            IsTransitioning = true;
            InputLock.Lock();

            // 反射式解耦：存档系统自身启动时注册到 WorldStateDirector.SaveRequest，
            // 避免 Core 程序集反向依赖具体的存档实现（同 LayerTransitionDirector 的做法）。
            if (requestSave) WorldStateDirector.SaveRequest?.Invoke();

            if (_crossing != null) StopCoroutine(_crossing);
            _crossing = StartCoroutine(Crossing(zoomSize, loadName, depth, duration));
        }

        private IEnumerator Crossing(float zoomSize, string loadName, WorldDepth depth, float duration)
        {
            var cam = ResolveCamera();
            float startSize = cam != null ? cam.orthographicSize : zoomSize;
            float zoomPhase = duration * 0.7f;
            float elapsed = 0f;

            // 第一段：镜头推近 + 过曝渐起（smoothstep，天然缓入缓出）
            while (elapsed < zoomPhase)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(elapsed / zoomPhase);
                float e = k * k * (3f - 2f * k);
                if (cam != null) cam.orthographicSize = Mathf.Lerp(startSize, zoomSize, e);
                SetExposure(Mathf.Lerp(0f, exposurePeak, e));
                yield return null;
            }

            // 收尾：全白盖屏，藏住场景切换的瞬间（用 unscaledTime 计时，
            // 即便撞上 timeScale=0 的暂停也不会让解锁被无限推迟）。
            SetExposure(1f);
            s_pendingArrival = true;
            s_arrivalSize = zoomSize;
            s_arrivalDepth = depth;

            yield return new WaitForSecondsRealtime(duration * 0.12f);

            // 全屏白幕下加载，场景跳变被完全遮住；新场景的 WorldStackDirector 负责淡出。
            SceneManager.LoadScene(loadName);
            _crossing = null;
        }

        private void ArriveFade()
        {
            IsTransitioning = true; // 进场白幕期间保持锁定

            if (s_pendingArrival)
            {
                var cam = ResolveCamera();
                if (cam != null) cam.orthographicSize = s_arrivalSize;
            }

            StartCoroutine(FadeIn());
        }

        private IEnumerator FadeIn()
        {
            float startAlpha = s_pendingArrival ? 1f : 0f;
            if (_overlay != null)
            {
                _overlay.alpha = startAlpha;
                _overlay.blocksRaycasts = startAlpha > 0.01f;

                float t = 0f;
                while (t < arrivalFadeDuration)
                {
                    t += Time.unscaledDeltaTime;
                    float a = Mathf.Lerp(startAlpha, 0f, Mathf.Clamp01(t / arrivalFadeDuration));
                    _overlay.alpha = a;
                    _overlay.blocksRaycasts = a > 0.01f;
                    yield return null;
                }

                _overlay.alpha = 0f;
                _overlay.blocksRaycasts = false;
            }

            // 谁锁的谁解：穿越没走完就被禁用（切场景）也绝不留输入锁死。
            s_pendingArrival = false;
            IsTransitioning = false;
            InputLock.Unlock();

            CurrentDepth = s_arrivalDepth;
            OnDepthChanged?.Invoke(CurrentDepth);
            s_arrivalDepth = WorldDepth.Surface;
        }

        private Camera ResolveCamera()
        {
            if (mainCamera != null) return mainCamera;
            return Camera.main;
        }

        private void SetExposure(float value)
        {
            if (_overlay == null) return;
            _overlay.alpha = value;
            _overlay.blocksRaycasts = value > 0.01f;
        }
    }
}
