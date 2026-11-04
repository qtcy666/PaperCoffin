namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 会话所处的阶段。骨架期只有三个：
    /// 校准（界面 A，采样期间不收任何输入）、游玩、已结束（界面 C，不可返回）。
    /// </summary>
    public enum Phase
    {
        Calibration = 0,
        Playing = 1,
        Ended = 2
    }
}
