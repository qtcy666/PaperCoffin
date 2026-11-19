using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 轻量提示条（非模态）：插香 / 拾取 / 缺材料 / 教学等短文本，屏幕下方停留数秒后淡出。
    /// 不走 UIManager 的模态栈（不挡移动与交互），只负责显示。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NoticeBoard : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text label;

        [SerializeField]
        private CanvasGroup group;

        [Tooltip("提示停留秒数")]
        [SerializeField]
        private float holdSeconds = 3.5f;

        [Tooltip("淡出速率（alpha/秒）")]
        [SerializeField]
        private float fadeSpeed = 1.6f;

        private float remain;

        private void Awake()
        {
            // #7：缺物 / 短提示固定在最上层，位于剧情文字与物品提示之上。
            // 旧值 y=130、高 96（占 82~178）与字幕、悬停标签三者互相重叠。
            BottomTextLayout.Apply(GetComponent<RectTransform>(), BottomTextLayout.NoticeCenterY,
                BottomTextLayout.NoticeWidth, BottomTextLayout.NoticeHeight);

            if (group != null)
            {
                group.alpha = 0f;
            }
        }

        /// <summary>显示一条提示。新提示覆盖旧提示并重新计时。</summary>
        public void Show(string text)
        {
            if (label == null || group == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            label.text = text;
            remain = holdSeconds;
            group.alpha = 1f;
        }

        private void Update()
        {
            if (group == null)
            {
                return;
            }

            if (remain > 0f)
            {
                remain -= Time.deltaTime;
                return;
            }

            if (group.alpha > 0f)
            {
                group.alpha = Mathf.Max(0f, group.alpha - fadeSpeed * Time.deltaTime);
            }
        }
    }
}
