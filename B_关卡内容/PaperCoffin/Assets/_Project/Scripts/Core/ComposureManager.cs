using System;
using PaperCoffin.EEG;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 心气系统（MMVP 4.2 / 5.8）：格数 + 积温。
    ///
    /// 规则（数值表）：
    /// - 初始 2 格 / 上限 3 格 / 初始积温 50（0~100）。
    /// - 聚气：处于「有燃烧香或常燃香」的房间，积温 +0.5/s（B-7：香支数加成 + 低心气加成，加法合计）；涨满回 1 格（封顶后停满）。
    /// - 恐惧：凝视对峙 −1.0/s、电话响铃 −0.5/s；高恐惧（压力 ≥ 0.75，即能触发吼叫的档）−2.0/s；
    ///   跌空扣 1 格并把积温拉回基态。高恐惧优先于聚气，避免香火房里恐惧反馈被回血抵消。
    /// - 被攻击：独立扣 1 格（蜡烛豁免由对峙控制器判定，不走这里）。
    /// - 归零：触发 <see cref="GameEvents.PlayerDied"/>，回档由存档系统接管。
    /// - 中堂开启确认：基态积温永久下降一阶（默认 25）。
    ///
    /// 全部判定只读配置与 <see cref="GameState"/> 数据，不写房间专用分支。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ComposureManager : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("数值（MMVP 数值表）")]
        [Tooltip("聚气速率（积温/秒）：有燃烧或常燃香火的房间")]
        [SerializeField]
        private float regenPerSecond = 0.5f;

        [Tooltip("恐惧速率（积温/秒）：凝视对峙中")]
        [SerializeField]
        private float standoffDrainPerSecond = 1.0f;

        [Tooltip("响铃惩罚（积温/秒）：数值表未给具体值，默认 0.5，可调")]
        [SerializeField]
        private float ringingDrainPerSecond = 0.5f;

        [Tooltip("中堂开启确认后基态积温的永久下降量（一阶）")]
        [SerializeField]
        private float hallBaselineDrop = 25f;

        [Tooltip("无威胁（非对峙 / 非响铃 / 非聚气房）时，积温向基态回归的速率（/秒）。让中堂后『恢复更慢』可感知")]
        [SerializeField]
        private float baselineRegressPerSecond = 0.06f;

        [Header("高恐惧扣温（用户反馈：高恐惧时积温应快速下降，原来不会降）")]
        [Tooltip("压力源。留空则运行时自动查找；达到 highFearOnset 时按快速率扣温")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("触发高恐惧扣温的压力起点（0-1）。与 GhostDirector 的吼叫阈值 0.75 对齐")]
        [SerializeField, Range(0f, 1f)]
        private float highFearOnset = 0.75f;

        [Tooltip("高恐惧时的积温下降速率（积温/秒）。比对峙的 1.0 更快，体现『快速』")]
        [SerializeField]
        private float highFearDrainPerSecond = 2.0f;

        /// <summary>测试钩子：≥0 时覆盖压力源的 Stress01，便于同步驱动高恐惧扣温。</summary>
        [NonSerialized] public float DebugStress01Override = -1f;

        [Tooltip("上限房（主厅 / 卧室等）聚气倍率。这些房间回血更舒服")]
        [SerializeField]
        private float capRoomMultiplier = 1.5f;

        [Tooltip("上限房 id 列表（聚气加速）。留空则不起作用")]
        [SerializeField]
        private string[] capRoomIds = { "main_hall", "starting_bedroom" };

        [Tooltip("B-7 心气越低聚气越快：低心气加成系数。加成 = 系数 ×（1 - 当前心气/心气上限），与香支加成加法合计")]
        [SerializeField]
        private float lowComposureBonusScale = 1.0f;

        private bool inStandoff;
        private bool phoneRinging;

        /// <summary>是否处于凝视对峙（P6 对峙控制器经事件驱动）。</summary>
        public bool InStandoff
        {
            get { return inStandoff; }
        }

        /// <summary>电话是否响铃中。</summary>
        public bool PhoneRinging
        {
            get { return phoneRinging; }
        }

        /// <summary>运行时绑定（Builder / 测试接线用）。</summary>
        public void Bind(GameStateManager manager)
        {
            stateManager = manager;
        }

        private void Awake()
        {
            if (stressDirector == null)
            {
                stressDirector = FindFirstObjectByType<StressDirector>();
            }
        }

        /// <summary>当前压力（0-1）；DebugStress01Override 优先，便于测试同步驱动。</summary>
        private float CurrentStress01()
        {
            if (DebugStress01Override >= 0f)
            {
                return Mathf.Clamp01(DebugStress01Override);
            }

            return stressDirector != null ? Mathf.Clamp01(stressDirector.Stress01) : 0f;
        }

        private void OnEnable()
        {
            GameEvents.StandoffStarted += HandleStandoffStarted;
            GameEvents.StandoffEnded += HandleStandoffEnded;
            GameEvents.PhoneRingStarted += HandlePhoneRingStarted;
            GameEvents.PhoneRingStopped += HandlePhoneRingStopped;
            GameEvents.HallConfirmed += ApplyHallConfirmed;
        }

        private void OnDisable()
        {
            GameEvents.StandoffStarted -= HandleStandoffStarted;
            GameEvents.StandoffEnded -= HandleStandoffEnded;
            GameEvents.PhoneRingStarted -= HandlePhoneRingStarted;
            GameEvents.PhoneRingStopped -= HandlePhoneRingStopped;
            GameEvents.HallConfirmed -= ApplyHallConfirmed;
        }

        private void HandleStandoffStarted() { inStandoff = true; }
        private void HandleStandoffEnded() { inStandoff = false; }
        private void HandlePhoneRingStarted() { phoneRinging = true; }
        private void HandlePhoneRingStopped() { phoneRinging = false; }

        private void Update()
        {
            if (stateManager == null || stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            // #1 / #8：剧情 / 模态期间积温与心气结算暂停。
            if (GamePauseContext.IsPaused)
            {
                return;
            }

            Tick(Time.deltaTime);
        }

        /// <summary>推进积温与心气结算。Update 自动调用；测试可手动驱动。</summary>
        public void Tick(float dt)
        {
            if (stateManager == null || stateManager.State == null || dt <= 0f)
            {
                return;
            }

            var state = stateManager.State;
            if (state.composure <= 0)
            {
                return;
            }

            if (inStandoff)
            {
                AddWarmth(state, -standoffDrainPerSecond * dt);
            }
            else if (phoneRinging)
            {
                AddWarmth(state, -ringingDrainPerSecond * dt);
            }
            else if (CurrentStress01() >= highFearOnset)
            {
                // 高恐惧（能触发吼叫的压力档）：积温快速下降。
                // 优先于聚气，避免站在香火房里「又怕又回血」把恐惧反馈抵消掉。
                AddWarmth(state, -highFearDrainPerSecond * dt);
            }
            else if (IsRegenRoom(state))
            {
                Regenerate(state, dt);
            }
            else
            {
                // 无香火、无威胁：积温以极慢速度回归基态。
                // 平时（非对峙/非响铃）积温不自然回落的规则保留；这里只在
                // 「离开聚气房」后把多余的暖意慢慢吐回去，使中堂后基态下降可感知。
                RegressToBaseline(state, dt);
            }
        }

        /// <summary>无威胁时积温缓慢回归基态（不低于基态）。</summary>
        private void RegressToBaseline(GameState state, float dt)
        {
            if (state.warmth <= state.warmthBaseline)
            {
                return; // 已经在基态或之下：交给对峙/响铃的下降逻辑，不在这里回血
            }

            var next = Mathf.MoveTowards(state.warmth, state.warmthBaseline, baselineRegressPerSecond * dt);
            if (Mathf.Approximately(next, state.warmth))
            {
                return;
            }

            state.warmth = next;
            GameEvents.RaiseWarmthChanged(state.warmth);
        }

        /// <summary>聚气房判定：房间有常燃香，或玩家插的香仍在燃烧。</summary>
        public bool IsRegenRoom(GameState state)
        {
            if (state == null || stateManager == null || stateManager.Layout == null)
            {
                return false;
            }

            var room = stateManager.Layout.FindRoom(state.currentRoomId);
            if (room == null)
            {
                return false;
            }

            if (room.everBurningIncense > 0)
            {
                return true;
            }

            int count;
            return state.incenseCount.TryGetValue(room.roomId, out count) && count > 0;
        }

        private void Regenerate(GameState state, float dt)
        {
            // 聚气加速（B-7 按剧本·二者结合·加法合计）：
            // ① 上限房（主厅 / 卧室）给 capRoomMultiplier 倍；
            // ② 房间内每燃一支香小幅加速（+0.15/支），让「多插香 = 更快回血」成立；
            // ③ 心气越低聚气越快（+缺失比例×系数），与香支加成**加法**并入总倍率。
            var mult = 1f;
            if (capRoomIds != null && stateManager != null && stateManager.Layout != null)
            {
                var room = stateManager.Layout.FindRoom(state.currentRoomId);
                if (room != null && System.Array.IndexOf(capRoomIds, room.roomId) >= 0)
                {
                    mult *= capRoomMultiplier;
                }
            }

            int sticks;
            if (state.incenseCount.TryGetValue(state.currentRoomId, out sticks) && sticks > 0)
            {
                mult += 0.15f * sticks;
            }

            // B-7 低心气加成：满心气无加成；心气越空，香火「回稳」越快。
            var cap = Mathf.Max(1, state.composureCap);
            var missing = 1f - Mathf.Clamp01((float)state.composure / cap);
            mult += lowComposureBonusScale * missing;

            var warmth = state.warmth + regenPerSecond * mult * dt;
            while (warmth >= GameState.WarmthMax)
            {
                if (state.composure >= state.composureCap)
                {
                    warmth = GameState.WarmthMax;
                    break;
                }

                state.composure += 1;
                warmth -= GameState.WarmthMax;
                GameEvents.RaiseComposureChanged(state.composure);
            }

            state.warmth = Mathf.Clamp(warmth, 0f, GameState.WarmthMax);
            GameEvents.RaiseWarmthChanged(state.warmth);
        }

        private void AddWarmth(GameState state, float delta)
        {
            state.warmth = Mathf.Clamp(state.warmth + delta, -1f, GameState.WarmthMax);
            if (state.warmth > 0f)
            {
                GameEvents.RaiseWarmthChanged(state.warmth);
                return;
            }

            // 积温跌空：扣 1 格，积温拉回基态；若因此归零则死亡。
            state.composure -= 1;
            GameEvents.RaiseDamageFlash();
            GameEvents.RaiseComposureChanged(Mathf.Max(0, state.composure));
            if (state.composure <= 0)
            {
                state.warmth = 0f;
                GameEvents.RaiseWarmthChanged(0f);
                GameEvents.RaisePlayerDied();
                return;
            }

            state.warmth = state.warmthBaseline;
            GameEvents.RaiseWarmthChanged(state.warmth);
        }

        /// <summary>纸灵攻击命中（未持蜡烛）。独立扣 1 格，不触碰积温。</summary>
        public void ApplyGhostAttack()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || state.composure <= 0)
            {
                return;
            }

            state.composure -= 1;
            var remaining = Mathf.Max(0, state.composure);
            GameEvents.RaiseDamageFlash();
            GameEvents.RaiseGhostAttacked(remaining);
            GameEvents.RaiseComposureChanged(remaining);
            if (state.composure <= 0)
            {
                GameEvents.RaisePlayerDied();
            }
        }

        /// <summary>中堂开启确认：基态积温永久下降一阶（由 HallConfirmed 事件驱动，门只发一次）。</summary>
        public void ApplyHallConfirmed()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null)
            {
                return;
            }

            state.warmthBaseline = Mathf.Max(0f, state.warmthBaseline - hallBaselineDrop);
        }
    }
}
