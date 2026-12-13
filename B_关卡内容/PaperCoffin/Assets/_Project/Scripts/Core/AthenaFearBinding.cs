using System.Globalization;
using PaperCoffin.EEG;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 课程组 EEG 接入绑定：把 com.papercoffin.fear-system 的 AthenaReceiver 状态
    /// 接到本作既有的「压力联动氛围」（界面 B / T4.10，即策划 v3.1 中
    /// 「脑环连接时为真实脑波……暗角加深、血色晕染、心跳声起」那一项效果）。
    ///
    /// 接线路径：AthenaReceiver.StateChanged → 本脚本 → StressDirector.EegFearContribution
    ///           → Stress01 → AmbientController（[Managers] 上的 Vignette / Fog / Sky / Candle 全屏层）。
    /// 接收器、冻结模型、0.450 阈值、质量门、400ms 时效检查全部原样复用，本脚本不做二次阈值化。
    ///
    /// 三态语义：
    ///   FEAR      → 置 EegFearContribution，启用/增强 EEG 对氛围的贡献；
    ///   NON_FEAR  → 归零，撤销 EEG 贡献（游戏原有压力贡献完全保留）；
    ///   UNKNOWN   → 归零，撤销 EEG 贡献；预热 warmup / 质量 signal_quality /
    ///               断流 service_timeout / 服务退出 service_disconnected /
    ///               接收器停用 receiver_disabled 等原因显示在调试信息里。
    ///
    /// 「按钮」：玩家原有的所有按钮与玩法保持原样，本脚本一个都不改。
    /// 另在开发构建里提供一个独立的调试按钮，切换一条蓝色边条（等价发布包
    /// BasicFearDemo 的 independent game stripe）。它由 buttonEffect 单独持有，
    /// EEG 任何状态都不会写它 —— 因此「按钮已开启 → EEG 从 FEAR 变 UNKNOWN」
    /// 时按钮贡献仍然生效，且 Console 证据行里 buttonEffect 保持 on。
    ///
    /// 生命周期：OnEnable 立即读 Current（不漏预热态）并订阅；OnDisable 退订并
    /// 立即复位自己的贡献。对象随 Mansion 场景卸载销毁，场景重进时新建唯一接收器，
    /// 不会保留对旧对象的订阅，也不会重复回调。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AthenaReceiver))]
    [AddComponentMenu("PaperCoffin/EEG/Athena Fear Binding")]
    public sealed class AthenaFearBinding : MonoBehaviour
    {
        /// <summary>Console 证据行的统一前缀，便于从 Unity 日志里抽取同一条消息的证据链。</summary>
        public const string EvidenceTag = "[Athena sample]";

        [Header("注入（由 Paper Coffin → EEG → 安装 Athena 绑定 自动接线）")]
        [SerializeField] private AthenaReceiver receiver;
        [SerializeField] private StressDirector stressDirector;
        [SerializeField] private AmbientController ambientController;
        [SerializeField] private Image vignetteLayer;
        [Tooltip("可选：数据源仲裁器，仅用于调试叠层显示当前压力值由谁驱动")]
        [SerializeField] private StressSourceArbiter sourceArbiter;

        [Header("EEG 贡献")]
        [Tooltip("FEAR 时叠加到 Stress01 的强度（0-1）。NON_FEAR / UNKNOWN 一律归零")]
        [Range(0f, 1f)] [SerializeField] private float fearContribution = 0.35f;

        [Tooltip("仅编辑器 / Development Build 显示调试信息与独立按钮；正式构建不受影响")]
        [SerializeField] private bool showDebugOverlay = true;

        // ── 运行时状态（只读暴露，供自检与证据链取值）──────────────────────
        private readonly FearTensionGate tensionGate = new FearTensionGate();
        private bool eegActive;
        private bool buttonEffect;          // 玩家按钮的独立贡献：EEG 永远不写
        private FearState state = FearState.UNKNOWN;
        private string unknownReason = "not_connected";
        private string sessionId = "";
        private long seq;
        private float? probability;
        private float lastVignetteAlpha = -1f;
        private float lastAmbientIntensity = -1f;
        private float lastBaseStress01;
        private int callbackCount;
        private string lastServiceUnknownReason = "";

        public FearState State => state;
        public string UnknownReason => unknownReason;
        public long Seq => seq;
        public string SessionId => sessionId;
        public float? Probability => probability;
        public bool EegActive => eegActive;
        public bool ButtonEffect => buttonEffect;
        public float LastVignetteAlpha => lastVignetteAlpha;
        public float LastAmbientIntensity => lastAmbientIntensity;
        public float LastBaseStress01 => lastBaseStress01;
        public int CallbackCount => callbackCount;
        /// <summary>最近一次「来自服务」的 UNKNOWN 原因（seq&gt;0），本地时效撤销不计入。</summary>
        public string LastServiceUnknownReason => lastServiceUnknownReason;
        public float EegContribution => stressDirector != null ? stressDirector.EegFearContribution : 0f;
        public float AmbientIntensity => ambientController != null ? ambientController.Intensity : -1f;

        private void Awake()
        {
            if (receiver == null) receiver = GetComponent<AthenaReceiver>();
            if (stressDirector == null) stressDirector = FindFirstObjectByType<StressDirector>();
            if (ambientController == null) ambientController = FindFirstObjectByType<AmbientController>();

            if (receiver == null || stressDirector == null)
            {
                Debug.LogError(EvidenceTag + " 缺少 AthenaReceiver / StressDirector，绑定停用。", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (receiver == null) return;

            // README：启用时先订阅主线程事件，再立即读取 Current；
            // 新订阅者能看到 not_connected / warmup 或当前状态。
            tensionGate.Reset();
            receiver.StateChanged += Apply;
            Apply(receiver.Current);
        }

        private void OnDisable()
        {
            if (receiver != null) receiver.StateChanged -= Apply;
            tensionGate.Reset();

            // README：停用绑定要解绑并立即复位自己的贡献。
            // 只清 EEG 那一份；游戏原有的 Stress / Mock 压力 / 玩家按钮一概不动。
            eegActive = false;
            if (stressDirector != null) stressDirector.EegFearContribution = 0f;
        }

        private void Apply(FearReading reading)
        {
            callbackCount++;
            state = reading.State;
            unknownReason = string.IsNullOrEmpty(reading.UnknownReason) ? "-" : reading.UnknownReason;
            sessionId = reading.SessionId;
            seq = reading.Sequence;
            probability = reading.Probability;
            if (reading.Sequence > 0 && reading.State == FearState.UNKNOWN)
                lastServiceUnknownReason = unknownReason;

            // 不把状态再次阈值化：接收器已按冻结模型 + 0.450 阈值 + 质量门判好。
            // 但已校准时还要过一道个体基线的持续门控，避免深呼吸被当成恐惧。
            UpdateContribution(0f);
            LogEvidence();
        }

        private void Update()
        {
            // README：状态不变时 StateChanged 不触发，持续显示概率要逐帧读 Current。
            if (receiver != null) probability = receiver.Current.Probability;
            UpdateContribution(Time.unscaledDeltaTime);
        }

        /// <summary>只有「服务判 FEAR」且「个体基线判定为持续紧张」时才叠加 EEG 贡献。</summary>
        private void UpdateContribution(float dt)
        {
            var stateFear = receiver != null && receiver.Current.State == FearState.FEAR;
            var sustained = FearBaselineProfile.HasProfile
                ? tensionGate.Evaluate(probability, dt)
                : stateFear;   // 未校准：完全沿用旧口径
            eegActive = stateFear && sustained;
            if (stressDirector != null)
                stressDirector.EegFearContribution = eegActive ? fearContribution : 0f;
        }

        private void LateUpdate()
        {
            // 在 AmbientController.Update 之后取实际画面属性，作为「实际游戏效果值」的证据。
            if (stressDirector != null) lastBaseStress01 = stressDirector.BaseStress01;
            if (ambientController != null) lastAmbientIntensity = ambientController.Intensity;
            if (vignetteLayer != null) lastVignetteAlpha = vignetteLayer.color.a;
        }

        /// <summary>
        /// 一条消息对应一行证据：seq → Unity 状态 → 实际游戏效果值 → 按钮状态 → 原有压力贡献。
        /// </summary>
        private void LogEvidence()
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "{0} session={1} seq={2} state={3} reason={4} p={5} eeg={6} contribution={7:F3} " +
                "baseStress01={8:F3} ambientIntensity={9:F3} vignetteAlpha={10:F3} buttonEffect={11} callbacks={12}",
                EvidenceTag,
                string.IsNullOrEmpty(sessionId) ? "-" : sessionId,
                seq,
                state,
                unknownReason,
                probability.HasValue ? probability.Value.ToString("F3", CultureInfo.InvariantCulture) : "null",
                eegActive ? "on" : "off",
                EegContribution,
                lastBaseStress01,
                lastAmbientIntensity,
                lastVignetteAlpha,
                buttonEffect ? "on" : "off",
                callbackCount));
        }

        /// <summary>切换玩家按钮的独立效果。自动化测试可直接调用以代替 IMGUI 点击。</summary>
        public void SetButtonEffect(bool on)
        {
            buttonEffect = on;
            LogEvidence();
        }

        /// <summary>供自检主动打一条当前证据行（不改变任何状态）。</summary>
        public void ForceLogEvidence()
        {
            LogEvidence();
        }

        private void OnGUI()
        {
            if (!showDebugOverlay) return;
            if (!(Application.isEditor || Debug.isDebugBuild)) return;

            // 玩家按钮贡献：与 EEG 完全独立，UNKNOWN 时仍然绘制。
            if (buttonEffect)
            {
                var savedColor = GUI.color;
                GUI.color = new Color(0.18f, 0.5f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(Screen.width - 40, 0, 40, Screen.height), Texture2D.whiteTexture);
                GUI.color = savedColor;
            }

            var p = probability.HasValue
                ? probability.Value.ToString("F3", CultureInfo.InvariantCulture)
                : "null";
            var reasonLine = state == FearState.UNKNOWN ? "  reason=" + unknownReason : string.Empty;
            var info = string.Format(CultureInfo.InvariantCulture,
                "Athena EEG  seq={0}  {1}{2}  p={3}\n" +
                "EEG contribution={4:F3}  baseStress01={5:F3}  ambientIntensity={6:F3}  vignetteAlpha={7:F3}\n" +
                "buttonEffect={8}  callbacks={9}  session={10}\n" +
                "数据源={11}  {12}\n" +
                "基线: {13}",
                seq, state, reasonLine, p, EegContribution, lastBaseStress01,
                lastAmbientIntensity, lastVignetteAlpha,
                buttonEffect ? "on" : "off", callbackCount,
                string.IsNullOrEmpty(sessionId) ? "-" : sessionId,
                sourceArbiter != null ? sourceArbiter.ActiveSourceName : "未安装仲裁器",
                sourceArbiter != null ? sourceArbiter.Reason : "-",
                FearBaselineProfile.Summary());

            GUI.Box(new Rect(16, 16, 500, 114), info);
            if (GUI.Button(new Rect(16, 134, 300, 30), "切换独立游戏效果（玩家按钮）"))
            {
                SetButtonEffect(!buttonEffect);
            }
        }
    }
}
