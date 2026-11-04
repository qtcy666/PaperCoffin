namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 一次会话的真实统计，供界面 C（结束画面）显示。
    ///
    /// 铁律：这些数字全部来自真实运行数据，**不虚构**。
    /// 任何一项没有采样到就保持默认值，不猜、不补。
    /// </summary>
    public struct SessionSummary
    {
        /// <summary>总时长（秒）。</summary>
        public float totalDurationSeconds;

        /// <summary>平均压力（0-1）。</summary>
        public float averageStress;

        /// <summary>压力峰值出现的时刻（秒，自会话开始）。</summary>
        public float peakStressTimeSeconds;

        /// <summary>压力峰值（0-1）。</summary>
        public float peakStress;

        /// <summary>触发过的环境变化次数。</summary>
        public int ambientChangeCount;

        /// <summary>走过的区域 id 序列，按首次到达顺序。</summary>
        public string[] roomSequence;
    }
}
