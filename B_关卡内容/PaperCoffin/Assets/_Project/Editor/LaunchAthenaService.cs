using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 一键启动课程组 Athena 检测服务，解决「脑机接不上」最常见的实际原因：
    /// 本机 18767 端口根本没有服务在监听，AthenaReceiver 只能停在 UNKNOWN/not_connected。
    ///
    /// 演示回放用发布包自带合成示例走真实冻结模型（编辑器 / Development Build 才允许 replay）；
    /// 真头环用 -Device，需要 Xmuse Direct 的 LSL outlet。
    /// 菜单：Paper Coffin → EEG → 启动 Athena 服务（演示 / 真头环）
    /// </summary>
    public static class LaunchAthenaService
    {
        private const string EnvDir = "ATHENA_RELEASE_DIR";

        [MenuItem("Paper Coffin/EEG/启动 Athena 服务（演示回放）", false, 40)]
        public static void LaunchDemo() { Launch("-Demo"); }

        [MenuItem("Paper Coffin/EEG/启动 Athena 服务（真头环 -Device）", false, 41)]
        public static void LaunchDevice() { Launch("-Device"); }

        [MenuItem("Paper Coffin/EEG/检查服务是否在运行", false, 42)]
        public static void Check()
        {
            Debug.Log("[EEG] 服务目录: " + ReleaseDir() +
                      "  脚本存在: " + File.Exists(ScriptPath()) +
                      "  虚拟环境存在: " + File.Exists(Path.Combine(ReleaseDir(), ".venv", "Scripts", "python.exe")) +
                      "  （端口 18767 是否在监听请另看命令行 netstat / Get-NetTCPConnection）");
        }

        private static string ReleaseDir()
        {
            var env = Environment.GetEnvironmentVariable(EnvDir);
            if (!string.IsNullOrEmpty(env)) return env;
            // Assets → ../../../../ = D:/Unity_Hub/
            return Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "..", "..", "纸灵", "FearSystemRelease"));
        }

        private static string ScriptPath() => Path.Combine(ReleaseDir(), "Start-Athena.ps1");

        private static void Launch(string mode)
        {
            var script = ScriptPath();
            if (!File.Exists(script))
            {
                Debug.LogError("[EEG] 找不到 " + script + "。可设置环境变量 " + EnvDir + " 指向发布包目录。");
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" " + mode,
                WorkingDirectory = ReleaseDir(),
                UseShellExecute = true,   // 保留窗口，玩家/开发者能看到服务日志与端口
            };
            var process = Process.Start(psi);
            Debug.Log("[EEG] 已请求启动 Athena 服务 " + mode + " pid=" +
                      (process != null ? process.Id.ToString() : "?") +
                      "，等待端口 18767 监听后 Unity 侧会自动接管。");
        }
    }
}
