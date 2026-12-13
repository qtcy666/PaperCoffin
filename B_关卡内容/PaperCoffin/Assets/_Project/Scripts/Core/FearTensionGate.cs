namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 「真紧张」门控：把个体基线阈值 + 持续时长合成一个布尔判定。
    ///
    /// 单纯的幅度阈值挡不住呼吸：呼气时概率冲高、吸气时回落，曲线形状与
    /// 惊吓很像。要求连续超阈 <see cref="FearBaselineProfile.SustainSeconds"/>
    /// （当前 1.0s，用户反馈 2.5s 在头环高丢点下几乎达不到）才放行；
    /// 低于阈值持续 1s 才撤销，构成带滞回的时间窗。
    /// 数据短时中断（UNKNOWN / 概率为空）在 <see cref="FearBaselineProfile.GapGraceSeconds"/>
    /// 内冻结计时、不清零，容忍 LSL 偶发丢点与头环低精度。
    ///
    /// 未校准时 hold=0 / release=0，等价于旧行为（状态一变立刻生效），
    /// 保证凡人之路、模拟源与既有联调测试语义不变。
    /// 做成实例类：AthenaStressSource 与 AthenaFearBinding 各持一份，
    /// 不会互相推进时间。
    /// </summary>
    public sealed class FearTensionGate
    {
        private float aboveSeconds;
        private float belowSeconds;
        private float gapSeconds;
        private bool tense;

        /// <summary>当前是否判定为持续紧张。</summary>
        public bool IsTense => tense;

        /// <summary>已连续超过阈值的秒数（诊断用）。</summary>
        public float AboveSeconds => aboveSeconds;

        public void Reset()
        {
            aboveSeconds = 0f;
            belowSeconds = 0f;
            gapSeconds = 0f;
            tense = false;
        }

        /// <summary>每帧喂一次原始 fear_probability 与 unscaledDeltaTime。</summary>
        public bool Evaluate(float? probability, float dt)
        {
            if (!probability.HasValue)
            {
                // 数据中断：头环 / LSL 常有几帧空档。宽限期内冻结计时，
                // 既不累计也不清零，避免一段持续紧张被偶发丢点打断归零。
                // 超过宽限仍无数据才按「信号丢失」撤销，回到放松态。
                gapSeconds += dt;
                if (gapSeconds <= FearBaselineProfile.GapGraceSeconds)
                {
                    return tense;
                }
                aboveSeconds = 0f;
                belowSeconds += dt;
                if (tense && belowSeconds >= FearBaselineProfile.ReleaseHoldSeconds)
                {
                    tense = false;
                }
                return tense;
            }

            gapSeconds = 0f;
            var onset = FearBaselineProfile.DetectionOnset;
            var aboveNow = probability.Value >= onset;

            if (aboveNow)
            {
                aboveSeconds += dt;
                belowSeconds = 0f;
            }
            else
            {
                aboveSeconds = 0f;
                belowSeconds += dt;
            }

            if (!tense && aboveNow && aboveSeconds >= FearBaselineProfile.HoldSeconds)
            {
                tense = true;
            }
            else if (tense && !aboveNow && belowSeconds >= FearBaselineProfile.ReleaseHoldSeconds)
            {
                tense = false;
            }

            return tense;
        }
    }
}
