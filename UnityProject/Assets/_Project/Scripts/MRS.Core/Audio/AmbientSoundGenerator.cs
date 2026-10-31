using System;
using System.Collections;
using UnityEngine;
using MRS.Core.World;

namespace MRS.Core.Audio
{
    /// <summary>
    /// 程序化环境底噪生成器（占位）。
    ///
    /// 【为什么需要它】
    /// 音频框架已经就位，但 Demo 还几乎听不到声音 —— 整个青禾镇是死寂的。
    /// 本组件用 <see cref="TestToneFactory"/> 给「现实 / 映界」两层各铺一层能听、不难听的底噪，
    /// 让世界在还没有任何素材时就「有呼吸」。
    ///
    /// 【两层性格】
    ///  · 现实（Surface）：偏亮的白噪风声（TestToneFactory.MakeSoftBed 轻滤波版，保留高频）。
    ///  · 映界（Reflectia）：偏低频的持续垫底音（TestToneFactory.MakePad），并叠更重的低通，听感"闷、远"。
    ///
    /// 【切层时】现实层截止频率高（高频保留多 → 明亮），映界层截止频率低（高频被切 → 沉闷）。
    /// 两层各自常驻一个 AudioSource，切层只是交叉淡入 + 切换可闻的那一层，不重建 clip。
    ///
    /// 【与 AudioManager 的关系】
    /// AudioManager 的听觉快照（Surface/Reflectia）塑形的是 BGM / 音效总线；
    /// 本组件只管环境底噪，是两条独立通路，互不打架。
    ///
    /// 【真实素材到位后】把下面两处 clip 换成 AudioDatabase 里的真实环境音即可，
    /// 本组件的桥接逻辑（切层 → 交叉淡入 + 低通差异）一行都不用改。
    ///
    /// 【自动随场景启动】以 RuntimeInitializeOnLoadMethod 懒常驻单例形式存在，
    /// Demo 进 Play 即有声，无需手动往场景里塞物体。也可在 Inspector 关掉。
    /// </summary>
    [AddComponentMenu("MRS/Audio/环境音生成器 (AmbientSoundGenerator)")]
    public class AmbientSoundGenerator : MonoBehaviour
    {
        [Header("总音量")]
        [Range(0f, 1f)]
        [Tooltip("环境底噪整体音量。占位音宜低，不盖过将来任何真实素材。")]
        [SerializeField] private float volume = 0.5f;

        [Header("切层淡入时长")]
        [Min(0.05f)]
        [Tooltip("两层之间交叉淡入的时长（秒）。切层是渐变，环境音不能瞬切。")]
        [SerializeField] private float crossfadeSeconds = 1.2f;

        [Header("低通（塑造明暗）")]
        [Range(300f, 22000f)]
        [Tooltip("现实层截止频率：高 = 明亮（保留更多高频风声）。")]
        [SerializeField] private float surfaceCutoffHz = 9000f;

        [Range(200f, 8000f)]
        [Tooltip("映界层截止频率：低 = 沉闷（高频被切，像隔着水听）。")]
        [SerializeField] private float reflectiaCutoffHz = 650f;

        [Header("开关")]
        [Tooltip("关闭后不生成任何环境音（用于排查或将来由真实音频接管）。")]
        [SerializeField] private bool ambientEnabled = true;

        private static AmbientSoundGenerator s_instance;

        private AudioSource _surface;
        private AudioSource _reflectia;
        private AudioLowPassFilter _surfaceFilter;
        private AudioLowPassFilter _reflectiaFilter;

        private Coroutine _crossfade;

