using System.Collections.Generic;
using PaperCoffin.Game.Interaction;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 把门热区从「贴在房间墙上」改到「贴在插画画面的对应位置」。
    ///
    /// 为什么必须这么做：美术的终稿是固定机位的 16:9 全屏插画，
    /// 天井北墙一次就并排画了三扇门。而 <c>MansionBuilder.BuildDoorHotspot</c>
    /// 是按「anchor 落在哪面墙」来放热区的，一个视向只表达得了一扇门。
    /// 结果是：画面里三扇门，但只有一扇能点中，而且位置偏到墙上去了。
    ///
    /// 这里不改生成器，只在运行时把热区挪到插画平面上的 UV 位置：
    /// <code>
    /// world = plane.position
    ///       + plane.right * ((u - 0.5) * viewWidth)
    ///       + plane.up    * ((v - 0.5) * viewHeight)
    /// </code>
    /// 其中 viewWidth/Height 是 <b>可见视野</b>，不含 overscan
    /// —— overscan 只是把平面放大出可转头的余量，不改变 UV 的语义。
    ///
    /// 没有配 UV 的房间（终稿只画了 5 个区域）整段跳过，回落到原来的贴墙逻辑。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArtHotspotBinder : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField] private RoomPresenter presenter;
        [SerializeField] private RoomArtBackdrop backdrop;
        [SerializeField] private PlayerLook look;
        [SerializeField] private Camera targetCamera;

        [Tooltip("热点比美术框放大多少倍。美术框是「洞口范围」，留一点余量更好点")]
        [SerializeField] private float hitPadding = 1.12f;

        private struct Snapshot
        {
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 ColliderSize;
            public bool ColliderEnabled;
        }

        private readonly Dictionary<DoorInteractable, Snapshot> saved =
            new Dictionary<DoorInteractable, Snapshot>();

        private readonly List<DoorInteractable> doors = new List<DoorInteractable>();
        private string lastKey;

        private void LateUpdate()
        {
            if (presenter == null || backdrop == null || targetCamera == null)
            {
                return;
            }

            var room = presenter.CurrentRoom;
            var roomId = room != null ? room.RoomId : null;

            // 方向必须和插画层一致：插画在换房瞬间按当时的基准朝向定格，
            // 之后不随转头变化。用 look.Yaw 实时判会踩到进场斜构（如 295°）
            // 把北向图误判成南向，导致整段跳过。
            var hasArt = backdrop.HasActiveArt;
            var facingNorth = backdrop.CurrentFacingNorth;

            // 单一视向的房间（美术只给了一个朝向的图，如起始卧室）允许反向查表。
            var facing = facingNorth;
            if (string.IsNullOrEmpty(roomId) || !SceneHotspots.HasLayout(roomId, facing))
            {
                facing = !facingNorth;
            }

            var useLayout = hasArt && (SceneHotspots.HasLayout(roomId, facing)
                                       || SceneHotspots.HasOverrideLayout(roomId, facing));
            var key = (roomId ?? "-") + "|" + facing + "|" + hasArt + "|" + useLayout;

            if (!string.Equals(key, lastKey, System.StringComparison.Ordinal))
            {
                RestoreAll();
                lastKey = key;
                doors.Clear();

                if (hasArt)
                {
                    // 只在换房 / 换视向时收集一次，避免每帧全场景查找。
                    var found = FindObjectsByType<DoorInteractable>(
                        FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    for (var i = 0; i < found.Length; i++)
                    {
                        doors.Add(found[i]);
                    }
                }
            }

            if (!hasArt)
            {
                return;
            }

            var plane = backdrop.transform;
            var halfFov = targetCamera.fieldOfView * 0.5f;
            var viewHeight = 2f * backdrop.Distance * Mathf.Tan(halfFov * Mathf.Deg2Rad);
            var viewWidth = viewHeight * Mathf.Max(0.1f, targetCamera.aspect);

            for (var i = 0; i < doors.Count; i++)
            {
                var door = doors[i];
                if (door == null)
                {
                    continue;
                }

                var collider = door.GetComponent<Collider>();
                SaveIfNeeded(door, collider);

                // 有插画就一定有画面：占位方块和文字标签一律藏掉，
                // 否则一个 2×3 米的块糊在 2.5 米远处，几乎占满小半个屏幕。
                HideVisual(door.transform);

                if (!useLayout)
                {
                    // 有插画但没有门位标注（如走廊）：保留碰撞体原状可点，
                    // 但不再显示占位块，避免错位的框在画面上乱飘。
                    if (collider != null)
                    {
                        collider.enabled = true;
                    }

                    continue;
                }

                SceneHotspots.Entry entry;
                var hasUv = SceneHotspots.TryGetEffective(roomId, facing, door.InteractionId, out entry);

                if (!hasUv)
                {
                    // 这张插画里没有这扇门：藏起来，否则它会飘在墙上乱点。
                    if (collider != null)
                    {
                        collider.enabled = false;
                    }

                    continue;
                }

                var uv = entry.Uv;
                var localX = (uv.x + uv.width * 0.5f - 0.5f) * viewWidth;
                var localY = (uv.y + uv.height * 0.5f - 0.5f) * viewHeight;

                door.transform.position = plane.position
                                          + plane.right * localX
                                          + plane.up * localY;
                door.transform.rotation = plane.rotation;

                // 插画画面上已经有门了：把占位的 2×3 方块和文字标签藏起来，
                // 只留不可见的碰撞体。否则一个 2m×3m 的方块糊在 2.5 米远处，
                // 能占掉小半个屏幕。
                HideVisual(door.transform);

                if (collider != null)
                {
                    collider.enabled = true;
                    var box = collider as BoxCollider;
                    if (box != null)
                    {
                        box.size = new Vector3(
                            Mathf.Max(0.2f, uv.width * viewWidth * hitPadding),
                            Mathf.Max(0.2f, uv.height * viewHeight * hitPadding),
                            0.35f);
                    }
                }
            }
        }

        /// <summary>藏掉 / 恢复 DoorHotspot 预制体里的占位视觉（Block 方块 + Label 文字）。</summary>
        private static void HideVisual(Transform doorRoot, bool visible)
        {
            var block = doorRoot.Find("Block");
            if (block != null)
            {
                block.gameObject.SetActive(visible);
            }

            var label = doorRoot.Find("Label");
            if (label != null)
            {
                label.gameObject.SetActive(visible);
            }
        }

        /// <summary>藏掉 DoorHotspot 预制体里的占位视觉（Block 方块 + Label 文字）。</summary>
        private static void HideVisual(Transform doorRoot)
        {
            HideVisual(doorRoot, false);
        }

        private void SaveIfNeeded(DoorInteractable door, Collider collider)
        {
            if (saved.ContainsKey(door))
            {
                return;
            }

            var box = collider as BoxCollider;
            saved[door] = new Snapshot
            {
                LocalPosition = door.transform.localPosition,
                LocalRotation = door.transform.localRotation,
                ColliderSize = box != null ? box.size : Vector3.zero,
                ColliderEnabled = collider != null && collider.enabled,
            };
        }

        private void RestoreAll()
        {
            foreach (var pair in saved)
            {
                var door = pair.Key;
                if (door == null)
                {
                    continue;
                }

                var snap = pair.Value;
                door.transform.localPosition = snap.LocalPosition;
                door.transform.localRotation = snap.LocalRotation;

                // 离开插画房间时把占位视觉恢复出来：没有插画画面，还是需要 3D 占位块顶住。
                HideVisual(door.transform, false);

                var box = door.GetComponent<BoxCollider>();
                if (box != null && snap.ColliderSize != Vector3.zero)
                {
                    box.size = snap.ColliderSize;
                }

                var collider = door.GetComponent<Collider>();
                if (collider != null)
                {
                    collider.enabled = snap.ColliderEnabled;
                }
            }

            saved.Clear();
        }

        public void Bind(RoomPresenter roomPresenter, RoomArtBackdrop artBackdrop,
            PlayerLook playerLook, Camera cam)
        {
            presenter = roomPresenter;
            backdrop = artBackdrop;
            look = playerLook;
            targetCamera = cam;
            lastKey = null;
            RestoreAll();
            doors.Clear();
        }
    }
}
