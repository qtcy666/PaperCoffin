using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// T4.2｜界面 A（校准）。
    ///
    /// 全屏纯黑 + 居中呼吸环 + 底部三行以内的说明。
    /// 环的缩放按权威口径：<c>SmoothStep(1.00, 0.72, 0.5 - 0.5cos(2πt / 6))</c>，
    /// 也就是 6 秒一次收放，<see cref="sampleDuration"/>（30 秒）= 5 次呼吸。
    ///
    /// 两条硬约束：
    /// ① **采样期间零输入**——这段时间点哪儿都不该有反应，也不该有任何按钮；
    /// ② 采样结果必须是真实数据：基线 = 整个窗口的**时间加权平均**，
    ///    而不是「最后几帧取一下」，后者在压力自然走高时会把基线圈高。
    ///
    /// 失败处理：信号连续不可用超过 <see cref="signalLossTolerance"/> 秒即判本次失败，
    /// 自动重试至多 <see cref="maxAutoAttempts"/> 次，之后停在失败界面等玩家点击
    /// （手动重试不限次数，否则就是死锁——玩家没有任何别的路可走）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CalibrationOverlay : MonoBehaviour
    {
        private enum State
        {
            Sampling = 0,
            WaitingForRetry = 1,
            Done = 2,
        }

        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("居中呼吸环（一张圆环贴图）")]
        [SerializeField]
        private RectTransform breathRing;

        [SerializeField]
        private TMP_Text statusText;

        [Tooltip("实现 IPointerSource 的组件（骨架期为 LegacyPointerSource）")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Tooltip("校准通过后进入的场景")]
        [SerializeField]
        private string nextSceneName = "Mansion";

        [Header("呼吸环")]
        [Tooltip("一次收放的周期（秒）。30 秒 ÷ 6 秒 = 5 次，与权威口径一致")]
        [SerializeField]
        private float ringPeriod = 6f;

        [Tooltip("环最小缩放（吸气顶点）")]
        [SerializeField]
        private float ringMinScale = 0.72f;

        [SerializeField]
        private float ringMaxScale = 1f;

        [Header("采样")]
        [Tooltip("采样窗口长度（秒）")]
        [SerializeField]
        private float sampleDuration = 30f;

        [Tooltip("信号连续不可用超过这么久判本次失败")]
        [SerializeField]
        private float signalLossTolerance = 10f;

        [Tooltip("自动重试次数上限（含第一次）")]
        [SerializeField]
        private int maxAutoAttempts = 3;

        [Tooltip("至少要有这么久的可用信号，基线才算数")]
        [SerializeField]
        private float minUsableSeconds = 15f;

        [Tooltip("成功文案停留多久再进下一个场景")]
        [SerializeField]
        private float holdAfterDone = 0.8f;

        [Header("文案")]
        [SerializeField]
        private string samplingText = "正在采集你的静息基线\n请保持安静，保持不动\n这段时间不会有任何操作";

        [SerializeField]
        private string retryText = "信号不稳，请重试\n点击任意位置重新采集";

        [SerializeField]
        private string doneText = "基线已记录";

        private IPointerSource pointer;
        private State state;
        private int attempt = 1;
        private float elapsed;
        private float lostSeconds;
        private float ringTime;
        private float sumStressSeconds;
        private float sampledSeconds;
        private bool active;

        /// <summary>当前是否处于采样中（采样中必须零输入）。</summary>
        public bool IsSampling
        {
            get { return active && state == State.Sampling; }
        }

        /// <summary>本次尝试已采样秒数。</summary>
        public float Elapsed
        {
            get { return elapsed; }
        }

        /// <summary>当前尝试序号（1 基）。</summary>
        public int Attempt
        {
            get { return attempt; }
        }

        /// <summary>已采到的可用信号秒数。</summary>
        public float UsableSeconds
        {
            get { return sampledSeconds; }
        }

        private void Awake()
        {
            if (stressDirector == null || statusText == null)
            {
                Debug.LogError("[PaperCoffin] CalibrationOverlay 未接线（stressDirector / statusText），校准界面关闭。", this);
                enabled = false;
                return;
            }

            if (breathRing == null)
            {
                Debug.LogWarning("[PaperCoffin] CalibrationOverlay 未接线 breathRing，只有文字没有呼吸环。", this);
            }

            pointer = pointerSourceBehaviour as IPointerSource;

            SessionClock.Begin();
            active = true;
            StartAttempt(1);
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            ApplyRing(dt);

            if (!active)
            {
                return;
            }

            switch (state)
            {
                case State.Sampling:
                    TickSampling(dt);
                    break;

                case State.WaitingForRetry:
                    if (pointer != null && pointer.LeftDownThisFrame)
                    {
                        // 手动重试：自动重试预算也一并恢复，不然第二次卡住就再也自动不起来了。
                        StartAttempt(1);
                    }

                    break;

                case State.Done:
                    break;
            }
        }

        // ── 采样 ──────────────────────────────────────────────────────────────

        private void TickSampling(float dt)
        {
            elapsed += dt;

            if (stressDirector.HasUsableSignal)
            {
                lostSeconds = 0f;
                sumStressSeconds += stressDirector.Stress * dt;
                sampledSeconds += dt;
            }
            else
            {
                lostSeconds += dt;
            }

            if (lostSeconds >= Mathf.Max(0.1f, signalLossTolerance))
            {
                FailAttempt();
                return;
            }

            if (elapsed >= Mathf.Max(1f, sampleDuration))
            {
                if (sampledSeconds >= Mathf.Max(0.1f, minUsableSeconds))
                {
                    Succeed();
                }
                else
                {
                    // 信号时断时续，凑不满可用时长——基线不可信，按失败处理。
                    FailAttempt();
                }
            }
        }

        private void StartAttempt(int number)
        {
            attempt = number;
            elapsed = 0f;
            lostSeconds = 0f;
            sumStressSeconds = 0f;
            sampledSeconds = 0f;
            state = State.Sampling;

            if (statusText != null)
            {
                statusText.text = samplingText;
            }
        }

        private void FailAttempt()
        {
            if (attempt < Mathf.Max(1, maxAutoAttempts))
            {
                StartAttempt(attempt + 1);
                return;
            }

            state = State.WaitingForRetry;

            if (statusText != null)
            {
                statusText.text = retryText;
            }
        }

        private void Succeed()
        {
            // 全窗口时间加权平均。采样秒数在上面已经保证足够久。
            var baseline = sampledSeconds > 0.01f ? sumStressSeconds / sampledSeconds : stressDirector.Stress;
            SessionClock.SetBaseline(baseline);

            state = State.Done;

            if (statusText != null)
            {
                statusText.text = doneText;
            }

            Debug.Log("[PaperCoffin] 校准完成，静息基线 " + baseline.ToString("0.0") + "（可用信号 " + sampledSeconds.ToString("0.0") + " 秒）。");

            StartCoroutine(EnterNextScene());
        }

        private System.Collections.IEnumerator EnterNextScene()
        {
            var wait = Mathf.Max(0f, holdAfterDone);
            if (wait > 0f)
            {
                yield return new WaitForSecondsRealtime(wait);
            }

            if (string.IsNullOrEmpty(nextSceneName))
            {
                Debug.LogError("[PaperCoffin] CalibrationOverlay 未配置 nextSceneName，无法进入关卡。", this);
                yield break;
            }

            SceneManager.LoadScene(nextSceneName);
        }

        // ── 呼吸环 ────────────────────────────────────────────────────────────

        private void ApplyRing(float dt)
        {
            if (breathRing == null)
            {
                return;
            }

            var period = Mathf.Max(0.1f, ringPeriod);
            ringTime += dt;

            var phase = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * Mathf.Repeat(ringTime, period) / period);
            var scale = Mathf.SmoothStep(ringMaxScale, ringMinScale, phase);

            breathRing.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
