using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 中堂仪式台（MMVP 5.8）：红纸 + 蜡烛 + 骨粉 + 毛笔四件齐全才能举行仪式。
    /// 缺件提示「好像还少了点东西」；齐全 → 结局二选一 → 结束会话。
    /// 结局文案为占位（待定稿），endingId 经 GameEvents.EndingChosen 全局可订阅。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RitualInteractable : MonoBehaviour, IInteractable
    {
        private static readonly string[] RequiredItems = { "red_paper", "candle", "bone_ash", "brush" };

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
            get { return "ritual_site"; }
        }

        public bool IsAvailable
        {
            get { return stateManager != null && !stateManager.HasFlag("ritual_done"); }
        }

        public void Interact()
        {
            if (stateManager == null || uiManager == null)
            {
                return;
            }

            if (stateManager.HasFlag("ritual_done"))
            {
                uiManager.ShowNotice("仪式已经完成。");
                return;
            }

            var missing = GetMissingItems();
            if (missing.Count > 0)
            {
                uiManager.ShowNotice("好像还少了点东西（还缺：" + string.Join("、", missing.ToArray()) + "）。");
                return;
            }

            uiManager.OpenEndingChoice(CompleteRitual);
        }

        /// <summary>还缺哪些仪式材料（全部齐备时为空）。</summary>
        public List<string> GetMissingItems()
        {
            var missing = new List<string>();
            if (stateManager == null)
            {
                return missing;
            }

            foreach (var itemId in RequiredItems)
            {
                if (!stateManager.HasItem(itemId))
                {
                    missing.Add(NameOf(itemId));
                }
            }

            return missing;
        }

        /// <summary>选定结局：消耗四件材料、记录结局、结束会话。</summary>
        public void CompleteRitual(string endingId)
        {
            foreach (var itemId in RequiredItems)
            {
                stateManager.TryConsumeItem(itemId, 1);
            }

            stateManager.SetFlag("ritual_done");
            GameEvents.RaiseEndingChosen(endingId);

            if (uiManager != null)
            {
                // 结局占位文案（待定稿）。
                uiManager.ShowNotice(endingId == "circular"
                    ? "你为纸人点上圆睛。宅子里，响起了第一声笑。"
                    : "你为纸人点上闭睛。香火升起，宅子终于安静。");

                if (sessionRecorder != null)
                {
                    uiManager.ShowEnd(sessionRecorder.BuildSummary());
                }
            }
        }

        private string NameOf(string itemId)
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(itemId) : null;
            return item != null ? item.displayName : itemId;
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
