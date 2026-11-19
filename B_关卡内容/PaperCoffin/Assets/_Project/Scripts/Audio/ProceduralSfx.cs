using UnityEngine;

namespace PaperCoffin.Game.Audio
{
    /// <summary>
    /// 程序合成的一次性音效（零素材成本）。当前只有 E-2 的「怪物低吼」：
    /// 低频锯齿 + 颤动 + 噪声呼吸包络，从心气告急（E-2 第二档）触发。
    /// 一次性创建，随场景存续；batchmode / 静音时不出声。
    /// </summary>
    public static class ProceduralSfx
    {
        private static AudioClip growlClip;
        private static AudioSource source;

        /// <summary>播放一声怪物低吼。重复调用会打断上一声（心气告急是低频事件，够用）。</summary>
        public static void PlayGrowl(float volume = 0.9f)
        {
            if (Application.isBatchMode || volume <= 0f || AudioListener.volume <= 0f)
            {
                return;
            }

            EnsureSource();
            if (source == null)
            {
                return;
            }

            source.pitch = Random.Range(0.92f, 1.05f);
            source.PlayOneShot(growlClip, Mathf.Clamp01(volume));
        }

        private static void EnsureSource()
        {
            if (growlClip == null)
            {
                growlClip = MakeGrowl();
            }

            if (source != null)
            {
                return;
            }

            var go = new GameObject("ProceduralSfx");
            Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        /// <summary>约 1.4 秒的低吼：50Hz 基频下滑 + 抖频 + 粗糙噪声。</summary>
        private static AudioClip MakeGrowl()
        {
            const int Rate = 22050;
            const float Duration = 1.4f;
            var n = Mathf.RoundToInt(Rate * Duration);
            var data = new float[n];

            var seed = 0x5EED0F;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)Rate;

                // 包络：0.12s 起、0.5s 处最响、尾部指数收。
                var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f))
                          * Mathf.Exp(-Mathf.Max(0f, t - 0.5f) * 2.6f);

                // 基频 62→46Hz 下滑，叠加 5Hz 抖频（喉音颤动）。
                var f0 = 62f - 16f * (t / Duration);
                var vib = 1f + 0.05f * Mathf.Sin(2f * Mathf.PI * 5.2f * t);
                var phase = 2f * Mathf.PI * f0 * vib * t;
                var saw = 2f * (phase % (2f * Mathf.PI)) / (2f * Mathf.PI) - 1f;

                // 粗糙度：简单 LCG 噪声（低通近似 = 与上一帧混合）。
                seed = seed * 1103515245 + 12345;
                var noise = (seed / (float)int.MaxValue) % 1f;
                noise = Mathf.Lerp(0f, noise, 0.35f);

                // 两个共振峰位置的低次谐波，让声音"有腔体"。
                var h2 = Mathf.Sin(phase * 2f) * 0.30f;
                var h3 = Mathf.Sin(phase * 3f) * 0.14f;

                data[i] = (saw * 0.42f + h2 + h3 + noise * 0.20f) * env * 0.85f;
            }

            var clip = AudioClip.Create("GhostGrowl", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
