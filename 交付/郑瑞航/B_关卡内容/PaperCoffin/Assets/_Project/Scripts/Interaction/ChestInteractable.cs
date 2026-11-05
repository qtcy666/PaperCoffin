using System;
using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 上锁容器（MMVP 起始卧室盒子 / 主厅盒子）：需要指定物品开锁，开出一件或多件奖励。
    /// 开过一次后记录流程标志，不再重复发放。
    /// 奖励配置为字符串："itemId:count;itemId:count"（Builder 数据表配置，零 Inspector 拖拽）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChestInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField]
        private string chestId;

        [SerializeField]
        private string requiredItemId;

        [SerializeField]
        private string rewards;

        [SerializeField]
        private string displayName = "盒子";

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private HoverHighlight highlight;

        private string OpenedFlag
        {
            get { return "chest_opened_" + chestId; }
        }

        public string InteractionId
        {
            get { return "chest_" + chestId; }
        }

        public string DisplayName
        {
            get { return string.IsNullOrEmpty(displayName) ? "盒子" : displayName; }
        }

        public bool IsAvailable
        {
            get { return stateManager != null && !stateManager.HasFlag(OpenedFlag); }
        }

        public void Interact()
        {
            if (stateManager == null)
            {
                Debug.LogError("[PaperCoffin] 盒子缺少 GameStateManager 引用。", this);
                return;
            }

            if (stateManager.HasFlag(OpenedFlag))
            {
                Notice("盒子已经空了。");
                return;
            }

            if (!stateManager.HasItem(requiredItemId))
            {
                var key = stateManager.Layout != null ? stateManager.Layout.FindItem(requiredItemId) : null;
                Notice("盒子锁着。需要：" + (key != null ? key.displayName : requiredItemId) + "。");
                return;
            }

            var names = new List<string>();
            foreach (var entry in rewards.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split(':');
                if (parts.Length == 0 || string.IsNullOrEmpty(parts[0]))
                {
                    continue;
                }

                var id = parts[0];
                var count = 1;
                if (parts.Length > 1)
                {
                    int.TryParse(parts[1], out count);
                    if (count <= 0)
                    {
                        count = 1;
                    }
                }

                stateManager.AddItem(id, count);
                var item = stateManager.Layout != null ? stateManager.Layout.FindItem(id) : null;
                names.Add((item != null ? item.displayName : id) + (count > 1 ? " ×" + count : string.Empty));
            }

            stateManager.SetFlag(OpenedFlag);
            Notice("打开了" + displayName + "，得到：" + string.Join("、", names.ToArray()) + "。");
        }

        private void Notice(string text)
        {
            if (uiManager != null)
            {
                uiManager.ShowNotice(text);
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
