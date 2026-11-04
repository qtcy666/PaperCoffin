namespace PaperCoffin.Game.World
{
    /// <summary>
    /// <see cref="EyeKind"/> 的中文显示名。
    ///
    /// 单独一个文件是因为有两个消费者：机关盒面板上的瞳眼标注（界面）与
    /// 场景生成器造的占位色块标签（世界）。写两处一定会漂移，所以只留这里一份。
    /// 文案与权威设定一致：竖睛损气，圆睛夺气，闭睛锁气，无睛无气。
    /// </summary>
    public static class EyeKindText
    {
        public static string Describe(EyeKind kind)
        {
            switch (kind)
            {
                case EyeKind.Vertical:
                    return "竖瞳";
                case EyeKind.Round:
                    return "圆瞳";
                case EyeKind.Closed:
                    return "闭瞳";
                case EyeKind.Blank:
                    return "无瞳";
                default:
                    return kind.ToString();
            }
        }
    }
}
