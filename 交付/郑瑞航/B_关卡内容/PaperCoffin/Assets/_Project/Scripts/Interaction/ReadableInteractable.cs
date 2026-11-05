using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 可阅读物。骨架期只有主卧室那本书（<c>book_dressing_room</c>，两页）。
    ///
    /// 交互只把 id 交给 <see cref="UIManager"/>，具体面板由 Phase 4 实现，
    /// 本类不认识任何面板类型。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReadableInteractable : MonoBehaviour, IInteractable
    {
        [Header("注入")]
        [SerializeField]
        private UIManager uiManager;

        [Tooltip("这本可阅读物的定义")]
        [SerializeField]
        private ReadableDefinition readable;

        [Tooltip("悬停高亮（可选）")]
        [SerializeField]
        private HoverHighlight highlight;

        /// <summary>可阅读物 id。</summary>
        public string InteractionId
        {
            get { return readable != null ? readable.readableId : name; }
        }

        /// <summary>可阅读物始终可交互（书不会被消耗）。</summary>
        public bool IsAvailable
        {
            get { return readable != null && uiManager != null; }
        }

        /// <summary>打开阅读面板。</summary>
        public void Interact()
        {
            if (readable == null || uiManager == null)
            {
                return;
            }

            uiManager.OpenReadable(readable.readableId);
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
