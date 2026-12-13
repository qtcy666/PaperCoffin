using System.Globalization;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 个体恐惧基线档案（概率域 0-1），在 Calibration.unity 采集、跨场景带到 Mansion.unity。
    ///
    /// 背景：冻结模型的 0.450 阈值混入了肌电/呼吸信息，深吸气降、呼气升，
    /// 用全局固定阈值会随呼吸反复误判。开场先量静息，再引导深呼吸测出
    /// 「呼吸本该造成的最大波动」，据此把检测阈值抬到波动带之上，
    /// 并配合 <see cref="FearTensionGate"/> 的持续时长门控，只有真正持续紧绷才算紧张。
    ///
    /// 全部是个体内相对量，不需要重新训练模型、不改冻结服务的 config.json。
    /// 未校准（凡人之路 / 模拟源）时保持旧口径：onset=0.450、无持续要求。
    /// </summary>
    public static class FearBaselineProfile
    {
        /// <summary>冻结模型自带阈值，与服务 frozen/config.json 的 threshold 一致。</summary>
        public const float ServiceThreshold = 0.45f;

        /// <summary>未校准时的映射上界（与 AthenaStressSource 的 highProbability 默认一致）。</summary>
        public const float DefaultHigh = 0.85f;

        /// <summary>静息均值之上取几倍标准差作为波动下界。</summary>
        public const float StdMultiplier = 2f;

        /// <summary>呼吸 95 分位之上再加的安全余量。</summary>
        public const float BreathMargin = 0.02f;

        /// <summary>阈值上限：再高就永远识别不到真紧张了。</summary>
        public const float MaxOnset = 0.80f;

        /// <summary>
        /// 2026-12-13 用户反馈：测出的阈值照搬仍偏严，头环精度低时很难触发紧张。
        /// 实际采用的阈值 = 测量值 − 这个回让量（下限仍为 ServiceThreshold）。
        /// 只用温和下调，呼吸波的兜底交给 1s 持续门控，避免一动就误判。
        /// </summary>
        public const float OnsetDiscount = 0.05f;

        /// <summary>
        /// 超过 onset 后需持续多久才判为紧张（秒）。用户反馈头环数据常中断且精度低，
        /// 原 2.5s 门槛在高丢点下几乎达不到，放宽到 1.0s；呼吸波过滤改由
        /// <see cref="GapGraceSeconds"/> 的中断容忍与个体阈值共同承担。
        /// </summary>
        public const float SustainSeconds = 1.0f;

        /// <summary>数据短时中断（UNKNOWN / 概率为空）时可容忍的秒数，期内冻结紧张计时、不清零。</summary>
        public const float GapGraceSeconds = 1.5f;

        /// <summary>回落到 onset 之下多久撤销紧张判定（秒）。</summary>
        public const float ReleaseSeconds = 1.0f;

        public static bool HasProfile { get; private set; }
        public static float RestMean { get; private set; }
        public static float RestStd { get; private set; }
        public static float BreathP95 { get; private set; }
        public static float BreathPeak { get; private set; }
        public static float BreathAmplitude { get; private set; }

        /// <summary>按采样统计直接算出的阈值（回让前），仅用于日志与证据链对比。</summary>
        public static float MeasuredOnset { get; private set; }

        /// <summary>实际采用的检测阈值（回让后）。</summary>
        public static float Onset { get; private set; }
        public static float High { get; private set; }
        public static float RestSeconds { get; private set; }
        public static float BreathSeconds { get; private set; }
        public static int RestSamples { get; private set; }
        public static int BreathSamples { get; private set; }

        /// <summary>实际用于检测的紧张起点；未校准时退回服务阈值。</summary>
        public static float DetectionOnset => HasProfile ? Onset : ServiceThreshold;

        /// <summary>实际用于压力映射的上界。</summary>
        public static float DetectionHigh => HasProfile ? High : DefaultHigh;

        /// <summary>需要持续超阈的秒数；未校准时为 0（保持原有即时响应）。</summary>
        public static float HoldSeconds => HasProfile ? SustainSeconds : 0f;

        /// <summary>紧张撤销需要低于阈值的秒数；未校准时为 0。</summary>
        public static float ReleaseHoldSeconds => HasProfile ? ReleaseSeconds : 0f;

        /// <summary>新会话开始时清空，避免上一局的档案串到这一局。</summary>
        public static void Clear()
        {
            HasProfile = false;
            RestMean = RestStd = BreathP95 = BreathPeak = BreathAmplitude = 0f;
            MeasuredOnset = ServiceThreshold;
            Onset = ServiceThreshold;
            High = DefaultHigh;
            RestSeconds = BreathSeconds = 0f;
            RestSamples = BreathSamples = 0;
        }

        /// <summary>
        /// 用两段采样的原始 fear_probability 统计落档并推导检测阈值。
        /// measured = clamp(max(0.450, 静息均值 + 2σ + 余量, 深呼吸 95 分位 + 余量), 0.450, 0.80)；
        /// onset = clamp(measured − <see cref="OnsetDiscount"/>, 0.450, 0.80)（低精度头环更容易触发）。
        /// 这样「呼吸能造成的最高波动」大体被划进静息带，只有持续超出才算真紧张，
        /// 但不再严格照搬测量值——留出 0.05 的回让抵消校准噪声。
        /// </summary>
        public static void SetProfile(float restMean, float restStd, float breathP95, float breathPeak,
            float restSeconds, float breathSeconds, int restSamples, int breathSamples)
        {
            RestMean = Mathf.Clamp01(restMean);
            RestStd = Mathf.Max(0f, restStd);
            BreathP95 = Mathf.Clamp01(breathP95);
            BreathPeak = Mathf.Clamp01(breathPeak);
            RestSeconds = Mathf.Max(0f, restSeconds);
            BreathSeconds = Mathf.Max(0f, breathSeconds);
            RestSamples = Mathf.Max(0, restSamples);
            BreathSamples = Mathf.Max(0, breathSamples);
            BreathAmplitude = Mathf.Max(0f, BreathP95 - RestMean);

            var byRest = RestMean + StdMultiplier * RestStd + BreathMargin;
            var byBreath = BreathP95 + BreathMargin;
            // 测量值照搬偏严：实际采用时再回让 OnsetDiscount，让低精度头环更容易触发紧张。
            // 下限仍是 ServiceThreshold，保证不会松到冻结模型阈值以下。
            MeasuredOnset = Mathf.Clamp(Mathf.Max(ServiceThreshold, byRest, byBreath), ServiceThreshold, MaxOnset);
            Onset = Mathf.Clamp(MeasuredOnset - OnsetDiscount, ServiceThreshold, MaxOnset);
            High = Mathf.Clamp(Mathf.Max(DefaultHigh, Onset + 0.18f), Onset + 0.08f, 0.98f);
            HasProfile = true;

            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[PaperCoffin] CALIB_BASELINE=OK restMean={0:F3} restStd={1:F3} breathP95={2:F3} " +
                "breathPeak={3:F3} measured={4:F3} onset={5:F3} high={6:F3} hold={7:F1}s " +
                "rest={8:F1}s/{9} breath={10:F1}s/{11}",
                RestMean, RestStd, BreathP95, BreathPeak, MeasuredOnset, Onset, High, SustainSeconds,
                RestSeconds, RestSamples, BreathSeconds, BreathSamples));
        }

        /// <summary>调试叠层 / 证据链用的一行摘要。</summary>
        public static string Summary()
        {
            return HasProfile
                ? string.Format(CultureInfo.InvariantCulture,
                    "calibrated rest={0:F3}±{1:F3} breathP95={2:F3} measured={3:F3} onset={4:F3} high={5:F3} hold={6:F1}s",
                    RestMean, RestStd, BreathP95, MeasuredOnset, Onset, High, SustainSeconds)
                : "uncalibrated onset=0.450 hold=0s";
        }
    }
}
