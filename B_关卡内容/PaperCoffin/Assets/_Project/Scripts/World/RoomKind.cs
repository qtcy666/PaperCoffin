namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 区域类型。走廊是一条独立规则集：无香炉、不可插香、无怪物邻近提示
    /// （即 maxIncense == 0 且 alertMode == None）。
    /// </summary>
    public enum RoomKind
    {
        /// <summary>普通房间。</summary>
        Room = 0,

        /// <summary>走廊。</summary>
        Corridor = 1
    }
}
