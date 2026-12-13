using PaperCoffin.EEG;
using PaperCoffin.Game.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 演示用「一键注入标准恐惧脑电信号」（F8）。
    ///
    /// 为什么需要：制作者本人很难真的害怕，录演示视频时真实脑电不会越过高个体阈值
    /// （校准后 onset 抬到呼吸波动带之上，0.4~0.6 的日常波动不会触发恐惧反馈）。
    /// 本组件只把一段预设概率曲线写进 <see cref="AthenaReceiver"/> 的演示覆盖层，
    /// 下游 AthenaStressSource / AthenaFearBinding / 氛围 / 音频 / 跳脸 / 对峙表现
    /// 全部照原链路消费，不硬改任何画面参数。冻结模型、服务、阈值判定都不动。
    ///
    /// 曲线（默认 3 + 15 + 4 = 22 秒）：
    ///   ① 0.30 → 0.98 平滑上升（3s）；
    ///   ② 0.94 ± 小幅波动保持（15s），高于个体阈值上限 0.80，任何校准结果都能触发；
    ///   ③ 0.98 → 0.30 平滑回落（4s），压力按既有低通自然退场。
    ///
    /// 再按一次 F8 可提前停止；播放到头自动停止。屏幕横幅始终标注「演示注入」，
    /// 防止把合成信号误当真实脑机取证。校准场景禁用，避免污染个体基线档案。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DemoFearInjector : MonoBehaviour
    {
        private const string CalibrationScene = "Calibration";

        public static DemoFearInjector Instance { get; private set; }

        [Header("触发")]
        [SerializeField] private KeyCode injectKey = KeyCode.F8;

        [Header("标准曲线（秒）")]
        [SerializeField] private float rampSeconds = 3f;
        [SerializeField] private float holdSeconds = 15f;
        [SerializeField] private float releaseSeconds = 4f;

        [Header("概率（0-1）")]
        [SerializeField] private float baseProbability = 0.30f;
        [SerializeField] private float peakProbability = 0.98f;
        [SerializeField] private float holdProbability = 0.94f;

        private AthenaReceiver receiver;
        private bool injecting;
        private float elapsed;
        private float currentProbability;
        private GameObject bannerRoot;
        private TMP_Text bannerText;

        private float TotalSeconds => Mathf.Max(1f, rampSeconds) + Mathf.Max(1f, holdSeconds)
                                     + Mathf.Max(0.5f, releaseSeconds);
        private float Ramp => Mathf.Max(1f, rampSeconds);
        private float Hold => Mathf.Max(1f, holdSeconds);
        private float Release => Mathf.Max(0.5f, releaseSeconds);

        public bool IsInjecting => injecting;
        public float Elapsed => elapsed;
        public float CurrentProbability => currentProbability;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("[DemoFearInjector]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<DemoFearInjector>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (injecting) StopInjection();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Input.GetKeyDown(injectKey))
            {
                if (injecting) StopInjection();
                else StartInjection();
            }

            if (!injecting) return;

            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= TotalSeconds)
            {
                StopInjection();
                return;
            }

            currentProbability = Curve(elapsed);
            var state = currentProbability >= FearBaselineProfile.ServiceThreshold
                ? FearState.FEAR : FearState.NON_FEAR;
            if (receiver != null) receiver.SetDemoOverride(state, currentProbability);
            RefreshBanner();
        }

        /// <summary>按 F8 或测试直接调用，开始一段标准恐惧信号注入。</summary>
        public void StartInjection()
        {
            if (injecting) return;
            if (SceneManager.GetActiveScene().name == CalibrationScene)
            {
                Debug.LogWarning("[DemoFear] 校准场景禁用注入，避免把演示数据写进个体档案。");
                return;
            }

            receiver = FindFirstObjectByType<AthenaReceiver>();
            if (receiver == null)
            {
                Debug.LogWarning("[DemoFear] 当前场景没有 AthenaReceiver，注入取消。");
                return;
            }

            injecting = true;
            elapsed = 0f;
            currentProbability = baseProbability;
            receiver.SetDemoOverride(FearState.NON_FEAR, baseProbability);
            ShowBanner();
            Debug.Log("[DemoFear] INJECT_START key=" + injectKey + " total=" + TotalSeconds.ToString("F1") +
                      "s peak=" + peakProbability.ToString("F2") +
                      " · 合成演示数据，不可用于真实脑机取证。");
        }

        /// <summary>提前停止；真实脑机帧在下一帧自然接管。</summary>
        public void StopInjection()
        {
            if (!injecting) return;
            injecting = false;
            elapsed = 0f;
            currentProbability = 0f;
            if (receiver != null)
            {
                receiver.ClearDemoOverride();
                receiver = null;
            }
            HideBanner();
            Debug.Log("[DemoFear] INJECT_STOP 演示注入结束。");
        }

        private float Curve(float t)
        {
            if (t < Ramp)
                return Mathf.SmoothStep(baseProbability, peakProbability, Mathf.Clamp01(t / Ramp));

            if (t < Ramp + Hold)
            {
                var local = t - Ramp;
                var wave = 0.035f * Mathf.Sin(local * 2.7f) + 0.015f * Mathf.Sin(local * 8.1f);
                return Mathf.Clamp(holdProbability + wave, 0.88f, 0.995f);
            }

            var k = Mathf.Clamp01((t - Ramp - Hold) / Release);
            return Mathf.SmoothStep(peakProbability, baseProbability, k);
        }

        // ── 演示横幅（Release 也可见，与基线提示错开高度避免叠字）──────────────

        private void ShowBanner()
        {
            HideBanner();

            var go = new GameObject("[DemoFearBanner]", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var root = go.GetComponent<RectTransform>();
            var panel = new GameObject("Panel", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            panel.transform.SetParent(root, false);
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.12f, 0.80f);
            panelRect.anchorMax = new Vector2(0.88f, 0.865f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            var image = panel.GetComponent<Image>();
            image.color = new Color(0.18f, 0.02f, 0.02f, 0.92f);
            image.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(root, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0.12f, 0.80f);
            textRect.anchorMax = new Vector2(0.88f, 0.865f);
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            bannerText = textGo.GetComponent<TextMeshProUGUI>();
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null) bannerText.font = font;
            bannerText.fontSize = 30f;
            bannerText.color = new Color(1f, 0.86f, 0.72f, 1f);
            bannerText.alignment = TextAlignmentOptions.Center;
            bannerText.textWrappingMode = TextWrappingModes.NoWrap;
            bannerText.raycastTarget = false;

            bannerRoot = go;
            RefreshBanner();
        }

        private void RefreshBanner()
        {
            if (bannerText == null) return;
            bannerText.text = string.Format(
                "演示注入 · 标准恐惧脑电信号   p={0:F2}   F8 停止 · 剩余 {1:F0}s",
                currentProbability, Mathf.Max(0f, TotalSeconds - elapsed));
        }

        private void HideBanner()
        {
            if (bannerRoot != null) Destroy(bannerRoot);
            bannerRoot = null;
            bannerText = null;
        }
    }
}
