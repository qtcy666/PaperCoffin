using UnityEngine;

namespace PaperCoffin.Game.Audio
{
    /// <summary>
    /// 压力 → 音频参数的纯映射（无状态、无副作用，全部可单测）。
    ///
    /// 映射口径迁移自组员版本 <c>MVPAdaptiveAudio</c>（已获授权）：
    /// ① 压力越高，BGM 低通越明显（22000 → 2800Hz，低通量随压力平方增长，体感前缓后急）；
    /// ② 音量轻微抬升（最多 +16%）、音高轻微下坠（最多 -3.5%）；
    /// ③ 压力越过 68% 后加入程序生成的心跳，越怕越密（1.05s → 0.56s）；
    /// ④ 全部由调用方做指数平滑，禁止单帧突变。
    /// </summary>
    public static class AdaptiveAudioMath
    {
        /// <summary>无压力时的低通截止（全开）。</summary>
        public const float CutoffOpen = 22000f;

        /// <summary>压力满格时的低通截止（闷在水里）。</summary>
        public const float CutoffClosed = 2800f;

        /// <summary>低通开始介入的压力阈值。</summary>
        public const float LowpassStart = 0.20f;

        /// <summary>心跳启搏阈值。</summary>
        public const float HeartbeatThreshold = 0.68f;

        /// <summary>强度平滑速率（指数趋近的时间常数倒数）。</summary>
        public const float SmoothingRate = 2.2f;

        /// <summary>刚过阈值时的心跳间隔（秒）。</summary>
        public const float HeartIntervalSlow = 1.05f;

        /// <summary>压力满格时的心跳间隔（秒）。</summary>
        public const float HeartIntervalFast = 0.56f;

        /// <summary>
        /// 指数平滑：与帧率无关的趋近，绝不超出目标值。
        /// <c>dt &lt;= 0</c>（暂停/无效帧）返回原值。
        /// </summary>
        public static float SmoothIntensity(float current, float target, float dt)
        {
            if (dt <= 0f)
            {
                return current;
            }

            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt * SmoothingRate));
        }

        /// <summary>低通截止频率：压力低于 <see cref="LowpassStart"/> 全开，之后按平方曲线收紧。</summary>
        public static float ComputeCutoff(float intensity)
        {
            var k = Mathf.Clamp01((intensity - LowpassStart) / (1f - LowpassStart));
            k *= k;
            return Mathf.Lerp(CutoffOpen, CutoffClosed, k);
        }

        /// <summary>BGM 音量倍率：1 → 1.16。</summary>
        public static float ComputeVolumeScale(float intensity)
        {
            return 1f + 0.16f * Mathf.Clamp01(intensity);
        }

        /// <summary>BGM 音高：1 → 0.965（轻微下坠感）。</summary>
        public static float ComputePitch(float intensity)
        {
            return 1f - 0.035f * Mathf.Clamp01(intensity);
        }

        /// <summary>当前强度是否应播心跳（阈值判断，与 <see cref="ComputeHeartbeat"/> 保持一致）。</summary>
        public static bool HeartbeatActive(float intensity)
        {
            return intensity > HeartbeatThreshold;
        }

        /// <summary>心跳参数：越怕越响、越密、越钝。</summary>
        public static HeartbeatParams ComputeHeartbeat(float intensity)
        {
            var over = Mathf.Clamp01((intensity - HeartbeatThreshold) / (1f - HeartbeatThreshold));
            return new HeartbeatParams
            {
                active = intensity > HeartbeatThreshold,
                volume = 0.20f + 0.22f * over,
                pitch = 0.95f + 0.06f * over,
                interval = Mathf.Lerp(HeartIntervalSlow, HeartIntervalFast, over),
            };
        }

        public struct HeartbeatParams
        {
            public bool active;
            public float volume;
            public float pitch;
            public float interval;
        }
    }
}
