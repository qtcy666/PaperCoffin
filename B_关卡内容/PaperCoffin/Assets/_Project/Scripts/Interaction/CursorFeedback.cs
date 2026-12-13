using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 光标反馈。骨架期用一个自绘的 UI 方块当指针（不产生任何 PNG 素材），
    /// 按三种反馈状态换色：可交互（偏白）/ 锁定（黄褐）/ 封死（暗红）。
    ///
    /// 跟随与换色都是插值，指针位置每帧对齐屏幕坐标（这是跟随，不算跳变）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CursorFeedback : MonoBehaviour
    {
        /// <summary>
        /// 屏幕热点（ScreenHotspotButton）是否悬停。InteractionManager 的 3D 射线
        /// 在纯 2D 画面里永远命不中，所以由热点自己置位，避免每帧被重置成 Default。
        /// </summary>
        public static bool HotspotHovered;

        [Header("注入")]
        [Tooltip("实现 IPointerSource 的组件（LegacyPointerSource）")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Tooltip("自绘指针。挂在一个 Overlay Canvas 下")]
        [SerializeField]
        private RectTransform cursorVisual;

        [Tooltip("自绘指针的着色组件")]
        [SerializeField]
        private Graphic cursorGraphic;

        [Header("系统光标")]
        [Tooltip("勾上则隐藏系统光标（用自绘指针）。批处理下无副作用")]
        [SerializeField]
        private bool hideSystemCursor = false;

        [Header("状态颜色")]
        [SerializeField]
        private Color defaultColor = new Color(1f, 1f, 1f, 0.9f);

        [SerializeField]
        private Color interactableColor = new Color(1f, 1f, 1f, 0.95f);

        [SerializeField]
        private Color lockedColor = new Color(0.85f, 0.66f, 0.25f, 0.95f);

        [SerializeField]
        private Color sealedColor = new Color(0.78f, 0.24f, 0.24f, 0.95f);

        [Tooltip("换色追随速度")]
        [SerializeField]
        private float colorLerpSpeed = 14f;

        private IPointerSource pointer;
        private CursorState state = CursorState.Default;
        private Color currentColor;
        private Texture2D handCursor;
        private Texture2D handCursorCopy;
        private bool handCursorResolved;

        /// <summary>由屏幕热点调用：进入 / 离开热点时切换手形光标。</summary>
        public static void SetHotspotHover(bool hovered)
        {
            HotspotHovered = hovered;
            var feedback = FindAnyObjectByType<CursorFeedback>();
            if (feedback == null)
            {
                return;
            }

            feedback.SetState(hovered ? CursorState.Interactable : CursorState.Default);
        }

        /// <summary>当前光标状态。</summary>
        public CursorState State
        {
            get { return state; }
        }

        private void Awake()
        {
            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null)
            {
                Debug.LogError(
                    "[PaperCoffin] CursorFeedback 未注入 IPointerSource（应指向 LegacyPointerSource），指针将不跟随鼠标。",
                    this);
            }

            currentColor = defaultColor;
            ApplyColor(currentColor);

            // 屏幕空间架构下用系统光标（更精确、不挡画面）；
            // 自绘方块只在需要完全自定义光标时才启用。
            if (!hideSystemCursor && cursorVisual != null)
            {
                cursorVisual.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (hideSystemCursor)
            {
                Cursor.visible = false;
            }
        }

        private void OnDisable()
        {
            // 退出游玩（含切场景、停止播放）时恢复系统光标，
            // 否则编辑器里会出现「鼠标不见了」的假故障。
            HotspotHovered = false;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            if (handCursorCopy != null)
            {
                Destroy(handCursorCopy);
                handCursorCopy = null;
            }
            handCursor = null;
            handCursorResolved = false;
        }

        /// <summary>设置光标状态。</summary>
        public void SetState(CursorState newState)
        {
            // 2D 热点已经命中时，3D 射线的 Default 不能把它覆盖掉。
            if (HotspotHovered && newState == CursorState.Default)
            {
                newState = CursorState.Interactable;
            }

            state = newState;
            ApplySystemCursor();
        }

        /// <summary>
        /// 命中任意热点就用正式手形光标 cursor_hand；离开热点恢复系统默认箭头。
        /// 自绘指针开启时由它自己着色，不改系统光标，避免两套指针打架。
        /// </summary>
        private void ApplySystemCursor()
        {
            if (hideSystemCursor)
            {
                return;
            }

            if (!handCursorResolved)
            {
                handCursorResolved = true;
                var ui = UIManager.Active != null ? UIManager.Active : FindAnyObjectByType<UIManager>();
                var library = ui != null ? ui.ArtLibrary : null;
                var sprite = library != null ? library.FindUi("cursor_hand") : null;
                handCursor = MakeReadableHandCursor(sprite);
            }

            if (state == CursorState.Default || handCursor == null || !handCursor.isReadable)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                return;
            }

            Cursor.SetCursor(handCursor, Vector2.zero, CursorMode.Auto);
        }

        /// <summary>
        /// 编辑器里源贴图是 CPU 可读的，正式构建里导入贴图默认 isReadable=0：
        /// Cursor.SetCursor(..., CursorMode.Auto) 会报 "was not CPU accessible"
        /// 并静默退回系统箭头，造成「编辑器有手形光标、exe 没有」的差异。
        /// 先从源头把导入设置改为可读，这里再按 sprite 区域做一次可读拷贝兜底，
        /// 保证两端行为一致，且不会把整张 UI 图集当成光标。
        /// </summary>
        private Texture2D MakeReadableHandCursor(Sprite sprite)
        {
            if (sprite == null) return null;
            var source = sprite.texture;
            if (source == null) return null;
            var rect = sprite.textureRect;
            var w = Mathf.Max(1, Mathf.RoundToInt(rect.width));
            var h = Mathf.Max(1, Mathf.RoundToInt(rect.height));
            var x = Mathf.Max(0, Mathf.RoundToInt(rect.x));
            var y = Mathf.Max(0, Mathf.RoundToInt(rect.y));

            if (source.isReadable)
            {
                if (x == 0 && y == 0 && w == source.width && h == source.height) return source;
                var direct = new Texture2D(w, h, TextureFormat.ARGB32, false);
                direct.SetPixels(source.GetPixels(x, y, w, h));
                direct.Apply(false, false);
                handCursorCopy = direct;
                return direct;
            }

            // 兜底：未开 isReadable 的构建用 GPU→CPU 拷贝裁出单张光标。
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(w, h, TextureFormat.ARGB32, false);
                copy.ReadPixels(new Rect(x, y, w, h), 0, 0);
                copy.Apply(false, false);
                handCursorCopy = copy;
                return copy;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[PaperCoffin] CURSOR_READABLE=FAIL 手形光标回退系统箭头：" + ex.Message);
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private void Update()
        {
            if (pointer != null && cursorVisual != null)
            {
                cursorVisual.position = pointer.ScreenPosition;
            }

            currentColor = Color.Lerp(currentColor, ResolveColor(state), Mathf.Clamp01(colorLerpSpeed * Time.deltaTime));
            ApplyColor(currentColor);
        }

        private Color ResolveColor(CursorState cursorState)
        {
            switch (cursorState)
            {
                case CursorState.Interactable:
                    return interactableColor;
                case CursorState.Locked:
                    return lockedColor;
                case CursorState.Sealed:
                    return sealedColor;
                default:
                    return defaultColor;
            }
        }

        private void ApplyColor(Color color)
        {
            if (cursorGraphic != null)
            {
                cursorGraphic.color = color;
            }
        }
    }
}
