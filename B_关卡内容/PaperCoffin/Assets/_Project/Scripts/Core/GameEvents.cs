using System;
using PaperCoffin.Game.World;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 全局玩法事件总线。静态、轻量、无反射。
    ///
    /// 调试入口（<c>DebugOverlay</c>）与各玩法管理器通过它解耦：
    /// 接收盘只依赖事件签名，不关心发送者是谁。
    /// </summary>
    public static class GameEvents
    {
        /// <summary>房间切换时触发：fromRoomId、toRoomId、viaDoorId（启动时 from 为空串）。</summary>
        public static event Action<string, string, string> RoomChanged;

        /// <summary>阶段变化时触发。</summary>
        public static event Action<Phase> PhaseChanged;

        /// <summary>门开闭状态变化时触发：doorId、isOpen。</summary>
        public static event Action<string, bool> DoorStateChanged;

        /// <summary>任意交互执行时触发，载荷为 interactionId（调试 / 教程监听用）。</summary>
        public static event Action<string> InteractionPerformed;

        /// <summary>玩家获得物品时触发，载荷为 itemId。</summary>
        public static event Action<string> ItemAcquired;

        /// <summary>阅读面板被打开时触发，载荷为 readableId。所有阅读入口共用。</summary>
        public static event Action<string> ReadableOpened;

        /// <summary>门打开时触发，载荷为 doorId。</summary>
        public static event Action<string> DoorOpened;

        /// <summary>谜题解开时触发，载荷为 puzzleId。</summary>
        public static event Action<string> PuzzleSolved;

        /// <summary>调试入口：快进压测中。</summary>
        public static event Action DebugFastForward;

        /// <summary>会话结束时触发，载荷为冻结的摘要。</summary>
        public static event Action<SessionSummary> SessionEnded;

        /// <summary>心率帧上报（StressDirector → HUD/音频/演出）。</summary>
        public static event Action<int> HeartRateSample;

        /// <summary>体感输入源切换。第二参为是否处于降级模式。</summary>
        public static event Action<IPointerSource, bool> PointerSourceChanged;

        /// <summary>切换到手柄导致的降级提示。</summary>
        public static event Action<string> DegradedNotice;

        /// <summary>心气格数变化（HUD）。</summary>
        public static event Action<int> ComposureChanged;

        /// <summary>积温变化（HUD）。</summary>
        public static event Action<float> WarmthChanged;

        /// <summary>玩家遭受纸灵攻击（未持蜡烛时），载荷为攻击后剩余格数。</summary>
        public static event Action<int> GhostAttacked;

        /// <summary>纸灵进入「相邻 / 同室」范围：进入为 true，离开为 false（环境提示与音画压迫用）。</summary>
        public static event Action<bool> GhostNearby;

        /// <summary>心气受到伤害（被攻击 / 积温跌空扣格）时的屏幕血色一闪。</summary>
        public static event Action DamageFlash;

        /// <summary>心气归零：死亡。由存档/回档系统接管重生。</summary>
        public static event Action PlayerDied;

        /// <summary>凝视对峙开始 / 结束（对峙期间积温持续下降）。</summary>
        public static event Action StandoffStarted;
        public static event Action StandoffEnded;

        /// <summary>电话响铃开始 / 停止（响铃期间积温下降、祠堂盒子锁定）。</summary>
        public static event Action PhoneRingStarted;
        public static event Action PhoneRingStopped;

        /// <summary>香火状态变化（插香 / 燃尽 / 驱散影响），载荷为 roomId。</summary>
        public static event Action<string> IncenseChanged;

        /// <summary>玩家主动插香成功（只有这一刻写存档；燃尽不写）。</summary>
        public static event Action<string> IncensePlaced;

        /// <summary>读档完成（死亡回档 / 未来继续游戏）：场景内容按回滚后的状态刷新。</summary>
        public static event Action SaveLoaded;

        /// <summary>中堂开启确认完成：基态积温永久下降一阶。</summary>
        public static event Action HallConfirmed;

        /// <summary>仪式完成并选定结局，载荷为 endingId（circular / closed）。</summary>
        public static event Action<string> EndingChosen;

        public static void RaiseRoomChanged(string fromRoomId, string toRoomId, string viaDoorId) { RoomChanged?.Invoke(fromRoomId, toRoomId, viaDoorId); }
        public static void RaisePhaseChanged(Phase phase) { PhaseChanged?.Invoke(phase); }
        public static void RaiseDoorStateChanged(string doorId, bool isOpen) { DoorStateChanged?.Invoke(doorId, isOpen); }
        public static void RaiseInteractionPerformed(string interactionId) { InteractionPerformed?.Invoke(interactionId); }
        public static void RaiseItemAcquired(string itemId) { ItemAcquired?.Invoke(itemId); }
        public static void RaiseReadableOpened(string readableId) { ReadableOpened?.Invoke(readableId); }
        public static void RaiseDoorOpened(string doorId) { DoorOpened?.Invoke(doorId); }
        public static void RaisePuzzleSolved(string puzzleId) { PuzzleSolved?.Invoke(puzzleId); }
        public static void RaiseDebugFastForward() { DebugFastForward?.Invoke(); }
        public static void RaiseSessionEnded(SessionSummary summary) { SessionEnded?.Invoke(summary); }
        public static void RaiseHeartRate(int bpm) { HeartRateSample?.Invoke(bpm); }
        public static void RaisePointerSourceChanged(IPointerSource p, bool degraded) { PointerSourceChanged?.Invoke(p, degraded); }
        public static void RaiseDegraded(string message) { DegradedNotice?.Invoke(message); }

        public static void RaiseComposureChanged(int composure) { ComposureChanged?.Invoke(composure); }
        public static void RaiseWarmthChanged(float warmth) { WarmthChanged?.Invoke(warmth); }
        public static void RaiseGhostAttacked(int remaining) { GhostAttacked?.Invoke(remaining); }
        public static void RaiseGhostNearby(bool near) { GhostNearby?.Invoke(near); }
        public static void RaiseDamageFlash() { DamageFlash?.Invoke(); }
        public static void RaisePlayerDied() { PlayerDied?.Invoke(); }
        public static void RaiseStandoffStarted() { StandoffStarted?.Invoke(); }
        public static void RaiseStandoffEnded() { StandoffEnded?.Invoke(); }
        public static void RaisePhoneRingStarted() { PhoneRingStarted?.Invoke(); }
        public static void RaisePhoneRingStopped() { PhoneRingStopped?.Invoke(); }
        public static void RaiseIncenseChanged(string roomId) { IncenseChanged?.Invoke(roomId); }
        public static void RaiseIncensePlaced(string roomId) { IncensePlaced?.Invoke(roomId); }
        public static void RaiseSaveLoaded() { SaveLoaded?.Invoke(); }
        public static void RaiseHallConfirmed() { HallConfirmed?.Invoke(); }
        public static void RaiseEndingChosen(string endingId) { EndingChosen?.Invoke(endingId); }

        /// <summary>
        /// 清空全部事件订阅（静态事件跨场景存活，会话复位时防止旧订阅泄漏）。
        /// 只能在声明类内把 event 置 null，因此集中在这里。
        /// </summary>
        public static void Clear()
        {
            RoomChanged = null;
            PhaseChanged = null;
            DoorStateChanged = null;
            InteractionPerformed = null;
            ItemAcquired = null;
            DoorOpened = null;
            PuzzleSolved = null;
            DebugFastForward = null;
            SessionEnded = null;
            HeartRateSample = null;
            PointerSourceChanged = null;
            DegradedNotice = null;
            ComposureChanged = null;
            WarmthChanged = null;
            GhostAttacked = null;
            GhostNearby = null;
            DamageFlash = null;
            PlayerDied = null;
            StandoffStarted = null;
            StandoffEnded = null;
            PhoneRingStarted = null;
            PhoneRingStopped = null;
            IncenseChanged = null;
            IncensePlaced = null;
            SaveLoaded = null;
            HallConfirmed = null;
            EndingChosen = null;
        }
    }
}
