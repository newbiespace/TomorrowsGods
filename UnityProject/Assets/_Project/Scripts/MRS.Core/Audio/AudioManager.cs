using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using MRS.Core.World;

namespace MRS.Core.Audio
{
    /// <summary>
    /// 音频管理器。全局常驻单例，独占一个 GameObject（纪律：DontDestroyOnLoad 的作用域
    /// 是整个 GameObject，共享容器会把兄弟组件一起拖进常驻场景）。
    ///
    /// 【职责边界】
    /// 只管"怎么放"，不管"放什么"。业务代码只说 <c>PlaySFX("ui.confirm")</c>，
    /// 具体是哪段素材由 <see cref="AudioDatabase"/> 决定；
    /// 素材没配时由 <see cref="TestToneFactory"/> 合成一个能听的占位音兜底。
    ///
    /// 【为什么不用 AudioMixer 资产】
    /// Unity 没有公开的"创建 .mixer 资产"API（只有内部 API），编辑器脚本造不出它。
    /// 软件总线（音量 × 低通）能覆盖本项目需要的全部塑形，且今天就能跑、能听、能调。
    /// 将来若真要做效果器链（混响/侧链），把 Mixer 挂到 mixerGroup 字段即可，
    /// 上层接口 <see cref="PlaySFX"/> / <see cref="PlayBGM"/> 一行都不用改。
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        // ============================================================
        //  配置
        // ============================================================

        [Header("资产表")]
        [Tooltip("代码只认 id。表里没有的 id 会走合成音兜底。")]
        [SerializeField] private AudioDatabase database;

        [Tooltip("资产表里查不到时，用程序化合成音顶上。关掉则静默跳过（生产期可关）。")]
        [SerializeField] private bool fallbackToTestTone = true;

        [Header("听觉快照")]
        [SerializeField] private List<AudioMoodProfile> moods = DefaultMoods();

        [Header("接线")]
        [Tooltip("开启后自动跟随世界层切换 Surface / Reflectia 快照，无需手动调用 SetMood。")]
        [SerializeField] private bool autoFollowLayer = true;

        [Tooltip("失焦（切到别的窗口）时压低音量而不是静音。静音会让玩家以为程序崩了。")]
        [SerializeField, Range(0f, 1f)] private float focusLossScale = 0.35f;

        [Header("通道")]
        [Tooltip("同时能响的音效数量。超出时复用最老的通道。")]
        [SerializeField, Min(2)] private int sfxChannelCount = 8;

        [Header("默认播放")]
        [Tooltip("启动即播的 BGM id。留空则不自动播。")]
        [SerializeField] private string bootBgmId = "bgm.surface";

        // ============================================================
        //  运行时状态
        // ============================================================

        private AudioSource _bgmA;
        private AudioSource _bgmB;
        private bool _bgmUseA = true;
        private string _currentBgmId = "";

        private AudioSource[] _sfxChannels;
        private AudioLowPassFilter[] _sfxFilters;

        /// <summary>每个通道当前在放的 id。总线音量变化时，已响的音要跟着变。</summary>
        private string[] _currentSfxId;
        private int _sfxCursor;

        private readonly Dictionary<string, AudioClip> _tones = new Dictionary<string, AudioClip>(StringComparer.Ordinal);

        // 三条总线的用户音量（存 PlayerPrefs），与快照音量相乘得到最终音量
        private float _volMaster = 1f;
        private float _volMusic = 1f;
        private float _volSfx = 1f;

        // 快照的当前插值状态 —— 协程每帧往目标值靠近
        private float _moodMusicVol = 1f;
        private float _moodSfxVol = 1f;
        private float _moodMusicCutoff = 22000f;
        private float _moodSfxCutoff = 22000f;

        private AudioMood _mood = AudioMood.Surface;
        private AudioMood _moodBeforePause = AudioMood.Surface;
        private bool _paused;
        private Coroutine _moodFade;
        private Coroutine _bgmCross;

