using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 画面上的一个可交互热点（透明命中区 + 悬停微光）。
    ///
    /// 点击直接调用 <see cref="IInteractable.Interact"/>，与旧 3D 射线走的是同一套业务逻辑；
    /// 区别只在于「命中判定」由屏幕矩形负责，所以画面上看到哪里就能点哪里。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenHotspotButton : MonoBehaviour, IPointerClickHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        public const float IdleAlpha = 0.015f;
        public const float HoverAlpha = 0.13f;

        [SerializeField]
        private Image fill;

        [Tooltip("悬停时热点轻微放大，提供点击确认感（密集热点下更易辨识）")]
        [SerializeField]
        private float hoverScale = 1.06f;

        private IInteractable target;
        private ScreenRoomPresenter owner;
        private string label;
        private bool hovered;
        private bool debugOn;
        private Vector3 baseScale = Vector3.one;
        private Color debugColor = new Color(0.3f, 1f, 0.5f, 0.3f);

        public IInteractable Target
        {
            get { return target; }
        }

        /// <summary>调试显示时用的底色（门红 / 道具绿）。</summary>
        public void SetDebugColor(Color color)
        {
            debugColor = color;
        }

        /// <summary>F1 调试：把所有热点描成半透明色块，便于核对位置。</summary>
        public void SetDebug(bool on)
        {
            debugOn = on;
            ApplyVisual();
        }

        public void Configure(ScreenRoomPresenter presenter, IInteractable interactable, string displayLabel, Image image)
        {
            owner = presenter;
            target = interactable;
            label = displayLabel;
            fill = image;

            if (fill != null)
            {
                fill.color = new Color(0.95f, 0.88f, 0.70f, IdleAlpha);
                fill.raycastTarget = true;
            }

            hovered = false;
            baseScale = transform != null ? transform.localScale : Vector3.one;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner == null || target == null)
            {
                return;
            }

            // 模态面板（书 / 机关盒 / 天平）打开时，点击归面板。
            if (owner.IsBlockedByModal)
            {
                return;
            }

            if (!target.IsAvailable)
            {
                owner.ShowHover("现在动不了");
                return;
            }

            Pulse();
            owner.Invoke(target);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            ApplyVisual();
            ApplyScale();
            if (owner != null)
            {
                owner.ShowHover(label);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            ApplyVisual();
            ApplyScale();
            if (owner != null)
            {
                owner.ShowHover(null);
            }
        }

        /// <summary>点击时给一下收缩反馈（手感 4）。</summary>
        public void Pulse()
        {
            if (transform != null)
            {
                transform.localScale = baseScale * 0.94f;
            }
        }

        private void ApplyScale()
        {
            if (transform == null)
            {
                return;
            }

            transform.localScale = hovered ? baseScale * hoverScale : baseScale;
        }

        /// <summary>面板关闭后指针不会重新进入，需要外部把悬停态清掉。</summary>
        public void ClearHover()
        {
            hovered = false;
            ApplyVisual();
        }

        private void ApplyVisual()
        {
            if (fill == null)
            {
                return;
            }

            if (debugOn)
            {
                fill.color = debugColor;
                return;
            }

            fill.color = hovered
                ? new Color(0.98f, 0.90f, 0.66f, HoverAlpha)
                : new Color(0.95f, 0.88f, 0.70f, IdleAlpha);
        }
    }
}
