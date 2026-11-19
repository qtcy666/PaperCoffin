using PaperCoffin.EEG;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 B｜压力氛围灯（屏幕最上方全宽的一条垂直衰减辉光带）。
    ///
    /// 强度映射（数值即验收口径）：
    /// 高度 = <c>Mathf.Lerp(0.02, 0.22, stress01) × 屏高</c>；
    /// 颜色 = <c>Color.Lerp(#FFFFFF, #6E0B0B, stress01)</c>；
    /// 叠一层约 4 秒周期的正弦脉动，幅度很小，只让灯「呼吸」，不闪烁。
    ///
    /// 三条硬约束：不闪烁、不单帧跳变、延迟 &lt; 500ms。
    /// 所以这里用 <c>Mathf.SmoothDamp</c>（时间常数 0.22s，远小于 0.5s）而不是直接取值；
    /// 脉动是连续正弦，相位只推进不跳变。
    ///
    /// 数字一律不放在这里——数字只在 F1 调试层（见 <c>DebugOverlay</c>）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StressAmbientBar : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("压力值的唯一出口")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("全宽辉光带的 Image。贴图由脚本运行时生成，不需要资源")]
        [SerializeField]
        private Image barImage;

        [Tooltip("画布根，用于取屏高（CanvasScaler 生效时它不等于 Screen.height）")]
        [SerializeField]
        private RectTransform canvasRect;

        [Header("强度映射")]
        [Tooltip("最低高度占屏高的比例")]
        [SerializeField]
        private float minExtent = 0.02f;

        [Tooltip("最高高度占屏高的比例")]
        [SerializeField]
        private float maxExtent = 0.22f;

        [SerializeField]
        private Color calmColor = Color.white;

        [Tooltip("#6E0B0B")]
        [SerializeField]
        private Color panicColor = new Color(0.431f, 0.043f, 0.043f, 1f);

        [Tooltip("基础不透明度。贴图本身再叠一层垂直衰减")]
        [Range(0f, 1f)]
        [SerializeField]
        private float baseAlpha = 0.85f;

        [Header("时序")]
        [Tooltip("脉动周期（秒）")]
        [SerializeField]
        private float pulsePeriod = 4f;

        [Tooltip("脉动幅度（相对高度）")]
        [Range(0f, 0.3f)]
        [SerializeField]
        private float pulseAmount = 0.06f;

        [Tooltip("跟随时间常数（秒）。必须显著小于 0.5，否则「延迟 <500ms」验收不达标")]
        [SerializeField]
        private float followSmoothTime = 0.22f;

        private float displayed;
        private float dampVelocity;
        private float phase;
        private RectTransform barRect;
        private Sprite generatedSprite;

        /// <summary>当前显示强度（0-1，已阻尼）。供调试层读取。</summary>
        public float Displayed
        {
            get { return displayed; }
        }

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] StressAmbientBar 未注入 StressDirector，氛围灯关闭。", this);
                enabled = false;
                return;
            }

            barRect = barImage != null ? barImage.rectTransform : null;
            if (barRect == null)
            {
                Debug.LogError("[PaperCoffin] StressAmbientBar 未注入 barImage，氛围灯关闭。", this);
                enabled = false;
                return;
            }

            generatedSprite = ProceduralTextures.VerticalFalloff();
            barImage.sprite = generatedSprite;
            barImage.type = Image.Type.Simple;
            barImage.color = calmColor;
            barImage.raycastTarget = false; // 顶部那条不能挡住热点

            // 起始值直接对齐，避免第一帧从 0 涨上来时出现一次跳变。
            displayed = Mathf.Clamp01(stressDirector.Stress01);
            Apply(displayed, 1f);
        }

        private void OnDestroy()
        {
            ProceduralTextures.DestroySprite(generatedSprite);
            generatedSprite = null;
        }

        private void Update()
        {
            var target = Mathf.Clamp01(stressDirector.Stress01);
            displayed = Mathf.SmoothDamp(displayed, target, ref dampVelocity, followSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
            displayed = Mathf.Clamp01(displayed);

            phase += Time.unscaledDeltaTime * (Mathf.PI * 2f / Mathf.Max(0.01f, pulsePeriod));
            if (phase > Mathf.PI * 2f)
            {
                phase -= Mathf.PI * 2f;
            }

            Apply(displayed, 1f + Mathf.Sin(phase) * pulseAmount);
        }

        private void Apply(float intensity, float pulse)
        {
            if (barRect == null)
            {
                return;
            }

            var extent = Mathf.Lerp(minExtent, maxExtent, intensity);
            var height = Mathf.Max(1f, ScreenHeight() * extent * pulse);
            barRect.sizeDelta = new Vector2(barRect.sizeDelta.x, height);

            var colour = Color.Lerp(calmColor, panicColor, intensity);
            colour.a = baseAlpha;
            barImage.color = colour;
        }

        private float ScreenHeight()
        {
            if (canvasRect != null && canvasRect.rect.height > 1f)
            {
                return canvasRect.rect.height;
            }

            return Screen.height;
        }
    }
}
