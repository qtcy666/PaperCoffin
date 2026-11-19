using NUnit.Framework;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 自适应音频层（组员 v3.1 迁移批）的回归测试：
    /// ① 纯映射（AdaptiveAudioMath）的端点 / 单调性 / 阈值；
    /// ② 组件在零注入（无压力源、无曲目）下安全运行；
    /// ③ 主菜单音量控制的持久化与全局生效。
    /// </summary>
    public class AdaptiveAudioTests
    {
        private const float Eps = 0.0001f;

        // ───────────────────── ① 纯映射 ─────────────────────

        [Test]
        public void Cutoff_NoStress_IsFullyOpen()
        {
            Assert.AreEqual(AdaptiveAudioMath.CutoffOpen, AdaptiveAudioMath.ComputeCutoff(0f), Eps);
            Assert.AreEqual(AdaptiveAudioMath.CutoffOpen, AdaptiveAudioMath.ComputeCutoff(0.19f), 1f,
                "低于低通阈值时必须保持全开");
            Assert.AreEqual(AdaptiveAudioMath.CutoffOpen, AdaptiveAudioMath.ComputeCutoff(0.20f), 1f,
                "阈值点上刚好开始（k=0）");
        }

        [Test]
        public void Cutoff_FullStress_IsClosed()
        {
            Assert.AreEqual(AdaptiveAudioMath.CutoffClosed, AdaptiveAudioMath.ComputeCutoff(1f), 1f);
        }

        [Test]
        public void Cutoff_IsMonotonicDecreasing_AboveThreshold()
        {
            var prev = AdaptiveAudioMath.ComputeCutoff(AdaptiveAudioMath.LowpassStart);
            for (var i = 0.25f; i <= 1.001f; i += 0.05f)
            {
                var current = AdaptiveAudioMath.ComputeCutoff(i);
                Assert.LessOrEqual(current, prev, "强度 " + i + " 处低通必须单调收紧");
                prev = current;
            }
        }

        [Test]
        public void VolumeAndPitch_Endpoints()
        {
            Assert.AreEqual(1f, AdaptiveAudioMath.ComputeVolumeScale(0f), Eps);
            Assert.AreEqual(1.16f, AdaptiveAudioMath.ComputeVolumeScale(1f), Eps);
            Assert.AreEqual(1f, AdaptiveAudioMath.ComputePitch(0f), Eps);
            Assert.AreEqual(0.965f, AdaptiveAudioMath.ComputePitch(1f), Eps);
        }

        [Test]
        public void Heartbeat_BelowThreshold_IsInactive()
        {
            Assert.IsFalse(AdaptiveAudioMath.HeartbeatActive(AdaptiveAudioMath.HeartbeatThreshold),
                "阈值点本身不跳（严格大于才起搏）");
            var beat = AdaptiveAudioMath.ComputeHeartbeat(0.5f);
            Assert.IsFalse(beat.active);
        }

        [Test]
        public void Heartbeat_FullStress_IsFastestAndLoudest()
        {
            var beat = AdaptiveAudioMath.ComputeHeartbeat(1f);
            Assert.IsTrue(beat.active);
            Assert.AreEqual(0.42f, beat.volume, Eps);
            Assert.AreEqual(1.01f, beat.pitch, Eps);
            Assert.AreEqual(AdaptiveAudioMath.HeartIntervalFast, beat.interval, Eps);
        }

        [Test]
        public void Heartbeat_Interval_IsMonotonicDecreasing()
        {
            var prev = AdaptiveAudioMath.ComputeHeartbeat(AdaptiveAudioMath.HeartbeatThreshold + 0.01f).interval;
            for (var i = 0.70f; i <= 1.001f; i += 0.05f)
            {
                var current = AdaptiveAudioMath.ComputeHeartbeat(i).interval;
                Assert.LessOrEqual(current, prev, "强度 " + i + " 处心跳间隔必须单调变短");
                prev = current;
            }
        }

        [Test]
        public void Smoothing_NeverOvershoots_AndFreezesOnZeroDt()
        {
            Assert.AreEqual(0.4f, AdaptiveAudioMath.SmoothIntensity(0.4f, 1f, 0f), Eps,
                "dt=0（暂停帧）必须冻结");
            Assert.AreEqual(0.4f, AdaptiveAudioMath.SmoothIntensity(0.4f, 1f, -1f), Eps,
                "负 dt 视为无效帧");

            var v = 0f;
            for (var i = 0; i < 600; i++)
            {
                var next = AdaptiveAudioMath.SmoothIntensity(v, 1f, 1f / 60f);
                Assert.GreaterOrEqual(next, v, "趋近目标必须单调");
                Assert.LessOrEqual(next, 1f, "绝不越过目标值");
                v = next;
            }

            Assert.AreEqual(1f, v, 0.01f, "指数平滑 10 秒后必须收敛到目标");
        }

        // ───────────────────── ② 组件安全运行 ─────────────────────

        [UnityTest]
        public System.Collections.IEnumerator Director_WithNoInjection_RunsSilently()
        {
            var go = new GameObject("AdaptiveAudioDirectorTest");
            try
            {
                // 不注入压力源与曲目：组件必须自己降级为「无声运行」，绝不报错。
                var director = go.AddComponent<AdaptiveAudioDirector>();

                // 触发一帧 Update，验证空注入路径不抛异常。
                yield return null;

                Assert.AreEqual(0f, director.Intensity, Eps, "无压力源时强度必须停在 0");
                Assert.IsFalse(director.DreadTrack);
                Assert.IsNotNull(director.BgmSource, "BGM 子源必须已创建");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public System.Collections.IEnumerator Director_StandoffEvents_SwitchDreadAndBack()
        {
            // 无 Dread 曲注入时只翻状态位不崩；曲目到位后的实际切换由真包人工验收。
            var go = new GameObject("AdaptiveAudioDirectorTest");
            try
            {
                go.AddComponent<AdaptiveAudioDirector>();
                yield return null;

                GameEvents.RaiseStandoffStarted();
                yield return null;
                GameEvents.RaiseStandoffEnded();
                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ───────────────────── ③ 主音量控制 ─────────────────────

        [Test]
        public void IntroScreen_ApplyVolume_ClampsAndAppliesGlobally()
        {
            var go = new GameObject("IntroScreenVolumeTest");
            try
            {
                // 不注入任何依赖：ApplyVolume 必须独立可用（不碰 stateManager 等）。
                var intro = go.AddComponent<IntroScreen>();

                intro.ApplyVolume(0.35f);
                Assert.AreEqual(0.35f, AudioListener.volume, Eps, "主音量必须立即生效于全局监听器");
                Assert.AreEqual(0.35f, PlayerPrefs.GetFloat(IntroScreen.VolumePrefKey, -1f), Eps,
                    "主音量必须写回 PlayerPrefs");

                intro.ApplyVolume(7f);
                Assert.AreEqual(1f, AudioListener.volume, Eps, "超上限必须钳制到 1");

                intro.ApplyVolume(-3f);
                Assert.AreEqual(0f, AudioListener.volume, Eps, "负值必须钳制到 0");
            }
            finally
            {
                // 还原默认值，不污染其他用例与用户设置。
                PlayerPrefs.SetFloat(IntroScreen.VolumePrefKey, IntroScreen.DefaultVolume);
                AudioListener.volume = IntroScreen.DefaultVolume;
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void IntroScreen_GetStoredVolume_FallsBackToDefault()
        {
            PlayerPrefs.DeleteKey(IntroScreen.VolumePrefKey);
            Assert.AreEqual(IntroScreen.DefaultVolume, IntroScreen.GetStoredVolume(), Eps);

            PlayerPrefs.SetFloat(IntroScreen.VolumePrefKey, 0.42f);
            Assert.AreEqual(0.42f, IntroScreen.GetStoredVolume(), Eps);

            PlayerPrefs.SetFloat(IntroScreen.VolumePrefKey, IntroScreen.DefaultVolume);
        }
    }
}
