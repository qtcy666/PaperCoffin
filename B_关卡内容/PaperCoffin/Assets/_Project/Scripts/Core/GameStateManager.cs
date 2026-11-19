using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 状态与流程的唯一权威。挂在场景根的 <c>[Managers]</c> 下。
    ///
    /// 铁律：本类不主动去找任何对象（禁用 <c>FindObjectOfType</c>），
    /// 依赖只有两个来源——Inspector 注入的引用，或构造注入。
    /// 表现层不反过来被本类调用，只订阅 <see cref="GameEvents"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameStateManager : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("宅院布局。生成器会把同一份 MansionLayout.asset 挂到这里")]
        [SerializeField]
        private MansionLayout layout;

        [Tooltip("本场景的起始阶段。Calibration.unity 用 Calibration，Mansion.unity 用 Playing")]
        [SerializeField]
        private Phase startPhase = Phase.Playing;

        private GameState state;
        private Phase currentPhase;

        /// <summary>宅院布局（只读）。</summary>
        public MansionLayout Layout
        {
            get { return layout; }
        }

        /// <summary>运行时状态（只读）。Awake 后可用。</summary>
        public GameState State
        {
            get { return state; }
        }

        /// <summary>当前阶段。</summary>
        public Phase CurrentPhase
        {
            get { return currentPhase; }
        }

        private void Awake()
        {
            if (layout == null)
            {
                Debug.LogError("[PaperCoffin] GameStateManager 未注入 MansionLayout，已禁用。", this);
                enabled = false;
                return;
            }

            state = new GameState();
            currentPhase = startPhase;
        }

        private void Start()
        {
            if (!enabled || state == null)
            {
                return;
            }

            // 首次落地：把出生点写进状态并发一次事件，让表现层一次性对齐。
            if (string.IsNullOrEmpty(state.currentRoomId))
            {
                // 引导意图优先于 layout 自带起点：薄壳场景（Corridor.unity）靠它指定落点。
                // Consume 读后即清，所以直接播放 Mansion.unity 时仍会回落到 layout.startRoomId。
                string bootRoomId;
                string bootDoorId;
                BootIntent.Consume(layout.startRoomId, layout.startDoorId, out bootRoomId, out bootDoorId);

                var startRoom = layout.FindRoom(bootRoomId);
                if (startRoom == null)
                {
                    Debug.LogError("[PaperCoffin] 找不到起始区域 roomId = " + bootRoomId, this);
                    return;
                }

                state.currentRoomId = startRoom.roomId;
                state.visitedRooms.Add(startRoom.roomId);
                GameEvents.RaiseRoomChanged(string.Empty, startRoom.roomId, bootDoorId);
            }

            GameEvents.RaisePhaseChanged(currentPhase);
        }

        private void OnDestroy()
        {
            // 兜底清理静态订阅，避免场景重载后残留委托。
            GameEvents.Clear();
        }

        /// <summary>
        /// 移动到指定区域。成功返回 true。
        /// 本方法不做门禁判定——门禁在 <c>DoorInteractable</c>，判定通过后才调用这里。
        /// </summary>
        public bool MoveTo(string roomId, string viaDoorId)
        {
            if (state == null)
            {
                return false;
            }

            var target = layout.FindRoom(roomId);
            if (target == null)
            {
                Debug.LogError("[PaperCoffin] MoveTo 目标区域不存在 roomId = " + roomId, this);
                return false;
            }

            var fromRoomId = state.currentRoomId;
            if (string.Equals(fromRoomId, roomId, System.StringComparison.Ordinal))
            {
                return false;
            }

            state.currentRoomId = roomId;
            if (!state.visitedRooms.Contains(roomId))
            {
                state.visitedRooms.Add(roomId);
            }

            GameEvents.RaiseRoomChanged(fromRoomId, roomId, viaDoorId);
            return true;
        }

        /// <summary>
        /// 拾取一件物品。所有物品都进通用背包计数；<c>ItemDefinition.isKey</c> 额外镜像进钥匙集合。
        /// 钥匙不可重复拾取（门禁唯一性），非钥匙可叠加。物品不存在返回 false。
        /// </summary>
        public bool TryAcquire(string itemId)
        {
            return AddItem(itemId, 1);
        }

        /// <summary>增加物品数量。钥匙重复拾取返回 false；其余物品叠加计数。</summary>
        public bool AddItem(string itemId, int count)
        {
            if (state == null || string.IsNullOrEmpty(itemId) || count <= 0)
            {
                return false;
            }

            var item = layout.FindItem(itemId);
            if (item == null)
            {
                Debug.LogError("[PaperCoffin] AddItem 物品不存在 itemId = " + itemId, this);
                return false;
            }

            if (item.isKey && state.keys.Contains(itemId))
            {
                return false;
            }

            state.AddItem(itemId, count);
            if (item.isKey)
            {
                state.keys.Add(itemId);
            }

            GameEvents.RaiseItemAcquired(itemId);
            return true;
        }

        /// <summary>消耗物品（置换、插香、仪式等）。数量足够才扣减。</summary>
        public bool TryConsumeItem(string itemId, int count)
        {
            return state != null && state.TryConsumeItem(itemId, count);
        }

        /// <summary>某物品持有数量。</summary>
        public int ItemCount(string itemId)
        {
            return state != null ? state.ItemCount(itemId) : 0;
        }

        /// <summary>是否持有某物品。</summary>
        public bool HasItem(string itemId)
        {
            return state != null && state.HasItem(itemId);
        }

        /// <summary>设置流程标志（电话、纸灵放出、中堂确认等）。</summary>
        public void SetFlag(string flag)
        {
            if (state != null)
            {
                state.SetFlag(flag);
            }
        }

        /// <summary>查询流程标志。</summary>
        public bool HasFlag(string flag)
        {
            return state != null && state.HasFlag(flag);
        }

        /// <summary>清除流程标志。</summary>
        public void ClearFlag(string flag)
        {
            if (state != null)
            {
                state.ClearFlag(flag);
            }
        }

        /// <summary>是否持有某把钥匙。</summary>
        public bool HasKey(string itemId)
        {
            return state != null && state.HasKey(itemId);
        }

        /// <summary>门是否打开。无记录时回落到 <c>DoorDefinition.initialOpen</c>。</summary>
        public bool IsDoorOpen(string doorId)
        {
            if (state == null || string.IsNullOrEmpty(doorId))
            {
                return false;
            }

            bool isOpen;
            if (state.doorOpen.TryGetValue(doorId, out isOpen))
            {
                return isOpen;
            }

            var door = layout.FindDoor(doorId);
            return door != null && door.initialOpen;
        }

        /// <summary>设置门的开闭。返回值变化时发事件。</summary>
        public void SetDoorOpen(string doorId, bool isOpen)
        {
            if (state == null || string.IsNullOrEmpty(doorId))
            {
                return;
            }

            var changed = IsDoorOpen(doorId) != isOpen;
            state.doorOpen[doorId] = isOpen;

            if (changed)
            {
                GameEvents.RaiseDoorStateChanged(doorId, isOpen);
            }
        }

        /// <summary>切换阶段。界面 A/B/C 与交互层都听这个事件。</summary>
        public void SetPhase(Phase phase)
        {
            if (currentPhase == phase)
            {
                return;
            }

            currentPhase = phase;
            GameEvents.RaisePhaseChanged(phase);
        }

        /// <summary>记录一次交互（光标反馈与统计用）。</summary>
        public void NotifyInteraction(string interactionId)
        {
            if (string.IsNullOrEmpty(interactionId))
            {
                return;
            }

            GameEvents.RaiseInteractionPerformed(interactionId);
        }

        /// <summary>标记谜题已解开。</summary>
        public void NotifyPuzzleSolved(string puzzleId)
        {
            if (state == null || string.IsNullOrEmpty(puzzleId))
            {
                return;
            }

            if (state.solvedPuzzles.Add(puzzleId))
            {
                GameEvents.RaisePuzzleSolved(puzzleId);
            }
        }

        // ─────────────────────────── 开局 / 继续（主菜单用） ───────────────────────────

        /// <summary>
        /// 「新游戏」：把状态清回初始态并落到 <c>MansionLayout.startRoomId</c>。
        /// 与 <see cref="SaveManager.DeleteSave"/> 配套调用；单独调用只清运行时状态。
        /// </summary>
        public bool StartNewRun()
        {
            if (state == null || layout == null)
            {
                return false;
            }

            state.Reset();

            var startRoom = layout.FindRoom(layout.startRoomId);
            if (startRoom == null)
            {
                Debug.LogError("[PaperCoffin] 起始区域不存在 roomId = " + layout.startRoomId, this);
                return false;
            }

            state.currentRoomId = startRoom.roomId;
            state.visitedRooms.Add(startRoom.roomId);

            // 先播房间切换（表现层换图），再播 SaveLoaded（各面板按新状态刷新）。
            GameEvents.RaiseRoomChanged(string.Empty, startRoom.roomId, null);
            GameEvents.RaiseSaveLoaded();
            return true;
        }

        /// <summary>
        /// 「继续游戏」：读档已经把 <c>State.currentRoomId</c> 换成存档里的房间，
        /// 这里只负责让表现层也搬过去。同房间也要强制重渲染，否则会停在主菜单背后的初始画面。
        /// </summary>
        public bool RestoreRoomFromState()
        {
            if (state == null || layout == null || string.IsNullOrEmpty(state.currentRoomId))
            {
                return false;
            }

            if (layout.FindRoom(state.currentRoomId) == null)
            {
                Debug.LogError("[PaperCoffin] 存档里的区域不存在 roomId = " + state.currentRoomId, this);
                return false;
            }

            GameEvents.RaiseRoomChanged(string.Empty, state.currentRoomId, null);
            return true;
        }
    }
}
