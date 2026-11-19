using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 连接 Python 桥接服务（<c>03_EEG/bridge/server.py</c>）的 WebSocket 客户端。
    ///
    /// 为什么走 WebSocket 而不是 Unity 原生插件：
    ///   1. Unity 6000.6 太新，EEG 插件生态普遍没跟上；进程外桥接与引擎版本解耦
    ///   2. Windows / macOS 不用分别编译原生库
    ///   3. 桥接服务崩了只表现为"压力值回落"，游戏不会崩
    ///
    /// 线程模型：网络收发在后台 Task，收到的帧先进无锁队列，
    /// 再由主线程的 <see cref="Update"/> 出队解析 —— 后台线程绝不触碰 Unity API。
    /// </summary>
    [AddComponentMenu("PaperCoffin/EEG/WebSocket Stress Source")]
    public class WebSocketStressSource : StressSourceBehaviour
    {
        [Header("桥接服务")]
        [Tooltip("与 bridge/server.py 的 --host/--port 保持一致")]
        [SerializeField] private string url = "ws://127.0.0.1:8765";
        [SerializeField] private bool autoConnectOnStart = true;
        [Tooltip("每帧最多解析多少条消息，避免卡顿尖峰")]
        [SerializeField] private int maxFramesPerUpdate = 32;

        [Header("重连（指数退避）")]
        [SerializeField] private float reconnectMinDelay = 1f;
        [SerializeField] private float reconnectMaxDelay = 10f;

        [Header("诊断")]
        [SerializeField] private bool logConnectionChanges = true;

        // --- 后台线程与主线程之间的唯一通道 ------------------------------------ //
        private readonly ConcurrentQueue<string> _inbox = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _outbox = new ConcurrentQueue<string>();

        private CancellationTokenSource _cts;
        private Task _runner;
        private volatile bool _socketOpen;
        private int _lastSeq = -1;

        public override bool IsRunning { get; protected set; }
        public string Url => url;

        /// <summary>因乱序/重复而丢弃的帧数。持续增长说明链路有问题。</summary>
        public int DroppedFrames { get; private set; }

        /// <summary>是否握手成功（比基类的 IsConnected 更早可判断）。</summary>
        public bool SocketOpen => _socketOpen;

        private void Start()
        {
            if (autoConnectOnStart) Connect();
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
            try { _cts?.Cancel(); } catch { /* 已释放 */ }
            IsRunning = false;
            _socketOpen = false;
        }

        private volatile bool _stopRequested;

        // --- 连接生命周期（后台线程） ------------------------------------------ //

        private async Task RunAsync(CancellationToken token)
        {
            float delay = reconnectMinDelay;

            while (!_stopRequested && !token.IsCancellationRequested)
            {
                using (var socket = new ClientWebSocket())
                {
                    try
                    {
                        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                            await socket.ConnectAsync(new Uri(url), connectTimeout.Token).ConfigureAwait(false);
                        }

                        _socketOpen = true;
                        delay = reconnectMinDelay;                       // 连上了就重置退避
                        if (logConnectionChanges) Debug.Log($"[EEG] 已连接 {url}");

                        var send = SendLoopAsync(socket, token);
                        var receive = ReceiveLoopAsync(socket, token);
                        await Task.WhenAny(send, receive).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // 主动断开或连接超时，两种情况都继续走下面的收尾
                    }
                    catch (Exception ex)
                    {
                        if (!_stopRequested && logConnectionChanges)
                            Debug.LogWarning($"[EEG] 连接 {url} 失败: {ex.GetType().Name}: {ex.Message}");
                    }
                    finally
                    {
                        _socketOpen = false;
                        if (logConnectionChanges && !_stopRequested)
                            Debug.Log("[EEG] 连接已断开，准备重连");
                    }
                }

                if (_stopRequested || token.IsCancellationRequested) break;

                try { await Task.Delay(TimeSpan.FromSeconds(delay), token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                delay = Mathf.Min(delay * 2f, reconnectMaxDelay);
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken token)
        {
            var buffer = new byte[8 * 1024];
            var builder = new StringBuilder();

            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token)
                                         .ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null,
                                                  CancellationToken.None).ConfigureAwait(false);
                    return;
                }

                builder.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (!result.EndOfMessage) continue;              // 分片未收完

                _inbox.Enqueue(builder.ToString());
                builder.Clear();
            }
        }

        private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken token)
        {
            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                if (_outbox.TryDequeue(out string payload))
                {
                    var bytes = Encoding.UTF8.GetBytes(payload);
                    await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text,
                                           true, token).ConfigureAwait(false);
                }
                else
                {
                    await Task.Delay(50, token).ConfigureAwait(false);
                }
            }
        }

        // --- 主线程：解析并广播 ------------------------------------------------ //

        protected override void Update()
        {
            base.Update();

            int budget = Mathf.Max(1, maxFramesPerUpdate);
            while (budget-- > 0 && _inbox.TryDequeue(out string raw))
            {
                StressSample sample;
                try
                {
                    sample = JsonUtility.FromJson<StressSample>(raw);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[EEG] 帧解析失败: {ex.Message}");
                    continue;
                }

                if (string.IsNullOrEmpty(sample.source))
                {
                    Debug.LogWarning($"[EEG] 帧缺少约定字段，已丢弃: {raw}");
                    continue;
                }

                if (sample.seq <= _lastSeq)
                {
                    // 桥接服务重启会让 seq 回到 0；大幅回退视为重启而不是乱序
                    if (_lastSeq - sample.seq > 1000) _lastSeq = -1;
                    else { DroppedFrames++; continue; }
                }

                _lastSeq = sample.seq;
                Publish(sample);
            }
        }

        // --- 上行命令 ---------------------------------------------------------- //

        [Serializable]
        private class Command
        {
            public string cmd;
            public string mode;
            public float intensity;
        }

        private void SendCommand(Command command)
        {
            if (!IsRunning)
            {
                Debug.LogWarning("[EEG] 尚未连接，命令未发送");
                return;
            }
            _outbox.Enqueue(JsonUtility.ToJson(command));
        }

        /// <summary>请求一次惊吓峰值（仅 Mock 来源支持；真硬件来源会忽略）。</summary>
        public override void RequestPulse(float intensity = 1f)
        {
            SendCommand(new Command { cmd = "pulse", intensity = Mathf.Clamp01(intensity) });
        }

        /// <summary>切换 Mock 模式：calm / rising / spike / breath / noise。</summary>
        public void RequestMode(string mode)
        {
            SendCommand(new Command { cmd = "mode", mode = mode });
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Disconnect();
        }

        private void OnApplicationQuit()
        {
            Disconnect();
        }

        /// <summary>供 UI 显示的诊断信息。</summary>
        public string Describe()
        {
            var latest = Latest;
            return string.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | stress {2:F1} | q {3:F2} | seq {4} | 丢弃 {5}",
                url, _socketOpen ? "已连接" : "未连接", latest.stress, latest.quality, latest.seq, DroppedFrames);
        }
    }
}