        private const string PrefsMaster = "MRS.Audio.Master";
        private const string PrefsMusic = "MRS.Audio.Music";
        private const string PrefsSfx = "MRS.Audio.Sfx";

        // ============================================================
        //  生命周期
        // ============================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            // 纪律：每场景一个实例的组件，守卫必须是"本场景实例接管"，
            // 而不是"销毁新来的"。陈旧实例住在 DontDestroyOnLoad 场景里。
            if (Instance != null && Instance != this)
            {
                bool stale = Instance.gameObject.scene != gameObject.scene;
                if (stale)
                {
                    // 陈旧实例可能正持有旧的 AudioSource，先把它干净地收掉再上位
                    Instance.TeardownSources();
                    Destroy(Instance.gameObject);
                }
                else
                {
                    Destroy(this);
                    return;
                }
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            LoadVolumes();
            BuildSources();
            ApplyMoodImmediate(DefaultProfile(_mood));
        }

        private void OnEnable()
        {
            if (autoFollowLayer) WorldStateDirector.OnLayerChanged += OnLayerChanged;

            // 场景切换后相机会换一个：常驻的本管理器和"本场景的耳朵"必须重新对齐。
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            WorldStateDirector.OnLayerChanged -= OnLayerChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void Start()
        {
            // 首场景的 sceneLoaded 早于本组件存在，这里补一次。
            EnsureListener();
            if (!string.IsNullOrWhiteSpace(bootBgmId)) PlayBGM(bootBgmId);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureListener();

        /// <summary>
        /// 保证场景里恰好有一个可用的 AudioListener。
        ///
        /// 【为什么这段代码必须存在】
        /// Unity 的「Create &gt; Camera」菜单建出的相机自带 AudioListener，而
        /// <c>new GameObject + AddComponent&lt;Camera&gt;()</c> 不会。本项目所有灰盒场景的
        /// 相机都是 Setup 脚本用后者造的，于是整条音频链路**没有收听的耳朵**。
        ///
        /// 症状具有极强的欺骗性：AudioSource 照常播放、不抛任何异常、
        /// 快照切换的日志全部正常，只是引擎在 Console 里打一句
        /// "There are no audio listeners in the scene."，而玩家什么都听不见。
        ///
        /// 【为什么优先保留主相机上的那个】
        /// 将来若引入 3D 音效（衰减、声像），衰减中心必须落在玩家视野上，
        /// 而不是常驻单例所在的场景原点。主相机是唯一正确的位置。
        /// </summary>
        private void EnsureListener()
        {
            var cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            var listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);

            AudioListener keep = null;

            // 1) 优先保留主相机身上的
            if (cam != null)
            {
                for (int i = 0; i < listeners.Length; i++)
                {
                    var l = listeners[i];
                    if (l != null && l.isActiveAndEnabled && l.gameObject == cam.gameObject)
                    {
                        keep = l;
                        break;
                    }
                }
            }

            // 2) 其次保留任意一个启用的
            if (keep == null)
            {
                for (int i = 0; i < listeners.Length; i++)
                {
                    var l = listeners[i];
                    if (l != null && l.isActiveAndEnabled) { keep = l; break; }
                }
            }

            // 3) 多出来的全部关掉 —— 两个启用的 Listener 会让 Unity 每帧告警，
            //    且音量会被重复计算（听感上像"莫名其妙变响了"）。
            for (int i = 0; i < listeners.Length; i++)
            {
                var l = listeners[i];
                if (l == null || l == keep || !l.isActiveAndEnabled) continue;
                l.enabled = false;
                Debug.LogWarning(
                    $"[Audio] 场景里存在多个 AudioListener，已关闭多余的一个（{l.gameObject.name}）。", l);
            }

            if (keep != null) return;

            // 4) 一个都没有：补一个。挂在主相机上，没有相机就挂到自己身上。
            var host = cam != null ? cam.gameObject : gameObject;
            var existing = host.GetComponent<AudioListener>();
            if (existing != null) existing.enabled = true;
            else host.AddComponent<AudioListener>();

            Debug.Log(
                $"[Audio] 场景内没有 AudioListener，已自动挂到 {host.name}。" +
                "（灰盒相机由脚本创建，不会自带这个组件——重跑场景 Setup 菜单可永久修正。）");
        }

        // ============================================================
        //  公开接口
        // ============================================================

        /// <summary>播放音效。id 未收录且未开合成兜底时静默跳过，不抛异常。</summary>
        public static void Sfx(string id, float volumeScale = 1f) => Instance?.PlaySFX(id, volumeScale);

        /// <summary>切换背景音乐。同一 id 重复调用无效果（不会重头播）。</summary>
        public static void Bgm(string id) => Instance?.PlayBGM(id);

        /// <summary>切换听觉快照。战斗开始/结束、暂停都由它驱动。</summary>
        public static void Mood(AudioMood mood) => Instance?.SetMood(mood);

        /// <summary>设置总线音量（0..1）并持久化。</summary>
        public static void SetBusVolume(AudioBusId bus, float value)
        {
            if (Instance == null) return;
            float v = Mathf.Clamp01(value);

            switch (bus)
            {
                case AudioBusId.Master:
                    Instance._volMaster = v;
                    PlayerPrefs.SetFloat(PrefsMaster, v);
                    break;
                case AudioBusId.Music:
                    Instance._volMusic = v;
                    PlayerPrefs.SetFloat(PrefsMusic, v);
                    break;
                case AudioBusId.SFX:
                    Instance._volSfx = v;
                    PlayerPrefs.SetFloat(PrefsSfx, v);
                    break;
            }

            Instance.PushVolumes();
        }

        /// <summary>读取总线音量。</summary>
        public static float GetBusVolume(AudioBusId bus)
        {
            if (Instance == null) return 1f;
            switch (bus)
            {
                case AudioBusId.Master: return Instance._volMaster;
                case AudioBusId.Music: return Instance._volMusic;
                case AudioBusId.SFX: return Instance._volSfx;
                default: return 1f;
            }
        }

        public void PlaySFX(string id, float volumeScale = 1f)
        {
            var clip = ResolveClip(id, false);
            if (clip == null) return;

            // 池是环形的：超出通道数时复用最老的那个，
            // 宁可打断一个旧音效，也不要为每次点击新建 AudioSource。
            int channel = _sfxCursor;
            var src = _sfxChannels[channel];
            _sfxCursor = (_sfxCursor + 1) % _sfxChannels.Length;

            src.clip = clip;
            src.volume = Mathf.Clamp01(volumeScale * CueVolume(id) * BusVolume(AudioBusId.SFX));
            src.loop = false;
            src.Play();

            _currentSfxId[channel] = id;
        }

        public void PlayBGM(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (_currentBgmId == id && (_bgmA.isPlaying || _bgmB.isPlaying)) return;

            var clip = ResolveClip(id, true);
            if (clip == null) return;

            _currentBgmId = id;

            var incoming = _bgmUseA ? _bgmA : _bgmB;
            var outgoing = _bgmUseA ? _bgmB : _bgmA;
            _bgmUseA = !_bgmUseA;

            float fade = FadeSecondsFor(id);
            incoming.clip = clip;
            incoming.loop = true;
            incoming.volume = 0f;
            incoming.Play();

            if (_bgmCross != null) StopCoroutine(_bgmCross);
            _bgmCross = StartCoroutine(CrossFadeBgm(incoming, outgoing, fade));
        }

        public void StopBGM(float fadeSeconds = 0.6f)
        {
            _currentBgmId = "";
            if (_bgmCross != null) StopCoroutine(_bgmCross);
            _bgmCross = StartCoroutine(FadeOutBgm(fadeSeconds));
        }

        public void SetMood(AudioMood mood)
        {
            if (mood == AudioMood.Paused)
            {
                if (_paused) return;
                _paused = true;
                _moodBeforePause = _mood;
            }
            else
            {
                // 从暂停恢复时不要把 Paused 记成"上一个快照"
                if (_paused && mood != AudioMood.Paused) _paused = false;
                _mood = mood;
            }

            FadeToMood(_paused ? AudioMood.Paused : mood);
        }

        /// <summary>游戏内暂停（存档菜单等）。与失焦共用一条通路。</summary>
        public static void SetPaused(bool paused)
        {
            if (Instance == null) return;
            if (paused) Instance.SetMood(AudioMood.Paused);
            else Instance.SetMood(Instance._moodBeforePause);
        }

        // ============================================================
        //  事件接线
        // ============================================================

        private void OnLayerChanged(WorldLayer layer)
        {
            // 战斗中不抢快照：共鸣对决有自己的听觉性格，切层不该把它顶掉。
            if (_mood == AudioMood.Battle) return;
            SetMood(layer == WorldLayer.Reflectia ? AudioMood.Reflectia : AudioMood.Surface);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // 失焦压低而非静音：玩家切出去再回来，听到的应该是"一直在"的世界。
            if (hasFocus)
            {
                if (_focusLost) { _focusLost = false; PushVolumes(); }
            }
            else
            {
                _focusLost = true;
                PushVolumes();
            }
        }

        private bool _focusLost;

        // ============================================================
        //  音量与快照的内部实现
        // ============================================================

        private void LoadVolumes()
        {
            _volMaster = PlayerPrefs.GetFloat(PrefsMaster, 1f);
            _volMusic = PlayerPrefs.GetFloat(PrefsMusic, 1f);
            _volSfx = PlayerPrefs.GetFloat(PrefsSfx, 1f);
        }

        /// <summary>用户音量 × 失焦压低。快照音量在 ApplyToSources 里再乘。</summary>
        private float BusVolume(AudioBusId bus)
        {
            float focus = _focusLost ? focusLossScale : 1f;
            switch (bus)
            {
                case AudioBusId.Music: return _volMaster * _volMusic * focus;
                case AudioBusId.SFX: return _volMaster * _volSfx * focus;
                default: return _volMaster * focus;
            }
        }

        private void PushVolumes() => ApplyToSources();

        private void BuildSources()
        {
            // BGM 两条轨：交叉淡入必须有两条，否则只能硬切。
            _bgmA = MakeSource("BGM_A", true);
            _bgmB = MakeSource("BGM_B", true);

            _sfxChannels = new AudioSource[Mathf.Max(2, sfxChannelCount)];
            _sfxFilters = new AudioLowPassFilter[_sfxChannels.Length];
            _currentSfxId = new string[_sfxChannels.Length];
            for (int i = 0; i < _sfxChannels.Length; i++)
            {
                _sfxChannels[i] = MakeSource($"SFX_{i}", false);
                _sfxFilters[i] = _sfxChannels[i].GetComponent<AudioLowPassFilter>();
            }
        }

        private AudioSource MakeSource(string childName, bool loop)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f; // 2D：本项目不需要距离衰减
            src.dopplerLevel = 0f;
            src.volume = 0f;

            // 低通是实现"映界更闷"的关键。默认全开（22000 ≈ 不滤）。
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;

            return src;
        }

