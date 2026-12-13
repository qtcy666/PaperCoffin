using PaperCoffin.EEG;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 把 AthenaReceiver 的 <c>fear_probability</c>（连续 0-1）转成 <see cref="StressSample"/>，
    /// 让 <see cref="StressDirector"/> 能像消费 Mock 一样消费「真实检测信号」。
    ///
    /// 为什么需要它：课程组冻结服务每秒多次下发 fear_probability，但
    /// <see cref="AthenaFearBinding"/> 只把三态压成 0 / 0.35 的叠加贡献，
    /// <see cref="StressDirector.Stress"/> 仍由场景默认的 MockStressSource（Rising，
    /// 60s 20→88→20）驱动 —— 这就是「连上脑环压力值还是演示曲线」的根因。
    ///
    /// 关键：AthenaReceiver.StateChanged 只在「状态 / 拒绝原因变化」时触发，
    /// 概率的连续变化只在 Current.Probability 里，所以必须逐帧读 Current（与
    /// AthenaFearBinding.Update 相同口径），不能只等事件。
    ///
    /// 质量门：UNKNOWN / 概率为空 / 窗口过期时 Publish quality=0，
    /// 由 StressDirector 按 fallbackRate 平滑回落到 20，而不是保持高位或乱跳。
    /// 接收器已做 400ms 时效、mode 与协议校验，这里不做二次阈值化。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AthenaReceiver))]
    [AddComponentMenu("PaperCoffin/EEG/Athena Stress Source")]
    public sealed class AthenaStressSource : StressSourceBehaviour
    {
        [Header("注入")]
        [SerializeField] private AthenaReceiver receiver;

        [Header("概率 → 压力映射")]
        [Tooltip("低于此概率视为 0 压力")]
        [SerializeField, Range(0f, 1f)] private float lowProbability = 0.15f;
        [Tooltip("高于此概率视为满压力")]
        [SerializeField, Range(0f, 1f)] private float highProbability = 0.85f;
        [Tooltip("一阶低通时间常数（秒），抑制单帧抖动")]
        [SerializeField] private float smoothing = 0.35f;

        [Header("生命周期")]
        [SerializeField] private bool autoConnectOnEnable = true;

        private readonly FearTensionGate tensionGate = new FearTensionGate();
        private int seq;
        private float clock;
        private float smooth01;
        private float activeLow;
        private float activeHigh;
        private float activeSmoothing;
        private float appliedOnset = -1f;

        /// <summary>当前生效的检测阈值（未校准时为 0.15 的默认映射下界）。</summary>
        public float EffectiveOnset => activeLow;

        /// <summary>当前生效的满压力映射上界。</summary>
        public float EffectiveHigh => activeHigh;

        /// <summary>当前是否判定为「持续紧张」（呼吸波动不会置位）。</summary>
        public bool IsTense => tensionGate.IsTense;

        /// <summary>本帧读到的原始概率；UNKNOWN 时为 null。</summary>
        public float? Probability { get; private set; }

        /// <summary>最近一次有效概率映射出的压力（0-100），调试与证据链用。</summary>
        public float MappedStress => smooth01 * 100f;

        /// <summary>仲裁器判定「实时信号可用」的唯一口径。</summary>
        public bool HasLiveSignal => IsRunning && IsConnected && Latest.IsUsable && Probability.HasValue;

        public override bool IsRunning { get; protected set; }

        private void Awake()
        {
            if (receiver == null) receiver = GetComponent<AthenaReceiver>();
            if (receiver == null)
                Debug.LogError("[EEG] AthenaStressSource 缺少 AthenaReceiver，实时压力源停用。", this);
        }

        private void OnEnable()
        {
            if (autoConnectOnEnable) Connect();
        }

        public override void Connect()
        {
            if (IsRunning || receiver == null) return;
            IsRunning = true;
            clock = 0f;
            smooth01 = 0f;
            seq = 0;
            tensionGate.Reset();
            ApplyBaseline();
            // 预热态也要立刻发一帧（quality=0），让 StressDirector 明确走兜底分支。
            PublishFrame(receiver.Current.Probability);
            Debug.Log("[EEG] AthenaStressSource 已启动：逐帧消费 fear_probability");
        }

        public override void Disconnect()
        {
            if (!IsRunning) return;
            IsRunning = false;
            Probability = null;
            Debug.Log("[EEG] AthenaStressSource 已停止");
        }

        // 必须 override：基类 Update 负责 IsConnected 判定与 ConnectionChanged 广播。
        protected override void Update()
        {
            base.Update();
            if (!IsRunning || receiver == null) return;

            float dt = Time.unscaledDeltaTime;
            clock += dt;

            // 校准档案可能在运行期才落档（同会话重开校准），阈值变了就重装映射。
            if (!Mathf.Approximately(appliedOnset, FearBaselineProfile.DetectionOnset)) ApplyBaseline();

            var current = receiver.Current;
            tensionGate.Evaluate(current.State == FearState.UNKNOWN ? (float?)null : current.Probability, dt);
            // 服务真的断了才停止 Publish，让基类 IsConnected 在 staleAfterSeconds 后转 false，
            // DegradedBanner 因此能正常提示；warmup / signal_quality 这类「服务活着但本帧不可用」
            // 仍以 quality=0 发帧，压力按既有兜底回落，不误报断线。
            if (current.State == FearState.UNKNOWN && IsHardDisconnect(current.UnknownReason))
            {
                Probability = null;
                return;
            }

            PublishFrame(current.Probability);
        }

        private static bool IsHardDisconnect(string reason)
        {
            return reason == "not_connected" || reason == "invalid_endpoint"
                || reason == "service_disconnected" || reason == "service_timeout"
                || reason == "receiver_disabled" || reason == "mode_not_allowed";
        }

        /// <summary>
        /// 把开场两段校准得到的个体阈值装到映射上：
        /// 低点抬到「呼吸波动带之上」，高点同步上移，低通再放宽一点抑制呼吸频率的抖动。
        /// 未校准时完全沿用 Inspector 默认值，旧行为不变。
        /// </summary>
        private void ApplyBaseline()
        {
            if (FearBaselineProfile.HasProfile)
            {
                activeLow = Mathf.Clamp(FearBaselineProfile.Onset, 0f, 0.95f);
                activeHigh = Mathf.Clamp(FearBaselineProfile.High, activeLow + 0.05f, 1f);
                activeSmoothing = Mathf.Max(smoothing, 0.8f);
            }
            else
            {
                activeLow = Mathf.Clamp01(lowProbability);
                activeHigh = Mathf.Clamp(highProbability, activeLow + 0.05f, 1f);
                activeSmoothing = smoothing;
            }

            appliedOnset = FearBaselineProfile.DetectionOnset;
        }

        private void PublishFrame(float? probability)
        {
            // 链路有效性与「是否真紧张」分开：链路一直 quality=1（不误报断线、不误触降级提示），
            // 但已校准时只有连续超阈才把概率喂给压力映射，呼吸的短促上冲映射为 0。
            bool valid = probability.HasValue && receiver.Current.State != FearState.UNKNOWN;
            bool gated = FearBaselineProfile.HasProfile && !tensionGate.IsTense;
            Probability = valid ? probability : null;

            float target = valid && !gated
                ? Mathf.InverseLerp(activeLow, activeHigh, probability.Value)
                : 0f;
            if (activeSmoothing <= 0.0001f)
                smooth01 = target;
            else
                smooth01 += (target - smooth01) * (1f - Mathf.Exp(-Time.unscaledDeltaTime / activeSmoothing));
            smooth01 = Mathf.Clamp01(smooth01);

            Publish(new StressSample
            {
                seq = ++seq,
                t = clock,
                stress = smooth01 * 100f,
                calm = 100f - smooth01 * 100f,
                // 低于 0.3 时 StressSample.IsUsable=false，StressDirector 走 fallbackStress 兜底。
                quality = valid ? 1f : 0f,
                mode = "athena:" + (valid ? receiver.Current.State.ToString().ToLowerInvariant() : "unknown")
                       + (gated ? ":gated" : ""),
                source = "athena",
                clients = 1,
                gyroYaw = 0f,
                gyroPitch = 0f,
                gyroRoll = 0f,
                gyroValid = false,
            });
        }
    }
}
