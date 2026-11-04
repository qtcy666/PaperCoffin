using PaperCoffin.Game.Core;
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
            Cursor.visible = true;
        }

        /// <summary>设置光标状态。</summary>
        public void SetState(CursorState newState)
        {
            state = newState;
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
