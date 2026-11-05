using System.Collections.Generic;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 纸灵游荡（MMVP 4.5 / 5.5 / 5.9）。
    ///
    /// - 第一阶段：只在「未开放区」（RoomDefinition.sealedOff）游荡，玩家过不去，只有环境提示。
    /// - 电话接听后被拉到中央走廊强制教学对峙；骨粉入手后 SetFlag("ghost_released") 解锁全图。
    /// - 永不进入：绝对安全区 / 常燃房 / 有燃烧香的房间（IncenseManager.HasGhostProtection）。
    /// - 遭遇：纸灵走进玩家房间、或玩家走进纸灵房间（且无防御）→ 普通对峙。
    /// - 结算：胜利退去（蜡烛驱散掉红纸）；失败攻击（蜡烛首次护身免伤并掉红纸，教学不豁免）。
    /// - ≥3 支香的房间：纸灵立即被驱走。
    /// - 2026-11-03 走查修订：任何一次遭遇结束后（无论胜负）都有 30s 遭遇冷却，
    ///   冷却期间玩家不会再遇到纸灵；冷却结束时纸灵重新出现在未开放区。
    ///   解锁后纸灵在**全区域**（开放区 + 未开放区）游荡，并优先待在未开放区，
    ///   避免它长时间滞留玩家所在的开放区造成连续遭遇。
    /// - 2026-11-04 走查补回：中堂大门确认开启（D06 → HallConfirmed）后，纸灵立刻
    ///   脱离自由游荡，沿房间拓扑**快速逐格逼近中堂**（设计文档 5.7 的「固定朝中堂靠近」，
    ///   MMVP 曾裁掉留桩）；抵达后至少驻留 5s，再恢复自由游荡。
    ///   这是剧情强制调度：不受香火保护圈 / 未解锁阶段 / 既有遭遇冷却阻挡，
    ///   否则玩家在门口等不到纸灵过来。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GhostDirector : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private IncenseManager incenseManager;

        [SerializeField]
        private StandoffController standoffController;

        [SerializeField]
        private ComposureManager composureManager;

        [SerializeField]
        private UIManager uiManager;

        [Header("游荡")]
        [SerializeField]
        [Tooltip("游荡间隔下限（秒）。电话事件后中后期压迫感靠它维持，已从 12s 缩到 6~8s")]
        private float wanderIntervalMin = 6f;

        [SerializeField]
        [Tooltip("游荡间隔上限（秒）")]
        private float wanderIntervalMax = 8f;

        [SerializeField]
        [Tooltip("开放区在游荡池中的权重（越高纸灵越常出现在可达区，压迫感越强）")]
        private int openRoomWeight = 3;

        [SerializeField]
        [Tooltip("未开放区在游荡池中的权重（MMVP 旧版为 3，现下调让开放区更常出现）")]
        private int unopenedRoomWeight = 1;

        [SerializeField]
        private string initialRoomId = "backyard";

        [Header("遭遇冷却")]
        [SerializeField]
        [Tooltip("一次遭遇结束后，玩家不会再遇到纸灵的秒数。冷却结束时纸灵重新出现在未开放区")]
        private float encounterCooldown = 30f;

        [Header("中堂开启后的逼近（设计 5.7）")]
        [SerializeField]
        [Tooltip("开启中堂后，纸灵每隔多少秒向中堂走一步。越小越快")]
        private float hallRushStepInterval = 0.35f;

        [SerializeField]
        [Tooltip("抵达中堂后至少停留的秒数，之后恢复自由游荡")]
        private float hallDwellSeconds = 5f;

        [SerializeField]
        [Tooltip("剧情目标房间：中堂")]
        private string hallRoomId = "central_hall";

        [Tooltip("纸灵占位视觉（可选）。随房间移动；美术终稿前为白块")]
        [SerializeField]
        private Transform ghostVisual;

        private readonly System.Random random = new System.Random(20260914);
        private float wanderTimer;
        private float nextWanderInterval = 7f;
        private float cooldownRemain;
        private bool ghostNearbyRaised;
        private Vector3 ghostBasePos;
        private float ghostBobPhase;
        private bool respawnPending;
        private bool hallRushActive;
        private float hallRushStepTimer;
        private float hallDwellRemain;

        /// <summary>纸灵当前所在房间。</summary>
        public string GhostRoomId { get; private set; }

        /// <summary>是否已解锁全图（电话骨粉事件后）。</summary>
        public bool Released
        {
            get { return stateManager != null && stateManager.HasFlag("ghost_released"); }
        }

        /// <summary>遭遇冷却剩余秒数（0 = 可以再次遭遇）。测试与调试用。</summary>
        public float EncounterCooldownRemaining
        {
            get { return Mathf.Max(0f, cooldownRemain); }
        }

        /// <summary>是否处于「中堂开启后快速逼近 / 驻留」的剧情调度中。</summary>
        public bool HallRushActive
        {
            get { return hallRushActive; }
        }

        /// <summary>中堂驻留剩余秒数（0 = 不在驻留阶段）。测试与调试用。</summary>
        public float HallDwellRemaining
        {
            get { return Mathf.Max(0f, hallDwellRemain); }
        }

        public void Bind(GameStateManager gsm, IncenseManager incense, StandoffController standoff,
            ComposureManager composure)
        {
            stateManager = gsm;
            incenseManager = incense;
            standoffController = standoff;
            composureManager = composure;
        }

        private void Awake()
        {
            GhostRoomId = initialRoomId;
            nextWanderInterval = NextWanderInterval();
            if (standoffController != null)
            {
                standoffController.Finished += HandleStandoffFinished;
            }

            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.IncenseChanged += HandleIncenseChanged;
            GameEvents.HallConfirmed += HandleHallConfirmed;
            UpdateVisual();
        }

        private void OnDestroy()
        {
            if (standoffController != null)
            {
                standoffController.Finished -= HandleStandoffFinished;
            }

            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.IncenseChanged -= HandleIncenseChanged;
            GameEvents.HallConfirmed -= HandleHallConfirmed;
            if (ghostNearbyRaised)
            {
                ghostNearbyRaised = false;
                GameEvents.RaiseGhostNearby(false);
            }
        }

        private void Update()
        {
            if (stateManager == null || stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            TickCooldown(Time.deltaTime);
            UpdateGhostProximity();
            BobGhost(Time.deltaTime);

            if (standoffController != null && standoffController.Active)
            {
                return; // 对峙中暂停游荡 / 逼近调度
            }

            // 中堂开启后的剧情调度优先于自由游荡：先快速走到中堂、驻留，再交回 Wander。
            if (hallRushActive)
            {
                TickHallRush(Time.deltaTime);
                return;
            }

            wanderTimer += Time.deltaTime;
            if (wanderTimer >= nextWanderInterval)
            {
                wanderTimer = 0f;
                nextWanderInterval = NextWanderInterval();
                Wander();
            }
        }

        /// <summary>
        /// 纸灵是否进入「同室 / 相邻」范围。进入为 true、离开为 false，驱动环境提示与音画压迫。
        /// 只在状态翻转时发事件，避免每帧刷屏。
        /// </summary>
        private void UpdateGhostProximity()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || string.IsNullOrEmpty(state.currentRoomId))
            {
                return;
            }

            var near = string.Equals(GhostRoomId, state.currentRoomId, System.StringComparison.Ordinal);
            if (!near)
            {
                foreach (var adj in AdjacentRooms(GhostRoomId))
                {
                    if (string.Equals(adj, state.currentRoomId, System.StringComparison.Ordinal))
                    {
                        near = true;
                        break;
                    }
                }
            }

            if (near != ghostNearbyRaised)
            {
                ghostNearbyRaised = near;
                GameEvents.RaiseGhostNearby(near);
            }
        }

        /// <summary>
        /// 推进遭遇冷却（Update 自动调用；测试可手动驱动）。
        /// 冷却归零时把纸灵重新放到未开放区，作为「30s 后再次出现」的落点。
        /// </summary>
        public void TickCooldown(float dt)
        {
            if (cooldownRemain <= 0f || dt <= 0f)
            {
                return;
            }

            cooldownRemain -= dt;
            if (cooldownRemain > 0f)
            {
                return;
            }

            cooldownRemain = 0f;
            if (respawnPending)
            {
                respawnPending = false;
                RespawnInUnopenedArea();
            }
        }

        /// <summary>
        /// 中堂大门确认开启（D06 / HallConfirmed）：纸灵立刻进入「快速逼近中堂」调度。
        /// 这是剧情强制事件，优先级高于 30s 遭遇冷却与香火保护，否则玩家开门后在门口等不到它。
        /// </summary>
        private void HandleHallConfirmed()
        {
            cooldownRemain = 0f;
            respawnPending = false;
            hallRushActive = true;
            hallRushStepTimer = 0f;
            hallDwellRemain = 0f;
            wanderTimer = 0f;

            // 纸灵恰好已在中堂：直接开始驻留计时。
            if (System.String.Equals(GhostRoomId, hallRoomId, System.StringComparison.Ordinal))
            {
                hallDwellRemain = hallDwellSeconds;
            }
        }

        /// <summary>
        /// 推进「逼近 / 驻留」。Update 自动调用；测试可手动驱动。
        /// 逼近阶段按房间拓扑逐格走向中堂（快于自由游荡的 12s 一次），
        /// 抵达后驻留至少 hallDwellSeconds，期间不游荡，之后恢复自由移动。
        /// </summary>
        public void TickHallRush(float dt)
        {
            if (!hallRushActive || dt <= 0f)
            {
                return;
            }

            if (System.String.Equals(GhostRoomId, hallRoomId, System.StringComparison.Ordinal))
            {
                if (hallDwellRemain <= 0f)
                {
                    hallDwellRemain = Mathf.Max(0f, hallDwellSeconds);
                }

                hallDwellRemain -= dt;
                if (hallDwellRemain > 0f)
                {
                    return;
                }

                hallDwellRemain = 0f;
                hallRushActive = false;
                wanderTimer = 0f;
                return;
            }

            hallRushStepTimer += dt;
            if (hallRushStepTimer < Mathf.Max(0.01f, hallRushStepInterval))
            {
                return;
            }

            hallRushStepTimer = 0f;
            // 沿最短路走一步；图不连通时兜底直接落到中堂，保证剧情一定会兑现。
            MoveTo(NextStepTowardHall() ?? hallRoomId);
        }

        /// <summary>
        /// 用 BFS 从中堂反推出每个房间到中堂的格数，返回当前位置的下一跳。
        /// 邻接表取 layout.doors 全量（含未开放区），不受 CanEnter 的香火 / 阶段限制。
        /// </summary>
        private string NextStepTowardHall()
        {
            if (string.IsNullOrEmpty(GhostRoomId) || string.IsNullOrEmpty(hallRoomId)
                || System.String.Equals(GhostRoomId, hallRoomId, System.StringComparison.Ordinal))
            {
                return null;
            }

            var distances = new Dictionary<string, int>();
            var queue = new Queue<string>();
            distances[hallRoomId] = 0;
            queue.Enqueue(hallRoomId);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var adjacent in AdjacentRooms(current))
                {
                    if (string.IsNullOrEmpty(adjacent) || distances.ContainsKey(adjacent))
                    {
                        continue;
                    }

                    distances[adjacent] = distances[current] + 1;
                    queue.Enqueue(adjacent);
                }
            }

            if (!distances.ContainsKey(GhostRoomId))
            {
                return null;
            }

            var best = int.MaxValue;
            string next = null;
            foreach (var adjacent in AdjacentRooms(GhostRoomId))
            {
                int distance;
                if (!distances.TryGetValue(adjacent, out distance) || distance >= best)
                {
                    continue;
                }

                best = distance;
                next = adjacent;
            }

            return next;
        }

        /// <summary>开启一次遭遇冷却。任何对峙结算（胜 / 负）都调用。</summary>
        private void StartEncounterCooldown()
        {
            cooldownRemain = Mathf.Max(0f, encounterCooldown);
            respawnPending = true;
            wanderTimer = 0f;
            // 遭遇已经发生，剧情逼近自然收尾，交回「冷却 + 自由游荡」。
            hallRushActive = false;
            hallDwellRemain = 0f;
        }

        /// <summary>
        /// 冷却结束：纸灵重新出现在未开放区（且避开玩家所在房间与香火保护区）。
        /// 只改 GhostRoomId 不走 MoveTo，避免刚结束冷却就立刻撞上玩家。
        /// </summary>
        private void RespawnInUnopenedArea()
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout == null || layout.rooms == null)
            {
                return;
            }

            var state = stateManager.State;
            var playerRoomId = state != null ? state.currentRoomId : null;
            var candidates = new List<string>();
            foreach (var room in layout.rooms)
            {
                if (room == null || string.IsNullOrEmpty(room.roomId) || !room.sealedOff)
                {
                    continue;
                }

                if (System.String.Equals(room.roomId, playerRoomId, System.StringComparison.Ordinal))
                {
                    continue;
                }

                if (!CanEnter(room.roomId))
                {
                    continue;
                }

                candidates.Add(room.roomId);
            }

            if (candidates.Count == 0)
            {
                return; // 全被香火保护：维持原位，冷却结束后照常游荡
            }

            GhostRoomId = candidates[random.Next(candidates.Count)];
            wanderTimer = 0f;
            UpdateVisual();
        }

        /// <summary>纸灵能否进入某房间（含阶段范围与香火防御）。</summary>
        public bool CanEnter(string roomId)
        {
            var room = FindRoom(roomId);
            if (room == null || incenseManager == null)
            {
                return false;
            }

            if (incenseManager.HasGhostProtection(roomId))
            {
                return false;
            }

            // ≥3 支香的邻近保护圈：纸灵连隔壁也不进。
            if (incenseManager.HasWardOffNeighbor(roomId))
            {
                return false;
            }

            if (!Released && !room.sealedOff)
            {
                return false; // 第一阶段仅未开放区
            }

            // 遭遇冷却期间纸灵主动避开玩家所在区域：即便玩家来回串门也不会撞上它。
            var state = stateManager != null ? stateManager.State : null;
            if (cooldownRemain > 0f && state != null
                && System.String.Equals(roomId, state.currentRoomId, System.StringComparison.Ordinal))
            {
                return false;
            }

            return true;
        }

        /// <summary>把纸灵放到某房间（电话事件等强制调度）。</summary>
        public void MoveTo(string roomId)
        {
            GhostRoomId = roomId;
            UpdateVisual();
            TryTriggerEncounter();
        }

        /// <summary>
        /// 全区域游荡（开放区 + 未开放区都进候选池），不再只在相邻房间之间打转。
        /// 未开放区权重更高（3:1），让纸灵大部分时间待在宅院深处，
        /// 而不是一直挤在玩家所在的开放区造成「刚被攻击、进个房间又遇到」；
        /// 开放区仍在池内，保证纸灵确实会走遍所有区域。
        /// </summary>
        private void Wander()
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout == null || layout.rooms == null)
            {
                return;
            }

            var openRooms = new List<string>();
            var unopenedRooms = new List<string>();
            foreach (var room in layout.rooms)
            {
                if (room == null || string.IsNullOrEmpty(room.roomId)
                    || System.String.Equals(room.roomId, GhostRoomId, System.StringComparison.Ordinal))
                {
                    continue;
                }

                if (!CanEnter(room.roomId))
                {
                    continue;
                }

                if (room.sealedOff)
                {
                    unopenedRooms.Add(room.roomId);
                }
                else
                {
                    openRooms.Add(room.roomId);
                }
            }

            // 游荡池按权重铺开：开放区权重更高（默认 3），让纸灵常出现在可达区维持压迫；
            // 未开放区保留少量权重（默认 1），仍会偶尔退回宅院深处。
            var pool = new List<string>();
            for (var i = 0; i < openRoomWeight; i++)
            {
                pool.AddRange(openRooms);
            }

            for (var j = 0; j < unopenedRoomWeight; j++)
            {
                pool.AddRange(unopenedRooms);
            }

            if (pool.Count == 0)
            {
                return;
            }

            MoveTo(pool[random.Next(pool.Count)]);
        }

        private void TryTriggerEncounter()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || standoffController == null || standoffController.Active)
            {
                return;
            }

            // 遭遇冷却：刚打完一场（无论胜负）30 秒内不会再遭遇纸灵。
            if (cooldownRemain > 0f)
            {
                return;
            }

            // 中堂开启后的剧情逼近 / 驻留期：纸灵正沿拓扑赶往中堂，
            // 途中（或驻留时玩家走进来）不触发遭遇。否则对峙结算会调用
            // StartEncounterCooldown → hallRushActive=false，「至少驻留 5s」永远兑现不了。
            // 驻留结束、恢复自由游荡后，遭遇判定照常生效。
            if (hallRushActive)
            {
                return;
            }

            if (state.currentRoomId != GhostRoomId)
            {
                return;
            }

            if (incenseManager.HasGhostProtection(state.currentRoomId))
            {
                Repel(false); // 房间有防御，纸灵不该待在这里
                return;
            }

            standoffController.BeginStandoff(state.currentRoomId, false);
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            if (toRoomId == GhostRoomId)
            {
                TryTriggerEncounter();
            }
        }

        private void HandleIncenseChanged(string roomId)
        {
            // ≥3 支香：插满瞬间纸灵立刻被驱走。
            if (roomId == GhostRoomId && incenseManager != null && incenseManager.HasWardOff(roomId))
            {
                Repel(false);
            }
        }

        private void HandleStandoffFinished(StandoffOutcome outcome)
        {
            // 无论胜利还是被攻击，都进入 30s 遭遇冷却：这是「刚摆脱又立刻撞上」的根治。
            StartEncounterCooldown();

            if (outcome == StandoffOutcome.Win)
            {
                Repel(standoffController.CandleUsed);
                return;
            }

            // 失败：蜡烛首次护身免伤并掉红纸（教学对峙不豁免）。
            // 蜡烛是永久物品、不消耗；消耗的是唯一一次驱灵机会，之后留包但失效，
            // 再被攻击就正常扣一格心气，也不会再掉红纸。
            if (!standoffController.Tutorial
                && stateManager.HasItem("candle")
                && !stateManager.HasFlag(StandoffController.CandleChargeFlag))
            {
                stateManager.SetFlag(StandoffController.CandleChargeFlag);
                Repel(true);
            }
            else
            {
                if (composureManager != null)
                {
                    composureManager.ApplyGhostAttack();
                }

                Repel(false);
            }
        }

        /// <summary>纸灵退去（至少退避一个区域）。dropRedPaper 时红纸入包。</summary>
        public void Repel(bool dropRedPaper)
        {
            // 被香火 / 对峙结算驱走时退出剧情逼近，避免下一帧又被强行拉回中堂。
            hallRushActive = false;
            hallDwellRemain = 0f;

            var state = stateManager != null ? stateManager.State : null;
            // ≥2 支香：对峙中纸灵退得更快（这里表现为多退一格）。
            var steps = state != null && incenseManager != null && incenseManager.HasFastRetreat(state.currentRoomId)
                ? 2
                : 1;

            for (var step = 0; step < steps; step++)
            {
                var candidates = new List<string>();
                foreach (var adj in AdjacentRooms(GhostRoomId))
                {
                    if (CanEnter(adj) && (state == null || adj != state.currentRoomId))
                    {
                        candidates.Add(adj);
                    }
                }

                // 逃生兜底：如果所有邻房都被三支香保护，允许纸灵穿过去，避免它卡在玩家房间反复触发。
                if (candidates.Count == 0)
                {
                    foreach (var adj in AdjacentRooms(GhostRoomId))
                    {
                        if (state == null || adj != state.currentRoomId)
                        {
                            candidates.Add(adj);
                        }
                    }
                }

                if (candidates.Count == 0)
                {
                    break;
                }

                GhostRoomId = candidates[random.Next(candidates.Count)];
            }

            UpdateVisual();

            if (dropRedPaper && stateManager != null)
            {
                stateManager.AddItem("red_paper", 1);
                if (uiManager != null)
                {
                    uiManager.ShowNotice("纸灵退去了，地上留下一张红纸。");
                }
            }
        }

        private List<string> AdjacentRooms(string roomId)
        {
            return incenseManager != null ? incenseManager.AdjacentRooms(roomId) : new List<string>();
        }

        private float NextWanderInterval()
        {
            var min = Mathf.Max(0.1f, wanderIntervalMin);
            var max = Mathf.Max(min, wanderIntervalMax);
            return min + (float)random.NextDouble() * (max - min);
        }

        private World.RoomDefinition FindRoom(string roomId)
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            return layout != null && !string.IsNullOrEmpty(roomId) ? layout.FindRoom(roomId) : null;
        }

        private void UpdateVisual()
        {
            if (ghostVisual == null)
            {
                return;
            }

            var room = FindRoom(GhostRoomId);
            if (room == null)
            {
                ghostVisual.gameObject.SetActive(false);
                return;
            }

            ghostVisual.gameObject.SetActive(true);
            ghostVisual.position = new Vector3(room.gridPos.x, 1.2f, -room.gridPos.y);
            ghostBasePos = ghostVisual.position;
        }

        /// <summary>
        /// 美术 1（占位阶段的程序化补强）：纸灵白块加一点悬浮与呼吸，让它「像活的」而非死贴片。
        /// 真实美术到位后这段代码可整体删掉，不依赖它。
        /// </summary>
        private void BobGhost(float dt)
        {
            if (ghostVisual == null || !ghostVisual.gameObject.activeSelf)
            {
                return;
            }

            ghostBobPhase += dt;
            var bob = Mathf.Sin(ghostBobPhase * 1.7f) * 0.12f;
            var breathe = 1f + 0.05f * Mathf.Sin(ghostBobPhase * 2.3f);
            ghostVisual.position = new Vector3(ghostBasePos.x, ghostBasePos.y + bob, ghostBasePos.z);
            ghostVisual.localScale = Vector3.one * breathe;
        }
    }
}