        /// <summary>懒常驻单例。仅在运行时自动生成（编辑期不造物体）。</summary>
        public static AmbientSoundGenerator Instance
        {
            get
            {
                if (s_instance != null) return s_instance;
                if (!Application.isPlaying) return null;
                var go = new GameObject("AmbientSoundGenerator");
                go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor;
                s_instance = go.AddComponent<AmbientSoundGenerator>();
                DontDestroyOnLoad(go);
                return s_instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // 关闭 Domain Reload 时静态量会跨局残留，不复位会让第二局多出一个幽灵实例。
            s_instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureRunning()
        {
            // 进场景即保证环境音在跑 —— Demo 不再死寂。
            _ = Instance;
        }

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;
            DontDestroyOnLoad(gameObject);

            if (!ambientEnabled) return; // 显式关闭：连物体都不建（Awake 已让位）

            BuildSources();
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        private void Start()
        {
            if (!ambientEnabled || _surface == null) return;

            // 初始层：以 WorldStateDirector 的当前层为准，没有则默认现实。
            var layer = WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.CurrentLayer
                : WorldLayer.Surface;

            ApplyImmediate(layer);
            WorldStateDirector.OnLayerChanged += OnLayerChanged;
        }

        private void OnDisable()
        {
            WorldStateDirector.OnLayerChanged -= OnLayerChanged;
        }

        private void OnEnable()
        {
            if (_surface != null) WorldStateDirector.OnLayerChanged += OnLayerChanged;
        }

        /// <summary>构造两层常驻音源 + 各自的低通。clip 用合成音占位。</summary>
        private void BuildSources()
        {
            // 现实：偏亮的白噪风声（轻滤波 → 保留高频）
            _surface = MakeSource("Ambient_Surface",
                TestToneFactory.MakeSoftBed("surface_wind", 8f, 0.10f, 0.16f));
            _surfaceFilter = _surface.GetComponent<AudioLowPassFilter>();
            if (_surfaceFilter != null) _surfaceFilter.cutoffFrequency = surfaceCutoffHz;

            // 映界：偏低频的持续垫底音（更闷），低通切得更重
            _reflectia = MakeSource("Ambient_Reflectia",
                TestToneFactory.MakePad("reflectia_drone", 55f, 12f, 0.16f));
            _reflectiaFilter = _reflectia.GetComponent<AudioLowPassFilter>();
            if (_reflectiaFilter != null) _reflectiaFilter.cutoffFrequency = reflectiaCutoffHz;
        }

        private AudioSource MakeSource(string childName, AudioClip clip)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;     // 2D：环境音不衰减
            src.dopplerLevel = 0f;
            src.volume = 0f;
            src.clip = clip;

            // 低通是实现"映界更闷"的关键；默认全开，具体值在各源建立后单独设。
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;

            return src;
        }

        /// <summary>切层回调：交叉淡入到对应层的底噪。</summary>
        private void OnLayerChanged(WorldLayer layer)
        {
            if (!ambientEnabled || _surface == null) return;
            if (_crossfade != null) StopCoroutine(_crossfade);
            _crossfade = StartCoroutine(CrossfadeTo(layer));
        }

        /// <summary>无演出地把指定层置为可闻（用于初始层，避免开场突兀淡入）。</summary>
        private void ApplyImmediate(WorldLayer layer)
        {
            bool surface = layer == WorldLayer.Surface;
            if (_surface != null)
            {
                _surface.volume = surface ? volume : 0f;
                if (!_surface.isPlaying) _surface.Play();
            }
            if (_reflectia != null)
            {
                _reflectia.volume = surface ? 0f : volume;
                if (!_reflectia.isPlaying) _reflectia.Play();
            }
        }

        private IEnumerator CrossfadeTo(WorldLayer layer)
        {
            bool toSurface = layer == WorldLayer.Surface;
            float surfFrom = _surface != null ? _surface.volume : 0f;
            float reflFrom = _reflectia != null ? _reflectia.volume : 0f;
            float surfTo = toSurface ? volume : 0f;
            float reflTo = toSurface ? 0f : volume;

            // 确保两层都在放（即便当前音量为 0），否则淡入无从谈起
            if (_surface != null && !_surface.isPlaying) _surface.Play();
            if (_reflectia != null && !_reflectia.isPlaying) _reflectia.Play();

            float t = 0f;
            float dur = Mathf.Max(0.05f, crossfadeSeconds);
            while (t < dur)
            {
                t += Time.unscaledDeltaTime; // 过场撞上 timeScale=0 也要走完
                float k = Mathf.Clamp01(t / dur);
                if (_surface != null) _surface.volume = Mathf.Lerp(surfFrom, surfTo, k);
                if (_reflectia != null) _reflectia.volume = Mathf.Lerp(reflFrom, reflTo, k);
                yield return null;
            }

            if (_surface != null) _surface.volume = surfTo;
            if (_reflectia != null) _reflectia.volume = reflTo;
            _crossfade = null;
        }

        /// <summary>运行时开关环境音（将来真实音频接管时调用）。</summary>
        public void SetAmbientEnabled(bool on)
        {
            ambientEnabled = on;
            if (!on)
            {
                if (_crossfade != null) { StopCoroutine(_crossfade); _crossfade = null; }
                if (_surface != null) _surface.volume = 0f;
                if (_reflectia != null) _reflectia.volume = 0f;
            }
            else if (_surface != null)
            {
                ApplyImmediate(WorldStateDirector.Instance != null
                    ? WorldStateDirector.Instance.CurrentLayer
                    : WorldLayer.Surface);
            }
        }
    }
}