        private void TeardownSources()
        {
            if (_bgmA != null) _bgmA.Stop();
            if (_bgmB != null) _bgmB.Stop();
            if (_sfxChannels == null) return;
            foreach (var s in _sfxChannels)
                if (s != null) s.Stop();
        }

        private void ApplyMoodImmediate(AudioMoodProfile p)
        {
            _moodMusicVol = p.musicVolume;
            _moodSfxVol = p.sfxVolume;
            _moodMusicCutoff = p.musicCutoffHz;
            _moodSfxCutoff = p.sfxCutoffHz;
            ApplyToSources();
        }

        private void FadeToMood(AudioMood target)
        {
            var p = ProfileFor(target);
            if (_moodFade != null) StopCoroutine(_moodFade);
            _moodFade = StartCoroutine(FadeMood(p));
        }

        private IEnumerator FadeMood(AudioMoodProfile target)
        {
            float dur = Mathf.Max(0.05f, target.fadeSeconds);
            float fromMus = _moodMusicVol, fromSfx = _moodSfxVol;
            float fromMusLp = _moodMusicCutoff, fromSfxLp = _moodSfxCutoff;

            // 截止频率按对数插值：线性插值从 22000 到 900 时，
            // 前 10% 的时间就已经掉到听感上的"很闷"了，过渡会显得突变。
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime; // 过场撞上 timeScale=0 也要走完
                float k = Mathf.Clamp01(t / dur);

                _moodMusicVol = Mathf.Lerp(fromMus, target.musicVolume, k);
                _moodSfxVol = Mathf.Lerp(fromSfx, target.sfxVolume, k);
                _moodMusicCutoff = ExpLerp(fromMusLp, target.musicCutoffHz, k);
                _moodSfxCutoff = ExpLerp(fromSfxLp, target.sfxCutoffHz, k);

                ApplyToSources();
                yield return null;
            }

