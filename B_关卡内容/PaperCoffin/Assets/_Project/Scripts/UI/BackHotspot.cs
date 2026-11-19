using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 过渡期的「原路退回」热区，贴在画面下边缘。
    ///
    /// 为什么需要它：进门朝向改成斜向构图后，相机被限位（普通房间 ±15°、走廊与天井 ±30°），
    /// 玩家看不到、也点不到身后那扇真实几何门。
    /// 美术的 2D 插画接入后，那扇门会画在画面下边缘、热区与画面里的门对齐，
    /// 届时本组件的可见性判定（<see cref="RoomPresenter.CanGoBack"/>）与
    /// <see cref="RoomPresenter.TryGoBack"/> 仍然复用，只是外观换成画出来的门。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BackHotspot : MonoBehaviour
    {
        [Tooltip("区域表现层。回退要经它再走一次「来时那扇门」")]
        [SerializeField]
        private RoomPresenter presenter;

        [Tooltip("能退回时的文字")]
        [SerializeField]
        private string backHint = "←  退回上一处";

        [Tooltip("没有来路、只能往前走时的文字（起始卧室这类单出口房间）")]
        [SerializeField]
        private string forwardHint = "←  往里走";

        private UnityEngine.UI.Text label;

        private Button button;
        private CanvasGroup group;

        /// <summary>生成器用它注入区域表现层。</summary>
        public void Bind(RoomPresenter target)
        {
            presenter = target;
        }

        private void Awake()
        {
            button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.AddListener(HandleClick);
            }

            group = GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = gameObject.AddComponent<CanvasGroup>();
            }

            label = GetComponentInChildren<UnityEngine.UI.Text>(true);
        }

        private void OnDestroy()
        {
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
            }
        }

        private void LateUpdate()
        {
            // 能退回去 → 显示「退回」；出生落地没有来路、但房间还有别的出口 → 显示「往里走」。
            // 两者都没有（死路）才隐藏。
            var canGoBack = presenter != null && presenter.CanGoBack;
            var canGoForward = !canGoBack && presenter != null && presenter.CanGoAnywhere;
            // #1 / #8：剧情文字或模态面板打开时世界完全静止，退路热区也不可见、不可点。
            var visible = (canGoBack || canGoForward) && !GamePauseContext.IsPaused;

            if (group == null)
            {
                return;
            }

            if (!Mathf.Approximately(group.alpha, visible ? 1f : 0f))
            {
                group.alpha = visible ? 1f : 0f;
            }

            if (group.interactable != visible)
            {
                group.interactable = visible;
                group.blocksRaycasts = visible;
            }

            if (label != null)
            {
                var text = canGoBack ? backHint : forwardHint;
                if (label.text != text)
                {
                    label.text = text;
                }
            }
        }

        private void HandleClick()
        {
            if (presenter == null || GamePauseContext.IsPaused)
            {
                return;
            }

            if (presenter.CanGoBack)
            {
                presenter.TryGoBack();
                return;
            }

            presenter.TryGoForward();
        }
    }
}
