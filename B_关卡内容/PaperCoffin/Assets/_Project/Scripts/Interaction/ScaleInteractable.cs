using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 天平（起始卧室）：E 打开天平特写面板。置换规则全在 <see cref="Core.ScaleManager"/>。
    /// MMVP 三级交互的「全景 → 特写」层；近景插画层待美术终稿后补，机制先行。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScaleInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "scale"; }
        }

        public bool IsAvailable
        {
            get { return uiManager != null; }
        }

        public void Interact()
        {
            if (uiManager != null)
            {
                uiManager.OpenScale();
            }
        }

        public void OnHoverEnter()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(true);
            }
        }

        public void OnHoverExit()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(false);
            }
        }
    }
}
