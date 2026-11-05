using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 可拾取的钥匙。骨架期不做背包，拾取只把它记进 <see cref="GameState.keys"/> 并把自身隐藏。
    ///
    /// 隐藏而不是销毁：销毁会打断正在进行的悬停退出与飘字协程；
    /// 隐藏后碰撞体一并失效，下一次 <c>OverlapPoint</c> 就不会再命中它。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KeyPickupInteractable : MonoBehaviour, IInteractable
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("这枚钥匙的定义")]
        [SerializeField]
        private ItemDefinition item;

        [Tooltip("拾取提示飘字（可选）")]
        [SerializeField]
        private WorldHintLabel hintLabel;

        [Tooltip("飘字位置锚点。留空则用本物体位置")]
        [SerializeField]
        private Transform hintAnchor;

        [Tooltip("悬停高亮（可选）")]
        [SerializeField]
        private HoverHighlight highlight;

        /// <summary>物品 id。</summary>
        public string InteractionId
        {
            get { return item != null ? item.itemId : name; }
        }

        /// <summary>已持有则不再可交互。</summary>
        public bool IsAvailable
        {
            get
            {
                return item != null
                    && stateManager != null
                    && stateManager.State != null
                    && !stateManager.State.HasKey(item.itemId);
            }
        }

        /// <summary>拾取。</summary>
        public void Interact()
        {
            if (item == null || stateManager == null || stateManager.State == null)
            {
                return;
            }

            if (!stateManager.TryAcquire(item.itemId))
            {
                return;
            }

            if (hintLabel != null)
            {
                hintLabel.Show("拾取了：" + item.displayName, hintAnchor != null ? hintAnchor.position : transform.position);
            }

            // 不隐藏：IsAvailable 已由 GameState.keys 决定；死亡读档回滚钥匙后，
            // 同一处会重新变得可拾取，不会出现「钥匙没了也捡不回来」的死档。
        }

        /// <summary>指针进入。</summary>
        public void OnHoverEnter()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(true);
            }
        }

        /// <summary>指针离开。</summary>
        public void OnHoverExit()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(false);
            }
        }
    }
}
