using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.MVP
{
    /// <summary>
    /// 游戏内管理脑机桥（bci_bridge）：启动 / 停止 / 重扫 / 日志。
    /// 只负责进程生命周期，数据仍由 BCIClient 从 127.0.0.1:9000 读取。
    /// 这样玩家不必先开终端双击脚本。
    /// </summary>
    public static class BCIBridgeLauncher
    {
        public enum State { Unknown, NoBinary, Starting, Running, External, Stopped, Failed }

        public const int Port = 9000;
        const int MaxLogLines = 200;

        public static State Current = State.Unknown;
        public static string LastError = "";
        public static string BinaryPath = "";

        static Process proc;
        static readonly List<string> logs = new List<string>();
        static readonly object gate = new object();
        static Thread launchWorker;
        static Thread portWorker;
        static float nextPortCheck;
        static bool portOpen;

        public static bool PortOpen { get { lock (gate) { return portOpen; } } }

        public static bool Running
        {
            get
            {
                var p = proc;
                try { return p != null && !p.HasExited; }
                catch { return false; }
            }
        }

        public static string[] Logs()
        {
            lock (gate) { return logs.ToArray(); }
        }

        public static void AddNote(string line) { AddLog(line); }

        /// <summary>主线程每帧调用：探测端口、同步进程状态。</summary>
        public static void Tick()
        {
            if (Time.unscaledTime >= nextPortCheck)
            {
                nextPortCheck = Time.unscaledTime + 1f;
                if (portWorker == null || !portWorker.IsAlive)
                {
                    portWorker = new Thread(ProbePort) { IsBackground = true };
                    portWorker.Start();
                }
            }

            var p = proc;
            if (p != null)
            {
                bool exited = false;
                try { exited = p.HasExited; } catch { exited = true; }
                if (exited)
                {
                    lock (gate) { proc = null; }
                    if (Current == State.Starting || Current == State.Running)
                        Current = PortOpen ? State.External : State.Failed;
                }
            }

            if (Running) Current = PortOpen ? State.Running : State.Starting;
            else if (PortOpen) Current = State.External;
        }

        /// <summary>在包内查找 bci_bridge；找不到返回 null。</summary>
        public static string FindBinary()
        {
            var names = new[] { "bci_bridge", "bci_bridge.exe" };
            var dirs = new List<string>();
            var dp = Application.dataPath;
            foreach (var up in new[] { "../", "../../", "../../../" })
                dirs.Add(Path.GetFullPath(Path.Combine(dp, up)));
            if (!string.IsNullOrEmpty(Application.streamingAssetsPath))
                dirs.Add(Application.streamingAssetsPath);

            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                foreach (var n in names)
                {
                    var p = Path.Combine(dir, n);
                    if (File.Exists(p)) return p;
                }
            }
            return null;
        }

        /// <summary>异步启动，避免 xattr/chmod 阻塞主线程。</summary>
        public static void StartAsync(bool simulate = false)
        {
            if (Running) return;
            if (PortOpen)
            {
                Current = State.External;
                AddLog("[启动器] 已有脑机桥在运行（端口 9000 已占用）");
                return;
            }

            string path = FindBinary();
            if (string.IsNullOrEmpty(path))
            {
                Current = State.NoBinary;
                LastError = "未找到 bci_bridge";
                AddLog("[启动器] 未找到 bci_bridge，请确认它与游戏在同一文件夹");
                return;
            }

            BinaryPath = path;
            Current = State.Starting;
            AddLog("[启动器] 正在启动：" + path);
            if (simulate) AddLog("[启动器] 模拟模式（不需要头环）");

            launchWorker = new Thread(() => Launch(path, simulate)) { IsBackground = true };
            launchWorker.Start();
        }

        public static void Stop()
        {
            var p = proc;
            bool managed = p != null || Current == State.Starting || Current == State.Running || Current == State.Failed;
            try { if (p != null && !p.HasExited) p.Kill(); } catch { }
            // PyInstaller 单文件会派生子进程；父进程退出后子进程仍占着 9000，必须按路径兜底清理。
            if (managed && !string.IsNullOrEmpty(BinaryPath)) KillByPath(BinaryPath);
            lock (gate) { proc = null; }
            if (Current != State.External) Current = State.Stopped;
            AddLog("[启动器] 已停止脑机桥");
        }

        static void KillByPath(string path)
        {
            try
            {
                var psi = new ProcessStartInfo("/usr/bin/pkill", "-9 -f \"" + path + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                var p = Process.Start(psi);
                if (p != null) p.WaitForExit(1500);
            }
            catch { }
        }

        /// <summary>重扫：停掉自己启动的进程再启动；外部桥只提示。</summary>
        public static void Restart()
        {
            if (Current == State.External)
            {
                AddLog("[启动器] 当前桥由外部启动，请关闭那个终端窗口后再重试");
                return;
            }
            Stop();
            StartAsync(false);
        }

        static void Launch(string path, bool simulate)
        {
            try
            {
                ClearQuarantine(path);
                EnsureExecutable(path);

                var psi = new ProcessStartInfo
                {
                    FileName = path,
                    WorkingDirectory = Path.GetDirectoryName(path),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                if (simulate) psi.Arguments = "--simulate --simulate-blink";

                var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) OnBridgeLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) OnBridgeLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                lock (gate) { proc = p; }
            }
            catch (Exception ex)
            {
                lock (gate) { Current = State.Failed; LastError = ex.Message; }
                AddLog("[启动器] 启动失败：" + ex.Message);
                Debug.LogWarning("[BCI] 启动脑机桥失败: " + ex);
            }
        }

        static void OnBridgeLine(string line)
        {
            AddLog(line);
            if (line.Contains("已监听")) Current = State.Running;
            else if (line.Contains("已连接（协议")) Current = State.Running;
            else if (line.Contains("未发现头环") || line.Contains("无法连接头环"))
            {
                Current = State.Failed;
                LastError = "未发现头环";
            }
        }

        static void ProbePort()
        {
            bool open = false;
            try
            {
                using (var c = new TcpClient())
                {
                    var ar = c.BeginConnect("127.0.0.1", Port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(250);
                    if (ok) { c.EndConnect(ar); open = c.Connected; }
                }
            }
            catch { open = false; }
            lock (gate) { portOpen = open; }
        }

        static void AddLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (gate)
            {
                logs.Add(line.TrimEnd());
                if (logs.Count > MaxLogLines) logs.RemoveRange(0, logs.Count - MaxLogLines);
            }
        }

        static void ClearQuarantine(string path)
        {
            try
            {
                var psi = new ProcessStartInfo("/usr/bin/xattr", "-d com.apple.quarantine \"" + path + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                var p = Process.Start(psi);
                if (p != null) p.WaitForExit(800);
            }
            catch { }
        }

        static void EnsureExecutable(string path)
        {
            try
            {
                var psi = new ProcessStartInfo("/bin/chmod", "+x \"" + path + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                var p = Process.Start(psi);
                if (p != null) p.WaitForExit(800);
            }
            catch { }
        }
    }
}
