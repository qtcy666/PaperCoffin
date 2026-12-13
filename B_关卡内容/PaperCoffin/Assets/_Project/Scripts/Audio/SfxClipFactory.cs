using UnityEngine;

namespace PaperCoffin.Game.Audio
{
    /// <summary>
    /// 程序化音效素材工厂（零素材成本）。
    ///
    /// 设计取舍：
    /// ① 所有音效都在运行时用 <c>AudioClip.Create</c> 合成，不依赖任何外部音频文件、不增加包体；
    /// ② 每个命名素材只合成一次并缓存（<c>Cached</c>），重复播放复用同一份 clip，避免 GC 抖动；
    /// ③ 合成使用确定性 LCG 种子，结果可复现；全部为单声道 clip，声像 / 低通 / 混响由
    ///    <see cref="HorrorSfxDirector"/> 在播放层（AudioSource）上施加，保持素材与空间解耦；
    /// ④ 上一轮建议中标注「最好用真实录音」的门轴 / 木梁 / 纸摩擦三类，这里用合成作为替代方案，
    ///    Freesound 等 CC0 素材仅作为日后无缝替换的候选（详见 Docs/音效实现计划.md）。
    /// </summary>
    public static class SfxClipFactory
    {
        private const int SR_ONE = 44100;
        private const int SR_LOOP = 22050;

        private static readonly System.Collections.Generic.Dictionary<string, AudioClip> cache =
            new System.Collections.Generic.Dictionary<string, AudioClip>();

        // ── 基础合成工具 ──────────────────────────────────────────────────────

        private static uint Seed(uint s) { return s * 1664525u + 1013904223u; }

        private static float Rand(ref uint s)
        {
            s = Seed(s);
            return ((int)(s & 0x00FFFFFF) / (float)(1 << 24)) * 2f - 1f;
        }

        private static float[] Alloc(int n) { return new float[n]; }

        /// <summary>棕噪声（积分白噪声 + 泄漏），归一化到约 ±0.9。</summary>
        private static void Brown(float[] d, ref uint s)
        {
            float last = 0f;
            for (var i = 0; i < d.Length; i++)
            {
                last = (last + Rand(ref s) * 0.18f) * 0.985f;
                d[i] = last;
            }

            var max = 1e-5f;
            for (var i = 0; i < d.Length; i++)
            {
                max = Mathf.Max(max, Mathf.Abs(d[i]));
            }

            var g = 0.9f / max;
            for (var i = 0; i < d.Length; i++)
            {
                d[i] *= g;
            }
        }

        /// <summary>一阶低通（a 越小越低沉）。用于把声音「闷」进墙后 / 远处。</summary>
        private static void OnePoleLp(float[] d, float a)
        {
            var y = 0f;
            var b = 1f - a;
            for (var i = 0; i < d.Length; i++)
            {
                y = y * a + d[i] * b;
                d[i] = y;
            }
        }

        /// <summary>简单高通（用差分近似），用于让耳语偏中高频。</summary>
        private static void DiffHp(float[] d)
        {
            var prev = 0f;
            for (var i = 0; i < d.Length; i++)
            {
                var hp = d[i] - prev;
                prev = d[i];
                d[i] = hp;
            }
        }

        private static void Build(ref float[] d, string name, int sr)
        {
            var clip = AudioClip.Create(name, d.Length, 1, sr, false);
            clip.SetData(d, 0);
            cache[name] = clip;
            d = null;
        }

        private static AudioClip Cached(string key, System.Func<AudioClip> make)
        {
            AudioClip c;
            if (cache.TryGetValue(key, out c) && c != null)
            {
                return c;
            }

            c = make();
            cache[key] = c;
            return c;
        }

        /// <summary>
        /// 真实录音优先（Assets/Resources/Audio/SFX/*.wav，Mixkit 免费授权，可用于商业游戏）。
        /// 缺失时返回 null，由调用方回退到程序合成，保证零素材也能运行。
        /// </summary>
        private static AudioClip Real(string name)
        {
            return Resources.Load<AudioClip>("Audio/SFX/" + name);
        }

        // ── 环境层（持续循环） ────────────────────────────────────────────────

