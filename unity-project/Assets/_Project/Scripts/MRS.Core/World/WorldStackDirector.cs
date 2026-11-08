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

        /// <summary>
        /// 本实例是否持有输入锁。
        ///
        /// 【为什么必须记"这是我锁的"】
        /// InputLock 是全局单一事实源，谁都能解。若本实例在没锁过时也去 Unlock()，
        /// 会把别人（对话、共鸣对决、时间跳跃过场）正当持有的锁一并解掉 ——
        /// 那是另一类"演出还在放，人已经能走了"的错。
        /// 只有自己锁过才负责解；同时这也是"穿越没走完就被销毁"时的兜底依据。
        /// </summary>
        private bool _holdsLock;

        /// <summary>进场淡出是否从全白开始（经由缩小穿越到达时为 true）。</summary>
        private bool _fadeFromFullWhite;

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

            // 换场景兜底。重复订阅在 Domain Reload 关闭时会叠加，先退再订。
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>
        /// 跨场景的输入锁看门狗。
        ///
        /// 【不变式】只有"缩小穿越"允许把输入锁带过场景边界（由 s_pendingArrival 标记），
        /// 而且它已经由旧实例的 <see cref="OnDisable"/> 解掉、由新实例的
        /// <see cref="ArriveFade"/> 重新锁上。除此之外，任何跨场景存活下来的锁都是陈旧锁，
        /// 一律清掉 —— 这是"输入永久锁死"的最后一道兜底，
        /// 即便某个场景忘了挂 WorldStackDirector 也不会再出现走不动的死局。
        /// </summary>
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (s_pendingArrival) return;
            // 【清场例外 · 跨场景陈旧锁兜底】这里必须用无参 Unlock() 一次清空所有来源，
            // 不能改成 Unlock(InputLockSource.Cutscene)。理由（子项 C 取证，2026-11-09 mcp Play 前置①）：
            //   ① 路 2 收口后，生产代码里 Dialogue 锁的唯一入口是 DialogueRunner.StartDialogueAt:340
            //      的 Lock(InputLockSource.Dialogue)；DialogueRunner 只有 Awake，没有 OnDisable / OnDestroy
            //      解锁，仅在 End() 与图解析失败分支 Unlock(Dialogue)。因此「对话进行中切场景」时，
            //      Dialogue 锁会随静态 InputLock 一起活过场景边界 —— 陈旧锁不只来自 Cutscene。
            //   ② 前置① T2 反证：s_pendingArrival=true 时本方法 :128 提前 return，构造的
            //      [Dialogue, Cutscene] 锁原样保留，证明锁确实能被带过边界；
            //      T1（pending=false 调本方法）与 T3（反射调 Start）都把两种来源全清为 []。
            //   ③ 若改成按来源只清 Cutscene，残留的 Dialogue 陈旧锁会让新场景开局即锁输入
            //      （IsLocked=true、玩家走不动、无报错），这道跨场景看门狗就形同虚设。
            // 无参 Unlock() 是 InputLock.cs:61-69 明确登记的三类用途之一
            // （测试夹具清场 / 跨场景陈旧锁兜底 / 编辑器诊断应急复位），此处属第二类，不是误用。
            InputLock.Unlock();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // 【陈旧实例必须让位 —— 这是"进了新场景却动不了"的关键修复】
                // DontDestroyOnLoad 的作用域是整个 GameObject：本组件只要与某个常驻单例
                // （SaveSystem / WorldStateDirector）共用一个容器，上一场景的整个容器
                // ——连同本组件——就会被捎带存活到新场景。那个陈旧实例的 Start 早已跑过，
                // 永远不会执行"到达淡出 + 解锁输入"，于是新场景里玩家一动不动。
                // 本类按设计就是"每个场景各一个实例"，所以本场景的实例必须接管。
                if (Instance.gameObject.scene != gameObject.scene)
                {
                    var stale = Instance;
                    Instance = this;

                    // 只销毁那个陈旧组件（不是它的容器）。
                    // 它的 OnDisable 会顺带把自己持有的输入锁解掉 —— 谁锁的谁解。
                    Destroy(stale);
                }
                else
                {
                    Debug.LogWarning(
                        "[WorldStack] 同一场景内存在多个实例，销毁多出来的这一个组件。", this);
                    Destroy(this);
                    return;
                }
            }

            Instance = this;
            _overlay = overexposureOverlay;
        }

        private void Start()
        {
            // 交接标记一次性消费：先把标记摘掉，再决定怎么演。
            // 若留着它，一旦本次 ArriveFade 因任何原因没跑完，
            // 之后所有换场景都会被看门狗当作"穿越中"跳过解锁 —— 死锁会被固化。
            bool arriving = s_pendingArrival;
            s_pendingArrival = false;
            _fadeFromFullWhite = arriving;

            if (arriving)
            {
                ArriveFade();
                return;
            }

            // 非穿越进入本场景（直接 Play、读档、菜单重开）：
            // 任何从上一场存活下来的锁都是陈旧锁，到这里必须清掉。
            //
            // 顺带兜住另一半"人动不了"的成因：timeScale 卡在 0。
            // FixedUpdate 在 timeScale=0 时根本不会被调用，PlayerController 就算没被锁
            // 也一帧都走不动。任何暂停菜单都会在换场景前自行关闭，
            // 所以"新场景开局 timeScale=0"同样是陈旧状态，必须复位。
            IsTransitioning = false;

            if (InputLock.IsLocked || Mathf.Approximately(Time.timeScale, 0f))
            {
                Debug.LogWarning(
                    "[WorldStack] 进入新场景时发现陈旧的输入锁 / timeScale=0，已强制复位。" +
                    "若这条日志频繁出现，说明有系统把锁或暂停带过了场景边界，应改为在自身 OnDisable 里释放。",
                    this);
            }

            // 【清场例外 · 新场景开局陈旧锁强制复位】同样必须用无参 Unlock() 全清，
            // 不能改成 Unlock(InputLockSource.Cutscene)。理由（子项 C 取证，2026-11-09 mcp Play 前置①）：
            //   ① 路 2 收口后，Dialogue 锁唯一入口是 DialogueRunner.StartDialogueAt:340 的
            //      Lock(InputLockSource.Dialogue)；DialogueRunner 无 OnDisable / OnDestroy 解锁，
            //      仅在 End() 与图解析失败分支 Unlock(Dialogue)，对话中切场景会把它带过边界。
            //   ② 前置① T2 反证（s_pendingArrival=true → 看门狗跳过清场、[Dialogue, Cutscene] 原样保留）
            //      证明带过边界的是「所有来源」而非仅 Cutscene；T3 反射调本 Start() 把它们全清为 []，
            //      说明本分支正是那道兜底。
            //   ③ 若改成按来源只清 Cutscene，Dialogue 陈旧锁会残留，新场景开局即锁输入
            //      （IsLocked=true、玩家走不动、无报错），与 :189-195 的复位告警意图相悖。
            // 本处与 OnSceneLoaded 的无参全清是同一不变式的两道冗余兜底；本次零行为改动，仅补注释。
            InputLock.Unlock();
            if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = 1f;
        }

        private void OnDisable()
        {
            // 谁锁的谁解。穿越演出没走完就被禁用（切场景是最常见的一种）时，
            // 绝不能把输入永久留在锁定态 —— 那是「游戏没崩，但玩家动不了」的最坏形态。
            // 新场景若需要继续锁，会在自己的 Start 里由 ArriveFade 重新锁上。
            if (_crossing != null)
            {
                StopCoroutine(_crossing);
                _crossing = null;
            }

            ReleaseLock();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>只在自己持有锁时才解锁，避免误解别人的锁。</summary>
        private void ReleaseLock()
        {
            if (!_holdsLock) return;
            _holdsLock = false;
            InputLock.Unlock(InputLockSource.Cutscene);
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
            InputLock.Lock(InputLockSource.Cutscene);
            _holdsLock = true;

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
            // 旧实例的 OnDisable 在切场景那一刻已经把锁解掉了（谁锁的谁解）。
            // 白幕还没散时必须重新锁上，否则玩家能在全白画面里先走出一段。
            IsTransitioning = true;
            InputLock.Lock(InputLockSource.Cutscene);
            _holdsLock = true;

            if (_fadeFromFullWhite)
            {
                var cam = ResolveCamera();
                if (cam != null) cam.orthographicSize = s_arrivalSize;
            }

            StartCoroutine(FadeIn());
        }

        private IEnumerator FadeIn()
        {
            float startAlpha = _fadeFromFullWhite ? 1f : 0f;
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

            // 谁锁的谁解：即便演出中途被打断，也绝不留输入锁死。
            s_pendingArrival = false;
            _fadeFromFullWhite = false;
            IsTransitioning = false;
            ReleaseLock();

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
