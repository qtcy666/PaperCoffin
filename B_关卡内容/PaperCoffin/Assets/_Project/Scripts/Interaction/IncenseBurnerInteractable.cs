using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 香炉：点击（鼠标左键）插一支香。规则全部由 <see cref="IncenseManager"/> 判定（限支 / 互斥 / 存档点），
    /// 这里只负责转发与提示。香炉总是可点，失败原因以提示条告知。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IncenseBurnerInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private string roomId;

        [SerializeField]
        private IncenseManager incenseManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "incense_burner_" + roomId; }
        }

        public bool IsAvailable
        {
            get { return incenseManager != null; }
        }

        public void Interact()
        {
            if (incenseManager == null)
            {
                Debug.LogError("[PaperCoffin] 香炉缺少 IncenseManager 引用。", this);
                return;
            }

            // 插前预告（引导 2）：若会熄灭隔壁燃着的香，先弹确认框列出影响，再点香。
            if (uiManager != null)
            {
                var eval = incenseManager.EvaluatePlacement(roomId);
                if (eval.allowed && !string.IsNullOrEmpty(eval.extinguishRoomId))
                {
                    var selfName = incenseManager.RoomDisplayName(roomId);
                    var otherName = incenseManager.RoomDisplayName(eval.extinguishRoomId);
                    uiManager.OpenConfirm(
                        "在" + selfName + "点香会先熄灭" + otherName + "燃着的香火。确定要换香火点吗？",
                        Place);
                    return;
                }
            }

            Place();
        }

        private void Place()
        {
            string message;
            incenseManager.TryPlaceIncense(roomId, out message);
            if (uiManager != null)
            {
                uiManager.ShowNotice(message);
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
