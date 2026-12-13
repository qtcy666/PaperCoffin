namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 恐惧值升高时「雪花 / 白噪」层统一口径。
    ///
    /// 反馈历史：
    ///   ① 太重盖住画面 → 压到「原效果 40% + 叠层不透明度 10%」；
    ///   ② 「雪花效果再变淡 70%」→ 在①基础上再留 30%，即原始效果的 12%、
    ///      叠层不透明度 3%。两处（卧室天平跳脸 / 3D 对峙）不再各写一套魔数。
    ///
    /// - EffectScale 作用于效果的强度：全屏抖动 amount、颗粒增量、
    ///   雪花刷新频率（频率 ×0.12 等价于刷新间隔 ÷0.12）。
    /// - Alpha 作用于雪花 RawImage 的 alpha：0.03 = 3% 不透明度（97% 透明）。
    ///
    /// 血色隧道、暗角、饱和度、对比度不属于雪花特效，不在此调整。
    /// </summary>
    public static class FearNoiseTuning
    {
        /// <summary>上一版 0.4 效果再淡 70%（保留 30%）→ 0.12。</summary>
        public const float EffectScale = 0.12f;

        /// <summary>上一版 0.10 不透明度再淡 70% → 0.03。</summary>
        public const float Alpha = 0.03f;

        /// <summary>把原刷新间隔换算成「保留当前比例刷新频率」后的间隔。</summary>
        public static float ScrollInterval(float original)
        {
            return original / EffectScale;
        }
    }
}
