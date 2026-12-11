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

        static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
        static bool Fresh(double stamp, double now) => now - stamp >= -FutureTolerance && now - stamp < MaxAge;

        void OnEnable()
        {
            session = null;
            sequence = 0;
            lastFrame = 0;
            allowReplay = allowDevelopmentReplay && (Application.isEditor || Debug.isDebugBuild);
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
            if (changed)
                StateChanged?.Invoke(reading);
        }
    }
}
