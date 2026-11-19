using PaperCoffin.EEG;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 D｜降级提示条：屏幕最上方一条 40px 高的细带，
    /// 半透明黑底 + 白字「EEG 信号中断 · 已切换模拟模式」。
    ///
    /// 三条硬约束：
    /// ① 不弹窗、不暂停、不遮挡热点（整条 <c>raycastTarget = false</c>，点击穿透到场景）；
    /// ② 0.4 秒 <c>Mathf.Lerp</c> 淡入淡出，恢复后停留 3 秒再淡出；
    /// ③ **Mock 模式全程不出现**——判据是来源的**类型**而不是文本，
    ///    所以把 Mock 换成真硬件后不会出现「文本没改导致误判」的问题。
    ///
    /// 关于时序口径：<c>.NET/Unity</c> 侧的断连判定由 EEG 包的 <c>staleAfterSeconds</c>（1.5s）负责，
    /// 本组件在此基础上再要求持续 <see cref="disconnectThreshold"/> 秒（1.0s），
    /// 也就是桥接进程挂掉后约 2.5 秒看到提示条。要更快就把 <c>staleAfterSeconds</c> 调小。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DegradedBanner : MonoBehaviour, IDegradedBanner
    {
        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("提示条容器。留空则用本对象自身的 RectTransform")]
        [SerializeField]
        private RectTransform bar;

        [Tooltip("整条的透明度控制。留空则尝试从自身取")]
        [SerializeField]
        private CanvasGroup group;

        [Header("时序（秒）")]
        [Tooltip("断连持续这么久才提示")]
        [SerializeField]
        private float disconnectThreshold = 1f;

        [Tooltip("恢复后持续这么久才淡出")]
        [SerializeField]
        private float recoverHold = 3f;

        [Tooltip("淡入淡出时长")]
        [SerializeField]
        private float fadeDuration = 0.4f;

        [Header("外观口径")]
        [Tooltip("提示条高度（像素），数值即验收口径")]
        [SerializeField]
        private float barHeight = 40f;

        private bool externalRequest;
        private bool autoRequest;
        private bool requested;
        private float disconnectedSeconds;
        private float connectedSeconds;
        private float visible01;
        private bool warnedNoSource;

        /// <summary>当前是否可见（逻辑值，不是 alpha）。</summary>
        public bool IsVisible
        {
            get { return requested; }
        }

        /// <summary>当前透明度 0-1，供调试层读取。</summary>
        public float Visible01
        {
            get { return visible01; }
        }

        private void Awake()
        {
            if (bar == null)
            {
                bar = transform as RectTransform;
            }

            if (group == null)
            {
                group = GetComponent<CanvasGroup>();
            }

            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] DegradedBanner 未注入 StressDirector，提示条关闭。", this);
                enabled = false;
                return;
            }

            if (group == null)
            {
                Debug.LogError("[PaperCoffin] DegradedBanner 需要 CanvasGroup 才能做 0.4 秒淡入淡出，提示条关闭。", this);
                enabled = false;
                return;
            }

            if (bar != null && !Mathf.Approximately(bar.sizeDelta.y, barHeight))
            {
                bar.sizeDelta = new Vector2(bar.sizeDelta.x, barHeight);
            }

            // 不遮挡热点：本条及其所有子图形一律不接收点击。
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            {
                graphic.raycastTarget = false;
            }

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var label = GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.raycastTarget = false;
            }
        }

        /// <summary>外部强制开关。正常路径由断连检测驱动；Mock 模式下本条被完全抑制。</summary>
        public void SetVisible(bool visible)
        {
            externalRequest = visible;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            var suppressed = IsSuppressed();

            if (suppressed)
            {
                disconnectedSeconds = 0f;
                connectedSeconds = 0f;
                autoRequest = false;
            }
            else if (stressDirector.IsConnected)
            {
                disconnectedSeconds = 0f;
                connectedSeconds += dt;

                if (connectedSeconds >= recoverHold)
                {
                    autoRequest = false;
                }
            }
            else
            {
                connectedSeconds = 0f;
                disconnectedSeconds += dt;

                if (disconnectedSeconds >= disconnectThreshold)
                {
                    autoRequest = true;
                }
            }

            requested = !suppressed && (autoRequest || externalRequest);

            visible01 = Mathf.MoveTowards(visible01, requested ? 1f : 0f, dt / Mathf.Max(0.01f, fadeDuration));
            group.alpha = visible01;
        }

        /// <summary>
        /// 是否抑制本条。两种情况下永不提示：
        /// ① 来源就是 Mock（模拟数据永远「连得上」，提示「信号中断」是假的）；
        /// ② 根本没有来源（连模拟数据都没有，提示「已切换模拟模式」同样是假的）。
        /// </summary>
        private bool IsSuppressed()
        {
            var source = stressDirector.Source;
            if (source == null)
            {
                if (!warnedNoSource)
                {
                    warnedNoSource = true;
                    Debug.LogWarning("[PaperCoffin] DegradedBanner 找不到压力来源，降级提示被抑制。", this);
                }

                return true;
            }

            return source is MockStressSource;
        }
    }
}
