using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PaperCoffin.EEG;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// EEGStress 包在 **真实帧循环** 下的运行期验证。
    ///
    /// 为什么必须有这一层：静态编译（csc / Unity 编译）只能证明"语法正确"，
    /// 证明不了"每帧真的跑了"。本项目已经踩过一次这类坑 ——
    /// MockStressSource 的 Update 曾写成 `private void Update()` 隐藏了基类实现，
    /// 编译完全通过，但基类的连接状态判定与事件广播**永不执行**。
    /// 下面的用例专门守住这一点。
    ///
    /// 运行方式（命令行，无人值守）：
    ///   Unity.exe -batchmode -nographics -projectPath &lt;工程&gt; \
    ///     -runTests -testPlatform PlayMode \
    ///     -testResults &lt;结果.xml&gt; -logFile &lt;日志&gt;
    /// 或直接在 Unity 里打开 Window &gt; General &gt; Test Runner &gt; PlayMode。
    /// </summary>
    public class MockStressSourceTests
    {
        private GameObject _go;
        private MockStressSource _src;
        private readonly List<StressSample> _samples = new List<StressSample>();
        private readonly List<bool> _connectionEvents = new List<bool>();
        private float _maxStress;

        private void CreateSource()
        {
            _samples.Clear();
            _connectionEvents.Clear();
            _maxStress = 0f;

            _go = new GameObject("EEGTestSource");
            _src = _go.AddComponent<MockStressSource>();

            // 先订阅再放行帧循环，避免漏掉开头几帧
            _src.SampleUpdated += OnSample;
            _src.ConnectionChanged += c => _connectionEvents.Add(c);
        }

        private void OnSample(StressSample s)
        {
            _samples.Add(s);
            if (s.stress > _maxStress) _maxStress = s.stress;
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end) yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (_go != null) Object.Destroy(_go);
            _go = null;
            _src = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Mock_每帧产生合法样本()
        {
            CreateSource();
            yield return WaitSeconds(1.0f);

            Assert.Greater(_samples.Count, 5, "1 秒内应收到多帧样本（20Hz 推流）");
            Assert.IsTrue(_src.IsRunning, "Start 时应已自动连接");
            Assert.IsTrue(_src.IsConnected, "有新鲜数据时 IsConnected 应为 true");

            foreach (var s in _samples)
            {
                Assert.That(s.stress, Is.InRange(0f, 100f), "stress 必须落在 0-100");
                Assert.That(s.calm, Is.InRange(0f, 100f), "calm 必须落在 0-100");
                Assert.That(s.stress + s.calm, Is.EqualTo(100f).Within(0.01f), "stress 与 calm 互补");
                Assert.AreEqual("mock", s.source);
                StringAssert.StartsWith("mock:", s.mode, "mode 应带 mock: 前缀，便于和真硬件区分");
            }
        }

        [UnityTest]
        public IEnumerator Mock_基类Update真的执行并广播连接状态()
        {
            CreateSource();
            yield return WaitSeconds(1.0f);

            // 这条断言就是 CS0114 那类 bug 的守门人：
            // 只有当基类 StressSourceBehaviour.Update() 真的被调用，ConnectionChanged 才会发出。
            CollectionAssert.Contains(_connectionEvents, true,
                "基类 Update() 未执行 —— 检查子类是否误写成隐藏（非 override）的 Update");

            _src.Disconnect();
            yield return WaitSeconds(0.3f);

            Assert.IsFalse(_src.IsRunning, "Disconnect 后 IsRunning 应为 false");
            Assert.IsFalse(_src.IsConnected, "Disconnect 后不应再报告已连接");
            CollectionAssert.Contains(_connectionEvents, false, "断开时应广播 ConnectionChanged(false)");
        }

        [UnityTest]
        public IEnumerator Mock_校准脉冲能拉高压力值()
        {
            CreateSource();
            _src.SetMode(MockStressSource.MockMode.Calm);
            yield return WaitSeconds(1.0f);

            float before = _src.Latest.stress;
            _src.RequestPulse(1f);
            yield return WaitSeconds(1.0f);

            // tau=0.8s、脉冲 1.5s 线性衰减，实测峰值出现在脉冲后约 0.6s
            Assert.Greater(_maxStress, before + 15f, "脉冲应明显拉高 stress");
            Assert.Greater(_maxStress, 45f, "脉冲峰值应进入明显紧张区间");
        }

        [UnityTest]
        public IEnumerator Mock_模式切换能绕回起点()
        {
            CreateSource();
            yield return null;

            var start = _src.Mode;
            int count = System.Enum.GetValues(typeof(MockStressSource.MockMode)).Length;

            for (int i = 0; i < count; i++) _src.CycleMode();
            Assert.AreEqual(start, _src.Mode, "轮完一圈应回到起始模式");

            _src.CycleMode();
            Assert.AreNotEqual(start, _src.Mode, "再切一次应离开起始模式");
        }

        [UnityTest]
        public IEnumerator Mock_停用组件时自动断开()
        {
            CreateSource();
            yield return WaitSeconds(0.5f);
            Assert.IsTrue(_src.IsRunning);

            _go.SetActive(false);
            yield return null;

            Assert.IsFalse(_src.IsRunning, "基类 OnDisable 应自动停止来源，避免残留后台推流");
        }
    }
}
