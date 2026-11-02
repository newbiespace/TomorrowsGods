using UnityEngine;

namespace MRS.Core.Audio
{
    /// <summary>
    /// 程序化合成音。
    ///
    /// 【为什么要有这个】
    /// 一套从未被听过的音频框架是空壳 —— 它所有的设计判断（总线怎么分、
    /// 快照过渡够不够柔、失焦压低到多少合适）都还没被验证过。
    /// 等素材到位再第一次听到声音，那时发现的每一个问题都要连着素材一起返工。
    ///
    /// 所以这里用代码合成几个"能听、不难听"的占位音，
    /// 让整条链路（PlaySFX → 总线 → 快照 → 低通 → 压低）在今天就跑起来。
    /// 它们明确是占位：音色是正弦叠加的垫底音与短促点击，
    /// 音量低、无高频尖峰，不会盖过将来任何真实素材的判断。
    ///
    /// 真实素材到位后，只要往 AudioDatabase 里填 id → clip，
    /// 合成音自动让位（<see cref="AudioManager"/> 优先查表，查不到才兜底）。
    /// </summary>
    public static class TestToneFactory
    {
        private const int SampleRate = 44100;

        /// <summary>
        /// 柔和垫底音（循环用）。基频 + 两个谐波，叠加缓慢起伏，首尾交叉淡入淡出。
        /// 用于 BGM 占位。
        /// </summary>
        public static AudioClip MakePad(string name, float baseFreq, float seconds, float amplitude = 0.18f)
        {
            int len = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
            var clip = AudioClip.Create($"Tone_Pad_{name}", len, 1, SampleRate, false);
            var data = new float[len];

            // 三个不成整数比的分音：纯整数比听起来像风琴，微微失谐才像"有呼吸的声音"
            float[] ratios = { 1f, 1.4983f, 2.0047f };
            float[] gains = { 1f, 0.42f, 0.22f };

            float fade = Mathf.Min(0.35f, seconds * 0.25f);
            int fadeLen = Mathf.Max(1, Mathf.RoundToInt(fade * SampleRate));

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;

                for (int h = 0; h < ratios.Length; h++)
                    s += gains[h] * Mathf.Sin(2f * Mathf.PI * baseFreq * ratios[h] * t);

                // 极缓慢的呼吸（0.07Hz 上下），避免长时间听感僵死
                s *= 0.82f + 0.18f * Mathf.Sin(2f * Mathf.PI * 0.07f * t);
                s *= amplitude;

                // 首尾淡入淡出：循环点不能有咔哒声
                float env = 1f;
                if (i < fadeLen) env = i / (float)fadeLen;
                else if (i > len - fadeLen) env = (len - i) / (float)fadeLen;
                s *= env;

                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// 短促柔和的点击音。正弦 + 指数衰减，尾部收干净。
        /// 用于 UI / 交互音效占位。
        /// </summary>
        public static AudioClip MakeBlip(string name, float freq, float seconds = 0.16f, float amplitude = 0.22f)
        {
            int len = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
            var clip = AudioClip.Create($"Tone_Blip_{name}", len, 1, SampleRate, false);
            var data = new float[len];

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)len;
                float s = Mathf.Sin(2f * Mathf.PI * freq * i / SampleRate);

                // 指数衰减代替线性：线性尾巴会有"被截断"的塑料感
                float env = Mathf.Exp(-4.2f * t);

                // 起音 8ms 淡入，避免起点的爆音
                int attack = Mathf.RoundToInt(0.008f * SampleRate);
                if (i < attack) env *= i / (float)attack;

                data[i] = Mathf.Clamp(s * env * amplitude, -1f, 1f);
            }

            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// 柔和的噪声床（过滤后的随机噪声）。用于环境底噪占位。
        /// 用一阶低通把噪声的高频磨掉 —— 未过滤的白噪声是刺耳的，
        /// 这既难听也违反"不出现高对比刺激"的体验基调。
        /// </summary>
        /// <param name="lowPassCoeff">
        /// 一阶低通系数：越小越闷（映界用默认 0.045），
        /// 越大越亮（现实风声可设 0.12~0.18 保留更多高频）。
        /// </param>
        public static AudioClip MakeSoftBed(string name, float seconds = 4f, float amplitude = 0.10f, float lowPassCoeff = 0.045f)
        {
            int len = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
            var clip = AudioClip.Create($"Tone_Bed_{name}", len, 1, SampleRate, false);
            var data = new float[len];

            float prev = 0f;
            float a = Mathf.Clamp(lowPassCoeff, 0.005f, 0.9f); // 一阶低通系数：越小越闷

            float fade = 0.5f;
            int fadeLen = Mathf.Max(1, Mathf.RoundToInt(fade * SampleRate));

            for (int i = 0; i < len; i++)
            {
                float white = Random.Range(-1f, 1f);
                prev = prev + a * (white - prev); // 一阶 IIR 低通
                float s = prev * amplitude;

                float env = 1f;
                if (i < fadeLen) env = i / (float)fadeLen;
                else if (i > len - fadeLen) env = (len - i) / (float)fadeLen;
                s *= env;

                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            clip.SetData(data, 0);
            return clip;
        }
    }
}
