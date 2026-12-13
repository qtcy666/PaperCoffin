using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 回归「压力值是否真的由实时脑机信号驱动」：
    /// 用发布包自带 --demo 服务（走真实冻结模型）启动 Mansion，选「两者辅助」，
    /// 断言 StressDirector 从 Mock 接管到 AthenaStressSource、Mock 停用、
    /// 且 Stress01 随 fear_probability 变化，而不是 Mock 的 60 秒 Rising 曲线。
    /// </summary>
    public class LiveStressSourceTests
    {
        private const string SceneName = "Mansion";
        private Process service;

        private static string ReleaseDir()
        {
            var env = Environment.GetEnvironmentVariable("ATHENA_RELEASE_DIR");
            if (!string.IsNullOrEmpty(env)) return env;
            return Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "..", "..", "纸灵", "FearSystemRelease"));
        }

        [SetUp]
        public void SetUp()
        {
            // 已有服务在监听就复用（避免与其它联调测试抢 18767 端口）。
            if (PortOpen())
            {
                Debug.Log("LIVE_STRESS_TEST reuse_existing_service=18767");
                return;
            }

            var dir = ReleaseDir();
            var python = Path.Combine(dir, ".venv", "Scripts", "python.exe");
            Assert.IsTrue(File.Exists(python), "服务虚拟环境不存在: " + python);
            service = Process.Start(new ProcessStartInfo
            {
                FileName = python,
                Arguments = "-B service/server.py --demo --port 18767",
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            Assert.IsNotNull(service);
        }

        [TearDown]
        public void TearDown()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            if (service == null) return;
            try
            {
                if (!service.HasExited) { service.Kill(); service.WaitForExit(5000); }
            }
            catch (Exception e) { Debug.LogWarning("LIVE_STRESS stop: " + e.Message); }
            service.Dispose();
            service = null;
        }

        [UnityTest]
        public IEnumerator AssistMode_TakesOverFromMock_AndStressFollowsProbability()
        {
            var wall = DateTime.UtcNow;
            while ((DateTime.UtcNow - wall).TotalSeconds < 2.0) yield return null;

            var op = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return op;

            var director = UnityEngine.Object.FindFirstObjectByType<StressDirector>();
            var live = UnityEngine.Object.FindFirstObjectByType<AthenaStressSource>();
            var arbiter = UnityEngine.Object.FindFirstObjectByType<StressSourceArbiter>();
            var mock = UnityEngine.Object.FindFirstObjectByType<MockStressSource>(FindObjectsInactive.Include);
            Assert.IsNotNull(director, "缺少 StressDirector");
            Assert.IsNotNull(live, "缺少 AthenaStressSource（请先运行 安装实时脑电源）");
            Assert.IsNotNull(arbiter, "缺少 StressSourceArbiter");
            Assert.IsNotNull(mock, "缺少 MockStressSource");

            Assert.IsInstanceOf<MockStressSource>(director.Source, "未接服务时应保持默认 Mock");

            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            yield return WaitFor(() => arbiter.IsLive, 20f, "仲裁器接管实时源");
            Assert.IsInstanceOf<AthenaStressSource>(director.Source, "两者辅助模式应切到实时脑电源");
            Assert.IsFalse(mock.enabled, "接管后 Mock 演示曲线必须停用");

            // 收集若干帧：Stress01 必须随概率变化，且能同时出现高低两档。
            float min = 1f, max = 0f;
            var deadline = Time.realtimeSinceStartup + 12f;
            int frames = 0;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (live.HasLiveSignal && live.Probability.HasValue)
                {
                    min = Mathf.Min(min, director.Stress01);
                    max = Mathf.Max(max, director.Stress01);
                    frames++;
                }
                yield return null;
            }
            Debug.Log(string.Format(
                "LIVE_STRESS_PROBE frames={0} minStress01={1:F3} maxStress01={2:F3} " +
                "spread={3:F3} source={4} reason={5}",
                frames, min, max, max - min, arbiter.ActiveSourceName, arbiter.Reason));
            Assert.Greater(frames, 10, "实时有效帧太少");
            Assert.Greater(max - min, 0.08f, "Stress01 应随真实概率波动，而不是演示曲线/常量");

            // 显式切回纯鼠标：凡人之路仍能恢复模拟源。
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            yield return WaitFor(() => director.Source == mock, 5f, "切回模拟源");
            Assert.IsTrue(mock.enabled, "切回纯鼠标后 Mock 需重新启用");
            Debug.Log("LIVE_STRESS_TEST=OK");
        }

        private static bool PortOpen()
        {
            try
            {
                using (var client = new System.Net.Sockets.TcpClient())
                {
                    var pending = client.ConnectAsync("127.0.0.1", 18767);
                    return pending.Wait(300) && client.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds, string label)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (condition()) yield break;
                yield return null;
            }
            Assert.Fail("等待超时: " + label);
        }
    }
}
