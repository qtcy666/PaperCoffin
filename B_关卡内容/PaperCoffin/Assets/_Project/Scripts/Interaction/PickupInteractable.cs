using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 通用拾取（MMVP 物品链）：拾取 N 件物品后，用 flag 记住「这一处已经拿过」。
    /// 不再 SetActive(false)：死亡读档把 flag 回滚后，同一处还能重新出现；
    /// 热点每次交互后重建，已拾取的点位会因为 IsAvailable=false 而消失。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PickupInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private string itemId;

        [SerializeField]
        private int count = 1;

        [Tooltip("这一处拾取点的稳定 id（房间:propId）；留空时退回 itemId。")]
        [SerializeField]
        private string pickupId;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private HoverHighlight highlight;

        public string ItemId
        {
            get { return itemId; }
        }

        public string InteractionId
        {
            get { return "pickup_" + itemId; }
        }

        public bool IsAvailable
        {
            get
            {
                if (stateManager == null || string.IsNullOrEmpty(itemId))
                {
                    return false;
                }

                return !stateManager.HasFlag(PickedFlag);
            }
        }

        private string PickedFlag
        {
            get { return "picked_" + (string.IsNullOrEmpty(pickupId) ? itemId : pickupId); }
        }

        public void Interact()
        {
            if (stateManager == null)
            {
                Debug.LogError("[PaperCoffin] 拾取物缺少 GameStateManager 引用。", this);
                return;
            }

            if (stateManager.HasFlag(PickedFlag))
            {
                return;
            }

            if (!stateManager.AddItem(itemId, count))
            {
                if (uiManager != null)
                {
                    uiManager.ShowNotice("无法拾取。");
                }

                return;
            }

            stateManager.SetFlag(PickedFlag);

            var item = stateManager.Layout != null ? stateManager.Layout.FindItem(itemId) : null;
            var displayName = item != null ? item.displayName : itemId;
            if (uiManager != null)
            {
                uiManager.ShowNotice("拾取：" + displayName + (count > 1 ? " ×" + count : string.Empty));
            }

            // C-10（按剧本）：拾取香时附一句风味旁白（“拾取：一炷香” + 风味句）。
            if (string.Equals(itemId, "incense", System.StringComparison.Ordinal))
            {
                StoryNarrator.Enqueue("干燥的香枝，凑近时似乎还有一缕若有似无的檀气。");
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
