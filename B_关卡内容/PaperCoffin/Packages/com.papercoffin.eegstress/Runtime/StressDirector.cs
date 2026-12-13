using UnityEngine;
using UnityEngine.Events;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 压力值的唯一出口。
    ///
    /// 所有玩法表现（后处理强度、光源、音效层、AI 追击）都从这里读压力值，
    /// 而不是各自去找信号源。这样"换来源 / 断线 / 离线回放"只影响这一个组件。
    ///
    /// 断线策略：不保持最后一帧的强度（那会让恐怖效果卡在高位），
    /// 而是按 <see cref="fallbackRate"/> 平滑回落到 <see cref="fallbackStress"/>。
    /// </summary>
    [AddComponentMenu("PaperCoffin/EEG/Stress Director")]
    [DisallowMultipleComponent]
    public class StressDirector : MonoBehaviour
    {
        [Header("数据来源")]
        [Tooltip("留空则自动在本对象及其子物体中查找")]
        [SerializeField] private StressSourceBehaviour source;

        [Header("平滑（在来源之上再加一层，防止后处理跳变）")]
        [Tooltip("时间常数（秒）。0 = 不平滑，越大越迟钝")]
        [Range(0f, 1f)]
        [SerializeField] private float smoothing = 0.15f;
        [SerializeField] private bool useUnscaledTime = true;

        [Header("惊吓阈值（带滞回，避免在边界反复触发）")]
        [SerializeField] private float panicEnter = 75f;
        [SerializeField] private float panicExit = 60f;

        [Header("断线兜底")]
        [Tooltip("断线或信号不可信时压力值回落到这里")]
        [SerializeField] private float fallbackStress = 20f;
        [Tooltip("回落速率（每秒多少分）")]
        [SerializeField] private float fallbackRate = 25f;

        [Header("事件")]
        [SerializeField] private UnityEvent<float> onStressChanged = new UnityEvent<float>();
        [SerializeField] private UnityEvent onPanicEnter = new UnityEvent();
        [SerializeField] private UnityEvent onPanicExit = new UnityEvent();
        [SerializeField] private UnityEvent<bool> onConnectionChanged = new UnityEvent<bool>();

        private float _lastBroadcast = -1f;

        /// <summary>当前压力值 0-100（已过本组件的平滑）。</summary>
        public float Stress { get; private set; }

        /// <summary>
        /// EEG 恐惧状态的独立叠加贡献（0-1），由 <c>AthenaFearBinding</c> 独占写入：
        /// FEAR 时置为配置值，NON_FEAR / UNKNOWN / 绑定停用时归零。
        ///
        /// 关键：它只叠加在 <see cref="Stress01"/> 这个「画面出口」上，<b>不改变 <see cref="Stress"/></b>。
        /// 所以游戏原有的压力来源（Mock 模拟、玩法事件、玩家按钮）贡献永远不会被 EEG 撤销或覆盖；
        /// EEG 失效时画面只是退回原有压力对应的强度，而不是被关掉。
        /// 不序列化：场景重进自动归零，避免残留上一轮的 EEG 贡献。
        /// </summary>
        [System.NonSerialized] public float EegFearContribution;

        /// <summary>归一化压力值 0-1，可直接喂给后处理插值/动画曲线。</summary>
        public float Stress01 => Mathf.Clamp01(Stress * 0.01f + EegFearContribution);

        /// <summary>不含 EEG 贡献的原有压力（0-1），调试与证据链用。</summary>
        public float BaseStress01 => Mathf.Clamp01(Stress * 0.01f);

        /// <summary>是否处于惊吓状态（带滞回）。</summary>
        public bool IsPanic { get; private set; }

        /// <summary>来源是否连通。</summary>
        public bool IsConnected => source != null && source.IsConnected;

        /// <summary>当前是否有可信信号。false 时表现层应走"降级"分支。</summary>
        public bool HasUsableSignal => source != null && source.IsConnected && source.Latest.IsUsable;

        /// <summary>当前模式/来源描述，调试与 UI 显示用。</summary>
        public string ModeDescription => source == null ? "no-source" : source.Latest.mode;

        public StressSourceBehaviour Source => source;

        /// <summary>
        /// 运行时切换数据源（供 <c>StressSourceArbiter</c> 在实时信号与模拟源之间仲裁）。
        /// 只改接线与连接事件的订阅，不动 <see cref="Stress"/> / <see cref="EegFearContribution"/>，
        /// 因此切换瞬间画面不会突变，也不影响既有 Mock / 桥接 / 断线兜底的任何语义。
        /// 返回是否真的发生了切换。
        /// </summary>
        public bool SetSource(StressSourceBehaviour newSource)
        {
            if (newSource == null || newSource == source) return false;

            if (source != null) source.ConnectionChanged -= HandleConnectionChanged;
            var previous = source == null ? "null" : source.GetType().Name;
            source = newSource;
            source.ConnectionChanged += HandleConnectionChanged;
            onConnectionChanged?.Invoke(IsConnected);
            Debug.Log("[EEG] 数据源切换: " + previous + " -> " + source.GetType().Name);
            return true;
        }

        private void Awake()
        {
            if (source == null) source = GetComponentInChildren<StressSourceBehaviour>();
            if (source == null)
                Debug.LogWarning("[EEG] StressDirector 没有找到 StressSourceBehaviour，将一直使用兜底值");
            Stress = fallbackStress;
        }

        private void OnEnable()
        {
            if (source != null) source.ConnectionChanged += HandleConnectionChanged;
            onConnectionChanged?.Invoke(IsConnected);
        }

        private void OnDisable()
        {
            if (source != null) source.ConnectionChanged -= HandleConnectionChanged;
        }

        private void HandleConnectionChanged(bool connected)
        {
            onConnectionChanged?.Invoke(connected);
            Debug.Log($"[EEG] 连接状态: {(connected ? "已连接" : "断开")}");
        }

        private void Update()
        {
            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;

            bool usable = HasUsableSignal;

            if (!usable)
            {
                // 断线 / 信号不可信：平滑回落，不要保持虚假的高强度
                Stress = Mathf.MoveTowards(Stress, fallbackStress, fallbackRate * dt);
            }
            else
            {
                float target = source.Latest.stress;
                float tau = Mathf.Max(0f, smoothing);
                float k = tau <= 0.0001f ? 1f : 1f - Mathf.Exp(-dt / tau);   // 帧率无关
                Stress += (target - Stress) * k;
                Stress = Mathf.Clamp(Stress, 0f, 100f);
            }

            UpdatePanicHysteresis();

            if (Mathf.Abs(Stress - _lastBroadcast) >= 0.01f)
            {
                _lastBroadcast = Stress;
                onStressChanged?.Invoke(Stress);
            }
        }

        private void UpdatePanicHysteresis()
        {
            bool wasPanic = IsPanic;
            if (!IsPanic && Stress >= panicEnter) IsPanic = true;
            else if (IsPanic && Stress <= panicExit) IsPanic = false;

            if (IsPanic == wasPanic) return;

            if (IsPanic) onPanicEnter?.Invoke();
            else onPanicExit?.Invoke();
        }

        /// <summary>供调试 UI / 日志使用。</summary>
        public string Describe()
        {
            return string.Format(
                "stress {0:F1} panic {1} signal {2} mode {3}",
                Stress, IsPanic, HasUsableSignal, ModeDescription);
        }
    }
}
