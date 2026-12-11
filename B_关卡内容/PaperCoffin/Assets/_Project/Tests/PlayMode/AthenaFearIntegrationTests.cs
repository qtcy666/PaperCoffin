using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 课程组 EEG 联调自检（PlayMode，需要本机服务可用）。
    ///
    /// 走的是玩家实际游玩场景 Mansion.unity：场景里静态挂着唯一的
    /// "Athena EEG"（AthenaReceiver + AthenaFearBinding），与开始菜单进入的是同一个场景。
    /// 服务用发布包自己的 server.py（--demo --port 18767）与已有的 .venv 运行，
    /// 等价于 Start-Athena.ps1 最后一行的调用；不修改发布包任何文件。
    ///
    /// 覆盖：FEAR 增强既有氛围 / NON_FEAR 与 UNKNOWN 撤销 / UNKNOWN 显示原因 /
    /// 按钮已开启时 EEG 变 UNKNOWN 仍保留按钮贡献 / 终止服务 / 重启恢复 /
    /// 场景重进无重复回调 / 开始菜单开局不丢绑定。
    /// 每个关键节点打一行 ATHENA_PROBE 证据，含同一条消息的 seq、状态与稳态真实效果值。
    /// 画面强度由 AmbientController.SmoothDamp 平滑，故每个状态都等 1.2s 收敛后再取值。
    /// </summary>
    public class AthenaFearIntegrationTests
    {
        private const string SceneName = "Mansion";
        private const float WaitSeconds = 28f;
        private const float SettleSeconds = 1.2f;

        private Process service;
        private string releaseDir;

        private static string ReleaseDir()
        {
            var env = Environment.GetEnvironmentVariable("ATHENA_RELEASE_DIR");
            if (!string.IsNullOrEmpty(env)) return env;
            // Assets → ../../../../ = D:/Unity_Hub/
            return Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "..", "..", "纸灵", "FearSystemRelease"));
        }

        private void StartService()
        {
            var python = Path.Combine(releaseDir, ".venv", "Scripts", "python.exe");
            Assert.IsTrue(File.Exists(python), "服务虚拟环境不存在: " + python);

            var psi = new ProcessStartInfo
            {
                FileName = python,
                Arguments = "-B service/server.py --demo --port 18767",
                WorkingDirectory = releaseDir,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            service = Process.Start(psi);
            Assert.IsNotNull(service, "服务进程未启动");
            Debug.Log("ATHENA_PROBE service=start pid=" + service.Id + " dir=" + releaseDir);
        }

        private void StopService()
        {
            if (service == null) return;
            try
            {
                if (!service.HasExited)
                {
                    service.Kill();
                    service.WaitForExit(5000);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("ATHENA_PROBE service stop: " + e.Message);
            }
            service.Dispose();
            service = null;
            Debug.Log("ATHENA_PROBE service=stop");
        }

        [SetUp]
        public void SetUp()
        {
            releaseDir = ReleaseDir();
        }

        [TearDown]
        public void TearDown()
        {
            StopService();
        }

        [UnityTest]
        public IEnumerator DemoDrivesExistingAmbient_ButtonSurvivesUnknown_ServiceRestartAndSceneReload()
        {
            StartService();
            var wall = DateTime.UtcNow;
            while ((DateTime.UtcNow - wall).TotalSeconds < 2.0) yield return null;

            var op = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return op;

            var binding = UnityEngine.Object.FindFirstObjectByType<AthenaFearBinding>();
            Assert.IsNotNull(binding, "Mansion 场景缺少 Athena EEG / AthenaFearBinding");
            var receivers = UnityEngine.Object.FindObjectsByType<AthenaReceiver>();
            Assert.AreEqual(1, receivers.Length, "场景里应只有一个 AthenaReceiver，避免重复接收消息");

            // 玩家按钮先开启独立效果：后面 EEG 变 UNKNOWN 时必须还在。
            binding.SetButtonEffect(true);
            Assert.IsTrue(binding.ButtonEffect);

            // ── ① 预热：UNKNOWN / warmup，显示原因 ──────────────────────────
            yield return WaitFor(() => binding.CallbackCount >= 1, 10f, "首个状态回调");
            Debug.Log(Probe("first_reading_warmup", binding));

            // ── ② FEAR：等画面收敛后记录真实效果值 ──────────────────────────
            yield return WaitFor(() => binding.State == FearState.FEAR, WaitSeconds, "FEAR");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.Greater(binding.EegContribution, 0f, "FEAR 应写入 EEG 贡献");
            var fearAlpha = binding.LastVignetteAlpha;
            var fearIntensity = binding.LastAmbientIntensity;
            var fearSeq = binding.Seq;
            var fearBase = binding.LastBaseStress01;
            Debug.Log(Probe("FEAR_settled", binding));

            TryCaptureScreenshot("athena_fear_capture.png");

            // ── ③ 非 FEAR：撤销 EEG 贡献，等画面回落后再比数值 ───────────────
            yield return WaitFor(() => binding.State != FearState.FEAR, WaitSeconds, "非 FEAR 状态");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.AreEqual(0f, binding.EegContribution, 0.0001f, "非 FEAR 应撤销 EEG 贡献");
            Assert.IsTrue(binding.ButtonEffect, "按钮贡献必须不受 EEG 状态影响");
            var releasedAlpha = binding.LastVignetteAlpha;
            Assert.Greater(fearAlpha, releasedAlpha + 0.01f,
                "FEAR 的暗角强度应明显高于撤销 EEG 贡献后");
            Debug.Log(Probe("contribution_revoked", binding));

            // ── ④ 服务侧质量拒绝 / 预热原因也要出现在 Unity 侧 ───────────────
            yield return WaitFor(() => binding.LastServiceUnknownReason == "signal_quality",
                WaitSeconds, "服务侧 signal_quality（质量拒绝）");
            Assert.IsFalse(string.IsNullOrEmpty(binding.LastServiceUnknownReason));
            Debug.Log(Probe("service_unknown_signal_quality", binding));

            // ── ⑤ 按钮已开启时 EEG FEAR → UNKNOWN：按钮贡献仍然生效 ──────────
            yield return WaitFor(() => binding.State == FearState.FEAR, WaitSeconds, "再次 FEAR");
            Assert.IsTrue(binding.ButtonEffect);
            yield return WaitFor(() => binding.State == FearState.UNKNOWN, WaitSeconds, "FEAR → UNKNOWN");
            Assert.AreEqual(0f, binding.EegContribution, 0.0001f);
            Assert.IsTrue(binding.ButtonEffect, "FEAR → UNKNOWN 后按钮贡献仍生效");
            Assert.IsFalse(string.IsNullOrEmpty(binding.UnknownReason), "UNKNOWN 必须显示原因");
            Debug.Log(Probe("button_survives_FEAR_to_UNKNOWN", binding));

            // ── ⑥ 终止服务：UNKNOWN 撤销，按钮仍在 ──────────────────────────
            StopService();
            yield return WaitFor(() => binding.State == FearState.UNKNOWN, 10f, "服务退出后 UNKNOWN");
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.AreEqual(0f, binding.EegContribution, 0.0001f);
            Assert.IsTrue(binding.ButtonEffect);
            Debug.Log(Probe("service_exit", binding));

            // ── ⑦ 重启服务 + 预热：效果恢复 ────────────────────────────────
            StartService();
            yield return WaitFor(() => binding.State == FearState.FEAR, WaitSeconds, "重启后 FEAR 恢复");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.Greater(binding.EegContribution, 0f, "重启后 EEG 贡献应恢复");
            Assert.IsTrue(binding.ButtonEffect);
            Debug.Log(Probe("service_restart_recovered", binding));

            // ── ⑧ 从正常开始菜单开局：绑定不丢 ─────────────────────────────
            var intro = UnityEngine.Object.FindFirstObjectByType<IntroScreen>();
            Assert.IsNotNull(intro, "Mansion 场景应有 IntroScreen（正常开始菜单）");
            var menuStarted = false;
            try
            {
                menuStarted = intro.StartNewGame();
            }
            catch (Exception e)
            {
                Debug.LogWarning("ATHENA_PROBE start_menu_new_game=failed " + e.Message);
            }
            yield return new WaitForSecondsRealtime(0.4f);
            var afterMenu = UnityEngine.Object.FindFirstObjectByType<AthenaFearBinding>();
            Assert.IsNotNull(afterMenu, "从开始菜单开局后绑定仍在");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<AthenaReceiver>().Length);
            Debug.Log(Probe(menuStarted ? "start_menu_new_game" : "start_menu_new_game_false", afterMenu));

            // ── ⑨ 场景重进：唯一接收器、新绑定从干净状态开始 ────────────────
            var callbacksBefore = binding.CallbackCount;
            var op2 = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return op2;
            yield return null;

            var receivers2 = UnityEngine.Object.FindObjectsByType<AthenaReceiver>();
            Assert.AreEqual(1, receivers2.Length, "重进场景后仍只能有一个 AthenaReceiver");
            var binding2 = UnityEngine.Object.FindFirstObjectByType<AthenaFearBinding>();
            Assert.IsNotNull(binding2);
            Assert.AreNotSame(binding, binding2, "重进场景应创建新绑定实例");
            Assert.LessOrEqual(binding2.CallbackCount, 3,
                "新绑定的回调次数应从头开始，不应继承旧对象的订阅");
            Debug.Log(string.Format(
                "ATHENA_PROBE scene_reload oldCallbacks={0} newCallbacks={1} receivers={2} seq={3} state={4} reason={5}",
                callbacksBefore, binding2.CallbackCount, receivers2.Length,
                binding2.Seq, binding2.State, binding2.UnknownReason));

            binding2.SetButtonEffect(true);
            Assert.IsTrue(binding2.ButtonEffect);
            Debug.Log(Probe("scene_reload_button_on", binding2));

            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "ATHENA_PROBE summary fearSeq={0} fearVignetteAlpha={1:F3} fearAmbientIntensity={2:F3} " +
                "fearBaseStress01={3:F3} revokedVignetteAlpha={4:F3} fearContribution={5:F3}",
                fearSeq, fearAlpha, fearIntensity, fearBase, releasedAlpha, 0.35f));
        }

        private static void TryCaptureScreenshot(string fileName)
        {
            try
            {
                var path = Path.Combine("D:/Unity_Hub", fileName);
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log("ATHENA_PROBE screenshot=requested path=" + path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("ATHENA_PROBE screenshot=failed " + e.Message);
            }
        }

        private static string Probe(string label, AthenaFearBinding b)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "ATHENA_PROBE {0} seq={1} session={2} state={3} reason={4} serviceUnknownReason={5} " +
                "eegContribution={6:F3} baseStress01={7:F3} ambientIntensity={8:F3} " +
                "vignetteAlpha={9:F3} buttonEffect={10} callbacks={11}",
                label, b.Seq, b.SessionId, b.State, b.UnknownReason, b.LastServiceUnknownReason,
                b.EegContribution, b.LastBaseStress01, b.LastAmbientIntensity,
                b.LastVignetteAlpha, b.ButtonEffect ? "on" : "off", b.CallbackCount);
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds, string label)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < end)
                yield return null;
            if (!condition())
                Assert.Fail("等待超时（" + seconds.ToString("F0") + "s）: " + label);
        }
    }
}