        /// <summary>A1 房间底噪：棕噪 + 缓慢风 LFO，约 8s 循环。</summary>
        public static AudioClip RoomTone()
        {
            return Cached("RoomTone", () =>
            {
                var n = SR_LOOP * 8;
                var d = Alloc(n);
                uint s = 0x1234;
                Brown(d, ref s);
                OnePoleLp(d, 0.18f);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_LOOP;
                    var lfo = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * 0.07f * t) * Mathf.Sin(2f * Mathf.PI * 0.013f * t);
                    var air = Rand(ref s) * 0.02f * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.05f * t));
                    d[i] = d[i] * lfo * 0.5f + air;
                }

                Build(ref d, "RoomTone", SR_LOOP);
                return cache["RoomTone"];
            });
        }

        /// <summary>A6 耳语层：窄带嘶声 + 颤动 + 偶发声节涌动，约 5s 循环。</summary>
        public static AudioClip Whisper()
        {
            return Cached("Whisper", () =>
            {
                var n = SR_LOOP * 5;
                var d = Alloc(n);
                uint s = 0x77CC;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_LOOP;
                    var flutter = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 3.3f * t) * Mathf.Sin(2f * Mathf.PI * 0.7f * t);
                    var syl = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.9f * t));
                    d[i] = Rand(ref s) * (0.3f + 0.5f * flutter * syl);
                }

                DiffHp(d);
                OnePoleLp(d, 0.45f);
                Build(ref d, "Whisper", SR_LOOP);
                return cache["Whisper"];
            });
        }

        /// <summary>E1 纸灵邻近低频嗡（循环，增益由导演在邻近时拉起）。</summary>
        public static AudioClip GhostDrone()
        {
            return Cached("GhostDrone", () =>
            {
                var n = SR_LOOP * 3;
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_LOOP;
                    var trem = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
                    var a = Mathf.Sin(2f * Mathf.PI * 48f * t);
                    var b = Mathf.Sin(2f * Mathf.PI * 72f * t) * 0.5f;
                    d[i] = (a + b) * trem * 0.5f;
                }

                Build(ref d, "GhostDrone", SR_LOOP);
                return cache["GhostDrone"];
            });
        }

        // ── 一次性反馈 ────────────────────────────────────────────────────────

        /// <summary>A2 风声阵：带通感噪声涌动，约 4s。</summary>
        public static AudioClip WindGust()
        {
            return Cached("WindGust", () =>
            {
                var n = SR_ONE * 4;
                var d = Alloc(n);
                uint s = 0x55AA;
                Brown(d, ref s);
                OnePoleLp(d, 0.08f);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.2f))
                              * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((4f - t) / 1.2f));
                    d[i] = d[i] * env * 0.8f + Rand(ref s) * 0.05f * env;
                }

                Build(ref d, "WindGust", SR_ONE);
                return cache["WindGust"];
            });
        }

        /// <summary>A3 木梁呻吟：低频正弦滑音 + 抖动，约 3s。</summary>
        public static AudioClip WoodBeam()
        {
            return Cached("WoodBeam", () =>
            {
                var n = SR_ONE * 3;
                var d = Alloc(n);
                uint s = 0xBEEF;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var f = 70f - 18f * Mathf.SmoothStep(0f, 1f, t / 3f) + 3f * Mathf.Sin(2f * Mathf.PI * 6f * t);
                    var env = Mathf.Exp(-t * 0.9f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.4f));
                    var s1 = Mathf.Sin(2f * Mathf.PI * f * t);
                    var s2 = Mathf.Sin(2f * Mathf.PI * 2.01f * f * t) * 0.4f;
                    d[i] = (s1 + s2 + Rand(ref s) * 0.06f) * env * 0.5f;
                }

                Build(ref d, "WoodBeam", SR_ONE);
                return cache["WoodBeam"];
            });
        }

        /// <summary>A5 远处不明异响：低沉闷响 + 长尾（远处 / 墙后）。</summary>
        public static AudioClip DistantThud()
        {
            return Cached("DistantThud", () =>
            {
                var n = SR_ONE * 2;
                var d = Alloc(n);
                uint s = 0x0D11;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var f = 55f - 20f * t;
                    var env = Mathf.Exp(-t * 3.5f);
                    d[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * env + Rand(ref s) * 0.04f * env) * 0.7f;
                }

                OnePoleLp(d, 0.25f);
                Build(ref d, "DistantThud", SR_ONE);
                return cache["DistantThud"];
            });
        }

        /// <summary>B1 进门沉重吱呀：多谐共振扫频 + 木裂噪声。</summary>
        public static AudioClip DoorCreak()
        {
            var real = Real("door_creak");
            if (real != null) return real;
            return Cached("DoorCreak", () =>
            {
                var n = SR_ONE;
                var d = Alloc(n);
                uint s = 0xD00D;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var prog = Mathf.Clamp01(t / 0.9f);
                    var baseF = 180f + 500f * prog + 30f * Mathf.Sin(2f * Mathf.PI * 11f * t);
                    var p = 2f * Mathf.PI * baseF * t;
                    var saw = ((p % (2f * Mathf.PI)) / (2f * Mathf.PI)) * 2f - 1f;
                    var sq = Mathf.Sign(Mathf.Sin(p * 1.5f));
                    var crackle = Rand(ref s) > 0.96f ? Rand(ref s) * 0.6f : 0f;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f))
                              * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - t) / 0.15f));
                    d[i] = (saw * 0.3f + sq * 0.15f + Rand(ref s) * 0.2f + crackle) * env * 0.5f;
                }

                OnePoleLp(d, 0.5f);
                Build(ref d, "DoorCreak", SR_ONE);
                return cache["DoorCreak"];
            });
        }

        /// <summary>B2 门闩空转 / 封死闷响：几下木 rattling + 低钝响。</summary>
        public static AudioClip DoorBlocked()
        {
            var real = Real("door_slam");
            if (real != null) return real;
            return Cached("DoorBlocked", () =>
            {
                var n = (int)(SR_ONE * 0.4f);
                var d = Alloc(n);
                uint s = 0xB10C;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var acc = 0f;
                    for (var k = 0; k < 5; k++)
                    {
                        var center = 0.03f + k * 0.06f;
                        acc += Rand(ref s) * 0.5f * Mathf.Exp(-Mathf.Abs(t - center) / 0.012f);
                    }

                    var th = Mathf.Exp(-t * 30f) * Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.5f;
                    d[i] = (acc * 0.6f + th) * 0.6f;
                }

                Build(ref d, "DoorBlocked", SR_ONE);
                return cache["DoorBlocked"];
            });
        }

        /// <summary>C1 通用点击轻响：极短滤波脉冲。</summary>
        public static AudioClip Click()
        {
            return Cached("Click", () =>
            {
                var n = (int)(SR_ONE * 0.05f);
                var d = Alloc(n);
                uint s = 0xC11C;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    d[i] = Rand(ref s) * 0.8f * Mathf.Exp(-t * 120f);
                }

                OnePoleLp(d, 0.4f);
                Build(ref d, "Click", SR_ONE);
                return cache["Click"];
            });
        }

        /// <summary>C2 物品拾取上扬音：上行三音小铃。</summary>
        public static AudioClip Pickup()
        {
            return Cached("Pickup", () =>
            {
                var n = (int)(SR_ONE * 0.45f);
                var d = Alloc(n);
                float[] notes = { 660f, 880f, 1175f };
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var acc = 0f;
                    for (var k = 0; k < notes.Length; k++)
                    {
                        var start = k * 0.06f;
                        if (t < start)
                        {
                            continue;
                        }

                        var lt = t - start;
                        var env = Mathf.Exp(-lt * 8f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lt / 0.005f));
                        acc += (Mathf.Sin(2f * Mathf.PI * notes[k] * lt)
                                + Mathf.Sin(2f * Mathf.PI * 2f * notes[k] * lt) * 0.2f) * env * 0.3f;
                    }

                    d[i] = acc;
                }

                Build(ref d, "Pickup", SR_ONE);
                return cache["Pickup"];
            });
        }

        /// <summary>C3/C9/C10 提示轻响：柔和高频 blip（短、轻，供频繁调用）。</summary>
        public static AudioClip Notice()
        {
            return Cached("Notice", () =>
            {
                var n = (int)(SR_ONE * 0.2f);
                var d = Alloc(n);
                uint s = 0x0ACE;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.01f)) * Mathf.Exp(-t * 9f);
                    d[i] = (Mathf.Sin(2f * Mathf.PI * 1320f * t) + Rand(ref s) * 0.05f) * env * 0.18f;
                }

                Build(ref d, "Notice", SR_ONE);
                return cache["Notice"];
            });
        }

        /// <summary>C5 机关盒交换：机械咔哒两声。</summary>
        public static AudioClip PuzzleSwap()
        {
            return Cached("PuzzleSwap", () =>
            {
                var n = (int)(SR_ONE * 0.22f);
                var d = Alloc(n);
                uint s = 0x5A9E;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var a = Mathf.Exp(-Mathf.Abs(t - 0.02f) / 0.008f);
                    var b = Mathf.Exp(-Mathf.Abs(t - 0.12f) / 0.01f);
                    d[i] = (Rand(ref s) * 0.5f * a + Mathf.Sin(2f * Mathf.PI * 900f * t) * b * 0.3f) * 0.6f;
                }

                Build(ref d, "PuzzleSwap", SR_ONE);
                return cache["PuzzleSwap"];
            });
        }

        /// <summary>C6 机关盒解开：锁簧弹开 + 木盖。</summary>
        public static AudioClip PuzzleSolve()
        {
            return Cached("PuzzleSolve", () =>
            {
                var n = (int)(SR_ONE * 0.6f);
                var d = Alloc(n);
                uint s = 0x5015;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var spring = Mathf.Exp(-Mathf.Abs(t - 0.08f) / 0.03f) * (Mathf.Sin(2f * Mathf.PI * 1500f * t) + Rand(ref s) * 0.3f);
                    var lid = Mathf.Exp(-Mathf.Abs(t - 0.26f) / 0.05f) * (Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.6f + Rand(ref s) * 0.2f);
                    var open = Mathf.Exp(-t * 4f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f)) * 0.2f;
                    d[i] = (spring * 0.5f + lid * 0.6f + open) * 0.6f;
                }

                Build(ref d, "PuzzleSolve", SR_ONE);
                return cache["PuzzleSolve"];
            });
        }

        /// <summary>C7 天平落盘：木盘 + 重物落定。</summary>
        public static AudioClip ScalePlace()
        {
            return Cached("ScalePlace", () =>
            {
                var n = (int)(SR_ONE * 0.5f);
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var pan = Mathf.Exp(-t * 8f) * Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.5f;
                    var thunk = Mathf.Exp(-t * 40f) * Mathf.Sin(2f * Mathf.PI * 90f * t) * 0.6f;
                    var settle = Mathf.Exp(-t * 3f) * 0.05f;
                    d[i] = (pan + thunk + settle) * 0.7f;
                }

                Build(ref d, "ScalePlace", SR_ONE);
                return cache["ScalePlace"];
            });
        }

        /// <summary>C7 天平取回：轻 lifting。</summary>
        public static AudioClip ScaleTake()
        {
            return Cached("ScaleTake", () =>
            {
                var n = (int)(SR_ONE * 0.3f);
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f)) * Mathf.Exp(-t * 6f) * Mathf.Sin(2f * Mathf.PI * 300f * t) * 0.4f;
                    var thunk = Mathf.Exp(-t * 25f) * Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.4f;
                    d[i] = (lift + thunk) * 0.6f;
                }

                Build(ref d, "ScaleTake", SR_ONE);
                return cache["ScaleTake"];
            });
        }

        /// <summary>C8 插香 / 蜡烛落定：气流 whoosh + 微铃。</summary>
        public static AudioClip Incense()
        {
            return Cached("Incense", () =>
            {
                var n = (int)(SR_ONE * 0.9f);
                var d = Alloc(n);
                uint s = 0x1CE9;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.3f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.9f - t) / 0.3f));
                    d[i] = Rand(ref s) * 0.4f * env;
                }

                OnePoleLp(d, 0.12f);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    if (t > 0.5f)
                    {
                        var lt = t - 0.5f;
                        d[i] += Mathf.Exp(-lt * 6f) * Mathf.Sin(2f * Mathf.PI * 1760f * lt) * 0.12f;
                    }
                }

                Build(ref d, "Incense", SR_ONE);
                return cache["Incense"];
            });
        }

        /// <summary>D3/D4 跳脸刺响：高频尖啸 + 低频砸。</summary>
        public static AudioClip Jumpscare()
        {
            var real = Real("jumpscare_deng");
            if (real != null) return real;
            return Cached("Jumpscare", () =>
            {
                var n = (int)(SR_ONE * 0.7f);
                var d = Alloc(n);
                uint s = 0x5CA6;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.Exp(-t * 5f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.005f));
                    var shriek = Mathf.Sin(2f * Mathf.PI * (1400f + 2500f * t) * t);
                    var fm = shriek + Mathf.Sin(2f * Mathf.PI * 2.01f * (1400f + 2500f * t) * t) * 0.4f;
                    var noise = Rand(ref s) * 0.5f;
                    var boom = Mathf.Exp(-t * 6f) * Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.7f;
                    d[i] = (fm * 0.5f + noise * 0.3f + boom) * env * 0.9f;
                }

                Build(ref d, "Jumpscare", SR_ONE);
                return cache["Jumpscare"];
            });
        }

        /// <summary>E5 蜡烛 / 香驱散退去：气流外扩 + 下行音。</summary>
        public static AudioClip CandleRepel(bool dropRedPaper)
        {
            var key = dropRedPaper ? "CandleRepelRed" : "CandleRepel";
            return Cached(key, () =>
            {
                var n = (int)(SR_ONE * 0.9f);
                var d = Alloc(n);
                uint s = dropRedPaper ? 0xC0DEu : 0xCE1Eu;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.9f - t) / 0.4f));
                    var whoosh = Rand(ref s) * 0.5f * env;
                    var tone = Mathf.Sin(2f * Mathf.PI * (520f - 260f * t) * t) * env * 0.3f;
                    d[i] = (whoosh + tone) * 0.7f;
                }

                OnePoleLp(d, 0.1f);
                Build(ref d, key, SR_ONE);
                return cache[key];
            });
        }

        /// <summary>D1 电话响铃：双音铃，可循环。</summary>
        public static AudioClip PhoneRing()
        {
            var real = Real("phone_ring");
            if (real != null) return real;
            return Cached("PhoneRing", () =>
            {
                var n = (int)(SR_ONE * 1.4f);
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    float ring = 0f;
                    if (t < 0.18f || (t > 0.3f && t < 0.48f))
                    {
                        var rt = t < 0.18f ? t : t - 0.3f;
                        ring = (Mathf.Sin(2f * Mathf.PI * 440f * rt) * 0.6f + Mathf.Sin(2f * Mathf.PI * 620f * rt) * 0.4f);
                        ring *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rt / 0.01f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.18f - rt) / 0.02f));
                        if (t > 0.3f)
                        {
                            ring *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.48f - (t - 0.3f)) / 0.02f));
                        }
                    }

                    d[i] = ring * 0.5f;
                }

                Build(ref d, "PhoneRing", SR_ONE);
                return cache["PhoneRing"];
            });
        }

        /// <summary>D2 接听后逼近：低频涌动 swell。</summary>
        public static AudioClip PhoneApproach()
        {
            var real = Real("approach_drums");
            if (real != null) return real;
            return Cached("PhoneApproach", () =>
            {
                var n = SR_ONE * 2;
                var d = Alloc(n);
                uint s = 0x1A90;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.0f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((2f - t) / 0.6f));
                    var swell = Mathf.Sin(2f * Mathf.PI * (55f + 40f * t) * t) * env * 0.6f;
                    var sub = Mathf.Sin(2f * Mathf.PI * 38f * t) * env * 0.4f;
                    var air = Rand(ref s) * 0.06f * env;
                    d[i] = (swell + sub + air) * 0.7f;
                }

                OnePoleLp(d, 0.3f);
                Build(ref d, "PhoneApproach", SR_ONE);
                return cache["PhoneApproach"];
            });
        }

        /// <summary>D6/D7 仪式高潮·撞门 / 门碎：闷重撞击 thud。</summary>
        public static AudioClip RitualBeat()
        {
            return Cached("RitualBeat", () =>
            {
                var n = (int)(SR_ONE * 0.5f);
                var d = Alloc(n);
                uint s = 0x2A11;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var low = Mathf.Exp(-t * 9f) * Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.8f;
                    var crack = Mathf.Exp(-t * 30f) * (Rand(ref s) > 0.7f ? Rand(ref s) : 0f) * 0.5f;
                    var body = Mathf.Exp(-t * 6f) * Mathf.Sin(2f * Mathf.PI * 160f * t) * 0.3f;
                    d[i] = (low + body + crack) * 0.8f;
                }

                Build(ref d, "RitualBeat", SR_ONE);
                return cache["RitualBeat"];
            });
        }

        /// <summary>E2/E6 纸灵渐近脚步：湿软拖步。</summary>
        public static AudioClip GhostFootstep()
        {
            return Cached("GhostFootstep", () =>
            {
                var n = (int)(SR_ONE * 0.3f);
                var d = Alloc(n);
                uint s = 0xF00D;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var wet = Mathf.Exp(-t * 18f) * (Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.3f + Rand(ref s) * 0.4f);
                    var squelch = Mathf.Exp(-t * 25f) * Mathf.Sin(2f * Mathf.PI * 90f * t) * 0.3f;
                    d[i] = (wet + squelch) * 0.6f;
                }

                OnePoleLp(d, 0.35f);
                Build(ref d, "GhostFootstep", SR_ONE);
                return cache["GhostFootstep"];
            });
        }

        /// <summary>E3 渐近呼吸：吸/呼两段噪声 + 共振。</summary>
        public static AudioClip GhostBreath()
        {
            return Cached("GhostBreath", () =>
            {
                var n = (int)(SR_ONE * 1.3f);
                var d = Alloc(n);
                uint s = 0xB33F;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    float env;
                    float rate;
                    if (t < 0.55f)
                    {
                        env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.15f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.55f - t) / 0.2f));
                        rate = 700f;
                    }
                    else
                    {
                        var lt = t - 0.6f;
                        env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lt / 0.1f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.7f - lt) / 0.2f));
                        rate = 520f;
                    }

                    var tone = Mathf.Sin(2f * Mathf.PI * rate * t) * env * 0.3f;
                    var noise = Rand(ref s) * 0.25f * env;
                    d[i] = (tone + noise) * 0.8f;
                }

                OnePoleLp(d, 0.2f);
                Build(ref d, "GhostBreath", SR_ONE);
                return cache["GhostBreath"];
            });
        }

        /// <summary>E4 攻击命中：撕裂 + 低频砸。</summary>
        public static AudioClip GhostAttack()
        {
            return Cached("GhostAttack", () =>
            {
                var n = (int)(SR_ONE * 0.7f);
                var d = Alloc(n);
                uint s = 0x4C7A;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var rip = Mathf.Exp(-t * 4f) * (Rand(ref s) * 0.5f + Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 900f * t)) * 0.3f);
                    var smash = Mathf.Exp(-t * 10f) * Mathf.Sin(2f * Mathf.PI * 80f * t) * 0.7f;
                    d[i] = (rip + smash) * 0.8f;
                }

                Build(ref d, "GhostAttack", SR_ONE);
                return cache["GhostAttack"];
            });
        }

        /// <summary>F1 死亡：下坠长音 + 耳鸣余韵。</summary>
        public static AudioClip Death()
        {
            return Cached("Death", () =>
            {
                var n = SR_ONE * 3;
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.1f)) * (1f - Mathf.Clamp01(t / 3f));
                    var drone = Mathf.Sin(2f * Mathf.PI * (120f - 60f * t) * t) * env * 0.5f;
                    var sub = Mathf.Sin(2f * Mathf.PI * 40f * t) * env * 0.4f;
                    var tin = Mathf.Sin(2f * Mathf.PI * 3200f * t) * env * 0.08f;
                    d[i] = (drone + sub + tin) * 0.8f;
                }

                Build(ref d, "Death", SR_ONE);
                return cache["Death"];
            });
        }

        /// <summary>F2 耳鸣：高频细鸣渐隐。</summary>
        public static AudioClip Tinnitus()
        {
            return Cached("Tinnitus", () =>
            {
                var n = (int)(SR_ONE * 1.5f);
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    d[i] = Mathf.Sin(2f * Mathf.PI * 3500f * t) * Mathf.Exp(-t * 1.5f) * 0.1f;
                }

                Build(ref d, "Tinnitus", SR_ONE);
                return cache["Tinnitus"];
            });
        }

        /// <summary>D8 结局收束：长尾氛围垫。</summary>
        public static AudioClip Ending()
        {
            return Cached("Ending", () =>
            {
                var n = SR_ONE * 3;
                var d = Alloc(n);
                uint s = 0x3E11;
                float[] notes = { 196f, 293.66f, 392f };
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.8f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((3f - t) / 1.0f));
                    var acc = 0f;
                    foreach (var f in notes)
                    {
                        acc += Mathf.Sin(2f * Mathf.PI * f * t) * 0.25f;
                    }

                    acc += Rand(ref s) * 0.02f;
                    d[i] = acc * env * 0.6f;
                }

                OnePoleLp(d, 0.5f);
                Build(ref d, "Ending", SR_ONE);
                return cache["Ending"];
            });
        }

        /// <summary>B3 禁忌之门开启低沉回响：低频 swell。</summary>
        public static AudioClip HallConfirm()
        {
            return Cached("HallConfirm", () =>
            {
                var n = SR_ONE * 2;
                var d = Alloc(n);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.4f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((2f - t) / 0.8f));
                    var low = Mathf.Sin(2f * Mathf.PI * (50f + 30f * t) * t) * env * 0.6f;
                    var sub = Mathf.Sin(2f * Mathf.PI * 33f * t) * env * 0.3f;
                    d[i] = (low + sub) * 0.8f;
                }

                OnePoleLp(d, 0.4f);
                Build(ref d, "HallConfirm", SR_ONE);
                return cache["HallConfirm"];
            });
        }

        /// <summary>C4 翻页 / 阅读：纸张高频噪声扫。</summary>
        public static AudioClip PageTurn()
        {
            var real = Real("page_turn");
            if (real != null) return real;
            return Cached("PageTurn", () =>
            {
                var n = (int)(SR_ONE * 0.3f);
                var d = Alloc(n);
                uint s = 0x9A90;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.02f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.3f - t) / 0.1f));
                    d[i] = Rand(ref s) * 0.4f * env;
                }

                OnePoleLp(d, 0.08f);
                Build(ref d, "PageTurn", SR_ONE);
                return cache["PageTurn"];
            });
        }

        /// <summary>F3 玩家脚步（可选接入）：木地板轻响。</summary>
        public static AudioClip Footstep()
        {
            return Cached("Footstep", () =>
            {
                var n = (int)(SR_ONE * 0.18f);
                var d = Alloc(n);
                uint s = 0x00F7;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var th = Mathf.Exp(-t * 40f) * (Mathf.Sin(2f * Mathf.PI * 150f * t) * 0.4f + Rand(ref s) * 0.3f);
                    d[i] = th * 0.5f;
                }

                Build(ref d, "Footstep", SR_ONE);
                return cache["Footstep"];
            });
        }

        /// <summary>
        /// 【3D 对峙】冲锋低吼：每次纸灵更猛烈扑来时叠一层。
        /// 频率随 chargeIndex 抬高，做「越来越凶」的听感。
        /// </summary>
        public static AudioClip ChargeLunge(int chargeIndex)
        {
            var key = "ChargeLunge_" + chargeIndex;
            return Cached(key, () =>
            {
                var n = (int)(SR_ONE * 0.7f);
                var d = Alloc(n);
                uint s = (uint)(0x4C11 + chargeIndex * 977);
                var baseHz = 70f + chargeIndex * 22f;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f))
                            * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.7f - t) / 0.28f));
                    var hz = baseHz * (1f + 0.5f * t) * (1f + 0.12f * Mathf.Sin(t * 18f));
                    var phase = 2f * Mathf.PI * hz * t;
                    var body = Mathf.Sin(phase) * 0.5f + Mathf.Sin(phase * 0.5f) * 0.3f;
                    d[i] = (body + Rand(ref s) * 0.28f) * env * 0.85f;
                }

                OnePoleLp(d, 0.06f);
                Build(ref d, key, SR_ONE);
                return cache[key];
            });
        }

        /// <summary>
        /// 【3D 对峙】怪物咆哮：切到血盆大口形态时的一声真实咆哮（Mixkit 免费授权）。
        /// 缺失时回退程序合成的低吼。
        /// </summary>
        public static AudioClip GhostRoar()
        {
            var real = Real("ghost_roar");
            if (real != null) return real;
            return Cached("GhostRoar", () =>
            {
                var n = (int)(SR_ONE * 1.6f);
                var d = Alloc(n);
                uint s = 0x40A4;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f))
                            * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1.6f - t) / 0.6f));
                    var hz = 82f + 26f * Mathf.Sin(t * 2f * Mathf.PI * 1.4f);
                    var ph = 2f * Mathf.PI * hz * t;
                    var body = Mathf.Sin(ph) * 0.6f + Mathf.Sin(ph * 0.5f) * 0.3f
                             + Mathf.Sin(ph * 2.02f) * 0.18f;
                    // 2026-12-13：高恐惧咆哮要明显更响；合成源整体抬 1.5 倍（峰值略削波换压迫感）。
                    d[i] = (body + Rand(ref s) * 0.35f) * env * 1.35f;
                }
                OnePoleLp(d, 0.1f);
                Build(ref d, "GhostRoar", SR_ONE);
                return cache["GhostRoar"];
            });
        }

        /// <summary>
        /// 【3D 对峙】怪物惨叫（两种随机）：纸灵被击退时播放。真实素材优先，缺失回退程序合成。
        /// </summary>
        public static AudioClip GhostShriek(int variant)
        {
            var index = Mathf.Clamp(variant, 0, 1);
            var real = Real("ghost_shriek_" + (index + 1));
            if (real != null) return real;
            var key = "GhostShriek_" + index;
            return Cached(key, () =>
            {
                var n = (int)(SR_ONE * 1.5f);
                var d = Alloc(n);
                uint s = (uint)(0x5A11 + index * 733);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var k = t / 1.5f;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f))
                            * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1.5f - t) / 0.5f));
                    var hz = Mathf.Lerp(index == 0 ? 420f : 300f, index == 0 ? 1250f : 760f,
                        Mathf.SmoothStep(0f, 1f, k));
                    var ph = 2f * Mathf.PI * hz * t * (1f + 0.04f * Mathf.Sin(t * 2f * Mathf.PI * 9f));
                    var tone = Mathf.Sin(ph) * 0.5f + Mathf.Sin(ph * 1.5f) * 0.28f;
                    d[i] = (tone + Rand(ref s) * 0.25f) * env * 0.85f;
                }
                Build(ref d, key, SR_ONE);
                return cache[key];
            });
        }

        /// <summary>【3D 对峙】终极尖叫：第三次击退后纸灵尖叫着跑入黑暗。</summary>
        public static AudioClip Scream()
        {
            var real = Real("scream");
            if (real != null) return real;
            return Cached("Scream", () =>
            {
                var n = (int)(SR_ONE * 1.4f);
                var d = Alloc(n);
                uint s = 0x5C3A;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)SR_ONE;
                    var k = t / 1.4f;
                    var env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f))
                            * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1.4f - t) / 0.55f));
                    // 基频从低爬到高再撕裂，叠一层失谐与噪声，模拟女鬼尖叫。
                    var hz = Mathf.Lerp(320f, 1180f, Mathf.SmoothStep(0f, 1f, k));
                    var vib = 1f + 0.035f * Mathf.Sin(t * 2f * Mathf.PI * 7f);
                    var ph = 2f * Mathf.PI * hz * vib * t;
                    var tone = Mathf.Sin(ph) * 0.5f + Mathf.Sin(ph * 1.5f + 1f) * 0.3f
                             + Mathf.Sin(ph * 2.03f) * 0.16f;
                    d[i] = (tone + Rand(ref s) * 0.22f) * env * 0.9f;
                }

                Build(ref d, "Scream", SR_ONE);
                return cache["Scream"];
            });
        }
    }
}
