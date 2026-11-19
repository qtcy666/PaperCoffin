using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 重读「完整的书」热键（R）。机关解法只在书末页，玩家需要随时能翻回去看，
    /// 否则得回起始卧室再置换一次——而灵眼已经耗完，会死档。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BookHotkey : MonoBehaviour
    {
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        private void Update()
        {
            if (stateManager == null || uiManager == null)
            {
                return;
            }

            if (stateManager.CurrentPhase != Phase.Playing || uiManager.IsModalOpen)
            {
                return;
            }

            // #1：剧情文字显示期间世界静止，不再用 R 键叠加打开书本。
            if (GamePauseContext.IsPaused)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.R) && stateManager.HasItem("book_complete"))
            {
                uiManager.OpenReadable("book_complete");
            }
        }
    }
}
