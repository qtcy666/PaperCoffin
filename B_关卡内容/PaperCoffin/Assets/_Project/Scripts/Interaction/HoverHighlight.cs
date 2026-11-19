using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 悬停高亮的统一实现。把「颜色/缩放插值」收在一处，
    /// 交互物只调用 <see cref="SetHighlighted"/>，不必各自写一遍。
    ///
    /// 铁律：过渡一律 <c>Mathf.Lerp</c> 追随目标值，禁止单帧跳变。
    /// 支持 2D 精灵（占位色块）与 UI Graphic 两种表现，二者都可留空。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HoverHighlight : MonoBehaviour
    {
        [Header("表现的载体（可只填一个）")]
        [SerializeField]
        private SpriteRenderer spriteRenderer;

        [SerializeField]
        private Graphic graphic;

        [Header("颜色与缩放")]
        [SerializeField]
        private Color normalColor = new Color(1f, 1f, 1f, 1f);

        [SerializeField]
        private Color highlightColor = new Color(1f, 0.93f, 0.75f, 1f);

        [Tooltip("高亮时的缩放倍数，1 表示不缩放")]
        [SerializeField]
        private float highlightScale = 1.06f;

        [Tooltip("追随速度。越大越快，但仍是插值，不是跳变")]
        [SerializeField]
        private float lerpSpeed = 12f;

        private float targetWeight;
        private float currentWeight;
        private Vector3 baseScale = Vector3.one;

        private void Awake()
        {
            baseScale = transform.localScale;
            Apply();
        }

        /// <summary>设置是否高亮。</summary>
        public void SetHighlighted(bool highlighted)
        {
            targetWeight = highlighted ? 1f : 0f;
        }

        /// <summary>
        /// 从外部改基色对（门的三态配色用）。改完立刻按当前的插值权重重算一次，
        /// 所以切换基色不会打断正在进行的悬停过渡。
        /// </summary>
        public void SetColorPair(Color normal, Color highlight)
        {
            normalColor = normal;
            highlightColor = highlight;
            Apply();
        }

        private void Update()
        {
            if (Mathf.Approximately(currentWeight, targetWeight))
            {
                return;
            }

            currentWeight = Mathf.Lerp(currentWeight, targetWeight, Mathf.Clamp01(lerpSpeed * Time.deltaTime));
            Apply();
        }

        private void Apply()
        {
            var color = Color.Lerp(normalColor, highlightColor, currentWeight);

            if (spriteRenderer != null)
            {
                spriteRenderer.color = color;
            }

            if (graphic != null)
            {
                graphic.color = color;
            }

            if (!Mathf.Approximately(highlightScale, 1f))
            {
                transform.localScale = baseScale * Mathf.Lerp(1f, highlightScale, currentWeight);
            }
        }
    }
}
