using System;
using UnityEngine;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 压力信号来源接口。
    ///
    /// 玩法代码只依赖这个接口，因此"换硬件"（Mock → Muse 2 → OpenBCI / 离线回放）
    /// 不需要改任何玩法逻辑 —— 这是把 EEG 放进 8 周课程项目的关键解耦点。
    /// </summary>
    public interface IStressSource
    {
        /// <summary>是否已发出连接请求（不代表数据新鲜，新鲜度看 IsConnected）。</summary>
        bool IsRunning { get; }

        /// <summary>是否正在收到新鲜数据（超时未更新为 false，可用于 UI 提示"头环未连接"）。</summary>
        bool IsConnected { get; }

        /// <summary>最近一帧。从未收到时为 <see cref="StressSample.Empty"/>。</summary>
        StressSample Latest { get; }

        void Connect();
        void Disconnect();

        /// <summary>请求一次惊吓峰值。Mock 支持；真硬件来源可忽略。</summary>
        void RequestPulse(float intensity = 1f);
    }

    /// <summary>
    /// 所有来源的 Unity 基类：统一了"最近一帧"的存放与事件广播。
    /// 不直接实现 IStressSource 的子类无法塞进 StressDirector 的 Inspector 字段，
    /// 所以务必继承本类。
    /// </summary>
    public abstract class StressSourceBehaviour : MonoBehaviour, IStressSource
    {
        [Header("断线判定")]
        [Tooltip("超过这个秒数没有新帧就视为断开（Mock 与真硬件都不应超过 0.5s）")]
        [SerializeField] protected float staleAfterSeconds = 1.5f;

        /// <summary>每收到一帧就广播一次（在主线程调用）。</summary>
        public event Action<StressSample> SampleUpdated;

        /// <summary>连接状态发生变化时广播。</summary>
        public event Action<bool> ConnectionChanged;

        private StressSample _latest = StressSample.Empty;
        private float _lastSampleTime = -999f;
        private bool _reportedConnected;

        public StressSample Latest => _latest;

        // 声明为 { get; protected set; } 而不是 { get; }：
        // 子类要用自动属性实现它，而 C# 不允许 override 时新增访问器（CS0546）。
        public abstract bool IsRunning { get; protected set; }

        public abstract void Connect();
        public abstract void Disconnect();
        public virtual void RequestPulse(float intensity = 1f) { }

        public bool IsConnected
        {
            get
            {
                if (!IsRunning) return false;
                return Time.unscaledTime - _lastSampleTime <= staleAfterSeconds;
            }
        }

        /// <summary>子类收到新帧后调用（务必在主线程）。</summary>
        protected void Publish(in StressSample sample)
        {
            _latest = sample;
            _lastSampleTime = Time.unscaledTime;
            SampleUpdated?.Invoke(sample);
        }

        protected virtual void Update()
        {
            // 延迟到 Update 检查，避免在事件里读 Time 造成不必要的耦合
            bool connected = IsConnected;
            if (connected != _reportedConnected)
            {
                _reportedConnected = connected;
                ConnectionChanged?.Invoke(connected);
            }
        }

        protected virtual void OnDisable()
        {
            if (IsRunning) Disconnect();
        }

        protected virtual void OnDestroy()
        {
            if (IsRunning) Disconnect();
        }
    }
}