            ApplyMoodImmediate(target);
            _moodFade = null;
        }

        private static float ExpLerp(float a, float b, float k) =>
            Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(1f, a)), Mathf.Log(Mathf.Max(1f, b)), k));

        private void ApplyToSources()
        {
            float musicBus = BusVolume(AudioBusId.Music) * _moodMusicVol;
            float sfxBus = BusVolume(AudioBusId.SFX) * _moodSfxVol;

            // BGM 的音量由交叉淡入协程接管（它要把淡入曲线乘上去），
            // 这里只同步低通，避免两边互相覆盖音量。
            if (_bgmA != null)
            {
                var f = _bgmA.GetComponent<AudioLowPassFilter>();
                if (f != null) f.cutoffFrequency = _moodMusicCutoff;
            }
            if (_bgmB != null)
            {
                var f = _bgmB.GetComponent<AudioLowPassFilter>();
                if (f != null) f.cutoffFrequency = _moodMusicCutoff;
            }

            if (_sfxChannels == null || _currentSfxId == null) return;
            for (int i = 0; i < _sfxFilters.Length; i++)
            {
                var f = _sfxFilters[i];
                if (f != null) f.cutoffFrequency = _moodSfxCutoff;

                // 已在播放的音效也实时跟随总线，避免"调小音量时正在响的那声不变小"
                var s = _sfxChannels[i];
                if (s != null && s.isPlaying)
                {
                    float cue = CueVolume(_currentSfxId[i]);
                    s.volume = Mathf.Clamp01(cue * sfxBus);
                }
            }
        }

        private IEnumerator CrossFadeBgm(AudioSource incoming, AudioSource outgoing, float dur)
        {
            dur = Mathf.Max(0.05f, dur);
            float target = BusVolume(AudioBusId.Music) * _moodMusicVol;
            float startOut = outgoing.isPlaying ? outgoing.volume : 0f;

            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);

                incoming.volume = Mathf.Clamp01(target * k);
                outgoing.volume = Mathf.Clamp01(startOut * (1f - k));
                yield return null;
            }

            incoming.volume = Mathf.Clamp01(target);
            if (outgoing.isPlaying) outgoing.Stop();
            outgoing.clip = null;
            _bgmCross = null;
        }

        private IEnumerator FadeOutBgm(float dur)
        {
            dur = Mathf.Max(0.05f, dur);
            float a = _bgmA.isPlaying ? _bgmA.volume : 0f;
            float b = _bgmB.isPlaying ? _bgmB.volume : 0f;

            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Clamp01(t / dur);
                _bgmA.volume = Mathf.Clamp01(a * k);
                _bgmB.volume = Mathf.Clamp01(b * k);
                yield return null;
            }

            _bgmA.Stop();
            _bgmB.Stop();
            _bgmA.clip = null;
            _bgmB.clip = null;
            _bgmCross = null;
        }

        // ============================================================
        //  素材解析
        // ============================================================

        private AudioClip ResolveClip(string id, bool isBgm)
        {
            if (database != null && database.TryGet(id, out var cue) && cue.clip != null)
                return cue.clip;

            return fallbackToTestTone ? GetOrMakeTone(id, isBgm) : null;
        }

        /// <summary>缓存：同一个 id 每次都合成会持续产生 GC 与卡顿。</summary>
        private AudioClip GetOrMakeTone(string id, bool isBgm)
        {
            if (_tones.TryGetValue(id, out var cached) && cached != null) return cached;

            float seed = StableHash(id) / (float)uint.MaxValue; // 0..1，同一 id 音高恒定
            AudioClip made = isBgm
                ? TestToneFactory.MakePad(id, 98f + seed * 66f, 10f)
                : TestToneFactory.MakeBlip(id, 300f + seed * 280f, 0.16f);

            _tones[id] = made;
            return made;
        }

        private float CueVolume(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return 1f;
            if (database != null && database.TryGet(id, out var cue)) return cue.volume;
            return 1f;
        }

        private float FadeSecondsFor(string id)
        {
            if (database != null && database.TryGet(id, out var cue) && cue.fadeOverride > 0f)
                return cue.fadeOverride;
            return ProfileFor(_paused ? AudioMood.Paused : _mood).fadeSeconds;
        }

        private static uint StableHash(string s)
        {
            uint h = 2166136261u; // FNV-1a
            foreach (var c in s)
            {
                h ^= c;
                h *= 16777619u;
            }
            return h;
        }

        // ============================================================
        //  快照表
        // ============================================================

        private AudioMoodProfile ProfileFor(AudioMood mood)
        {
            if (moods != null)
            {
                foreach (var p in moods)
                    if (p != null && p.mood == mood) return p;
            }
            return DefaultProfile(mood);
        }

        /// <summary>
        /// 出厂快照。
        /// 映界压低 4dB 左右并切到 900Hz —— 关键是"闷"而不是"小"；
        /// 战斗让音乐退到 0.45，把听觉前台让给心结反应的音效。
        /// </summary>
        private static List<AudioMoodProfile> DefaultMoods() => new List<AudioMoodProfile>
        {
            new AudioMoodProfile
            {
                mood = AudioMood.Surface,
                musicVolume = 1f, sfxVolume = 1f,
                musicCutoffHz = 22000f, sfxCutoffHz = 22000f,
                fadeSeconds = 0.8f,
            },
            new AudioMoodProfile
            {
                mood = AudioMood.Reflectia,
                musicVolume = 0.68f, sfxVolume = 0.8f,
                musicCutoffHz = 900f, sfxCutoffHz = 1600f,
                fadeSeconds = 0.9f,
            },
            new AudioMoodProfile
            {
                mood = AudioMood.Battle,
                musicVolume = 0.45f, sfxVolume = 1f,
                musicCutoffHz = 1400f, sfxCutoffHz = 22000f,
                fadeSeconds = 0.5f,
            },
            new AudioMoodProfile
            {
                mood = AudioMood.Paused,
                musicVolume = 0.35f, sfxVolume = 0.35f,
                musicCutoffHz = 700f, sfxCutoffHz = 700f,
                fadeSeconds = 0.25f,
            },
        };

        private static AudioMoodProfile DefaultProfile(AudioMood mood)
        {
            foreach (var p in DefaultMoods())
                if (p.mood == mood) return p;
            return DefaultMoods()[0];
        }

        // ============================================================
        //  编辑器期自检
        // ============================================================

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (moods == null || moods.Count == 0) moods = DefaultMoods();
        }
#endif
    }
}
