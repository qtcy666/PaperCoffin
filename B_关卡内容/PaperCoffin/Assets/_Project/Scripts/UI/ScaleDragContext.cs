using System;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 「底部物品栏 → 天平托盘」拖拽的轻量协议（用户反馈 #6）。
    ///
    /// 不用 uGUI 的 IDropHandler：底部物品栏与天平面板分属不同层级，
    /// 且 Screen Space Overlay 下跨 Canvas 的 drop 事件并不稳定。
    /// 改为在指针抬起时广播一次屏幕坐标，由天平自己用
    /// <see cref="RectTransformUtility.RectangleContainsScreenPoint"/> 判定落在哪个托盘，
    /// 逻辑单一、可在无图形环境里被测试直接驱动。
    /// </summary>
    public static class ScaleDragContext
    {
        /// <summary>当前拖拽中的物品 id；未在拖拽为 null。</summary>
        public static string ItemId { get; private set; }

        public static bool IsDragging
        {
            get { return !string.IsNullOrEmpty(ItemId); }
        }

        /// <summary>指针抬起（携带屏幕坐标）。天平物理视图订阅此事件。</summary>
        public static event Action<string, Vector2> Dropped;

        /// <summary>拖拽被取消（例如按 Esc）。</summary>
        public static event Action Cancelled;

        public static void Begin(string itemId)
        {
            ItemId = itemId;
        }

        public static void Drop(string itemId, Vector2 screenPosition)
        {
            ItemId = null;
            if (string.IsNullOrEmpty(itemId))
            {
                return;
            }

            var handler = Dropped;
            if (handler != null)
            {
                handler(itemId, screenPosition);
            }
        }

        public static void Cancel()
        {
            ItemId = null;
            var handler = Cancelled;
            if (handler != null)
            {
                handler();
            }
        }

        /// <summary>测试与场景复位用：清掉订阅与拖拽态，避免静态事件跨场景泄漏。</summary>
        public static void Reset()
        {
            ItemId = null;
            Dropped = null;
            Cancelled = null;
        }
    }
}
