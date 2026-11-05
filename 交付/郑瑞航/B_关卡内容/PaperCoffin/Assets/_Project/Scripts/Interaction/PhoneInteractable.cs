using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 中央走廊的电话。响铃时 E 接听（触发纸灵接近与教学对峙）；未响时只是摆设。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PhoneInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private PhoneEventController phoneEvent;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "phone"; }
        }

        public bool IsAvailable
        {
            get { return phoneEvent != null; }
        }

        public void Interact()
        {
            if (phoneEvent != null)
            {
                phoneEvent.AnswerPhone();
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
