using System.Collections;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 区域表现层。订阅 <c>RoomChanged</c>，负责一次「切场景式」移动的完整演出：
    /// 淡出 → 切换激活的区域根 / 把玩家落到对应出生点并转向房内 → 淡入。
    ///
    /// 视角是第一人称：相机挂在玩家标记下（见 <see cref="PlayerLook"/>），
    /// 所以换房时本类只搬标记、只定朝向，相机自己跟过去。
    /// 订阅放在 <c>OnEnable</c>（早于任何 <c>Start</c>），因此
    /// <see cref="GameStateManager"/> 在 Start 里发的首次落地事件一定能收到，
    /// 不依赖两个脚本的 Start 执行顺序。
    ///
    /// 进门朝向 = <b>入口所在墙的对立面 + 斜角</b>（斜向构图）：刚穿过的那扇门因此
    /// 落在画面边缘，玩家一眼知道「我从哪来」。再配合转头限位，「转到背后」这件事
    /// 交给美术的 2D 插画承担（门画在画面下边缘），不靠真实转身。
    /// 那扇门还没画出来的过渡期，由画面下边缘的 BackHotspot 顶替「原路退回」。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomPresenter : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("全部区域根。生成器会把每个 RoomView 挂上来")]
        [SerializeField]
        private RoomView[] rooms = new RoomView[0];

        [Tooltip("全屏黑遮罩，淡入淡出靠它的 alpha")]
        [SerializeField]
        private Image fadeOverlay;

        [Tooltip("玩家标记 = 第一人称站立点。相机是它的子物体")]
        [SerializeField]
        private Transform playerMarker;

        [Tooltip("第一人称朝向。换房后自动转向房内")]
        [SerializeField]
        private PlayerLook playerLook;

        [Tooltip("锁门提示飘字。不属于任何区域根，切区域时不被连带禁用")]
        [SerializeField]
        private WorldHintLabel hintLabel;

        [Tooltip("房间表与门表。用来推算「进门朝向 = 入口所在墙的对立面 + 斜角」")]
        [SerializeField]
        private MansionLayout layout;

        [Tooltip("状态管理器。过渡期的「下边缘退回」要经它再走一次那扇门")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("时序（秒）")]
        [SerializeField]
        private float fadeOutDuration = 0.25f;

        [SerializeField]
        private float fadeInDuration = 0.25f;

        [Tooltip("玩家出生点在房间内的站位（相对区域根的世界偏移）")]
        [SerializeField]
        private Vector3 playerSpawnOffset = Vector3.zero;

        [Header("进门朝向（斜向构图）")]
        [Tooltip("斜角（度）。进门朝向在「入口墙的对面」基础上再朝右手边偏这么多，"
            + "好让刚穿过的那扇门落在画面边缘（美术的 2D 插画按同一套斜构图出图）")]
        [SerializeField]
        private float entrySkewDegrees = 25f;

        [Tooltip("普通房间的转头限位（度）")]
        [SerializeField]
        private float roomYawLimit = 15f;

        [Tooltip("走廊等大空间的转头限位（度）")]
        [SerializeField]
        private float corridorYawLimit = 30f;

        [Tooltip("除 RoomKind.Corridor 之外，也按走廊幅度转头的大空间（天井这类枢纽）")]
        [SerializeField]
        private string[] wideLookRoomIds = new string[] { "skywell" };

        private Coroutine routine;
        private RoomView currentRoom;

        /// <summary>来路：玩家是从哪个区域走进当前区域的。</summary>
        private string lastFromRoomId;

        /// <summary>来路：走进当前区域所经过的那扇门。</summary>
        private string lastViaDoorId;

        /// <summary>当前呈现的区域。</summary>
        public RoomView CurrentRoom
        {
            get { return currentRoom; }
        }

        /// <summary>过渡期：当前是否能沿原路退回（出生落地时为 false）。</summary>
        public bool CanGoBack
        {
            get { return !string.IsNullOrEmpty(lastFromRoomId) && !string.IsNullOrEmpty(lastViaDoorId); }
        }

        /// <summary>
        /// 过渡期：沿原路退回上一个区域（走同一扇门回另一端）。
        /// 2D 插画接入后，这个功能改由「画面下边缘那扇画出来的门」承担，
        /// 本方法仍是它的实现（热区点击 → TryGoBack）。
        /// </summary>
        public bool TryGoBack()
        {
            if (!CanGoBack || stateManager == null)
            {
                return false;
            }

            return stateManager.MoveTo(lastFromRoomId, lastViaDoorId);
        }

        /// <summary>
        /// 出生落地时没有来路，<see cref="CanGoBack"/> 为 false —— 这时下边缘热区改为
        /// <b>往前走</b>：取当前区域里第一扇走得通的门。
        /// 限制：只用于起始卧室这类<b>只有一个出口</b>的房间；多出口房间仍由门热区负责。
        /// </summary>
        public bool TryGoForward()
        {
            string nextRoomId;
            string doorId;
            if (!TryFindForwardDoor(out nextRoomId, out doorId))
            {
                return false;
            }

            return stateManager.MoveTo(nextRoomId, doorId);
        }

        /// <summary>下边缘热区是否该显示：能退回，或者能往前走。</summary>
        public bool CanGoAnywhere
        {
            get
            {
                if (CanGoBack)
                {
                    return true;
                }

                string nextRoomId;
                string doorId;
                return TryFindForwardDoor(out nextRoomId, out doorId);
            }
        }

        /// <summary>
        /// 找当前区域里第一扇<b>走得通</b>的门（方向判断由 <c>MoveTo</c> 之外的离线条件完成：
        /// 这里只做「这扇门连到别的房间」的静态筛选，锁没锁交给 MoveTo 最终裁决）。
        /// </summary>
        private bool TryFindForwardDoor(out string nextRoomId, out string doorId)
        {
            nextRoomId = null;
            doorId = null;

            if (stateManager == null || layout == null || currentRoom == null || layout.doors == null)
            {
                return false;
            }

            var roomId = currentRoom.RoomId;
            for (var i = 0; i < layout.doors.Length; i++)
            {
                var door = layout.doors[i];
                if (door == null || door.roomA == null || door.roomB == null)
                {
                    continue;
                }

                var isA = string.Equals(door.roomA.roomId, roomId, System.StringComparison.Ordinal);
                var isB = string.Equals(door.roomB.roomId, roomId, System.StringComparison.Ordinal);
                if (!isA && !isB)
                {
                    continue;
                }

                var target = isA ? door.roomB : door.roomA;
                if (target == null || string.IsNullOrEmpty(target.roomId))
                {
                    continue;
                }

                nextRoomId = target.roomId;
                doorId = door.doorId;
                return true;
            }

            return false;
        }

        private void OnEnable()
        {
            GameEvents.RoomChanged += HandleRoomChanged;
        }

        private void OnDisable()
        {
            GameEvents.RoomChanged -= HandleRoomChanged;
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            var target = FindView(toRoomId);
            if (target == null)
            {
                Debug.LogError("[PaperCoffin] RoomPresenter 找不到区域根 roomId = " + toRoomId, this);
                return;
            }

            // 首次落地（fromRoomId 为空）= 出生，直接对齐不做演出。
            var isFirstPlacement = string.IsNullOrEmpty(fromRoomId) && currentRoom == null;

            // 记下来路，供过渡期的下边缘退回使用；出生落地不记（出生不该能退回去）。
            if (isFirstPlacement)
            {
                lastFromRoomId = null;
                lastViaDoorId = null;
            }
            else if (!string.IsNullOrEmpty(fromRoomId) && !string.IsNullOrEmpty(viaDoorId))
            {
                lastFromRoomId = fromRoomId;
                lastViaDoorId = viaDoorId;
            }

            if (routine != null)
            {
                StopCoroutine(routine);
            }

            routine = StartCoroutine(isFirstPlacement
                ? SnapRoutine(target, viaDoorId)
                : TransitionRoutine(target, viaDoorId));
        }

        private RoomView FindView(string roomId)
        {
            if (rooms == null)
            {
                return null;
            }

            for (var i = 0; i < rooms.Length; i++)
            {
                var view = rooms[i];
                if (view != null && string.Equals(view.RoomId, roomId, System.StringComparison.Ordinal))
                {
                    return view;
                }
            }

            return null;
        }

        /// <summary>出生：不做淡入淡出，一次对齐到目标区域。</summary>
        private IEnumerator SnapRoutine(RoomView target, string viaDoorId)
        {
            SetFadeAlpha(0f);
            foreach (var view in rooms)
            {
                if (view != null)
                {
                    view.SetVisible(view == target);
                }
            }

            PlacePlayer(target, viaDoorId);
            FaceRoomInterior(target, viaDoorId);
            currentRoom = target;
            routine = null;
            yield break;
        }

        /// <summary>移动：淡出 → 切换 → 淡入。</summary>
        private IEnumerator TransitionRoutine(RoomView target, string viaDoorId)
        {
            if (hintLabel != null)
            {
                hintLabel.HideImmediate();
            }

            // 1) 淡出到全黑
            if (fadeOverlay != null)
            {
                var startAlpha = fadeOverlay.color.a;
                float t = 0f;
                while (t < fadeOutDuration)
                {
                    t += Time.deltaTime;
                    SetFadeAlpha(Mathf.Lerp(startAlpha, 1f, Mathf.Clamp01(t / fadeOutDuration)));
                    yield return null;
                }
            }

            SetFadeAlpha(1f);

            // 2) 黑屏中切换激活区域、搬玩家、定朝向
            foreach (var view in rooms)
            {
                if (view != null)
                {
                    view.SetVisible(view == target);
                }
            }

            PlacePlayer(target, viaDoorId);
            FaceRoomInterior(target, viaDoorId);
            currentRoom = target;

            // 3) 淡入
            if (fadeOverlay != null)
            {
                float t = 0f;
                while (t < fadeInDuration)
                {
                    t += Time.deltaTime;
                    SetFadeAlpha(Mathf.Lerp(1f, 0f, Mathf.Clamp01(t / fadeInDuration)));
                    yield return null;
                }
            }

            SetFadeAlpha(0f);
            routine = null;
        }

        /// <summary>
        /// 站位对齐后定朝向：<b>朝向 = 入口所在墙的对立面</b>，再朝右手边偏一个斜角，
        /// 同时按房间类型设好转头限位。出生落地（没有门信息）时退化为「朝房间中心」。
        /// </summary>
        private void FaceRoomInterior(RoomView target, string viaDoorId)
        {
            if (playerLook == null)
            {
                return;
            }

            float baseYaw;
            if (TryResolveEntryYaw(target.RoomId, viaDoorId, out baseYaw))
            {
                playerLook.SetView(baseYaw + entrySkewDegrees, ResolveYawLimit(target.RoomId));
                return;
            }

            // 出生点（以及数据缺入口点时的兜底）：朝房间中心。
            var toCenter = target.GetCenter() - playerMarker.position;
            toCenter.y = 0f;
            var centerYaw = toCenter.sqrMagnitude < 0.0001f
                ? playerLook.Yaw
                : Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
            playerLook.SetView(centerYaw, ResolveYawLimit(target.RoomId));
        }

        /// <summary>
        /// 从门表推出进门基准朝向：门开在房间的哪面墙，就往它的对面看。
        /// 找不到门（出生）或没有门表时返回 false。
        /// </summary>
        private bool TryResolveEntryYaw(string roomId, string viaDoorId, out float yaw)
        {
            yaw = 0f;
            if (layout == null || string.IsNullOrEmpty(viaDoorId))
            {
                return false;
            }

            var door = layout.FindDoor(viaDoorId);
            if (door == null)
            {
                return false;
            }

            Vector2 anchor;
            if (door.roomA != null && string.Equals(door.roomA.roomId, roomId, System.StringComparison.Ordinal))
            {
                anchor = door.anchorA;
            }
            else if (door.roomB != null && string.Equals(door.roomB.roomId, roomId, System.StringComparison.Ordinal))
            {
                anchor = door.anchorB;
            }
            else
            {
                return false;
            }

            yaw = YawFromExitAnchor(anchor);
            return true;
        }

        /// <summary>
        /// 门在哪面墙 → 进门要面朝它的对立面。
        /// 锚点约定：y≈0 南墙、y≈1 北墙、x≈0 西墙、x≈1 东墙。
        /// 世界映射 world = (−gridX, 0, −gridY)，所以北 = yaw 180、南 = 0、西 = 90、东 = 270。
        /// </summary>
        private static float YawFromExitAnchor(Vector2 anchor)
        {
            const float eps = 0.02f;

            if (anchor.y <= eps)
            {
                return 180f; // 从南墙进 → 面朝北
            }

            if (anchor.y >= 1f - eps)
            {
                return 0f; // 从北墙进 → 面朝南
            }

            if (anchor.x <= eps)
            {
                return 270f; // 从西墙进 → 面朝东
            }

            if (anchor.x >= 1f - eps)
            {
                return 90f; // 从东墙进 → 面朝西
            }

            return 180f; // 兜底（数据异常时按面朝北处理）
        }

        /// <summary>转头限位：走廊与枢纽大空间放宽，普通房间收窄。</summary>
        private float ResolveYawLimit(string roomId)
        {
            if (layout != null)
            {
                var room = layout.FindRoom(roomId);
                if (room != null && room.kind == RoomKind.Corridor)
                {
                    return corridorYawLimit;
                }
            }

            if (wideLookRoomIds != null)
            {
                for (var i = 0; i < wideLookRoomIds.Length; i++)
                {
                    if (string.Equals(wideLookRoomIds[i], roomId, System.StringComparison.Ordinal))
                    {
                        return corridorYawLimit;
                    }
                }
            }

            return roomYawLimit;
        }

        /// <summary>把玩家标记落到 <c>EntryPoint_{viaDoorId}</c>。</summary>
        private void PlacePlayer(RoomView target, string viaDoorId)
        {
            if (playerMarker == null)
            {
                return;
            }

            var entry = target.GetEntryPoint(viaDoorId);
            var position = entry != null ? entry.position : target.GetCenter();

            if (entry == null && !string.IsNullOrEmpty(viaDoorId))
            {
                Debug.LogWarning(
                    "[PaperCoffin] 区域 " + target.RoomId + " 缺少出生点 EntryPoint_" + viaDoorId + "，已回落到区域中心。",
                    target);
            }

            playerMarker.position = position + playerSpawnOffset;
        }

        private void SetFadeAlpha(float alpha)
        {
            if (fadeOverlay == null)
            {
                return;
            }

            var color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;

            var shouldBlock = alpha > 0.001f;
            if (fadeOverlay.raycastTarget != shouldBlock)
            {
                // 黑屏期间挡掉点击，避免「看不见时误触发门」。
                fadeOverlay.raycastTarget = shouldBlock;
            }
        }
    }
}
