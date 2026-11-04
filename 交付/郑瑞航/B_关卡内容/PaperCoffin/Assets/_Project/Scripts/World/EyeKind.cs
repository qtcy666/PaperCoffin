namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 眼睛类型。这个枚举同时被两处使用，二者必须保持一致：
    /// 1) 四处墙上眼睛的归属——书房=竖瞳、祠堂=无瞳、厨房=圆瞳、主卧室=闭瞳；
    /// 2) 祠堂机关盒四瞳眼的正确摆放。
    /// 改一处必须同步改另一处（对应验收断言 14）。
    ///
    /// 语义来自权威设定《纸灵·设定与剧情》：竖睛损气、圆睛夺气、闭睛锁气、无睛无气。
    /// </summary>
    public enum EyeKind
    {
        /// <summary>竖瞳——书房。设定：「竖睛损气」。</summary>
        Vertical = 0,

        /// <summary>圆瞳——厨房。设定：「圆睛夺气」。</summary>
        Round = 1,

        /// <summary>闭瞳——主卧室。设定：「闭睛锁气」。</summary>
        Closed = 2,

        /// <summary>无瞳——祠堂。设定：「无睛无气」。</summary>
        Blank = 3
    }
}
