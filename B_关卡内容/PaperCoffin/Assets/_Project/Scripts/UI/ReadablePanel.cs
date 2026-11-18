using PaperCoffin.Game.Audio;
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

        [Tooltip("「合上」按钮（剧本 G-5）。打开时显示，锁定期间禁用")]
        [SerializeField]
        private Button closeButton;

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

        /// <summary>
        /// 外部锁定秒数（C-8 祖籍书剧情）：&gt; 0 时忽略 Esc / 右键 / 点暗背景等一切关闭请求，
        /// 按 unscaled 时间自动递减。死亡回档等代码路径直接调 <see cref="Close"/> 不受此锁影响。
        /// </summary>
        public float CloseLockSeconds { get; set; }

        /// <summary>当前页码（0 基）。</summary>
        public int PageIndex
        {
            get { return pageIndex; }
        }

        /// <summary>
        /// 当前页是否真的有正文显示（用户反馈 #6：祖籍书剧情据此确认「内容已呈现」）。
        /// 只看 IsOpen 不够——面板可能开着但正文为空（定义丢失 / 未接线）。
        /// </summary>
        public bool HasContent
        {
            get { return isOpen && bodyText != null && !string.IsNullOrEmpty(bodyText.text); }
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

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Close);
            }

            ConfigureBody();
            wired = true;
            ApplyPage();
        }

        /// <summary>
        /// 用户反馈 #2 / #6：长页正文溢出书页、压住「上一页 / 合上 / 下一页」。
        ///
        /// 场景里 bodyText 是固定 fontSize=30、autoSizing=0、overflowMode=Overflow，
        /// 且矩形只按 (x=-80, y=-140) 缩进 —— 主厅纸条第 2 页、《残缺的祖籍》
        /// 这种十几行的长正文会一直往下画到按钮区甚至面板外。
        /// 这里在运行时统一收敛：正文限制在「页码之下、按钮之上」的框里并自动缩字号，
        /// 再给书页加 RectMask2D 兜底裁切。不改场景资源，MansionBuilder 重建后依然生效。
        /// </summary>
        private void ConfigureBody()
        {
            const float leftRight = 40f;
            const float bottomMargin = 100f;   // 按钮 y=30、高 52 → 顶边约 56，留足余量
            const float topMargin = 72f;       // 页码指示器所在行

            var rt = bodyText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(leftRight, bottomMargin);
            rt.offsetMax = new Vector2(-leftRight, -topMargin);

            bodyText.alignment = TextAlignmentOptions.TopLeft;
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            bodyText.enableAutoSizing = true;
            bodyText.fontSizeMin = 12f;
            bodyText.fontSizeMax = 30f;
            bodyText.overflowMode = TextOverflowModes.Ellipsis;

            // 正文是书页的第一个子节点，天然压在按钮之下；再加遮罩防止极端长页外溢。
            bodyText.transform.SetAsFirstSibling();
            if (content != null && content.GetComponent<RectMask2D>() == null)
            {
                content.gameObject.AddComponent<RectMask2D>();
            }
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
            HorrorSfxDirector.PlayPageTurn(); // 打开书：真实翻页（皱巴巴纸张）音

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

            if (CloseLockSeconds > 0f)
            {
                CloseLockSeconds = Mathf.Max(0f, CloseLockSeconds - dt);
            }

            // 「合上」按钮：打开时显示；锁定期间（C-8 祖籍书剧情）禁用，强制读完。
            if (closeButton != null)
            {
                closeButton.gameObject.SetActive(isOpen);
                closeButton.interactable = CloseLockSeconds <= 0f;
            }

            if (isOpen && CloseLockSeconds <= 0f && pointer != null && Time.frameCount != openedFrame)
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
            HorrorSfxDirector.PlayPageTurn();
        }

        private void NextPage()
        {
            if (pageIndex >= pages.Length - 1)
            {
                return;
            }

            pageIndex++;
            ApplyPage();
            HorrorSfxDirector.PlayPageTurn();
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
