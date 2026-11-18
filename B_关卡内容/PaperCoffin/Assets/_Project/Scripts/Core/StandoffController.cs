using System;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>对峙结算。</summary>
    public enum StandoffOutcome
    {
        None,
        Win,
        Lose
    }

    /// <summary>
    /// 凝视对峙（MMVP 4.5 / 5.9.4）：30 秒内逐区累计注视 3 秒。
    ///
    /// - 普通对峙 3 个闪烁分区（12/13/15Hz），教学对峙只有 1 个分区且不能用蜡烛。
    /// - 注视：面板每帧把当前注视分区传给 <see cref="Tick"/>（降级 = 鼠标悬停分区；SSVEP 分类留接口）。
    /// - 失败：连续走神 2.5s / 超时 / 心气归零（心气由 ComposureManager 独立结算）。
    /// - 跳脸：TriggerJumpscare 进入豁免窗口（默认 1.5s），期间走神清零且不计时。
    /// - 蜡烛：永久持有物品，只有一次「驱灵」机会；主动 UseCandle 立即获胜（教学禁用）。
    ///   用掉后蜡烛仍留在背包里，只是失去驱灵功能；结算与纸灵去向由 GhostDirector 监听 Finished。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StandoffController : MonoBehaviour
    {
        /// <summary>
        /// 「蜡烛驱灵机会已用掉」的流程标志。蜡烛本身是永久物品，不消耗；
        /// 这个标志只代表它已经挡过一次纸灵（或主动驱散过一次），之后不再免伤 / 掉红纸 / 可主动使用。
        /// 存进 GameState.flags，随插香存档一起持久化。
        /// </summary>
        public const string CandleChargeFlag = "candle_repel_used";

        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("数值（MMVP 5.9.4）")]
        [SerializeField]
        private float timeLimit = 30f;

        [SerializeField]
        private float gazePerZone = 3f;

        [SerializeField]
        private float distractionLimit = 2.5f;

        [SerializeField]
        private float jumpscareGrace = 1.5f;

        [Header("3D 对峙（新玩法）")]
        [Tooltip("开启后由 Ghost3DConfrontationDirector 接管表现层与判定层：\n" +
                 "StandoffPanel 隐藏 2D 闪烁点，3D 黑空间用「视角中心持续注视 + 三次强化冲锋」结算。\n" +
                 "逻辑真源（BeginStandoff / Finished / GameEvents）完全不变，故 GhostDirector / 电话教学无需改动。")]
        [SerializeField]
        private bool use3DConfrontation = true;

        /// <summary>是否使用 3D 对峙新玩法。</summary>
        public bool Use3DConfrontation { get { return use3DConfrontation; } }

        /// <summary>
        /// 由 3D 对峙导演在三次冲锋结束后调用，走与 2D 完全相同的结算路径
        /// （RaiseStandoffEnded → Finished → GhostDirector.HandleStandoffFinished）。
        /// </summary>
        public void ForceFinish(StandoffOutcome outcome, string reason)
        {
            Finish(outcome, reason);
        }

        /// <summary>是否对峙中。</summary>
        public bool Active { get; private set; }

        /// <summary>全局是否有任意对峙进行中（纯脑机扫描控制器据此暂停世界扫描，避免空格误触身后热点）。</summary>
        public static bool IsStandoffActive { get; private set; }

        /// <summary>是否教学对峙（电话事件：1 分区、禁蜡烛）。</summary>
        public bool Tutorial { get; private set; }

        /// <summary>对峙所在房间。</summary>
        public string RoomId { get; private set; }

        /// <summary>剩余秒数。</summary>
        public float Remaining { get; private set; }

        /// <summary>各分区累计注视秒数。</summary>
        public float[] ZoneProgress { get; private set; }

        /// <summary>打开一条缝线需要的注视秒数（表现层据此判断缝线是否崩开）。</summary>
        public float GazePerZone
        {
            get { return gazePerZone; }
        }

        /// <summary>当前连续走神秒数。</summary>
        public float Distraction { get; private set; }

        /// <summary>跳脸豁免窗口是否生效。</summary>
        public bool GraceActive { get; private set; }

        /// <summary>本次是否用了蜡烛主动驱散。</summary>
        public bool CandleUsed { get; private set; }

        /// <summary>结算（None = 未结束）。</summary>
        public StandoffOutcome Outcome { get; private set; }

        /// <summary>
        /// 对峙场次序号，每次 <see cref="BeginStandoff"/> 自增。
        /// 表现层用它识别「上一局刚结算、同一帧又立刻开新局」的重入场景——
        /// 只看 Active 布尔量会漏掉这种情况，导致面板停在上一局的分区显隐状态。
        /// </summary>
        public int StandoffId { get; private set; }

        /// <summary>失败原因（显示在结算提示里；胜利为 null）。</summary>
        public string LastFailureReason { get; private set; }

        /// <summary>结算事件（GhostDirector 据此决定纸灵退去 / 攻击 / 掉红纸）。</summary>
        public event Action<StandoffOutcome> Finished;

        /// <summary>分区数：教学 1，普通 3。</summary>
        public int ZoneCount
        {
            get { return Tutorial ? 1 : 3; }
        }

        private float graceRemain;

        public void Bind(GameStateManager manager)
        {
            stateManager = manager;
        }

        /// <summary>开始一场对峙。</summary>
        public void BeginStandoff(string roomId, bool tutorial)
        {
            StandoffId++;
            RoomId = roomId;
            Tutorial = tutorial;
            Active = true;
            IsStandoffActive = true;
            Outcome = StandoffOutcome.None;
            LastFailureReason = null;
            CandleUsed = false;
            Remaining = timeLimit;
            Distraction = 0f;
            GraceActive = false;
            graceRemain = 0f;
            ZoneProgress = new float[ZoneCount];
            GameEvents.RaiseStandoffStarted();
        }

        /// <summary>
        /// 推进对峙。fixatedZone 为当前注视分区（-1 = 没有注视任何分区）。
        /// Update 由面板驱动；测试可手动驱动。
        /// </summary>
        public void Tick(float dt, int fixatedZone)
        {
            if (!Active || dt <= 0f)
            {
                return;
            }

            Remaining -= dt;

            if (GraceActive)
            {
                graceRemain -= dt;
                if (graceRemain <= 0f)
                {
                    GraceActive = false;
                }
                // 豁免窗口：不计走神、不累计注视，但倒计时照走。
            }
            else if (fixatedZone >= 0 && fixatedZone < ZoneCount)
            {
                ZoneProgress[fixatedZone] += dt;
                Distraction = 0f;
                if (AllZonesComplete())
                {
                    Finish(StandoffOutcome.Win);
                    return;
                }
            }
            else
            {
                Distraction += dt;
                if (Distraction >= distractionLimit)
                {
                    Finish(StandoffOutcome.Lose, "你走神太久，纸灵扑了上来。");
                    return;
                }
            }

            if (Remaining <= 0f)
            {
                Finish(StandoffOutcome.Lose, "三十秒过去，纸灵扑了上来。");
            }
        }

        /// <summary>跳脸：进入豁免窗口（纸灵主动惊吓，不应因此判玩家走神）。</summary>
        public void TriggerJumpscare()
        {
            if (!Active)
            {
                return;
            }

            GraceActive = true;
            graceRemain = jumpscareGrace;
            Distraction = 0f;
        }

        /// <summary>
        /// 主动举蜡烛驱散：立即获胜（教学对峙禁用）。
        /// 蜡烛是永久持有的物品，不消耗；消耗的是它唯一的一次「驱灵」机会。
        /// 机会用掉后蜡烛仍留在背包里（仪式还要用），只是不能再驱灵。
        /// </summary>
        public bool UseCandle()
        {
            if (!Active || Tutorial || stateManager == null || !stateManager.HasItem("candle"))
            {
                return false;
            }

            if (stateManager.HasFlag(CandleChargeFlag))
            {
                return false; // 驱灵功能已失效
            }

            stateManager.SetFlag(CandleChargeFlag);
            CandleUsed = true;
            Finish(StandoffOutcome.Win);
            return true;
        }

        private bool AllZonesComplete()
        {
            for (var i = 0; i < ZoneProgress.Length; i++)
            {
                if (ZoneProgress[i] < gazePerZone)
                {
                    return false;
                }
            }

            return true;
        }

        private void Finish(StandoffOutcome outcome)
        {
            Finish(outcome, null);
        }

        private void Finish(StandoffOutcome outcome, string failureReason)
        {
            if (!Active)
            {
                return;
            }

            Outcome = outcome;
            LastFailureReason = outcome == StandoffOutcome.Lose ? failureReason : null;
            Active = false;
            IsStandoffActive = false;
            GameEvents.RaiseStandoffEnded();
            Finished?.Invoke(outcome);
        }
    }
}
