using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 主线脑机桥（<c>tools/bci_bridge.py</c>）的 TCP 客户端。
    ///
    /// 主线桥是<strong>服务端</strong>，监听 127.0.0.1:9000，按行下发 JSON：
    /// {"fear":0.83,"target":"none","blink":false,"jaw":false}
    /// 本组件作为客户端连入，把 fear 换算成 0-100 的压力值 Publish 给 StressDirector。
    /// 若头环带陀螺仪，桥可额外下发同层的
    /// {"gyroYaw":12.5,"gyroPitch":-4.0,"gyroRoll":0,"gyroValid":true}（单位：度）。
    /// 这些是可选字段：不下发时 gyroValid=false，对峙视角自动退回纯鼠标。
    ///
    /// 与 WebSocketStressSource 并存：两者都继承 StressSourceBehaviour，
    /// StressDirector.source 同一时刻只指向其中一个。场景默认是 Mock / WebSocket，
    /// 需要改用主线硬件桥时把 source 指向本组件即可。
    ///
    /// 线程模型与 WebSocketStressSource 一致：后台 Task 只收字符串入无锁队列，
    /// 主线程 Update 出队并 Publish，绝不在后台线程调用 Unity API。
    /// </summary>
    [AddComponentMenu("PaperCoffin/EEG/TCP Stress Source (mainline bridge)")]
    public class TcpStressSource : StressSourceBehaviour
    {
        [Header("主线脑机桥")]
        [Tooltip("与 tools/bci_bridge.py 的 GAME_HOST/GAME_PORT 一致")]
        [SerializeField] private string host = "127.0.0.1";
        [SerializeField] private int port = 9000;

        [Header("重连（指数退避）")]
        [SerializeField] private float reconnectMinDelay = 1f;
        [SerializeField] private float reconnectMaxDelay = 10f;
        [SerializeField] private int maxFramesPerUpdate = 32;

        [Header("诊断")]
        [SerializeField] private bool logConnectionChanges = true;

        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private CancellationTokenSource _cts;
        private Task _runner;
        private volatile bool _stopRequested;
        private int _seq;
        private int _droppedFrames;

        public override bool IsRunning { get; protected set; }
        public string Endpoint => host + ":" + port;
        public int DroppedFrames => _droppedFrames;

        /// <summary>运行时指定桥地址（跨机器联调时由 BciEndpointBootstrap 调用）。</summary>
        public void Configure(string newHost, int newPort)
        {
            if (!string.IsNullOrWhiteSpace(newHost)) host = newHost.Trim();
            if (newPort > 0) port = newPort;
        }

        [Serializable]
        private class BridgeFrame
        {
            public float fear;
            public string target;
            public bool blink;
            public bool jaw;
            // 可选：头环陀螺仪姿态（度）。旧桥不带这几个字段时自动为 0/false。
            public float gyroYaw;
            public float gyroPitch;
            public float gyroRoll;
            public bool gyroValid;
        }

        private void Start()
        {
            Connect();
        }

        public override void Connect()
        {
            if (IsRunning) return;
            _stopRequested = false;
            _cts = new CancellationTokenSource();
            IsRunning = true;
            _runner = Task.Run(() => RunAsync(_cts.Token));
        }

        public override void Disconnect()
        {
            if (!IsRunning) return;
            _stopRequested = true;
            try { _cts?.Cancel(); } catch { /* already disposed */ }
            IsRunning = false;
        }

        private async Task RunAsync(CancellationToken token)
        {
            float delay = reconnectMinDelay;

            while (!_stopRequested && !token.IsCancellationRequested)
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    var connectTask = client.ConnectAsync(host, port);
                    if (await Task.WhenAny(connectTask, Task.Delay(5000, token)).ConfigureAwait(false) != connectTask)
                    {
                        client.Close();
                        client = null;
                        throw new TimeoutException("connect timeout");
                    }
                    await connectTask.ConfigureAwait(false);

                    delay = reconnectMinDelay;
                    if (logConnectionChanges) Debug.Log("[EEG] TCP 已连接 " + Endpoint);

                    using (var reader = new StreamReader(client.GetStream(), Encoding.UTF8,
                                                   false, 1024, leaveOpen: true))
                    {
                        string line;
                        while (!token.IsCancellationRequested &&
                               (line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                        {
                            if (!string.IsNullOrWhiteSpace(line)) _inbox.Enqueue(line);
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    if (!_stopRequested && logConnectionChanges)
                        Debug.LogWarning("[EEG] TCP 连接 " + Endpoint + " 失败: " +
                                         ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    client?.Close();
                    if (logConnectionChanges && !_stopRequested)
                        Debug.Log("[EEG] TCP 连接断开，准备重连");
                }

                if (_stopRequested || token.IsCancellationRequested) break;
                try { await Task.Delay(TimeSpan.FromSeconds(delay), token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                delay = Mathf.Min(delay * 2f, reconnectMaxDelay);
            }
        }

        protected override void Update()
        {
            int budget = maxFramesPerUpdate;
            while (budget-- > 0 && _inbox.TryDequeue(out var line))
            {
                BridgeFrame frame;
                try { frame = JsonUtility.FromJson<BridgeFrame>(line); }
                catch { _droppedFrames++; continue; }
                if (frame == null) { _droppedFrames++; continue; }

                // 主线 fear 通常是 0-1；若桥已下发 0-100 则无需再放大。
                float stress = frame.fear > 1.5f ? frame.fear : frame.fear * 100f;
                stress = Mathf.Clamp(stress, 0f, 100f);

                _seq++;
                Publish(new StressSample
                {
                    seq = _seq,
                    t = Time.unscaledTime,
                    stress = stress,
                    calm = 100f - stress,
                    quality = 0.9f,
                    mode = "tcp:9000",
                    source = "bci-bridge",
                    clients = 1,
                    gyroYaw = frame.gyroYaw,
                    gyroPitch = frame.gyroPitch,
                    gyroRoll = frame.gyroRoll,
                    gyroValid = frame.gyroValid
                });
            }
            base.Update();
        }

        protected override void OnDestroy()
        {
            Disconnect();
            base.OnDestroy();
        }
    }
}
