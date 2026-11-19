using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// C-7（按剧本）/ F-2（按目前实际 + 出大门）：大门上的红纸封印。
    /// 闭睛（结局·灰）仪式完成后玩家获得「大门钥匙」（key_gate），
    /// 到大门点击封印 → 撕开红纸 → 推门出宅 → 结束画面（endingId = closed）。
    /// 没有钥匙时只提示封死，仪式前/圆睛路线均到不了这里。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GateSealInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private SessionRecorder sessionRecorder;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "red_paper_seal"; }
        }

        public bool IsAvailable
        {
            get { return stateManager != null && !stateManager.HasFlag("gate_opened"); }
        }

        public void Interact()
        {
            if (!IsAvailable)
            {
                return;
            }

            if (stateManager == null || uiManager == null)
            {
                return;
            }

            if (!stateManager.HasItem("key_gate"))
            {
                uiManager.ShowNotice("红纸层层叠叠，把大门封得严严实实。");
                return;
            }

            stateManager.SetFlag("gate_opened");
            StoryNarrator.Enqueue("你撕开层层红纸，推开大门。夜风灌了进来。");

            if (sessionRecorder != null)
            {
                uiManager.ShowEnding(sessionRecorder.BuildSummary(), "closed");
            }
            else
            {
                uiManager.ShowEnding(default(SessionSummary), "closed");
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
