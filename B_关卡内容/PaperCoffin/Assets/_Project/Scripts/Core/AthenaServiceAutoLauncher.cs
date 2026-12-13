using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 发布版开局自动拉起课程组 Athena 检测服务，解决「提示先运行 Start-Athena.ps1，但玩家找不到脚本」。
    ///
    /// 脚本实际在私下交接的发布包目录（本机 D:\Unity_Hub\纸灵\FearSystemRelease），
    /// 不在 Unity 工程、也不在 Builds 目录里。这里按「环境变量 → exe 同级 → 工程同级 → 本机交接目录」
    /// 依次查找，找到且 18767 未监听时用 powershell 以 -Device 启动（正式构建只信任真头环数据）。
    ///
    /// 行为约束：
    /// - 编辑器 / 批处理不启动（避免干扰 PlayMode 测试与开发服务）；
    /// - 已有服务监听则不重复拉起；
    /// - 支持 -athenaNoAutoStart 或环境变量 PAPERCOFFIN_NO_ATHENA_AUTOSTART=1 关闭；
    /// - -athenaDemo 可强制演示模式（仍需显式 -athenaAllowReplay 才被发布版接收）。
    /// 日志关键字：ATHENA_AUTOSTART=OK / SKIP / FAIL。
    /// </summary>
    public static class AthenaServiceAutoLauncher
    {
        private const string ReleaseDirEnv = "ATHENA_RELEASE_DIR";
        private const string DisableEnv = "PAPERCOFFIN_NO_ATHENA_AUTOSTART";
        private const int AthenaPort = 18767;
        private const string ScriptName = "Start-Athena.ps1";

        private static bool attempted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (attempted) return;
            attempted = true;

            if (Application.isEditor || Application.isBatchMode)
            {
                Debug.Log("[EEG] ATHENA_AUTOSTART=SKIP reason=editor_or_batch 编辑器/批处理不自动拉起服务。");
                return;
            }

            if (HasArg("-athenaNoAutoStart") || Env(DisableEnv) == "1")
            {
                Debug.Log("[EEG] ATHENA_AUTOSTART=SKIP reason=opt_out 已按启动参数/环境变量关闭自动拉起。");
                return;
            }

            if (IsPortOpen())
            {
                Debug.Log("[EEG] ATHENA_AUTOSTART=SKIP reason=already_listening 端口 " +
                          AthenaPort + " 已有服务，不重复启动。");
                return;
            }

            var dir = FindReleaseDir();
            if (string.IsNullOrEmpty(dir))
            {
                Debug.LogWarning("[EEG] ATHENA_AUTOSTART=FAIL reason=script_dir 找不到 " + ScriptName +
                                 "。请设置环境变量 " + ReleaseDirEnv + " 指向 FearSystemRelease 目录。");
                return;
            }

            var script = Path.Combine(dir, ScriptName);
            if (!File.Exists(script))
            {
                Debug.LogWarning("[EEG] ATHENA_AUTOSTART=FAIL reason=no_script 找不到脚本：" + script);
                return;
            }
            if (!File.Exists(Path.Combine(dir, ".venv", "Scripts", "python.exe"))
                || !File.Exists(Path.Combine(dir, "service", "server.py")))
            {
                Debug.LogWarning("[EEG] ATHENA_AUTOSTART=FAIL reason=no_runtime 服务目录不完整（缺 .venv 或 service/server.py）：" + dir);
                return;
            }

            // 正式构建只接受 mode=device && simulated=false；演示帧会被 AthenaReceiver 判 mode_not_allowed。
            var mode = HasArg("-athenaDemo") ? "-Demo" : "-Device";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" " + mode,
                    WorkingDirectory = dir,
                    UseShellExecute = true, // 保留服务窗口，玩家能看到端口/LSL 日志
                };
                var process = Process.Start(psi);
                Debug.Log("[EEG] ATHENA_AUTOSTART=OK mode=" + mode +
                          " pid=" + (process != null ? process.Id.ToString() : "?") +
                          " script=" + script + " port=" + AthenaPort +
                          "；服务冷启动需数秒，校准界面会自动等待并显示实时信号（接收器 150ms 重连）。");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[EEG] ATHENA_AUTOSTART=FAIL reason=process " + ex.Message);
            }
        }

        private static string FindReleaseDir()
        {
            var env = Env(ReleaseDirEnv);
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return Path.GetFullPath(env);

            // 玩家把 FearSystemRelease 放在 exe 同级或工程同级时的相对查找。
            var exeDir = Path.GetDirectoryName(Application.dataPath) ?? "";
            var candidates = new[]
            {
                Path.Combine(exeDir, "FearSystemRelease"),
                Path.Combine(exeDir, "..", "FearSystemRelease"),
                Path.Combine(Application.dataPath, "..", "FearSystemRelease"),
                // 本机私下交接目录（Start-Athena.ps1 的真实位置），其他机器可用环境变量覆盖。
                "D:\\Unity_Hub\\纸灵\\FearSystemRelease",
            };
            foreach (var candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                string full;
                try { full = Path.GetFullPath(candidate); }
                catch { continue; }
                if (File.Exists(Path.Combine(full, ScriptName))) return full;
            }
            return null;
        }

        private static bool IsPortOpen()
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var result = client.BeginConnect("127.0.0.1", AthenaPort, null, null);
                    var connected = result.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(250));
                    if (!connected) return false;
                    client.EndConnect(result);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string Env(string name)
        {
            try { return Environment.GetEnvironmentVariable(name) ?? ""; }
            catch { return ""; }
        }

        private static bool HasArg(string flag)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                for (var i = 0; i < args.Length; i++)
                    if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }
    }
}
