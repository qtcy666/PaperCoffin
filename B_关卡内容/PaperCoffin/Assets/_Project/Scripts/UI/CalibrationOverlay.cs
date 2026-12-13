using System.Collections.Generic;
using System.Globalization;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// T4.2｜界面 A（校准）：两段式个体基线。
    ///
    /// 全屏纯黑 + 居中呼吸环 + 底部三行以内的说明。
    /// 环的缩放按权威口径：<c>SmoothStep(1.00, 0.72, 0.5 - 0.5cos(2πt / 6))</c>，
    /// 即 6 秒一次收放；总窗口 <see cref="sampleDuration"/> = 30 秒。
    ///
    /// 两段（修复「呼吸被误判为恐惧」）：
    ///   ① 静息段 <see cref="restDuration"/>：自然呼吸、保持安静，统计概率均值与标准差；
    ///   ② 深呼吸段（剩余时长）：按环的节律做三次深呼吸，统计 95 分位与峰值，
    ///      也就是「呼吸本身最多能把概率推多高」。
    ///   结果写入 <see cref="FearBaselineProfile"/>，由 <see cref="FearTensionGate"/>
    ///   与 <see cref="AthenaStressSource"/> 用于检测阈值和持续门控。
    ///
    /// 两条硬约束：
    /// ① **采样期间零输入**——这段时间点哪儿都不该有反应，也不该有任何按钮；
    /// ② 采样结果必须是真实数据：静息基线 = 整个窗口的**时间加权平均**，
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

        private enum Phase
        {
            Rest = 0,
            Breathing = 1,
        }

        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("实时脑电接收器（由 Paper Coffin → EEG → 安装校准基线 接线）。有它才能采到原始 fear_probability")]
        [SerializeField]
        private AthenaReceiver athenaReceiver;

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
        [Tooltip("一次收放的周期（秒）。深呼吸段 18 秒 ÷ 6 秒 = 3 次")]
        [SerializeField]
        private float ringPeriod = 6f;

        [Tooltip("环最小缩放（吸气顶点）")]
        [SerializeField]
        private float ringMinScale = 0.72f;

        [SerializeField]
        private float ringMaxScale = 1f;

        [Header("采样")]
        [Tooltip("采样窗口总长度（秒）")]
        [SerializeField]
        private float sampleDuration = 30f;

        [Tooltip("第一段：静息测量时长（秒）。剩余时长用于引导深呼吸")]
        [SerializeField]
        private float restDuration = 12f;

        [Tooltip("静息段至少要有这么久的实时概率，个体基线才算数")]
        [SerializeField]
        private float minRestSeconds = 5f;

        [Tooltip("深呼吸段至少要采到这么多帧实时概率")]
        [SerializeField]
        private int minBreathSamples = 20;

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

        [Tooltip("读到有效信号后，显示层允许它短暂 UNKNOWN（LSL 偶发丢样本）仍算已接入的宽限秒数；只影响文字，不影响落档判定")]
        [SerializeField]
        private float signalDisplayGrace = 2f;

        [Tooltip("开局自动拉起的服务/头环需要数秒暖机；先等首帧真实概率再开始 30 秒正式采样，等待时间不计入采样窗口。超时则按当前样本结算，不卡死玩家。")]
        [SerializeField]
        private float signalReadyTimeout = 45f;

        [Header("凡人之路（G-6）：无脑环设备玩家的兜底")]
        [Tooltip("纯无脑环联动（跳过校准）时写下的中性基线，避免后续压力机制缺失")]
        [SerializeField]
        private float neutralBaseline = 30f;

        [Tooltip("纯无脑环联动对应的模式（跳过校准、不接压力联动，交由主菜单再选）")]
        [SerializeField]
        private GameModeSettings.Mode noDeviceMode = GameModeSettings.Mode.Mouse;

        [Header("文案")]
        [SerializeField]
        private string samplingText = "正在测量静息状态\n请保持安静、自然呼吸、保持不动\n这段时间不会有任何操作";

        [SerializeField]
        private string breathingText = "跟着光环做三次深呼吸\n随环的收放缓慢吸气、缓慢呼气\n尽量放松肩颈与额头";

        [SerializeField]
        private string retryText = "信号不稳，请重试\n点击任意位置重新采集";

        [SerializeField]
        private string doneText = "基线已记录";

        private readonly List<float> restProbabilities = new List<float>();
        private readonly List<float> breathProbabilities = new List<float>();

        private IPointerSource pointer;
        private State state;
        private Phase phase;
        private int attempt = 1;
        private float elapsed;
        private float lostSeconds;
        private float ringTime;
        private float sumStressSeconds;
        private float sampledSeconds;
        private float restSum;
        private float restSumSq;
        private float restSeconds;
        private float breathSeconds;
        private float statusRefresh;
        private float lastLiveSignalTime = -999f;
        private bool waitingForSignal;
        private float signalWaitSeconds;
        private string signalWaitReason = "";
        private bool active;

        // 开场校准屏（运行时自建，不依赖场景里那块几乎看不见的深灰文字）。
        private TMP_Text screenPhase;
        private TMP_Text screenHint;
        private RectTransform progressFill;
        private RectTransform progressTrack;

        /// <summary>当前是否处于采样中（采样中必须零输入）。</summary>
        public bool IsSampling
        {
            get { return active && state == State.Sampling; }
        }

        /// <summary>当前处于静息段还是深呼吸段。</summary>
        public string PhaseName => phase == Phase.Rest ? "rest" : "breathing";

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

        /// <summary>静息段实时概率累计秒数（诊断 / 自检用）。</summary>
        public float RestSeconds => restSeconds;

        /// <summary>两段采到的实时概率帧数（诊断 / 自检用）。</summary>
        public int ProbabilitySamples => restProbabilities.Count + breathProbabilities.Count;

        private float RestDuration => Mathf.Clamp(restDuration, 1f, Mathf.Max(2f, sampleDuration - 1f));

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

            if (athenaReceiver == null) athenaReceiver = FindFirstObjectByType<AthenaReceiver>();

            pointer = pointerSourceBehaviour as IPointerSource;

            SessionClock.Begin();
            BuildVisibleScreen();
            active = true;
            StartAttempt(1);
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            ApplyRing(dt);
            RefreshVisibleScreen();

            if (!active)
            {
                return;
            }

            // 凡人之路（G-6）：采样期与重试期都允许按 1 / 2 选择兜底方案。
            if (state == State.Sampling || state == State.WaitingForRetry)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                {
                    SkipWithoutEeg();
                    return;
                }

                if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                {
                    UseSimulatedSource();
                    return;
                }
            }

            switch (state)
            {
                case State.Sampling:
                    TickSampling(dt);
                    // 让「打开游戏先测量」这件事看得见：阶段 + 倒计时 + 实时信号状态。
                    statusRefresh -= dt;
                    if (state == State.Sampling && statusRefresh <= 0f)
                    {
                        statusRefresh = 0.2f;
                        RefreshSamplingStatus();
                    }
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

        /// <summary>
        /// G-6·方案 1：纯无脑环联动。跳过校准，写下中性基线，并默认落到「无压力联动」模式。
        /// 信号缺失的玩家不必卡在采集界面；没有个体档案时检测退回服务原阈值。
        /// </summary>
        private void SkipWithoutEeg()
        {
            GameModeSettings.Select(noDeviceMode);
            FearBaselineProfile.Clear();
            SessionClock.SetBaseline(neutralBaseline);

            state = State.Done;
            if (statusText != null)
            {
                statusText.text = "已跳过校准（纯无脑环联动）。";
            }

            if (screenPhase != null) screenPhase.text = "已跳过校准 · 不接脑环联动";
            Debug.Log("[PaperCoffin] 凡人之路·纯无脑环联动：跳过校准，基线 " + neutralBaseline.ToString("0.0") + "。");
            StartCoroutine(EnterNextScene());
        }

        /// <summary>
        /// G-6·方案 2：使用模拟压力源。确保 StressDirector 接到 MockStressSource（场景默认即 Mock），
        /// 禁用可能接上的 WebSocket 桥，然后重开一次采集——Mock 持续供信号，本次会自然成功。
        /// 运行时切换数据源走反射设置私有序列化字段「source」，避免引用 UnityEditor 导致构建失败。
        /// </summary>
        private void UseSimulatedSource()
        {
            var mock = Object.FindAnyObjectByType<MockStressSource>(FindObjectsInactive.Include);
            var bridge = Object.FindAnyObjectByType<WebSocketStressSource>(FindObjectsInactive.Include);

            if (mock != null)
            {
                mock.enabled = true;
                if (stressDirector != null)
                {
                    var field = stressDirector.GetType()
                        .GetField("source", System.Reflection.BindingFlags.Instance
                                           | System.Reflection.BindingFlags.Public
                                           | System.Reflection.BindingFlags.NonPublic);
                    if (field != null)
                    {
                        field.SetValue(stressDirector, mock);
                    }
                }
            }

            if (bridge != null)
            {
                bridge.gameObject.SetActive(false);
            }

            Debug.Log("[PaperCoffin] 凡人之路·使用模拟压力源：校准改走 Mock 信号。");
            StartAttempt(1);
        }

        // ── 开场可见性 ────────────────────────────────────────────────────────

        /// <summary>
        /// 运行时自建一层高对比度校准屏。
        ///
        /// 为什么必须这样做：场景里原本只有「全屏纯黑 + 居中的灰环 + 底部 30px 的 0.54 灰字」，
        /// 在 1600×900 窗口下看起来就是一个黑屏加载页，玩家反馈「没看到静息校准界面」。
        /// 这里不依赖场景手工接线，自建 Canvas（1920×1080 参考分辨率）压在最上层：
        /// 大标题、阶段与倒计时、进度条、信号状态，并把原有 TMP 文本提亮放大。
        /// 采样期仍是零输入（raycastTarget 全关），不改变采样逻辑与时长。
        /// </summary>
        private void BuildVisibleScreen()
        {
            var go = new GameObject("BaselineCalibrationScreen", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var root = go.GetComponent<RectTransform>();
            var amber = new Color(1f, 0.82f, 0.56f, 1f);

            // 场景里那块 70% 宽 × 45% 高的深灰「祭坛」矩形，与自建横幅叠在一起
            // 形成一个突兀的灰色方框；这里直接停用它的 Image，改为纯黑底 + 一条细分隔线。
            if (statusText != null && statusText.transform.parent != null)
            {
                var altar = statusText.transform.parent.Find("Altar");
                if (altar != null)
                {
                    var altarImage = altar.GetComponent<Image>();
                    if (altarImage != null) altarImage.enabled = false;
                }
            }

            // 字号层级：56 标题 > 40 阶段 > 26 副标题 ≈ 24 状态 > 22 兜底。
            // 顶部暗红横幅：黑底上给出明确的「开场在测什么」。
            MakePanel("TitleBanner", root, new Color(0.12f, 0.03f, 0.025f, 0.96f),
                new Vector2(0f, 0.88f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            MakeText("Title", root, "静 息 基 线 校 准", 56f, amber,
                new Vector2(0.05f, 0.928f), new Vector2(0.95f, 0.995f),
                Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            MakeText("Subtitle", root, "开场必测 · 约 30 秒 · 请保持安静、不要操作", 26f,
                new Color(0.92f, 0.88f, 0.82f, 1f),
                new Vector2(0.05f, 0.884f), new Vector2(0.95f, 0.928f),
                Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);

            progressTrack = MakePanel("ProgressTrack", root, new Color(0.30f, 0.26f, 0.22f, 0.95f),
                new Vector2(0.18f, 0.862f), new Vector2(0.82f, 0.874f), Vector2.zero, Vector2.zero);
            progressFill = MakePanel("ProgressFill", progressTrack, amber,
                Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            // 阶段大字移到光环**上方**（光环占 0.35~0.65），不再压在中间挡住环。
            screenPhase = MakeText("PhaseHeadline", root, "① 静息测量", 40f,
                new Color(1f, 0.97f, 0.90f, 1f),
                new Vector2(0.05f, 0.700f), new Vector2(0.95f, 0.790f),
                Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);

            MakePanel("BottomRule", root, new Color(0.55f, 0.36f, 0.20f, 0.42f),
                new Vector2(0.12f, 0.200f), new Vector2(0.88f, 0.202f), Vector2.zero, Vector2.zero);
            screenHint = MakeText("FallbackHint", root,
                "无脑环设备？按 [1] 跳过校准（纯鼠标）  ·  按 [2] 使用模拟压力源", 22f,
                new Color(0.72f, 0.69f, 0.64f, 1f),
                new Vector2(0.05f, 0.012f), new Vector2(0.95f, 0.052f),
                Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);

            // 原场景文本保留（文案与自检都读它），改成拉伸锚点落在底部细线之上，
            // 不再是一个 1700×190 的居中大块，也不会与阶段大字重叠。
            if (statusText != null)
            {
                statusText.color = new Color(0.94f, 0.92f, 0.88f, 1f);
                statusText.fontSize = 24f;
                statusText.alignment = TextAlignmentOptions.Center;
                var rt = statusText.rectTransform;
                rt.anchorMin = new Vector2(0.08f, 0.058f);
                rt.anchorMax = new Vector2(0.92f, 0.190f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            Debug.Log("[PaperCoffin] CALIB_SCREEN=OK 开场校准屏已重构（去灰框/统一字号/阶段不挡中央）。");
        }

        private static RectTransform MakePanel(string name, Transform parent, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            SetRect(rt, anchorMin, anchorMax, offsetMin, offsetMax);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        private static TMP_Text MakeText(string name, Transform parent, string content,
            float fontSize, Color color, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, offsetMin, offsetMax);
            var text = go.GetComponent<TextMeshProUGUI>();
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null) text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        /// <summary>每帧刷新进度条与大号阶段/倒计时；完成态文案由 Succeed / Skip 写入。</summary>
        private void RefreshVisibleScreen()
        {
            float k = Mathf.Clamp01(elapsed / Mathf.Max(1f, sampleDuration));
            if (progressFill != null)
            {
                progressFill.anchorMax = new Vector2(k, 1f);
                progressFill.offsetMin = Vector2.zero;
                progressFill.offsetMax = Vector2.zero;
            }

            if (screenPhase == null) return;

            if (state == State.Sampling)
            {
                // 服务冷启动 / 头环预热期：此刻 30 秒窗口还没开始，不要显示误导性的倒计时。
                if (waitingForSignal)
                {
                    screenPhase.text = string.Format(CultureInfo.InvariantCulture,
                        "等待脑环信号就绪 · 已等待 {0:F0}s", signalWaitSeconds);
                    return;
                }

                float remain = phase == Phase.Rest
                    ? Mathf.Max(0f, RestDuration - elapsed)
                    : Mathf.Max(0f, Mathf.Max(1f, sampleDuration) - elapsed);
                screenPhase.text = string.Format(CultureInfo.InvariantCulture,
                    "{0}    {1:F0} s",
                    phase == Phase.Rest ? "① 静息测量 · 保持不动" : "② 深呼吸引导 · 跟着光环",
                    remain);
            }
            else if (state == State.WaitingForRetry)
            {
                screenPhase.text = "信号不稳 · 点击任意位置重新采集";
            }

            if (screenHint != null)
            {
                screenHint.enabled = state == State.Sampling || state == State.WaitingForRetry;
            }
        }

        // ── 采样 ──────────────────────────────────────────────────────────────

        private void TickSampling(float dt)
        {
            // 只有接收器的原始 fear_probability 才能用于个体基线；Mock 的演示曲线不算数。
            float probability;
            bool live = TryReadLiveProbability(out probability);

            // 游戏自动拉起的服务 / 头环需要数秒暖机。实机日志里静息段前 8 秒全是
            // UNKNOWN，导致 rest=4.0s 未达 5s 门槛，而深呼吸段其实采到 2948 帧有效概率，
            // 最后却显示「未采到信号」。所以首帧真实概率到达前不推进 30 秒窗口，
            // 等待时间也不计入信号丢失容忍；等待期玩家仍可按 [1]/[2] 走兜底。
            if (waitingForSignal)
            {
                signalWaitSeconds += dt;
                if (live)
                {
                    waitingForSignal = false;
                    lastLiveSignalTime = Time.unscaledTime;
                    Debug.Log("[PaperCoffin] CALIB_SIGNAL=READY 等待 " + signalWaitSeconds.ToString("F1") +
                              "s 后收到首帧实时概率，开始 30s 正式采样。");
                    statusRefresh = 0f;
                    RefreshSamplingStatus();
                    return;
                }
                if (signalWaitSeconds >= Mathf.Max(1f, signalReadyTimeout))
                {
                    signalWaitReason = "等待脑环实时信号超时（" + signalWaitSeconds.ToString("F0") + "s） · " + DiagnoseSignal();
                    waitingForSignal = false;
                    Succeed(); // 没样本就沿用默认阈值，不把玩家卡在等待界面
                }
                return;
            }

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

            if (live)
            {
                lastLiveSignalTime = Time.unscaledTime;
                if (phase == Phase.Rest)
                {
                    restProbabilities.Add(probability);
                    restSum += probability * dt;
                    restSumSq += probability * probability * dt;
                    restSeconds += dt;
                }
                else
                {
                    breathProbabilities.Add(probability);
                    breathSeconds += dt;
                }
            }

            if (lostSeconds >= Mathf.Max(0.1f, signalLossTolerance))
            {
                FailAttempt();
                return;
            }

            if (phase == Phase.Rest && elapsed >= RestDuration)
            {
                EnterBreathing();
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

        /// <summary>从实时接收器读原始概率；无接收器 / UNKNOWN 时返回 false。</summary>
        private bool TryReadLiveProbability(out float probability)
        {
            probability = 0f;
            if (athenaReceiver == null) return false;
            var reading = athenaReceiver.Current;
            if (reading.State == FearState.UNKNOWN || !reading.Probability.HasValue) return false;
            probability = Mathf.Clamp01(reading.Probability.Value);
            return true;
        }

        private void EnterBreathing()
        {
            phase = Phase.Breathing;
            ringTime = 0f; // 让吸气顶点与提示文案对齐
            statusRefresh = 0f;
            RefreshSamplingStatus();

            Debug.Log("[PaperCoffin] 校准进入深呼吸引导段；静息累计 " + restSeconds.ToString("F1") + " 秒。");
        }

        /// <summary>采样期可见反馈：阶段、倒计时、以及「这次到底有没有实时脑环信号」。</summary>
        private void RefreshSamplingStatus()
        {
            if (statusText == null) return;

            if (waitingForSignal)
            {
                statusText.text = AppendFanrenHint(
                    "正在等待脑环实时信号\n服务冷启动 / 头环预热通常需要几秒，请保持佩戴、无需操作\n" +
                    string.Format(CultureInfo.InvariantCulture, "已等待 {0:F0}s（最长 {1:F0}s）\n",
                        signalWaitSeconds, Mathf.Max(1f, signalReadyTimeout)) +
                    SignalLine());
                return;
            }

            var baseText = phase == Phase.Rest ? samplingText : breathingText;
            statusText.text = AppendFanrenHint(baseText + "\n" + PhaseProgress() + "\n" + SignalLine());
        }

        private string PhaseProgress()
        {
            var total = Mathf.Max(1f, sampleDuration);
            return phase == Phase.Rest
                ? string.Format(CultureInfo.InvariantCulture,
                    "① 静息测量 {0:F0}s / {1:F0}s（保持不动）", elapsed, RestDuration)
                : string.Format(CultureInfo.InvariantCulture,
                    "② 深呼吸引导 {0:F0}s / {1:F0}s（跟着光环）",
                    Mathf.Max(0f, elapsed - RestDuration), Mathf.Max(1f, total - RestDuration));
        }

        private string SignalLine()
        {
            float p;
            if (TryReadLiveProbability(out p))
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "脑环实时信号：已接入 · 当前概率 {0:F3}", p);
            }

            // LSL 偶发丢一个样本会触发冻结模型的 timestamp_discontinuity，
            // 服务端短暂输出 UNKNOWN。只要 2 秒内读到过有效值，就按「已接入、
            // 信号短暂波动」显示，避免界面在采集中途闪出「未接入」吓到玩家。
            // 注意：这里只放宽文字，TickSampling 的落档判定仍逐帧用真实概率。
            if (Time.unscaledTime - lastLiveSignalTime <= Mathf.Max(0f, signalDisplayGrace))
            {
                return "脑环实时信号：已接入 · 短暂波动，正在恢复";
            }

            return "脑环实时信号：未接入 · " + DiagnoseSignal();
        }

        /// <summary>
        /// 把接收器的拒绝原因翻译成玩家能照做的提示。
        /// 以前一律写「未接入」，真头环连着但服务跑在 --demo 时也被发布版按
        /// mode_not_allowed 拒掉，玩家完全看不出到底哪里没接上。
        /// </summary>
        private string DiagnoseSignal()
        {
            var reason = athenaReceiver != null ? athenaReceiver.Current.UnknownReason : "no_receiver";
            switch (reason)
            {
                case "mode_not_allowed":
                    return "发布版拒绝了演示/回放数据 · 需要真头环服务（mode=device），本次沿用 0.450";
                case "not_connected":
                case "service_disconnected":
                case "service_timeout":
                    return "脑机服务未响应 · 游戏已尝试自动启动，请确认头环与 Xmuse Direct 的 LSL outlet 已开启（本次沿用 0.450）";
                case "invalid_endpoint":
                    return "接收端地址配置有误 · 检查 AthenaReceiver.endpoint（本次沿用 0.450）";
                case "waiting_for_device":
                case "connecting":
                case "warmup":
                case "stale_window":
                case "stream_timeout":
                case "malformed_batch":
                    return "服务已启动、正在等待头环数据流 · 保持佩戴不动（本次可能沿用 0.450）";
                case "signal_quality":
                    return "头环信号质量未通过检测 · 请调整佩戴与电极接触后重开游戏（本次沿用 0.450）";
                case "timestamp_discontinuity":
                    return "头环数据偶发丢点 · 请保持佩戴稳定后重开游戏（本次可能沿用 0.450）";
                case "no_receiver":
                    return "校准场景缺少脑电接收器 · 本次不会生成个体阈值（沿用 0.450）";
                default:
                    return "本次不会生成个体阈值（沿用 0.450）· 原因：" + reason;
            }
        }

        private void StartAttempt(int number)
        {
            attempt = number;
            elapsed = 0f;
            lostSeconds = 0f;
            sumStressSeconds = 0f;
            sampledSeconds = 0f;
            restSum = 0f;
            restSumSq = 0f;
            restSeconds = 0f;
            breathSeconds = 0f;
            ringTime = 0f;
            statusRefresh = 0f;
            lastLiveSignalTime = -999f;
            waitingForSignal = true;
            signalWaitSeconds = 0f;
            signalWaitReason = "";
            restProbabilities.Clear();
            breathProbabilities.Clear();
            phase = Phase.Rest;
            state = State.Sampling;

            RefreshSamplingStatus();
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
                statusText.text = AppendFanrenHint(retryText);
            }
        }

        /// <summary>在采样 / 重试文案后追加凡人之路提示，引导无设备玩家。</summary>
        private static string AppendFanrenHint(string baseText)
        {
            // 兜底提示已由开场校准屏单独一行大字呈现（screenHint），
            // 不再往 statusText 里追加两行，避免底部文字叠在一起看不清。
            return baseText;
        }

        private void Succeed()
        {
            string calibFailure = "";

            // 旧口径：全窗口时间加权平均（压力域 0-100），供 DebugOverlay 显示。
            var legacyBaseline = sampledSeconds > 0.01f ? sumStressSeconds / sampledSeconds : stressDirector.Stress;

            if (athenaReceiver != null && restSeconds >= Mathf.Max(0.1f, minRestSeconds)
                && breathProbabilities.Count >= Mathf.Max(1, minBreathSamples))
            {
                var restMean = restSum / Mathf.Max(0.01f, restSeconds);
                var variance = restSumSq / Mathf.Max(0.01f, restSeconds) - restMean * restMean;
                var restStd = Mathf.Sqrt(Mathf.Max(0f, variance));

                breathProbabilities.Sort();
                var last = breathProbabilities.Count - 1;
                var p95Index = Mathf.Clamp(Mathf.CeilToInt(breathProbabilities.Count * 0.95f) - 1, 0, last);
                FearBaselineProfile.SetProfile(restMean, restStd,
                    breathProbabilities[p95Index], breathProbabilities[last],
                    restSeconds, breathSeconds, restProbabilities.Count, breathProbabilities.Count);

                // SessionClock 仍用 0-100 口径，改成真正的静息概率均值而非 Mock 曲线均值。
                SessionClock.SetBaseline(restMean * 100f);
            }
            else
            {
                // 没接到实时概率（凡人之路 / 模拟源）：不造虚假档案，退回服务原阈值。
                FearBaselineProfile.Clear();
                SessionClock.SetBaseline(legacyBaseline);
                var samples = restProbabilities.Count + breathProbabilities.Count;
                // 以前一律写「没采到信号 + reason=接收器当前原因」，真头环其实采到
                // 2948 帧、只是静息秒数差 1 秒时，reason 是空字符串，界面就显示「原因：」。
                // 现在按实际采样结果给出可判断的原因。
                if (!string.IsNullOrEmpty(signalWaitReason))
                {
                    calibFailure = signalWaitReason;
                }
                else if (samples > 0)
                {
                    calibFailure = string.Format(CultureInfo.InvariantCulture,
                        "收到 {0} 帧实时概率，但静息有效时长仅 {1:F1}s（需 ≥{2:F1}s）、深呼吸 {3} 帧（需 ≥{4}）",
                        samples, restSeconds, Mathf.Max(0.1f, minRestSeconds),
                        breathProbabilities.Count, Mathf.Max(1, minBreathSamples));
                }
                else
                {
                    calibFailure = DiagnoseSignal();
                }
                Debug.Log("[PaperCoffin] CALIB_BASELINE=SKIP " + calibFailure +
                          "；旧口径静息基线 " + legacyBaseline.ToString("0.0") +
                          "；receiverReason=" + (athenaReceiver != null ? athenaReceiver.Current.UnknownReason : "no_receiver") +
                          "；rest=" + restSeconds.ToString("F1") + "s breath=" + breathProbabilities.Count + "帧。");
            }

            state = State.Done;

            if (statusText != null)
            {
                // 结果必须写实：真落了档案才显示个体阈值，没采到实时信号就明说没应用。
                // 之前一律显示「基线已记录」，是「怎么没看到」的直接原因之一。
                statusText.text = FearBaselineProfile.HasProfile
                    ? string.Format(CultureInfo.InvariantCulture,
                        "{5}（已应用到本局）\n静息 {0:F3}±{1:F3} · 深呼吸波动上限 {2:F3}\n紧张阈值 {3:F3} · 需持续 {4:F1}s 才判紧张",
                        FearBaselineProfile.RestMean, FearBaselineProfile.RestStd,
                        FearBaselineProfile.BreathP95, FearBaselineProfile.Onset,
                        FearBaselineProfile.HoldSeconds, doneText)
                    : calibFailure + "\n本局未应用个体静息基线，沿用默认阈值 0.450";
            }

            if (screenPhase != null)
            {
                screenPhase.text = FearBaselineProfile.HasProfile
                    ? "校准完成 · 个体紧张阈值已生效"
                    : "校准完成 · 沿用默认阈值 0.450";
            }

            Debug.Log("[PaperCoffin] 校准完成；" + FearBaselineProfile.Summary());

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

            // 静息段环保持静止（只有文字引导），进入深呼吸段才开始 6 秒一次收放。
            if (!IsSampling || phase != Phase.Breathing)
            {
                breathRing.localScale = new Vector3(ringMaxScale, ringMaxScale, 1f);
                return;
            }

            var period = Mathf.Max(0.1f, ringPeriod);
            ringTime += dt;

            var phaseValue = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * Mathf.Repeat(ringTime, period) / period);
            var scale = Mathf.SmoothStep(ringMaxScale, ringMinScale, phaseValue);

            breathRing.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
