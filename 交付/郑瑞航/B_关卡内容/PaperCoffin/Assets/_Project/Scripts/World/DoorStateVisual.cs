using PaperCoffin.Game.Interaction;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 门热区的三态配色：可开（绿）/ 上锁（琥珀）/ 封死（红）。
    ///
    /// 状态来源是 <see cref="IHoverCursorProvider.CursorState"/>，也就是 <c>DoorInteractable</c>
    /// 已经算好的锁判定结果——这里不重复读 <c>DoorDefinition</c>，避免两处规则漂移。
    /// 因此拿到钥匙的那一刻，中堂的门会自己从琥珀变绿。
    ///
    /// 表现走 <see cref="HoverHighlight"/>：把三态色推成它的「常态色」，
    /// 悬停高亮仍由 <c>HoverHighlight</c> 用 <c>Mathf.Lerp</c> 追随，两者不打架。
    ///
    /// 门的状态只由 <c>GameStateManager</c> 改变，不需要每帧查询 → 按 <see cref="refreshInterval"/> 轮询。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorStateVisual : MonoBehaviour
    {
        [Header("注入（留空则自动在本物体上找）")]
        [Tooltip("提供 CursorState 的组件，通常是同物体上的 DoorInteractable")]
        [SerializeField]
        private MonoBehaviour cursorStateSource;

        [Tooltip("悬停高亮")]
        [SerializeField]
        private HoverHighlight highlight;

        [Tooltip("色块（留空则取子物体里的第一个 SpriteRenderer）")]
        [SerializeField]
        private SpriteRenderer block;

        [Header("三态颜色")]
        [Tooltip("可通行：绿 #2E6E4E")]
        [SerializeField]
        private Color openColor = new Color(0.180f, 0.431f, 0.306f, 1f);

        [Tooltip("上锁：琥珀 #8A6A2A")]
        [SerializeField]
        private Color lockedColor = new Color(0.541f, 0.416f, 0.165f, 1f);

        [Tooltip("封死：红 #8A2A2A")]
        [SerializeField]
        private Color sealedColor = new Color(0.541f, 0.165f, 0.165f, 1f);

        [Tooltip("轮询间隔（秒）。门状态只由 GameStateManager 改，不需每帧查询")]
        [SerializeField]
        private float refreshInterval = 0.2f;

        private IHoverCursorProvider provider;
        private PaperCoffin.Game.Interaction.CursorState appliedState;
        private bool hasApplied;
        private float nextRefreshTime;

        private void Awake()
        {
            provider = ResolveProvider();

            if (highlight == null)
            {
                highlight = GetComponent<HoverHighlight>();
            }

            if (block == null)
            {
                block = GetComponentInChildren<SpriteRenderer>();
            }

            // 首帧就把颜色摆对，避免 prefab 里烘的默认色在前几帧露出来。
            Refresh(true);
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefreshTime)
            {
                return;
            }

            Refresh(false);
        }

        private IHoverCursorProvider ResolveProvider()
        {
            var direct = cursorStateSource as IHoverCursorProvider;
            if (direct != null)
            {
                return direct;
            }

            // 自动兜底：本物体上的任意组件实现了这个接口就用它。
            var behaviours = GetComponents<MonoBehaviour>();
            for (var i = 0; i < behaviours.Length; i++)
            {
                var candidate = behaviours[i] as IHoverCursorProvider;
                if (candidate != null)
                {
                    return candidate;
                }
            }

            return null;
        }

        private void Refresh(bool force)
        {
            nextRefreshTime = Time.unscaledTime + Mathf.Max(0.02f, refreshInterval);

            var state = provider != null
                ? provider.CursorState
                : PaperCoffin.Game.Interaction.CursorState.Interactable;

            if (!force && hasApplied && state == appliedState)
            {
                return;
            }

            appliedState = state;
            hasApplied = true;

            var color = ColorFor(state);

            if (highlight != null)
            {
                highlight.SetColorPair(color, Lighten(color));
            }
            else if (block != null)
            {
                block.color = color;
            }
        }

        private Color ColorFor(PaperCoffin.Game.Interaction.CursorState state)
        {
            switch (state)
            {
                case PaperCoffin.Game.Interaction.CursorState.Sealed:
                    return sealedColor;

                case PaperCoffin.Game.Interaction.CursorState.Locked:
                    return lockedColor;

                default:
                    return openColor;
            }
        }

        private static Color Lighten(Color color)
        {
            return new Color(
                Mathf.Lerp(color.r, 1f, 0.25f),
                Mathf.Lerp(color.g, 1f, 0.25f),
                Mathf.Lerp(color.b, 1f, 0.25f),
                color.a);
        }
    }
}
