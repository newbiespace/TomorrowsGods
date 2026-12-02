using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRS.Core.Audio
{
    /// <summary>音频总线。Master 是总闸，Music / SFX 是两条可被快照分别塑形的支路。</summary>
    public enum AudioBusId
    {
        Master = 0,
        Music = 1,
        SFX = 2,
    }

    /// <summary>
    /// 听觉场景。视觉有「现实 / 映界」两层，听觉必须有对应的两套性格，
    /// 否则切层只是画面变了，身体没跟着走。
    /// </summary>
    public enum AudioMood
    {
        /// <summary>现实：干净、开阔，高频不被切。</summary>
        Surface = 0,

        /// <summary>映界：闷一点、远一点（低通 + 轻微压低），像隔着水听。</summary>
        Reflectia = 1,

        /// <summary>共鸣对决：音乐退后，音效上前 —— 让玩家听清每一次心结反应。</summary>
        Battle = 2,

        /// <summary>暂停 / 失焦：整体压低但不停。静音会让玩家以为程序崩了。</summary>
        Paused = 3,
    }

    /// <summary>
    /// 一个听觉快照：对每条支路设音量与低通截止频率。
    ///
    /// 【为什么用低通而不是只有音量】
    /// "映界"的听感核心不是更小声，而是更远、更闷。只改音量，
    /// 玩家听到的是「同一个世界调小了」；加上低通才是「我潜到了水下」。
    /// </summary>
    [Serializable]
    public class AudioMoodProfile
    {
        public AudioMood mood = AudioMood.Surface;

        [Range(0f, 1f)] public float musicVolume = 1f;
        [Range(0f, 1f)] public float sfxVolume = 1f;

        /// <summary>低通截止频率（Hz）。22000 等于不滤。</summary>
        [Range(200f, 22000f)] public float musicCutoffHz = 22000f;
        [Range(200f, 22000f)] public float sfxCutoffHz = 22000f;

        /// <summary>切到本快照的过渡时长（秒）。切层是渐变，音频不能瞬切。</summary>
        [Min(0.05f)] public float fadeSeconds = 0.6f;
    }

    /// <summary>一条音效/BGM 条目。id 是代码里唯一的引用方式 —— 代码永不直接持有 clip 引用。</summary>
    [Serializable]
    public class AudioCue
    {
        public string id = "";
        public AudioClip clip;

        [Range(0f, 1f)] public float volume = 1f;

        /// <summary>BGM 淡入淡出时长（秒）。留 0 则用快照的 fadeSeconds。</summary>
        [Min(0f)] public float fadeOverride = 0f;
    }

    /// <summary>
    /// 音频资产表。代码只认 <c>id</c>，美术/音频同学只改这张表。
    ///
    /// 【为什么 id 与 clip 分离】
    /// 现在没有素材，运行时会用合成音兜底（见 <see cref="TestToneFactory"/>）；
    /// 将来买了素材，只要往这张表里填 id → clip，代码一行都不用改。
    /// 如果代码直接持有 clip 引用，那么"补素材"就变成了"改代码"。
    /// </summary>
    [CreateAssetMenu(
        menuName = "MRS/音频/音频资产表 (AudioDatabase)",
        fileName = "AudioDatabase")]
    public class AudioDatabase : ScriptableObject
    {
        [Header("背景音乐")]
        public List<AudioCue> bgm = new List<AudioCue>();

        [Header("音效")]
        public List<AudioCue> sfx = new List<AudioCue>();

        private Dictionary<string, AudioCue> _map;
        private bool _mapBuilt;

        /// <summary>按 id 查条目。找不到返回 false —— 调用方决定是否用合成音兜底。</summary>
        public bool TryGet(string id, out AudioCue cue)
        {
            cue = null;
            if (string.IsNullOrWhiteSpace(id)) return false;

            EnsureMap();
            return _map.TryGetValue(id, out cue);
        }

        /// <summary>该 id 是否已有真实素材（有则优先用真素材，不用合成音）。</summary>
        public bool Has(string id) => TryGet(id, out _);

        private void EnsureMap()
        {
            if (_mapBuilt) return;
            _mapBuilt = true;
            _map = new Dictionary<string, AudioCue>(StringComparer.Ordinal);

            AddAll(bgm);
            AddAll(sfx);
        }

        private void AddAll(List<AudioCue> list)
        {
            if (list == null) return;
            foreach (var c in list)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.id)) continue;
                _map[c.id] = c; // 后写的覆盖先写的，便于"覆盖式替换素材"
            }
        }

        private void OnValidate() => _mapBuilt = false; // Inspector 改完重建索引
    }
}
