using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 祠堂机关盒。点击打开面板（Phase 4 的 <c>PuzzleBoxPanel</c>）。
    ///
    /// 解开之后本交互物自动失去可交互性：盒盖已开、钥匙已取，
    /// 再点进去无事可做，少一个可交互热点也让光标反馈更干净。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PuzzleBoxInteractable : MonoBehaviour, IInteractable
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [Tooltip("机关盒谜题定义")]
        [SerializeField]
        private PuzzleDefinition puzzle;

        [Tooltip("悬停高亮（可选）")]
        [SerializeField]
        private HoverHighlight highlight;

        /// <summary>谜题 id。</summary>
        public string InteractionId
        {
            get { return puzzle != null ? puzzle.puzzleId : name; }
        }

        /// <summary>已解开则不再可交互。</summary>
        public bool IsAvailable
        {
            get
            {
                return puzzle != null
                    && uiManager != null
                    && stateManager != null
                    && stateManager.State != null
                    && !stateManager.State.IsPuzzleSolved(puzzle.puzzleId);
            }
        }

        /// <summary>打开机关盒面板。响铃期间机关线索不出现（先接电话）。</summary>
        public void Interact()
        {
            if (puzzle == null || uiManager == null)
            {
                return;
            }

            // 旧实现只看 phone_ringing 一个标志：读档 / 回档或响铃流程异常时该标志可能残留，
            // 即便玩家早已接完电话，机关盒也永远回一句「先接电话」，主线彻底卡死。
            // 现在以「是否已接听」为准：接听之后无条件放行，并顺手清掉残留标志。
            if (stateManager != null)
            {
                var answered = stateManager.HasFlag("phone_answered");
                if (answered && stateManager.HasFlag("phone_ringing"))
                {
                    stateManager.ClearFlag("phone_ringing");
                }

                if (!answered && stateManager.HasFlag("phone_ringing"))
                {
                    uiManager.ShowNotice("电话在响，先接电话。");
                    return;
                }
            }

            uiManager.OpenPuzzleBox(puzzle.puzzleId);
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
