using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using UnityEngine;

namespace PaperCoffin.EEG
{
    [Serializable] public sealed class AthenaState
    {
        public int protocol_version;
        public long seq;
        public string session_id, mode, state, model_version, feature_version;
        public double window_start, window_end, sent_at;
        public bool valid, stable, simulated, service_ready; public string device_status, signal_status;
        public string fear_state, model_status, unknown_reason;
        public float fear_score;
        public string[] quality_reasons;
        [NonSerialized] public int level = -1;
        [NonSerialized] public bool invalidLevel;
    }

    // Attach to an empty object. No puzzle, inventory or scene dependencies.
    public sealed class AthenaReceiver : MonoBehaviour
    {
        public string endpoint = "ws://127.0.0.1:8765";
        public bool showOverlay = true;
        public Light atmosphereLight;
        public float transitionSeconds = .5f;
        public float fearThreshold = 0f;
        public bool useLocalThreshold = false;
        public float effectIntensity = 1.5f;
        [Range(0f, 2f)] public float smoothing = .1f;
        public bool Simulated { get; private set; }
        public event Action<int, bool> FearLevelReceived;
        public int Level { get; private set; } = -1;
        bool staleReported;
        public double TransmissionMs { get; private set; }
        public bool Connected => enabled && Now-lastAccepted < .4; public string DeviceStatus { get; private set; } = "disconnected"; public string SignalStatus { get; private set; } = "unavailable"; public string ModelStatus { get; private set; } = "unavailable"; float smoothedEffect;
        public string State { get; private set; } = "unknown";
        public string Mode { get; private set; } = "disconnected";
        public double ProcessingLatencyMs { get; private set; }
        public float VisualTransitionMs { get; private set; }
        readonly object gate = new object();
        AthenaState latest;
        CancellationTokenSource cancel;
        string session;
        long sequence = -1;
        double lastAccepted;
        float transitionStart, initialIntensity;
        static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

        void OnEnable()
        {
            cancel = new CancellationTokenSource();
            if (atmosphereLight) initialIntensity = atmosphereLight.intensity;
            _ = Receive(cancel.Token);
        }
        async Task Receive(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using (var socket = new ClientWebSocket())
                    {
                        await socket.ConnectAsync(new Uri(endpoint), token);
                        var buffer = new byte[16384];
                        while (socket.State == WebSocketState.Open)
                        {
                            int length = 0; WebSocketReceiveResult part;
                            do
                            {
                                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length-length), token);
                                if (part.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
                                length += part.Count;
                                if (length >= buffer.Length) throw new FormatException("Oversize EEG message");
                            } while (!part.EndOfMessage);
                            string json = Encoding.UTF8.GetString(buffer, 0, length);
                            var message = JsonUtility.FromJson<AthenaState>(json);
                            message.level = -1; // Missing/null must never become JsonUtility's default integer zero.
                            var explicitLevel = Regex.Match(json, "\"fear_level\"\\s*:\\s*([^,}\\s]+)");
                            if (explicitLevel.Success && explicitLevel.Groups[1].Value != "null")
                            {
                                string value = explicitLevel.Groups[1].Value;
                                message.invalidLevel = value != "0" && value != "1" && value != "2";
                                if (!message.invalidLevel) message.level = int.Parse(value);
                            }
                            lock (gate) latest = message; // Single-slot mailbox, no backlog.
                        }
                    }
                }
                catch (Exception) { lock (gate) latest = null; }
                try { await Task.Delay(100, token); } catch (OperationCanceledException) { return; }
            }
        }
        void Update()
        {
            AthenaState m;
            lock (gate) { m = latest; latest = null; }
            double now = Now;
            if (m != null)
            {
                bool fresh = m.sent_at <= now + .05 && now-m.sent_at < .4;
                bool known = m.protocol_version == 1 && m.feature_version == "muse-logpower-v1" &&
                    (m.mode == "simulate" || m.mode == "replay" || m.mode == "device");
                if (!UnityEngine.Debug.isDebugBuild && (m.simulated || m.mode != "device")) known = false; if (!fresh || !known) { SetState("unknown"); PublishLevel(-1); }
                else if (m.session_id != session || m.seq > sequence)
                {
                    if (m.session_id != session) { session = m.session_id; sequence = -1; }
                    DeviceStatus = m.device_status; SignalStatus = m.signal_status; ModelStatus = m.model_status; sequence = m.seq; Mode = m.mode; Simulated = m.simulated || m.mode == "simulate"; lastAccepted = now;
                    TransmissionMs = (now-m.sent_at)*1000;
                    bool usable = m.valid && m.model_version != "unavailable" &&
                        now-m.window_end < .4 && m.window_end <= now+.05;
                    string incoming = string.IsNullOrEmpty(m.fear_state) ? m.state : m.fear_state;
                    if (incoming == "nonfear") incoming = "non_fear";
                    if (useLocalThreshold && usable && incoming != "unknown" && m.model_status != "simulation_fixture")
                        incoming = m.fear_score >= fearThreshold ? "fear" : "non_fear";
                    SetState(usable && (incoming == "fear" || incoming == "non_fear") ? incoming : "unknown");
                    staleReported = false;
                    PublishLevel(State == "unknown" || m.invalidLevel ? -1 : m.level >= 0 ? m.level : State == "fear" ? 2 : 0);
                    ProcessingLatencyMs = usable ? (now-m.window_end)*1000 : double.NaN;
                }
            }
            if (now-lastAccepted >= .4) { SetState("unknown"); DeviceStatus = "disconnected"; SignalStatus = "unavailable"; if (!staleReported) { PublishLevel(-1); staleReported = true; } }
            if (atmosphereLight)
            {
                smoothedEffect = Mathf.Lerp(smoothedEffect, State == "fear" ? 1f : 0f,
                    1f-Mathf.Exp(-Time.unscaledDeltaTime/Mathf.Max(smoothing,.001f)));
                float target = initialIntensity * (1f + smoothedEffect*Mathf.Max(0,effectIntensity));
                atmosphereLight.intensity = Mathf.MoveTowards(atmosphereLight.intensity, target,
                    Time.unscaledDeltaTime * Mathf.Max(initialIntensity, .01f)/Mathf.Max(transitionSeconds,.01f));
                if (Mathf.Abs(atmosphereLight.intensity-target) > .001f)
                    VisualTransitionMs = (Time.unscaledTime-transitionStart)*1000;
            }
        }
        void SetState(string value) { if (State != value) transitionStart = Time.unscaledTime; State = value; }
        void PublishLevel(int value) { Level = value; FearLevelReceived?.Invoke(value, Simulated); }
        void OnGUI() { if (showOverlay || Simulated) GUI.Label(new Rect(10,10,700,30), "EEG: " + State + " | " + Mode + (Simulated ? " [妯℃嫙 SIMULATION]" : "")); }
        void OnDisable() { cancel?.Cancel(); lastAccepted = 0; DeviceStatus = "disconnected"; SignalStatus = "unavailable"; SetState("unknown"); PublishLevel(-1); staleReported = true; if (atmosphereLight) atmosphereLight.intensity = initialIntensity; }
    }
}

