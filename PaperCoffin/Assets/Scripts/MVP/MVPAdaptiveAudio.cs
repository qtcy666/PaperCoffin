using UnityEngine;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 压力驱动的音频分层（融合郑瑞航关卡工程「音频按压力分层」的设计）
    //   - 压力越高，BGM 低通越明显（世界像被按进水里），音量轻微抬升
    //   - 压力越过 70% 后加入程序生成的双拍心跳，越怕越密
    //   - 全部使用指数平滑，禁止单帧突变；鼠标模式保持原声
    // ======================================================================
    public static class AdaptiveAudio
    {
        static AudioSource bgm;
        static AudioLowPassFilter lowpass;
        static AudioSource heart;
        static float baseVolume = 0.55f;
        static float intensity;
        static float heartTimer;

        public static float Intensity { get { return intensity; } }

        public static void Bind(AudioSource source)
        {
            bgm = source;
            if (bgm != null)
            {
                baseVolume = bgm.volume;
                lowpass = bgm.GetComponent<AudioLowPassFilter>();
                if (lowpass == null) lowpass = bgm.gameObject.AddComponent<AudioLowPassFilter>();
                lowpass.cutoffFrequency = 22000f;
                lowpass.lowpassResonanceQ = 1f;
            }

            var go = new GameObject("Heartbeat");
            go.transform.SetParent(bgm != null ? bgm.transform.parent : null, false);
            heart = go.AddComponent<AudioSource>();
            heart.clip = MakeThump();
            heart.playOnAwake = false;
            heart.loop = false;
            heart.volume = 0f;
        }

        public static void Tick(float dt)
        {
            if (dt <= 0f) return;
            float target = MVPStress.BciEnabled ? MVPStress.Value01 : 0f;
            intensity = Mathf.Lerp(intensity, target, 1f - Mathf.Exp(-dt * 2.2f));

            if (lowpass != null)
            {
                float k = Mathf.Clamp01((intensity - 0.20f) / 0.80f);
                k *= k;
                lowpass.cutoffFrequency = Mathf.Lerp(22000f, 2800f, k);
            }
            if (bgm != null)
            {
                bgm.volume = baseVolume * (1f + 0.16f * intensity);
                bgm.pitch = 1f - 0.035f * intensity;
            }

            if (heart == null) return;
            bool panic = intensity > 0.68f;
            if (!panic) { heartTimer = 0f; return; }
            heartTimer -= dt;
            if (heartTimer > 0f) return;

            float over = Mathf.Clamp01((intensity - 0.68f) / 0.32f);
            heart.volume = 0.20f + 0.22f * over;
            heart.pitch = 0.95f + 0.06f * over;
            heart.Play();
            heartTimer = Mathf.Lerp(1.05f, 0.56f, over);
        }

        public static void Reset()
        {
            intensity = 0f;
            heartTimer = 0f;
            if (lowpass != null) lowpass.cutoffFrequency = 22000f;
            if (bgm != null) { bgm.volume = baseVolume; bgm.pitch = 1f; }
        }

        static AudioClip MakeThump()
        {
            const int rate = 44100;
            int n = Mathf.RoundToInt(rate * 0.22f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Exp(-t * 26f);
                float a = Mathf.Sin(2f * Mathf.PI * 55f * t);                       // 第一拍
                float b = Mathf.Sin(2f * Mathf.PI * 92f * t) * Mathf.Exp(-t * 9f) * 0.45f; // 第二拍
                data[i] = (a + b) * env * 0.9f;
            }
            var clip = AudioClip.Create("HeartThump", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
