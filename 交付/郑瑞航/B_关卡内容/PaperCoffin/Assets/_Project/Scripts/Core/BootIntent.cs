namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 跨场景的「引导意图」。存在的唯一理由：铁律禁止 <c>FindObjectOfType</c>，
    /// 而薄壳场景（<c>Corridor.unity</c>）需要在加载 <c>Mansion.unity</c> 之前
    /// 把「这次从哪个区域开始」传过去。
    ///
    /// 用法：薄壳在 <c>LoadScene</c> 前 <see cref="Set"/>，<c>GameStateManager</c> 在
    /// <c>Start</c> 里 <see cref="Consume"/> 一次即清空——
    /// 读后即清是刻意的，避免残留值影响下一次直接播放 Mansion 的场景。
    /// </summary>
    public static class BootIntent
    {
        private static string pendingStartRoomId;
        private static string pendingStartDoorId;

        /// <summary>设置下一次加载 Mansion 时的起点。空串表示回落到 <c>MansionLayout</c> 自带的起点。</summary>
        public static void Set(string startRoomId, string startDoorId)
        {
            pendingStartRoomId = startRoomId;
            pendingStartDoorId = startDoorId;
        }

        /// <summary>是否有待处理的引导意图。</summary>
        public static bool HasPending
        {
            get { return !string.IsNullOrEmpty(pendingStartRoomId); }
        }

        /// <summary>
        /// 取走引导意图：有设置则用它，否则用传入的兜底值（来自 <c>MansionLayout</c>）。读后即清。
        /// 起点区域被覆盖时，落点门 id 也一并采用传入值（可以为空 = 落在区域中心附近的默认入口）。
        /// </summary>
        public static void Consume(string fallbackRoomId, string fallbackDoorId, out string roomId, out string doorId)
        {
            if (HasPending)
            {
                roomId = pendingStartRoomId;
                doorId = pendingStartDoorId;
            }
            else
            {
                roomId = fallbackRoomId;
                doorId = fallbackDoorId;
            }

            pendingStartRoomId = null;
            pendingStartDoorId = null;
        }
    }
}
