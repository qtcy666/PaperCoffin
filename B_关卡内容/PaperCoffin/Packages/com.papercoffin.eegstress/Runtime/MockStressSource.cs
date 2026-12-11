using UnityEngine;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 纯 Unity 内的假压力源：不起 Python 服务、不要硬件，打开场景就能调恐怖节奏。
    ///
    /// 与 <c>bridge/sources.py</c> 的 MockSource 语义保持一致（同名模式、同样的目标曲线），
    /// 所以"在 Unity 里调好的手感"切到真硬件时不会突变。
    ///
    /// 用途：
    ///   1. 关卡/后处理/音效设计师的日常调试（不必等 EEG 桥接服务）
    ///   2. 答辩演示保底：即使硬件或 Python 环境当场出问题，演示也能照常进行
    /// </summary>
    [AddComponentMenu("PaperCoffin/EEG/Mock Stress Source")]
    public class MockStressSource : StressSourceBehaviour
    {
        public enum MockMode
        {
            /// <summary>守夜静坐：缓慢低幅波动 ~18-28</summary>
            Calm,
            /// <summary>恐怖逼近：60s 一个周期，20 → 88 再回落（用来调"张力爬升"）</summary>
            Rising,
            /// <summary>惊吓：平时 ~25，每 8-15s 一个 ~95 峰值，2s 内衰减</summary>
            Spike,
            /// <summary>呼吸引导：4s 一次正弦，40 ± 25</summary>
            Breath,
            /// <summary>随机游走：压测/联调用</summary>
            Noise,
        }

        [Header("模式")]
        [SerializeField] private MockMode mode = MockMode.Rising;
        [SerializeField] private bool autoConnectOnStart = true;
        [Tooltip("推流频率，与 Python 侧默认 20Hz 对齐")]
        [SerializeField] private float updateHz = 20f;
        [Tooltip("一阶低通时间常数（秒）：越大越平滑")]
        [SerializeField] private float tau = 0.8f;
        [SerializeField] private int seed = 0;

        [Header("运行时热键（调试用）")]
        [SerializeField] private bool enableHotkeys = true;
        [SerializeField] private KeyCode pulseKey = KeyCode.Space;
        [SerializeField] private KeyCode cycleModeKey = KeyCode.M;

        [Header("模拟陀螺仪（无硬件验收 / 答辩演示用，默认关）")]
        [Tooltip("开启后 Mock 会同时下发缓慢摆头的姿态帧，用于验证「有陀螺仪」分支；关闭即等同无设备，视角走纯鼠标")]
        [SerializeField] private bool simulateGyro = false;
        [SerializeField] private float simulateGyroYawAmp = 22f;
        [SerializeField] private float simulateGyroPitchAmp = 12f;

        private System.Random _rng;
        private float _value = 20f;
        private float _accum;
        private float _clock;
        private float _nextSpike;
        private float _spikePeakTime = -999f;
        private float _spikePeakValue;
        private float _manual;

        public override bool IsRunning { get; protected set; }
        public MockMode Mode => mode;

        private void Awake()
        {
            _rng = new System.Random(seed);
            _nextSpike = NextSpikeDelay();

#if !ENABLE_LEGACY_INPUT_MANAGER
            if (enableHotkeys)
            {
                Debug.LogWarning(
                    "[EEG] 本工程未启用旧输入系统（Input Manager），Mock 热键已自动跳过。" +
                    "若需要热键：Project Settings > Player > Active Input Handling 改为 Both。");
            }
#endif
        }

        private void Start()
        {
            if (autoConnectOnStart) Connect();
        }

        public override void Connect()
        {
            if (IsRunning) return;
            IsRunning = true;
            _clock = 0f;
            _accum = 0f;
            _value = 20f;
            Debug.Log($"[EEG] MockStressSource 已启动, mode={mode}, {updateHz:g}Hz");
        }

        public override void Disconnect()
        {
            if (!IsRunning) return;
            IsRunning = false;
            Debug.Log("[EEG] MockStressSource 已停止");
        }

        // 必须 override 而不是隐藏：基类 Update() 负责连接状态判定与事件广播，
        // 若写成 private void Update() 会隐藏基类实现（CS0114），事件将永不触发。
        protected override void Update()
        {
            base.Update();
            if (!IsRunning) return;

            float dt = Time.unscaledDeltaTime;
            _clock += dt;

            // Player Settings 若把 Active Input Handling 设为 "Input System Package (New)"，
            // 调用 UnityEngine.Input 会在运行期抛 InvalidOperationException —— 编译期查不出来，
            // 所以用官方符号在编译期就把这段摘掉。
#if ENABLE_LEGACY_INPUT_MANAGER
            if (enableHotkeys)
            {
                if (Input.GetKeyDown(pulseKey)) RequestPulse(1f);
                if (Input.GetKeyDown(cycleModeKey)) CycleMode();
            }
#endif

            _accum += dt;
            float interval = 1f / Mathf.Max(1f, updateHz);
            while (_accum >= interval)
            {
                _accum -= interval;
                Step(interval);
            }
        }

        private void Step(float dt)
        {
            float target = Target(_clock);
            if (_manual > 0f)
            {
                target = Mathf.Max(target, 100f * _manual);
                _manual = Mathf.Max(0f, _manual - dt / 1.5f);
            }

            _value += (target - _value) * Mathf.Min(1f, dt / Mathf.Max(0.01f, tau));
            _value = Mathf.Clamp(_value, 0f, 100f);

            // 模拟头环陀螺仪：只在显式开启时下发，默认关闭 → 无设备行为与改动前完全一致。
            float gy = 0f, gp = 0f;
            if (simulateGyro)
            {
                gy = Mathf.Sin(_clock * 0.55f) * simulateGyroYawAmp;
                gp = Mathf.Sin(_clock * 0.37f + 0.8f) * simulateGyroPitchAmp;
            }

            Publish(new StressSample
            {
                seq = ++_seq,
                t = _clock,
                stress = _value,
                calm = 100f - _value,
                quality = 0.97f + 0.03f * (float)_rng.NextDouble(),
                mode = "mock:" + mode.ToString().ToLowerInvariant(),
                source = "mock",
                clients = 1,
                gyroYaw = gy,
                gyroPitch = gp,
                gyroRoll = 0f,
                gyroValid = simulateGyro,
            });
        }

        private int _seq;

        private float Target(float t)
        {
            switch (mode)
            {
                case MockMode.Calm:
                    return 23f + 5f * Mathf.Sin(2f * Mathf.PI * t / 25f);

                case MockMode.Rising:
                {
                    float phase = Mathf.Repeat(t, 60f) / 60f;
                    return phase < 0.6f
                        ? 20f + 68f * Mathf.Pow(phase / 0.6f, 1.4f)
                        : 88f - 68f * ((phase - 0.6f) / 0.4f);
                }

                case MockMode.Spike:
                {
                    float baseline = 25f + 4f * Mathf.Sin(2f * Mathf.PI * t / 17f);
                    float age = t - _spikePeakTime;
                    if (age < 1.5f)
                        return baseline + (_spikePeakValue - baseline) * Mathf.Exp(-age / 0.45f);
                    if (t >= _nextSpike)
                    {
                        _spikePeakTime = t;
                        _spikePeakValue = 92f + (float)_rng.NextDouble() * 8f;
                        _nextSpike = t + NextSpikeDelay();
                    }
                    return baseline;
                }

                case MockMode.Breath:
                    return 40f + 25f * Mathf.Sin(2f * Mathf.PI * t / 4f);

                default: // Noise
                    return 50f + ((float)_rng.NextDouble() * 2f - 1f) * 35f;
            }
        }

        private float NextSpikeDelay() => 8f + (float)_rng.NextDouble() * 7f;

        public override void RequestPulse(float intensity = 1f)
        {
            _manual = Mathf.Clamp(intensity, 0.05f, 1f);
        }

        public void SetMode(MockMode newMode)
        {
            mode = newMode;
            _nextSpike = _clock + NextSpikeDelay();
        }

        public void CycleMode()
        {
            int next = ((int)mode + 1) % System.Enum.GetValues(typeof(MockMode)).Length;
            SetMode((MockMode)next);
            Debug.Log($"[EEG] Mock 模式 -> {mode}");
        }
    }
}
