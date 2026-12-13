using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// F8 演示注入回归：合成读数必须走既有链路——接收器变 FEAR、概率高于个体阈值上限、
    /// AthenaStressSource 压力上升；停止后接收器退出覆盖，真实帧可接管。
    /// 不依赖 18767 服务端口，纯游戏内覆盖层测试。
    /// </summary>
    public class DemoFearInjectionTests
    {
        [UnityTest]
        public IEnumerator F8Injection_DrivesFear_AndStress_ThenStops()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            var op = SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return op;

            var injector = DemoFearInjector.Instance;
            Assert.IsNotNull(injector, "DemoFearInjector 自举实例缺失");
            var receiver = UnityEngine.Object.FindFirstObjectByType<AthenaReceiver>();
            var live = UnityEngine.Object.FindFirstObjectByType<AthenaStressSource>();
            Assert.IsNotNull(receiver, "Mansion 缺少 AthenaReceiver");
            Assert.IsNotNull(live, "Mansion 缺少 AthenaStressSource");
            if (!live.IsRunning) live.Connect();

            injector.StartInjection();
            Assert.IsTrue(injector.IsInjecting, "注入未启动");
            Assert.IsTrue(receiver.IsDemoInjecting, "接收器未进入演示覆盖");

            // 越过 ramp(3s) 与个体持续门控(2.5s)，进入保持段。
            var wall = DateTime.UtcNow;
            while ((DateTime.UtcNow - wall).TotalSeconds < 6.0) yield return null;

            Assert.AreEqual(FearState.FEAR, receiver.Current.State, "注入期间应为 FEAR");
            Assert.IsTrue(receiver.Current.Probability.HasValue
                          && receiver.Current.Probability.Value >= 0.88f,
                "保持段概率应高于任何个体阈值上限 0.80");
            Assert.Greater(live.MappedStress, 40f, "标准恐惧信号应推动压力上升");

            injector.StopInjection();
            yield return null;
            Assert.IsFalse(injector.IsInjecting, "停止后应退出注入");
            Assert.IsFalse(receiver.IsDemoInjecting, "接收器应退出演示覆盖");

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
        }

        private static void ForcePlayingPhase()
        {
            var gsm = UnityEngine.Object.FindFirstObjectByType<GameStateManager>();
            Assert.IsNotNull(gsm, "Mansion 缺少 GameStateManager");
            var field = typeof(GameStateManager).GetField("currentPhase",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "GameStateManager.currentPhase 字段不存在");
            field.SetValue(gsm, Phase.Playing);
        }

        [UnityTest]
        public IEnumerator F6DemoChance_Is100Percent_AndIgnoresCooldown()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            ForcePlayingPhase();

            var jumpscare = FearJumpscareDirector.Instance;
            Assert.IsNotNull(jumpscare, "FearJumpscareDirector 自举实例缺失");
            jumpscare.DemoForceChance100 = true;
            jumpscare.DebugStressOverride = 1f;
            jumpscare.DebugCooldownOverride = 999f;

            Assert.AreEqual(1f, jumpscare.ChanceAt(0.9f), "演示开启后高恐惧区间概率应为 100%");
            Assert.AreEqual(0f, jumpscare.ChanceAt(0.5f), "低恐惧区间不应被演示开关污染");
            Assert.IsTrue(jumpscare.TryRoll("demo:100"), "100% 概率且跳过冷却时必须触发");
            Assert.AreEqual(1f, jumpscare.LastChance);

            jumpscare.DemoForceChance100 = false;
            Assert.IsFalse(jumpscare.TryRoll("demo:off"),
                "关闭演示后 999s 冷却应重新生效，避免正式流程连吓");

            jumpscare.DebugStressOverride = -1f;
            jumpscare.DebugCooldownOverride = -1f;
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
        }

        [UnityTest]
        public IEnumerator F7ForceStandoff_BypassesCooldown()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            ForcePlayingPhase();

            var standoff = UnityEngine.Object.FindFirstObjectByType<StandoffController>();
            Assert.IsNotNull(standoff, "Mansion 缺少 StandoffController");
            Assert.IsFalse(standoff.Active, "测试开始时不应已在对峙中");

            var shortcuts = DemoShortcuts.Instance;
            Assert.IsNotNull(shortcuts, "DemoShortcuts 自举实例缺失");
            Assert.IsTrue(shortcuts.ForceStandoff(), "F7 强制对峙应成功");
            Assert.IsTrue(standoff.Active, "StandoffController 未进入对峙");
            Assert.IsFalse(standoff.Tutorial, "演示快捷键进的是普通对峙，不是教学对峙");

            standoff.ForceFinish(StandoffOutcome.Win, "demo shortcut test");
            yield return null;
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
        }
    }
}
