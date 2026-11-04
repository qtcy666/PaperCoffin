namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 区域的环境反应模式。压力升高时各区域按此模式改变表现。
    /// </summary>
    public enum AlertMode
    {
        /// <summary>无环境反应。4 条走廊统一使用此值。</summary>
        None = 0,

        /// <summary>红烛闪烁 + 暗角加深。除走廊与天井外的所有房间（含中堂）使用此值。</summary>
        CandleLow = 1,

        /// <summary>天空转血红。仅天井使用。</summary>
        SkyBlood = 2
    }
}
