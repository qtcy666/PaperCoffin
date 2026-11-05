using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// T4.9｜阅读面板（主卧室书）。
    ///
    /// 页数取自 <see cref="ReadableDefinition.pages"/>，单页时不显示翻页控件。
    /// 关闭方式三种：Esc、右键、点击面板外的暗背景。
    /// 淡入淡出全部 <c>Mathf.Lerp</c>，骨架期**不记录阅读进度**（每次打开都从第 1 页开始）。
    ///
    /// 面板打开期间<see cref="IsOpen"/> 为 true，交互层据此把手点击收走（见 <c>InteractionManager</c>）。
    /// 淡出过程中仍然为 true，避免「正在消失的面板下面正好是门口」被误点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReadablePanel : MonoBehaviour, IReadablePanel
    {
        [Header("注入")]
        [Tooltip("实现 IPointerSource 的组件（骨架期为 LegacyPointerSource）")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Tooltip("Screen Space Camera 画布才需要；Overlay 画布留空")]
        [SerializeField]
        private Camera uiCamera;

        [Tooltip("整块面板的透明度")]
        [SerializeField]
        private CanvasGroup group;

        [Tooltip("全屏暗背景。只有点在它上面、又不在面板本体上时才关闭")]
        [SerializeField]
        private RectTransform backdrop;

        [Tooltip("面板本体（书页那一块）。点在里面算「操作面板」，不关闭")]
        [SerializeField]
        private RectTransform content;

        [SerializeField]
        private TMP_Text bodyText;

        [Tooltip("页码指示，例如 1 / 2。单页时会被隐藏")]
        [SerializeField]
        private TMP_Text pageIndicator;

        [SerializeField]
        private Button prevButton;

        [SerializeField]
        private Button nextButton;

        [Header("时序（秒）")]
        [SerializeField]
        private float fadeDuration = 0.25f;

        private IPointerSource pointer;
        private string[] pages = new string[0];
        private int pageIndex;
        private bool isOpen;
        private float alpha01;
        private bool wired;

        /// <summary>
        /// 打开的那一帧。
        /// 面板是被「这一帧的左键点击」打开的，而脚本执行顺序不保证：
        /// 若本组件的 Update 排在 InteractionManager 之后，同一个 <c>LeftDownThisFrame</c>
        /// 会被当成「点面板外」把关掉的一瞬间又关掉——玩家什么都看不到。
        /// 所以打开当帧一律不吃输入。
        /// </summary>
        private int openedFrame = -1;

        /// <summary>是否处于打开（或正在淡出）状态。</summary>
        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        /// <summary>当前页码（0 基）。</summary>
        public int PageIndex
        {
            get { return pageIndex; }
        }

        /// <summary>面板本体（书页区域）。测试用。</summary>
        public RectTransform Content
        {
            get { return content; }
        }

        /// <summary>
        /// 这个屏幕点上的左键点击是否应该关闭面板 = 落在暗背景上、又不在书页上。
        ///
        /// 不能用「点在 backdrop 里」来判断：backdrop 是**全屏**的，
        /// 那样任何点击（包括「下一页」按钮）都会被当成点背景而立刻关闭面板 —— 曾经的真 bug。
        /// </summary>
        public bool ClosesOnLeftClickAt(Vector2 screenPoint)
        {
            if (content == null)
            {
                // 未接线时不吃左键（Esc / 右键仍可关），避免退化成「点哪都关」。
                return false;
            }

            if (RectTransformUtility.RectangleContainsScreenPoint(content, screenPoint, uiCamera))
            {
                return false;
            }

            return backdrop != null &&
                   RectTransformUtility.RectangleContainsScreenPoint(backdrop, screenPoint, uiCamera);
        }

        private void Awake()
        {
            if (group == null || bodyText == null)
            {
                Debug.LogError("[PaperCoffin] ReadablePanel 未接线（group / bodyText），阅读面板关闭。", this);
                enabled = false;
                return;
            }

            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null)
            {
                Debug.LogError("[PaperCoffin] ReadablePanel 未注入可用的 IPointerSource，阅读面板关闭。", this);
                enabled = false;
                return;
            }

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            if (content == null)
            {
                // 非致命：Esc / 右键仍能关，只是「点面板外关闭」失效。
                Debug.LogError("[PaperCoffin] ReadablePanel 未接线 content（书页面板），「点暗背景关闭」已停用。", this);
            }

            if (prevButton != null)
            {
                prevButton.onClick.RemoveAllListeners();
                prevButton.onClick.AddListener(PrevPage);
            }

            if (nextButton != null)
            {
                nextButton.onClick.RemoveAllListeners();
                nextButton.onClick.AddListener(NextPage);
            }

            wired = true;
            ApplyPage();
        }

        /// <summary>打开一本可阅读物。总是从第 1 页开始。</summary>
        public void Open(ReadableDefinition readable)
        {
            if (!enabled || !wired)
            {
                return;
            }

            if (readable == null)
            {
                Debug.LogError("[PaperCoffin] ReadablePanel.Open 收到空定义。", this);
                return;
            }

            var source = readable.pages;
            if (source == null || source.Length == 0)
            {
                Debug.LogError("[PaperCoffin] 可阅读物没有内容 readableId = " + readable.readableId, this);
                return;
            }

            pages = new string[source.Length];
            System.Array.Copy(source, pages, source.Length);

            pageIndex = 0;
            isOpen = true;
            openedFrame = Time.frameCount;
            ApplyPage();

            group.blocksRaycasts = true;
            group.interactable = true;
        }

        /// <summary>关闭面板。</summary>
        public void Close()
        {
            if (!isOpen)
            {
                return;
            }

            isOpen = false;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;

            if (isOpen && pointer != null && Time.frameCount != openedFrame)
            {
                var closeRequested = pointer.EscapeDownThisFrame || pointer.RightDownThisFrame;

                // 点「面板外」才关闭：命中测试必须**排除书页本体**，
                // 否则全屏 backdrop 会把「下一页」按钮的点击也吃掉（书一翻就关）。
                if (!closeRequested && pointer.LeftDownThisFrame && ClosesOnLeftClickAt(pointer.ScreenPosition))
                {
                    closeRequested = true;
                }

                if (closeRequested)
                {
                    Close();
                }
            }

            var target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target))
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, dt / Mathf.Max(0.01f, fadeDuration));
                group.alpha = alpha01;
            }
        }

        private void PrevPage()
        {
            if (pageIndex <= 0)
            {
                return;
            }

            pageIndex--;
            ApplyPage();
        }

        private void NextPage()
        {
            if (pageIndex >= pages.Length - 1)
            {
                return;
            }

            pageIndex++;
            ApplyPage();
        }

        private void ApplyPage()
        {
            var hasPages = pages != null && pages.Length > 0;
            bodyText.text = hasPages ? pages[Mathf.Clamp(pageIndex, 0, pages.Length - 1)] : string.Empty;

            var multiPage = hasPages && pages.Length > 1;

            if (pageIndicator != null)
            {
                pageIndicator.gameObject.SetActive(multiPage);
                if (multiPage)
                {
                    pageIndicator.text = (pageIndex + 1) + " / " + pages.Length;
                }
            }

            if (prevButton != null)
            {
                prevButton.gameObject.SetActive(multiPage);
                prevButton.interactable = multiPage && pageIndex > 0;
            }

            if (nextButton != null)
            {
                nextButton.gameObject.SetActive(multiPage);
                nextButton.interactable = multiPage && pageIndex < pages.Length - 1;
            }
        }
    }
}
