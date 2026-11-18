using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 屏幕底部三层文字的统一布局（用户反馈 #7）。
    ///
    /// 从下到上固定为：剧情文字 → 物品提示 → 缺少物品提醒（短提示）。
    /// 用户反馈需求 2：物品栏下移到屏幕最底部（y≈60），三层文字整体上移让位，
    /// 仍保持「剧情 → 物品提示 → 缺物提醒」自下而上的顺序且互不重叠。
    /// 三层都由各自的持有者在 Awake / Start 里调用 <see cref="Apply"/>，
    /// 不写进 Mansion.unity 序列化数据 —— 场景由 MansionBuilder 重建，手改会被覆盖。
    /// </summary>
    public static class BottomTextLayout
    {
        public const float StoryCenterY = 170f;   // 覆盖约 118~222，底部物品栏顶边约 102
        public const float StoryWidth = 1100f;
        public const float StoryHeight = 104f;

        public const float HoverCenterY = 248f;   // 覆盖约 231~265
        public const float HoverWidth = 900f;
        public const float HoverHeight = 34f;

        public const float NoticeCenterY = 308f;  // 覆盖约 270~346
        public const float NoticeWidth = 1100f;
        public const float NoticeHeight = 76f;

        /// <summary>把一个底部居中的文字层放到指定高度；pivot 固定居中，便于按 y 直接排序。</summary>
        public static void Apply(TMP_Text text, float centerY, float width, float height)
        {
            if (text == null)
            {
                return;
            }

            Apply(text.rectTransform, centerY, width, height);
        }

        /// <summary>把一个底部居中的 RectTransform 放到指定高度。</summary>
        public static void Apply(RectTransform rt, float centerY, float width, float height)
        {
            if (rt == null)
            {
                return;
            }

            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, centerY);
            rt.sizeDelta = new Vector2(width, height);
        }
    }
}
