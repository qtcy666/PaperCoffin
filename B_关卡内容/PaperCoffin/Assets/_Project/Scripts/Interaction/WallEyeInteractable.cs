using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// C-8（按剧本）：祠堂墙上那只「无睛」眼眶的可交互热点。
    /// 点击 → 提示「好像掉出了什么东西。」→ 自动拾取《残缺的祖籍》→
    /// 自动翻开祖籍书并触发 3 秒锁定 + 身份剧情 + 跳脸（<see cref="AncestralBookSequence"/>）。
    /// 拾取状态用 flag（wall_eye_taken）记：死亡回档后热点会回来，但取过的存档里它已消失。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WallEyeInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "eye_blank"; }
        }

        public bool IsAvailable
        {
            get { return stateManager != null && !stateManager.HasFlag("wall_eye_taken"); }
        }

        public void Interact()
        {
            if (!IsAvailable)
            {
                return;
            }

            if (!stateManager.AddItem("book_ancestral", 1))
            {
                if (uiManager != null)
                {
                    uiManager.ShowNotice("无法拾取。");
                }

                return;
            }

            stateManager.SetFlag("wall_eye_taken");

            // 先只翻开书。拾取弹窗 / 获得提示由 AncestralBookSequence 在玩家合上书后补上，
            // 否则会在翻页瞬间同时弹出，读起来像「还没看就拿到了」。
            if (HudItemBar.Active != null)
            {
                HudItemBar.Active.HidePopup();
            }

            AncestralBookSequence.Begin(stateManager, uiManager);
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
