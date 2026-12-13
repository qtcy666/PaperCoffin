using PaperCoffin.EEG;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 压力数据源仲裁：决定 <see cref="StressDirector"/> 到底消费「真实检测信号」还是演示 Mock。
    ///
    /// 修复的问题：场景里 StressDirector.source 静态指向 MockStressSource（mode=Rising，
    /// 60 秒 20→88→20），且 <see cref="GameModeSettings"/> 只控制扫描/点击，从不切数据源。
    /// 因此即使 Athena 服务连上、玩家选了「两者辅助」，压力值仍是演示曲线，只叠了
    /// 一个二值的 0/0.35 EEG 贡献。
    ///
    /// 仲裁规则：
    ///   ① 模式意图来自 <see cref="GameModeSettings.PrefersLiveSignal"/>（两者辅助 / 二者混合）。
    ///   ② 实时源连续可用 acquireSeconds 后才接管，避免预热抖动来回切。
    ///   ③ 一旦接管就是「粘性」的：信号中断时保持实时源，由 StressDirector 按
    ///      fallbackStress 平滑回落并显示降级提示，**绝不退回演示曲线**。
    ///   ④ 只有玩家显式切回「纯鼠标」时才退回 Mock（走凡人之路），且需重新 Connect。
    ///
    /// 不改 Stress / EegFearContribution / 玩法规则；只改 StressDirector 的接线。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("PaperCoffin/EEG/Stress Source Arbiter")]
    public sealed class StressSourceArbiter : MonoBehaviour
    {
        [Header("注入（由 Paper Coffin → EEG → 安装实时脑电源 自动接线）")]
        [SerializeField] private StressDirector director;
        [SerializeField] private AthenaStressSource live;
        [SerializeField] private MockStressSource mock;
        [SerializeField] private WebSocketStressSource bridge;

        [Header("仲裁")]
        [Tooltip("实时源连续可用多久才接管（秒）")]
        [SerializeField] private float acquireSeconds = 0.6f;
        [Tooltip("是否只在二者混合模式才接管")]
        [SerializeField] private bool requireEegMode = true;

        private float acquireTimer;
        private bool liveMode;

        /// <summary>当前是否处于实时信号驱动。</summary>
        public bool IsLive => liveMode;

        /// <summary>当前实际数据源名，调试与证据链用。</summary>
        public string ActiveSourceName => director != null && director.Source != null
            ? director.Source.GetType().Name : "null";

        /// <summary>一句话说明当前为什么是这个源。</summary>
        public string Reason
        {
            get
            {
                if (liveMode)
                    return live != null && live.HasLiveSignal
                        ? "实时脑机概率驱动"
                        : "实时信号不可用，按兜底回落（不回演示曲线）";
                if (requireEegMode && !GameModeSettings.PrefersLiveSignal)
                    return "当前为纯鼠标模式 / 未接脑环";
                return live != null && live.HasLiveSignal
                    ? "实时信号接管中"
                    : "未检测到实时信号，暂用模拟源";
            }
        }

        private void Awake()
        {
            if (director == null) director = FindFirstObjectByType<StressDirector>();
            if (live == null) live = FindFirstObjectByType<AthenaStressSource>(FindObjectsInactive.Include);
            if (mock == null) mock = FindFirstObjectByType<MockStressSource>(FindObjectsInactive.Include);
            if (bridge == null) bridge = FindFirstObjectByType<WebSocketStressSource>(FindObjectsInactive.Include);

            if (director == null || live == null)
            {
                Debug.LogError("[EEG] StressSourceArbiter 缺 StressDirector / AthenaStressSource，仲裁停用。", this);
                enabled = false;
                return;
            }

            // 场景重进 / 域重载后从实际接线恢复状态，不盲目宣称已在实时模式。
            liveMode = director.Source == live;
        }

        private void Update()
        {
            if (director == null || live == null) return;

            bool wantsLive = !requireEegMode || GameModeSettings.PrefersLiveSignal;
            bool liveOk = live.HasLiveSignal;

            if (!liveMode)
            {
                if (!wantsLive || !liveOk)
                {
                    acquireTimer = 0f;
                    return;
                }

                acquireTimer += Time.unscaledDeltaTime;
                if (acquireTimer < Mathf.Max(0f, acquireSeconds)) return;
                SwitchToLive();
            }
            else if (!wantsLive)
            {
                // 玩家显式切回纯鼠标：按凡人之路放回模拟源。
                SwitchToMock();
            }
            // liveMode && !liveOk 时什么也不做：粘性保持，交给兜底与降级提示。
        }

        private void SwitchToLive()
        {
            acquireTimer = 0f;
            if (mock != null)
            {
                mock.Disconnect();
                mock.enabled = false;
            }
            if (bridge != null && bridge.gameObject.activeSelf)
                bridge.gameObject.SetActive(false);

            director.SetSource(live);
            liveMode = true;
            Debug.Log("[EEG] 数据源仲裁：已接管为实时脑机信号，Mock 演示曲线停用。");
        }

        private void SwitchToMock()
        {
            if (mock == null) return;
            mock.gameObject.SetActive(true);
            mock.enabled = true;
            // 组件被禁用时基类 OnDisable 会 Disconnect，重开必须显式 Connect，否则永远无信号。
            mock.Connect();
            director.SetSource(mock);
            liveMode = false;
            acquireTimer = 0f;
            Debug.Log("[EEG] 数据源仲裁：切回模拟源（纯鼠标 / 凡人之路）。");
        }
    }
}
