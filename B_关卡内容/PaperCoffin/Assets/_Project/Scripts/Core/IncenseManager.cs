using System.Collections.Generic;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 香火系统（MMVP 4.3 / 5.7 / 5.9.3）：插香 = 存档点 + 聚气点 + 防御。
    ///
    /// 规则：
    /// - 每房限插 maxIncense 支；持续 1 支 120s / 2 支 180s / 3 支 300s，逐根燃尽。
    /// - 相邻两个房间不能同时燃香（香火互斥，会「跳到隔壁去」）；主厅常燃香不参与互斥。
    /// - B-2（按剧本）：满三支的房间香火不熄（三香不灭），本房仍可插香；熄灭只挑 1~2 支的邻房。
    /// - 防御：≥1 支纸灵不敢进；≥2 支对峙中退得更快；≥3 支纸灵不会来（插香瞬间驱走）。
    /// - B-3（按剧本）：从 ≥2 支燃香的房间离开后，获得 TwoIncenseBlessSeconds 秒「二香祝福」，
    ///   期间出室遇灵之机大减（GhostDirector 消费）。
    /// - 主厅 1 支常燃香永续；起始卧室 / 大门为规则级绝对安全区（不写香火也安全）。
    /// - 插香记录 lastIncenseRoomId（最近存档点）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IncenseManager : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("燃烧时长（秒，按当前支数逐根燃尽）")]
        [SerializeField]
        private float durationOne = 120f;

        [SerializeField]
        private float durationTwo = 180f;

        [SerializeField]
        private float durationThree = 300f;

        [Header("B-3 二香祝福：离开 ≥2 支燃香房间后的庇佑时长（秒）")]
        [SerializeField]
        private float twoIncenseBlessSeconds = 60f;

        /// <summary>当前二香祝福剩余秒数（B-3，供测试与表现层读取）。</summary>
        public float BlessRemain { get; private set; }

        /// <summary>二香祝福是否生效（B-3：出室一段时间遇灵之机大减）。</summary>
        public bool TwoIncenseBlessed
        {
            get { return BlessRemain > 0f; }
        }

        public void Bind(GameStateManager manager)
        {
            stateManager = manager;
        }

        /// <summary>某支数的单根燃烧时长。</summary>
        public float DurationForCount(int count)
        {
            if (count >= 3)
            {
                return durationThree;
            }

            return count == 2 ? durationTwo : durationOne;
        }

        /// <summary>房间当前燃烧的香支数（不含常燃）。</summary>
        public int BurningCount(string roomId)
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || string.IsNullOrEmpty(roomId))
            {
                return 0;
            }

            int count;
            return state.incenseCount.TryGetValue(roomId, out count) ? count : 0;
        }

        /// <summary>规则级绝对安全区：起始卧室 / 大门 / 常燃香房间。</summary>
        public bool IsAbsoluteSafe(string roomId)
        {
            var room = FindRoom(roomId);
            return room != null && (room.ghostNeverEnter || room.everBurningIncense > 0);
        }

        /// <summary>≥1 支香（或常燃 / 安全区）：纸灵不敢进。</summary>
        public bool HasGhostProtection(string roomId)
        {
            return IsAbsoluteSafe(roomId) || BurningCount(roomId) >= 1;
        }

        /// <summary>≥2 支香：对峙中纸灵退得更快。</summary>
        public bool HasFastRetreat(string roomId)
        {
            return BurningCount(roomId) >= 2;
        }

        /// <summary>≥3 支香：纸灵不会来；插满瞬间应把纸灵立刻驱走（由纸灵系统查询）。</summary>
        public bool HasWardOff(string roomId)
        {
            return BurningCount(roomId) >= 3;
        }

        /// <summary>邻近房间有 ≥3 支香：3 支香的保护圈，纸灵不进入本房间。</summary>
        public bool HasWardOffNeighbor(string roomId)
        {
            foreach (var adjId in AdjacentRooms(roomId))
            {
                if (HasWardOff(adjId))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>经门直接相邻的房间 id 列表。</summary>
        public List<string> AdjacentRooms(string roomId)
        {
            var result = new List<string>();
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout == null || string.IsNullOrEmpty(roomId))
            {
                return result;
            }

            foreach (var door in layout.doors)
            {
                if (door == null)
                {
                    continue;
                }

                if (door.roomA != null && door.roomA.roomId == roomId && door.roomB != null)
                {
                    result.Add(door.roomB.roomId);
                }
                else if (door.roomB != null && door.roomB.roomId == roomId && door.roomA != null)
                {
                    result.Add(door.roomA.roomId);
                }
            }

            return result;
        }

        /// <summary>
        /// 香火互斥邻域：从 roomId 出发，沿门遍历，但「穿过」无香炉的房间（走廊）继续扩散。
        /// 这样被中央走廊隔开的天井 / 祠堂 / 书房 / 中堂会彼此视为相邻，构成真正的取舍题；
        /// 而只认门直连的旧实现让它们互不互斥、玩家可同时插满。
        /// 返回的列表只含「有香炉的房间」（走廊不计入，因为它们本身不能插香）。
        /// </summary>
        public List<string> IncenseAdjacentRooms(string roomId)
        {
            var result = new List<string>();
            var visited = new HashSet<string>(System.StringComparer.Ordinal);
            if (string.IsNullOrEmpty(roomId))
            {
                return result;
            }

            visited.Add(roomId);
            var queue = new Queue<string>();
            queue.Enqueue(roomId);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var nb in AdjacentRooms(current))
                {
                    if (string.IsNullOrEmpty(nb) || visited.Contains(nb))
                    {
                        continue;
                    }

                    visited.Add(nb);
                    var room = FindRoom(nb);
                    if (room == null)
                    {
                        continue;
                    }

                    if (room.maxIncense > 0)
                    {
                        result.Add(nb);
                    }
                    else
                    {
                        // 无香炉（走廊）：继续穿过它扩散邻域。
                        queue.Enqueue(nb);
                    }
                }
            }

            return result;
        }

        /// <summary>插香评估结果（预览用，不消耗、不改状态）。</summary>
        public sealed class IncensePlacement
        {
            public bool allowed;
            public string extinguishRoomId;
            public string message;
        }

        /// <summary>
        /// 纯评估：在 roomId 插一支香是否允许、是否会先熄灭邻房、以及提示语。
        /// 规则：常燃香房（主厅）豁免一切冲突；B-2（按剧本）邻房满三支也不拒绝本房插香——
        /// 三支香护及四邻、香火不灭；邻房有 1~2 支则允许但会先熄灭它（先插熄灭）。
        /// </summary>
        public IncensePlacement EvaluatePlacement(string roomId)
        {
            var result = new IncensePlacement { allowed = true };
            var state = stateManager != null ? stateManager.State : null;
            var room = FindRoom(roomId);
            if (room == null)
            {
                result.allowed = false;
                result.message = "这里无法插香。";
                return result;
            }

            if (room.maxIncense <= 0)
            {
                result.allowed = false;
                result.message = "这里没有香炉。";
                return result;
            }

            if (BurningCount(roomId) >= room.maxIncense)
            {
                result.allowed = false;
                result.message = "香炉已插满（" + BurningCount(roomId) + "/" + room.maxIncense + " 支）。";
                return result;
            }

            if (state == null || !state.HasItem("incense"))
            {
                result.allowed = false;
                result.message = "没有香了。香可以在祠堂、天井等地找到。";
                return result;
            }

            // 常燃香房（主厅）：不参与相邻互斥，直接允许。
            if (room.everBurningIncense > 0)
            {
                return result;
            }

            foreach (var nb in IncenseAdjacentRooms(roomId))
            {
                var nroom = FindRoom(nb);
                if (nroom == null || nroom.everBurningIncense > 0)
                {
                    continue;
                }

                var count = BurningCount(nb);
                if (count <= 0)
                {
                    continue;
                }

                if (count >= 3)
                {
                    // B-2（按剧本）：满三支的房间香火不灭（三香护及四邻），但仍允许本房插香。
                    continue;
                }

                if (result.extinguishRoomId == null)
                {
                    result.extinguishRoomId = nb;
                }
            }

            return result;
        }

        /// <summary>
        /// 插一支香。全部校验集中在管理器（配置驱动），交互物只负责转发与提示。
        /// 冲突处理：邻房有 1~2 支香时先熄灭它（先插熄灭），再在本房点香；
        /// B-2（按剧本）邻房满三支时香火不灭，仍允许本房插香。
        /// B-8（按剧本）：成功话术为「香已插入，时光于此刻定格……」。
        /// </summary>
        public bool TryPlaceIncense(string roomId, out string message)
        {
            var state = stateManager != null ? stateManager.State : null;
            var room = FindRoom(roomId);
            if (state == null || room == null)
            {
                message = "这里无法插香。";
                return false;
            }

            var eval = EvaluatePlacement(roomId);
            if (!eval.allowed)
            {
                message = eval.message;
                return false;
            }

            // 先插熄灭：点香会熄灭相邻燃着的香（三支满的房间已在上一步被拒）。
            if (!string.IsNullOrEmpty(eval.extinguishRoomId))
            {
                var extinguished = FindRoom(eval.extinguishRoomId);
                state.incenseCount.Remove(eval.extinguishRoomId);
                state.incenseRemain.Remove(eval.extinguishRoomId);
                GameEvents.RaiseIncenseChanged(eval.extinguishRoomId);
                if (extinguished != null && string.Equals(state.lastIncenseRoomId, eval.extinguishRoomId, System.StringComparison.Ordinal))
                {
                    state.lastIncenseRoomId = roomId;
                }
            }

            if (!state.TryConsumeItem("incense", 1))
            {
                message = "没有香了。";
                return false;
            }

            var next = BurningCount(roomId) + 1;
            state.incenseCount[roomId] = next;
            // 当前这根按新支数对应的时长重新计（1 支 120s / 2 支 180s / 3 支 300s）。
            state.incenseRemain[roomId] = DurationForCount(next);
            state.lastIncenseRoomId = roomId;
            GameEvents.RaiseIncenseChanged(roomId);
            GameEvents.RaiseIncensePlaced(roomId);

            if (!string.IsNullOrEmpty(eval.extinguishRoomId))
            {
                var extinguished = FindRoom(eval.extinguishRoomId);
                // B-8（按剧本）：熄灭场景保留前缀，随后接定格话术。
                message = "你先熄灭了隔壁" + (extinguished != null ? extinguished.displayName : "房间") + "的香火。"
                    + "香已插入，时光于此刻定格。若身死，你将回到此香燃起之时、此室之中。";
            }
            else
            {
                // B-8（按剧本）：插香成功 = 存档点定格话术。
                message = "香已插入，时光于此刻定格。若身死，你将回到此香燃起之时、此室之中。";
            }

            return true;
        }

        private void Start()
        {
            // 注意：GameStateManager.Awake 会 GameEvents.Clear()，订阅必须放 Start（不放 OnEnable）。
            GameEvents.RoomChanged += HandleRoomChangedForBlessing;
        }

        private void OnDestroy()
        {
            GameEvents.RoomChanged -= HandleRoomChangedForBlessing;
        }

        /// <summary>
        /// B-3（按剧本）：从 ≥2 支燃香的房间离开时，获得一段时间的「二香祝福」——
        /// 「二香：灵不常近于身，出室一时辰内，遇灵之机大减。」
        /// </summary>
        private void HandleRoomChangedForBlessing(string fromRoomId, string toRoomId, string viaDoorId)
        {
            if (string.IsNullOrEmpty(fromRoomId))
            {
                return;
            }

            if (BurningCount(fromRoomId) >= 2)
            {
                BlessRemain = twoIncenseBlessSeconds;
            }
        }

        private void Update()
        {
            if (stateManager == null || stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            // #1 / #8：剧情 / 模态期间香不燃尽、二香祝福不递减。
            // 只 gate Update，公开 Tick(float) 仍供测试手动驱动。
            if (GamePauseContext.IsPaused)
            {
                return;
            }

            Tick(Time.deltaTime);
        }

        /// <summary>燃尽结算 + 二香祝福递减。Update 自动调用；测试可手动驱动。</summary>
        public void Tick(float dt)
        {
            // B-3：二香祝福独立于香火燃尽倒计时（即使全宅无香也可在祝福期内）。
            if (dt > 0f && BlessRemain > 0f)
            {
                BlessRemain = Mathf.Max(0f, BlessRemain - dt);
            }

            var state = stateManager != null ? stateManager.State : null;
            if (state == null || dt <= 0f || state.incenseCount.Count == 0)
            {
                return;
            }

            var roomIds = new List<string>(state.incenseCount.Keys);
            foreach (var roomId in roomIds)
            {
                var count = BurningCount(roomId);
                if (count <= 0)
                {
                    continue;
                }

                float remain;
                if (!state.incenseRemain.TryGetValue(roomId, out remain))
                {
                    remain = DurationForCount(count);
                }

                remain -= dt;
                var changed = false;
                while (remain <= 0f && count > 0)
                {
                    count -= 1;
                    changed = true;
                    if (count > 0)
                    {
                        remain += DurationForCount(count);
                    }
                }

                if (count <= 0)
                {
                    state.incenseCount.Remove(roomId);
                    state.incenseRemain.Remove(roomId);
                }
                else
                {
                    state.incenseCount[roomId] = count;
                    state.incenseRemain[roomId] = remain;
                }

                if (changed)
                {
                    GameEvents.RaiseIncenseChanged(roomId);
                }
            }
        }

        private RoomDefinition FindRoom(string roomId)
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            return layout != null && !string.IsNullOrEmpty(roomId) ? layout.FindRoom(roomId) : null;
        }

        /// <summary>房间中文名（预览确认框用）。</summary>
        public string RoomDisplayName(string roomId)
        {
            var room = FindRoom(roomId);
            return room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : roomId;
        }
    }
}
