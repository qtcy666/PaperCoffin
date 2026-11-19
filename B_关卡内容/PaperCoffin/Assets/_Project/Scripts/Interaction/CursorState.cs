namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 光标反馈状态。
    ///
    /// 计划里写的是「三种光标状态（可交互 / 锁定 / 封死）」，
    /// 这里多一个 <see cref="Default"/>：指针悬空时必须有一种状态，
    /// 否则上一种反馈会残留在屏幕上（属于必要补充，不是范围扩张）。
    /// </summary>
    public enum CursorState
    {
        /// <summary>没有命中任何交互物，普通箭头。</summary>
        Default = 0,

        /// <summary>可交互（普通门、钥匙、书、机关盒）。</summary>
        Interactable = 1,

        /// <summary>上锁（有门禁但缺钥匙）。</summary>
        Locked = 2,

        /// <summary>封死（永久不可通行）。</summary>
        Sealed = 3
    }

    /// <summary>
    /// 由交互物自行上报光标形态。门会根据锁类型返回锁定 / 封死，
    /// 其余交互物不实现本接口，<see cref="InteractionManager"/> 回落到「可交互」。
    /// </summary>
    public interface IHoverCursorProvider
    {
        CursorState CursorState { get; }
    }
}
