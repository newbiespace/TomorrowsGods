using System;
using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 世界层：现实 / 映界。
    /// 注意：此处刻意使用 0/1 数值而非 enum 参与运算，
    /// 因为混值（过渡中）本身就是合法状态，enum 无法表达"一半"。
    /// </summary>
    public enum WorldLayer
    {
        /// <summary>现实层：白天的青禾镇。</summary>
        Surface = 0,

        /// <summary>映界：与现实同坐标的梦境层。</summary>
        Reflectia = 1
    }

    /// <summary>
    /// 世界层状态机与全局混合值。
    ///
    /// 【架构约束 — 不可违反】
    /// 1. 本类是"单一状态源"（Single Source of Truth）。
    ///    任何系统都不得自行保存"当前是现实还是映界"的副本，必须订阅 OnBlendChanged。
    /// 2. 状态切换是"一次性 Apply"，禁止异步分批写入，否则多锚点切换会状态错乱。
    /// 3. blend 是过渡进度（0=现实，1=映界），过渡中它是合法值。
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldStateDirector : MonoBehaviour
    {
        [Header("过渡设置")]
        [Tooltip("现实→映界 / 映界→现实 的过渡时长（秒）。原型阶段建议 0.8")]
        [SerializeField, Min(0.05f)] private float transitionDuration = 0.8f;

        [Header("昼夜（0=现实白天, 1=映界夜）")]
        [Tooltip("影响全局光照强度与色调，建议由时间系统驱动")]
        [SerializeField, Range(0f, 1f)] private float dayNightFactor = 0f;

        // ---- 运行时状态 ----
        private float _blend;
        private float _blendTarget;
        private float _blendVelocity;
        private bool _isTransitioning;

        /// <summary>当前世界层（仅在过渡结束时代表最终状态）。</summary>
        public WorldLayer CurrentLayer { get; private set; } = WorldLayer.Surface;

        /// <summary>
        /// 混合值：0 = 完全现实，1 = 完全映界，过渡中为中间值。
        /// 视觉层应当基于此值插值，而不是基于 CurrentLayer 做硬切换。
        /// </summary>
        public float Blend => _blend;

        /// <summary>是否正在过渡中。交互系统据此拒绝玩家输入。</summary>
        public bool IsTransitioning => _isTransitioning;

        /// <summary>
        /// 过渡时长（秒）。过渡演出据此决定输入锁的最短时长。
        /// 只对外暴露只读值：duration 的修改权留在 Inspector，避免运行时被别的系统篡改。
        /// </summary>
        public float TransitionDuration => Mathf.Max(0.05f, transitionDuration);

        /// <summary>昼夜因子，供光照与色调插值使用。</summary>
        public float DayNightFactor
        {
            get => dayNightFactor;
            set => dayNightFactor = Mathf.Clamp01(value);
        }

        /// <summary>层状态变化事件（仅在过渡完成时触发一次）。</summary>
        public static event Action<WorldLayer> OnLayerChanged;

        /// <summary>混合值每帧变化事件（视觉层可订阅此事件做插值）。</summary>
        public static event Action<float> OnBlendChanged;

        /// <summary>过渡开始/结束事件。用于锁定输入、播放音效、存档。</summary>
        public static event Action<bool> OnTransitionStateChanged;

        /// <summary>
        /// 静态单例。刻意不实现为普通 Instance 属性，
        /// 以便在 Domain Reload 关闭时仍能从静态重置入口清理。
        /// </summary>
        public static WorldStateDirector Instance { get; private set; }

        /// <summary>
        /// 静态状态重置。
        ///
        /// 【重要】本项目在 Project Settings 中关闭了 Domain Reload（迭代提速 30%-50%），
        /// 代价是静态字段在退出 Play 模式后不会自动重置。
        /// 若不做此清理，会出现"第二次运行游戏时状态还是映界"这类幽灵 Bug。
        ///
        /// 该方法通过 SubsystemRegistration 注册，保证每次运行都执行。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;

            // 注意：CurrentLayer / _blend / _isTransitioning 都是实例成员，
            // 静态方法里既访问不到也不需要在这里清理 —— 它们的复位放在 Awake() 里，
            // 这样即便 Domain Reload 与 Scene Reload 双双关闭（实例跨局存活）也成立。
            OnLayerChanged = null;
            OnBlendChanged = null;
            OnTransitionStateChanged = null;
            SaveRequest = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning(
                    "[WorldStateDirector] 场景中存在多个实例，销毁多出来的这一个组件。" +
                    "本类必须全局唯一。", this);

                // 【只销毁组件，绝不销毁 GameObject】
                // 本类是 DontDestroyOnLoad 的全局单例，而 Setup 脚本把多个系统
                // （SaveSystem / WorldStackDirector / Chapter1Director）挂在同一个
                // 名为 Systems 的容器物体上。跨场景加载时，新场景必然会再造一份本组件，
                // 此时若 Destroy(gameObject)，整个容器会被一起带走 ——
                // 新场景的 WorldStackDirector 随之消失，缩小穿越的"到达淡出 + 解锁"
                // 永远执行不到，表现为「进了碎片世界，画面正常，但人一动不动」。
                // 容器不是本组件的所有物，单例守卫无权销毁它。
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // 运行时状态复位。
            // 这里必须做：ResetStatics() 是静态方法，动不了实例成员；
            // 而当 Domain Reload 与 Scene Reload 双双关闭时，同一个实例会带着上一局的状态跨过来，
            // 直接表现为「第二次运行游戏时世界还是映界」——正是 ResetStatics 想防的那类幽灵 Bug。
            CurrentLayer = WorldLayer.Surface;
            _blend = 0f;
            _blendTarget = 0f;
            _blendVelocity = 0f;
            _isTransitioning = false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            // 以 Inspector 配置作为初始层，避免运行时闪烁
            _blend = CurrentLayer == WorldLayer.Reflectia ? 1f : 0f;
            _blendTarget = _blend;
            OnBlendChanged?.Invoke(_blend);
        }

        private void Update()
        {
            if (Mathf.Approximately(_blend, _blendTarget)) return;

            // SmoothDamp 给出自然的缓入缓出，无需自己写缓动曲线
            _blend = Mathf.SmoothDamp(
                _blend, _blendTarget, ref _blendVelocity,
                transitionDuration * 0.5f, Mathf.Infinity, Time.deltaTime);
            _blend = Mathf.Clamp01(_blend);

            OnBlendChanged?.Invoke(_blend);

            if (Mathf.Abs(_blend - _blendTarget) < 0.001f)
            {
                _blend = _blendTarget;
                _isTransitioning = false;
                OnLayerChanged?.Invoke(CurrentLayer);
                OnTransitionStateChanged?.Invoke(false);
            }
        }

        /// <summary>
        /// 切换世界层。这是对外的唯一入口。
        /// </summary>
        /// <param name="target">目标层</param>
        /// <param name="autoSave">是否在切换前自动存档（推荐 true）</param>
        public void SetLayer(WorldLayer target, bool autoSave = true)
        {
            if (_isTransitioning && CurrentLayer == target) return;
            if (_blendTarget == (target == WorldLayer.Reflectia ? 1f : 0f)) return;

            if (autoSave)
            {
                // 用反射式解耦，避免 Core 程序集反向依赖 Save 程序集。
                // 存档系统在自身启动时注册到这里。
                SaveRequest?.Invoke();
            }

            CurrentLayer = target;
            _blendTarget = target == WorldLayer.Reflectia ? 1f : 0f;
            _blendVelocity = 0f;
            _isTransitioning = true;
            OnTransitionStateChanged?.Invoke(true);
        }

        /// <summary>便捷方法：切到映界。</summary>
        public void EnterReflectia() => SetLayer(WorldLayer.Reflectia);

        /// <summary>便捷方法：切回现实。</summary>
        public void EnterSurface() => SetLayer(WorldLayer.Surface);

        /// <summary>
        /// 无演出地把世界层直接置为指定层。仅供读档使用。
        ///
        /// 【为什么读档不能走 SetLayer】
        /// SetLayer 会触发过渡演出：锁输入 0.8 秒、放薄雾、还可能触发一次自动存档。
        /// 读档时放过渡等于「刚读进来就演一段没来由的变天」；更糟的是若过渡途中又触发
        /// 自动存档，会和本次读档争抢 <see cref="SaveSystem.Current"/>。
        /// 这里只把 blend 与目标层一次性落到位，并把变化广播出去，让锚点贴图跟着刷新。
        /// </summary>
        public void ApplyLayerImmediate(WorldLayer target)
        {
            _blendTarget = target == WorldLayer.Reflectia ? 1f : 0f;
            _blend = _blendTarget;
            _blendVelocity = 0f;
            _isTransitioning = false;
            CurrentLayer = target;

            OnBlendChanged?.Invoke(_blend);
            OnLayerChanged?.Invoke(target);
        }

        /// <summary>
        /// 切换前请求存档。由存档系统在 Awake 时赋值。
        /// </summary>
        public static Action SaveRequest;
    }
}
