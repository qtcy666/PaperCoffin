using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PaperCoffin.EEG
{
    public enum FearState { UNKNOWN, NON_FEAR, FEAR }

    public readonly struct FearReading
    {
        public FearState State { get; }
        public float? Probability { get; }
        public string UnknownReason { get; }
        public string SessionId { get; }
        public long Sequence { get; }
        public double WindowEnd { get; }
        public double SentAt { get; }
        public double ReceivedAt { get; }

        internal FearReading(FearState state, float? probability, string reason, string session, long sequence,
            double windowEnd, double sentAt, double receivedAt)
        {
            State = state;
            Probability = probability;
            UnknownReason = reason;
            SessionId = session;
            Sequence = sequence;
            WindowEnd = windowEnd;
            SentAt = sentAt;
            ReceivedAt = receivedAt;
        }

        internal static FearReading Unavailable(string reason) =>
            new FearReading(FearState.UNKNOWN, null, reason, "", 0, 0, 0, 0);
    }

    [DisallowMultipleComponent]
    public sealed class AthenaReceiver : MonoBehaviour
    {
        public string endpoint = "ws://127.0.0.1:18767";
        public bool allowDevelopmentReplay;
        public FearReading Current { get; private set; } = FearReading.Unavailable("not_connected");
        public event Action<FearReading> StateChanged;

        const double MaxAge = .4;
        const double FutureTolerance = .05;
        const int MaxFrame = 16384;
        static readonly Regex ProbabilityField = new Regex(
            "\"fear_probability\"\\s*:\\s*(-?(?:0|[1-9][0-9]*)(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)\\s*[,}]",
            RegexOptions.CultureInvariant);
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        #pragma warning disable CS0649 // JsonUtility assigns the wire fields.
        [Serializable]
        sealed class Wire
        {
            public int protocol_version;
            public long seq;
            public string session_id, mode, feature_version, model_version, fear_state, unknown_reason;
            public bool simulated, valid, service_ready;
            public double sent_at, window_end;
        }
        #pragma warning restore CS0649

        sealed class Inbox
        {
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public readonly Queue<(string json, double received)> Frames = new Queue<(string, double)>();
            public bool Closed;
        }

        Inbox inbox;
        string session;
        long sequence;
        double lastFrame;
        bool allowReplay;

        // 演示注入（仅 DemoFearInjector 显式调用）：用合成 FearReading 覆盖真实帧，
        // 下游 AthenaStressSource / AthenaFearBinding / 校准界面照常从 Current 读数。
        // 不碰冻结模型、阈值判定与 WebSocket 协议；只是把「游戏看到的读数」临时换掉。
        private bool demoOverride;
        private FearReading demoReading;
        private long demoSequence;

        /// <summary>当前是否处于演示注入状态（HUD / 测试用）。</summary>
        public bool IsDemoInjecting => demoOverride;

        static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
        static bool Fresh(double stamp, double now) => now - stamp >= -FutureTolerance && now - stamp < MaxAge;

        /// <summary>
        /// 演示注入：写入一条合成读数并覆盖真实 WebSocket 帧。
        /// 只有游戏内按 F8（DemoFearInjector）才会调用；用于录像演示，不能作为真实脑机取证。
        /// </summary>
        public void SetDemoOverride(FearState state, float? probability, string reason = "")
        {
            demoOverride = true;
            var now = Now;
            demoReading = new FearReading(state, probability, reason, "demo-inject",
                ++demoSequence, now, now, now);
            Apply(demoReading);
        }

        /// <summary>结束演示注入：Current 回到 demo_ended，下一次真实帧自然接管。</summary>
        public void ClearDemoOverride()
        {
            if (!demoOverride) return;
            demoOverride = false;
            demoSequence = 0;
            Apply(FearReading.Unavailable("demo_ended"));
        }

        /// <summary>发布版显式允许 replay / demo 的开关（命令行或环境变量），仅供展示排障。</summary>
        public static bool ExplicitReplayOptIn
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("PAPERCOFFIN_ALLOW_REPLAY");
                if (env == "1" || string.Equals(env, "true", StringComparison.OrdinalIgnoreCase)) return true;
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "-athenaAllowReplay", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(args[i], "--athena-allow-replay", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
        }

        /// <summary>最近一次被拒绝的模式原因（校准界面据此给出可操作的提示）。</summary>
        public string LastRejectReason { get; private set; } = "";

        void OnEnable()
        {
            session = null;
            sequence = 0;
            lastFrame = 0;
            demoOverride = false;
            demoReading = default;
            demoSequence = 0;
            // 发布版默认只信任 mode=device && !simulated（真头环）；
            // 编辑器 / Development Build 允许 replay（课程组演示包）。
            // 发布版若要跑 --demo / --replay 做展示，必须显式带 -athenaAllowReplay
            // 或环境变量 PAPERCOFFIN_ALLOW_REPLAY=1，避免「以为连上了真头环、其实吃的是合成数据」。
            allowReplay = allowDevelopmentReplay
                          && (Application.isEditor || Debug.isDebugBuild || ExplicitReplayOptIn);
            if (allowReplay && !Application.isEditor && !Debug.isDebugBuild)
                Debug.LogWarning("[Athena] RELEASE_REPLAY=ON 发布版已按启动参数显式允许 replay/demo 数据；" +
                                 "这不是真头环信号，请勿用于课程验收取证。");
            Apply(FearReading.Unavailable("not_connected"));
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || (uri.Scheme != "ws" && uri.Scheme != "wss"))
            {
                Apply(FearReading.Unavailable("invalid_endpoint"));
                return;
            }
            var connection = new Inbox();
            inbox = connection;
            _ = Task.Run(() => Receive(uri, connection));
        }

        void OnDisable()
        {
            demoOverride = false;
            var connection = inbox;
            inbox = null;
            if (connection != null)
            {
                lock (connection)
                    connection.Stop.Cancel();
            }
            Apply(FearReading.Unavailable("receiver_disabled"));
        }

        static async Task Receive(Uri uri, Inbox connection)
        {
            var stop = connection.Stop.Token;
            var buffer = new byte[4096];
            while (!stop.IsCancellationRequested)
            {
                using (var socket = new ClientWebSocket())
                {
                    try
                    {
                        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
                        {
                            timeout.CancelAfter(TimeSpan.FromSeconds(2));
                            await socket.ConnectAsync(uri, timeout.Token).ConfigureAwait(false);
                        }
                        while (!stop.IsCancellationRequested && socket.State == WebSocketState.Open)
                        {
                            using var message = new MemoryStream();
                            WebSocketReceiveResult part;
                            bool invalidFrame;
                            do
                            {
                                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), stop).ConfigureAwait(false);
                                invalidFrame = part.MessageType != WebSocketMessageType.Text || message.Length + part.Count > MaxFrame;
                                if (invalidFrame)
                                    break;
                                message.Write(buffer, 0, part.Count);
                            } while (!part.EndOfMessage);
                            if (invalidFrame)
                                break;
                            var json = StrictUtf8.GetString(message.GetBuffer(), 0, (int)message.Length);
                            lock (connection)
                            {
                                if (connection.Frames.Count == 64)
                                    connection.Frames.Dequeue();
                                connection.Frames.Enqueue((json, Now));
                            }
                        }
                    }
                    catch (Exception error) when (error is WebSocketException || error is OperationCanceledException
                        || error is IOException || error is DecoderFallbackException || error is InvalidOperationException) { }
                    finally
                    {
                        lock (connection)
                        {
                            connection.Frames.Clear();
                            connection.Closed = true;
                        }
                    }
                }
                try { await Task.Delay(150, stop).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        void Update()
        {
            if (demoOverride)
            {
                // 逐帧刷新窗口时间，避免下游把注入读数判成 window_expired；
                // 真实帧仍留在 Inbox 里，ClearDemoOverride 后由既有时效校验丢弃。
                var demoNow = Now;
                demoReading = new FearReading(demoReading.State, demoReading.Probability,
                    demoReading.UnknownReason, demoReading.SessionId, demoReading.Sequence,
                    demoNow, demoNow, demoNow);
                Current = demoReading;
                return;
            }

            var connection = inbox;
            if (connection == null)
                return;
            bool closed;
            (string json, double received)[] frames;
            lock (connection)
            {
                closed = connection.Closed;
                connection.Closed = false;
                frames = connection.Frames.ToArray();
                connection.Frames.Clear();
            }
            if (closed && lastFrame != 0)
            {
                lastFrame = 0;
                Apply(FearReading.Unavailable("service_disconnected"));
            }
            foreach (var frame in frames)
            {
                if (inbox != connection)
                    return;
                Accept(frame.json, frame.received);
            }
            if (inbox != connection)
                return;
            var now = Now;
            if (lastFrame != 0 && !Fresh(lastFrame, now))
            {
                lastFrame = 0;
                Apply(FearReading.Unavailable("service_timeout"));
            }
            else if (Current.State != FearState.UNKNOWN && !Fresh(Current.WindowEnd, now))
                Apply(FearReading.Unavailable("window_expired"));
        }

        void Accept(string json, double received)
        {
            Wire wire;
            try { wire = JsonUtility.FromJson<Wire>(json); }
            catch (ArgumentException) { return; }
            if (wire == null || wire.protocol_version != 1 || wire.feature_version != "muse-logpower-v1"
                || wire.model_version != "stage2-frozen" || !wire.service_ready || wire.seq <= 0
                || string.IsNullOrEmpty(wire.session_id))
                return;
            if (!(wire.mode == "device" && !wire.simulated) && !(wire.mode == "replay" && allowReplay))
            {
                Apply(FearReading.Unavailable("mode_not_allowed"));
                return;
            }
            if (!Fresh(wire.sent_at, received) || !Fresh(wire.sent_at, Now))
                return;
            if (wire.session_id == session && wire.seq <= sequence)
                return;
            session = wire.session_id;
            sequence = wire.seq;
            lastFrame = received;
            FearState state = FearState.UNKNOWN;
            float? probability = null;
            string reason = string.IsNullOrEmpty(wire.unknown_reason) ? "invalid_state" : wire.unknown_reason;
            if (wire.valid && (wire.fear_state == "fear" || wire.fear_state == "non_fear"))
            {
                var match = ProbabilityField.Match(json);
                if (!Fresh(wire.window_end, received) || !Fresh(wire.window_end, Now))
                    reason = "window_expired";
                else if (!match.Success || !float.TryParse(match.Groups[1].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var parsed) || !(parsed >= 0 && parsed <= 1))
                    reason = "invalid_probability";
                else
                {
                    probability = parsed;
                    state = wire.fear_state == "fear" ? FearState.FEAR : FearState.NON_FEAR;
                    reason = "";
                }
            }
            Apply(new FearReading(state, probability, reason, session, sequence, wire.window_end, wire.sent_at, received));
        }

        void Apply(FearReading reading)
        {
            bool changed = Current.State != reading.State || Current.UnknownReason != reading.UnknownReason;
            Current = reading;
            if (reading.State == FearState.UNKNOWN) LastRejectReason = reading.UnknownReason;
            if (changed)
                StateChanged?.Invoke(reading);
        }
    }
}
