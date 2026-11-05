using System.Collections.Generic;
using PaperCoffin.Game.Interaction;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 游戏内热点定位工具。
    ///
    /// 用法（运行 Mansion.unity，按 F1 进入定位模式）：
    ///   · 鼠标左键按住黄色框拖动 → 把框拖到画面里的门洞上（点空白拖动 = 移动当前选中的框）
    ///   · 点击某个框 → 选中它（变绿）
    ///   · [ ] 键 → 缩小 / 放大选中框
    ///   · 方向键 → 微调选中框（按住 Shift 是细调）
    ///   · Tab → 循环选中下一扇门
    ///   · R → 重置选中框为内置数据
    ///   · S → 保存全部（写 hotspot_calibration.json，游戏启动自动加载）
    ///   · F1 → 退出定位模式
    ///
    /// 定位模式下普通点击不会开门（InteractionManager 已被拦掉）。
    /// 拖拽时实时写入校准覆盖层，binder 下一帧就把门碰撞体挪过去，
    /// 所以「框」和「能点的门」永远在一起。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotspotCalibrator : MonoBehaviour
    {
        /// <summary>定位模式全局开关（InteractionManager 靠它拦截普通点击）。</summary>
        public static bool Active { get; private set; }

        [Header("注入")]
        [SerializeField] private RoomArtBackdrop backdrop;
        [SerializeField] private RoomPresenter presenter;

        private Camera cam;
        private readonly List<Item> items = new List<Item>();
        private Item selected;
        private bool dragging;
        private Vector2 dragOffsetLocal;
        private string lastKey = "";

        private sealed class Item
        {
            public string RoomId;
            public bool Facing;
            public string DoorId;
            public Rect Uv;
            public GameObject Quad;
            public MeshRenderer QuadRenderer;
        }

        private void Awake()
        {
            if (backdrop == null)
            {
                backdrop = GetComponent<RoomArtBackdrop>();
            }

            if (presenter == null)
            {
                presenter = Object.FindAnyObjectByType<RoomPresenter>();
            }

            cam = Camera.main;
        }

        private void OnEnable()
        {
            SceneHotspots.TryAutoLoad();
        }

        private void Update()
        {
            if (backdrop == null || presenter == null || cam == null ||
                !backdrop.gameObject.activeInHierarchy)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.F1))
            {
                SetActive(!Active);
            }

            if (!Active)
            {
                return;
            }

            // 房间 / 视向切换 → 重建条目。
            // facing 用和 binder 完全一样的算法，保证保存后能命中。
            var room = presenter.CurrentRoom;
            var roomId = room != null ? room.RoomId : string.Empty;
            var facingNorth = backdrop.CurrentFacingNorth;
            var facing = facingNorth;
            if (string.IsNullOrEmpty(roomId) || !SceneHotspots.HasLayout(roomId, facing))
            {
                facing = !facingNorth;
            }

            var key = roomId + "|" + facing;
            if (key != lastKey)
            {
                Rebuild(roomId, facing);
                lastKey = key;
            }

            if (items.Count == 0)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Tab))
            {
                SelectNext();
            }

            if (selected != null && Input.GetKeyDown(KeyCode.R))
            {
                ResetSelected();
            }

            if (Input.GetKeyDown(KeyCode.S))
            {
                SaveAll();
            }

            if (selected != null)
            {
                var scaleStep = Input.GetKey(KeyCode.LeftShift) ? 0.003f : 0.02f;
                if (Input.GetKeyDown(KeyCode.RightBracket))
                {
                    Grow(scaleStep);
                }

                if (Input.GetKeyDown(KeyCode.LeftBracket))
                {
                    Grow(-scaleStep);
                }

                var moveStep = Input.GetKey(KeyCode.LeftShift) ? 0.002f : 0.008f;
                if (Input.GetKey(KeyCode.UpArrow))
                {
                    Move(0f, moveStep);
                }

                if (Input.GetKey(KeyCode.DownArrow))
                {
                    Move(0f, -moveStep);
                }

                if (Input.GetKey(KeyCode.LeftArrow))
                {
                    Move(-moveStep, 0f);
                }

                if (Input.GetKey(KeyCode.RightArrow))
                {
                    Move(moveStep, 0f);
                }
            }

            // 鼠标拖拽
            if (Input.GetMouseButtonDown(0))
            {
                BeginDrag();
            }

            if (dragging && Input.GetMouseButton(0))
            {
                UpdateDrag();
            }

            if (Input.GetMouseButtonUp(0))
            {
                dragging = false;
            }

            UpdateQuads();
        }

        private void SetActive(bool on)
        {
            Active = on;

            if (on)
            {
                lastKey = "";
                if (backdrop.HasActiveArt)
                {
                    Debug.Log("[热点校准] 已进入定位模式：拖动黄色框到画面门洞；"
                              + "[ ] 缩放；方向键微调；Tab 切门；R 重置；S 保存；F1 退出。");
                }
                else
                {
                    Debug.Log("[热点校准] 当前房间没有插画，热点用贴墙逻辑，无需校准。F1 退出。");
                }
            }
            else
            {
                DestroyItems();
                Debug.Log("[热点校准] 已退出定位模式。");
            }
        }

        private void Rebuild(string roomId, bool facing)
        {
            DestroyItems();

            if (!backdrop.HasActiveArt)
            {
                return;
            }

            var doors = Object.FindObjectsByType<DoorInteractable>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (var i = 0; i < doors.Length; i++)
            {
                var door = doors[i];
                var item = new Item
                {
                    RoomId = roomId,
                    Facing = facing,
                    DoorId = door.InteractionId,
                };

                SceneHotspots.Entry entry;
                Rect uv;
                if (SceneHotspots.TryGetOverride(roomId, facing, door.InteractionId, out uv))
                {
                    item.Uv = uv;
                }
                else if (SceneHotspots.TryGet(roomId, facing, door.InteractionId, out entry))
                {
                    item.Uv = entry.Uv;
                }
                else
                {
                    // 没标过的门：给一个画面中央偏下的默认框，玩家自己拖。
                    item.Uv = new Rect(0.46f, 0.40f, 0.18f, 0.26f);
                }

                items.Add(item);
            }

            if (items.Count > 0)
            {
                selected = items[0];
            }

            UpdateQuads();
        }

        private void DestroyItems()
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Quad != null)
                {
                    Destroy(items[i].Quad);
                }
            }

            items.Clear();
            selected = null;
            dragging = false;
        }

        private void SelectNext()
        {
            if (items.Count == 0)
            {
                return;
            }

            var idx = selected != null ? items.IndexOf(selected) : -1;
            idx = (idx + 1) % items.Count;
            selected = items[idx];
            Debug.Log("[热点校准] 选中 " + selected.DoorId);
        }

        private void ResetSelected()
        {
            var s = selected;
            SceneHotspots.Entry entry;
            Rect uv;
            if (SceneHotspots.TryGet(s.RoomId, s.Facing, s.DoorId, out entry))
            {
                uv = entry.Uv;
            }
            else
            {
                uv = new Rect(0.46f, 0.40f, 0.18f, 0.26f);
            }

            SceneHotspots.ClearOverride(s.RoomId, s.Facing, s.DoorId);
            s.Uv = uv;
            Debug.Log("[热点校准] 重置 " + s.DoorId + " 为内置位置。");
        }

        private void Grow(float step)
        {
            var s = selected;
            var w = Mathf.Clamp(s.Uv.width + step, 0.02f, 0.9f);
            var h = Mathf.Clamp(s.Uv.height + step, 0.02f, 0.95f);
            var nx = s.Uv.x + (s.Uv.width - w) * 0.5f;
            var ny = s.Uv.y + (s.Uv.height - h) * 0.5f;
            s.Uv = new Rect(nx, ny, w, h);
            PushSelectedOverride();
        }

        private void Move(float dx, float dy)
        {
            var s = selected;
            s.Uv = new Rect(
                Mathf.Clamp01(s.Uv.x + dx),
                Mathf.Clamp01(s.Uv.y + dy),
                s.Uv.width,
                s.Uv.height);
            PushSelectedOverride();
        }

        /// <summary>拖拽 / 微调期间实时写校准覆盖层，binder 下一帧就把门挪过去。</summary>
        private void PushSelectedOverride()
        {
            var s = selected;
            SceneHotspots.SetOverride(s.RoomId, s.Facing, s.DoorId, s.Uv);
        }

        private void BeginDrag()
        {
            var world = RaycastPlane();
            if (world == null)
            {
                return;
            }

            var local = backdrop.transform.InverseTransformPoint(world.Value);
            var viewHeight = ViewHeight();
            var viewWidth = viewHeight * cam.aspect;

            // 先看点中了哪个框
            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var cx = (it.Uv.center.x - 0.5f) * viewWidth;
                var cy = (it.Uv.center.y - 0.5f) * viewHeight;
                var hw = it.Uv.width * viewWidth * 0.5f;
                var hh = it.Uv.height * viewHeight * 0.5f;
                if (Mathf.Abs(local.x - cx) <= hw && Mathf.Abs(local.y - cy) <= hh)
                {
                    selected = it;
                    dragOffsetLocal = new Vector2(local.x - cx, local.y - cy);
                    dragging = true;
                    return;
                }
            }

            // 点空白：拖当前选中的框
            if (selected != null)
            {
                var cx = (selected.Uv.center.x - 0.5f) * viewWidth;
                var cy = (selected.Uv.center.y - 0.5f) * viewHeight;
                dragOffsetLocal = new Vector2(local.x - cx, local.y - cy);
                dragging = true;
            }
        }

        private void UpdateDrag()
        {
            var world = RaycastPlane();
            if (world == null || selected == null)
            {
                return;
            }

            var local = backdrop.transform.InverseTransformPoint(world.Value);
            var viewHeight = ViewHeight();
            var viewWidth = viewHeight * cam.aspect;

            var cx = Mathf.Clamp01((local.x - dragOffsetLocal.x) / viewWidth + 0.5f);
            var cy = Mathf.Clamp01((local.y - dragOffsetLocal.y) / viewHeight + 0.5f);

            selected.Uv = new Rect(
                Mathf.Clamp01(cx - selected.Uv.width * 0.5f),
                Mathf.Clamp01(cy - selected.Uv.height * 0.5f),
                selected.Uv.width,
                selected.Uv.height);
            PushSelectedOverride();
        }

        private Vector3? RaycastPlane()
        {
            if (cam == null)
            {
                return null;
            }

            var ray = cam.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(backdrop.transform.forward, backdrop.transform.position);
            float dist;
            if (plane.Raycast(ray, out dist))
            {
                return ray.GetPoint(dist);
            }

            return null;
        }

        private float ViewHeight()
        {
            return 2f * backdrop.Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        private void UpdateQuads()
        {
            if (items.Count == 0)
            {
                return;
            }

            var viewHeight = ViewHeight();
            var viewWidth = viewHeight * cam.aspect;
            var toCam = (cam.transform.position - backdrop.transform.position).normalized;

            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.Quad == null)
                {
                    BuildQuad(it);
                    if (it.Quad == null)
                    {
                        continue;
                    }
                }

                var plane = backdrop.transform;
                var centerLocal = new Vector3(
                    (it.Uv.center.x - 0.5f) * viewWidth,
                    (it.Uv.center.y - 0.5f) * viewHeight,
                    0f);

                it.Quad.transform.position = plane.TransformPoint(centerLocal) + toCam * 0.03f;
                it.Quad.transform.rotation = plane.rotation;
                it.Quad.transform.localScale = new Vector3(
                    Mathf.Max(0.05f, it.Uv.width * viewWidth),
                    Mathf.Max(0.05f, it.Uv.height * viewHeight),
                    1f);

                var color = it == selected
                    ? new Color(0.25f, 1f, 0.45f, 0.5f)
                    : new Color(1f, 0.85f, 0.2f, 0.3f);
                it.QuadRenderer.sharedMaterial.SetColor("_BaseColor", color);
            }
        }

        private void BuildQuad(Item it)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "_CalibQuad_" + it.DoorId;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                Object.Destroy(collider);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogWarning("[热点校准] 找不到 URP/Unlit shader，定位框不可见。");
                Object.Destroy(go);
                return;
            }

            var mat = new Material(shader);
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f); // Alpha
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f); // 双面，防朝向歧义
            mat.renderQueue = 3000;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            renderer.sharedMaterial = mat;

            it.Quad = go;
            it.QuadRenderer = renderer;
        }

        private void SaveAll()
        {
            for (var i = 0; i < items.Count; i++)
            {
                var it = items[i];
                SceneHotspots.SetOverride(it.RoomId, it.Facing, it.DoorId, it.Uv);
            }

            var ok = SceneHotspots.SaveOverridesFile();
            Debug.Log("[热点校准] 已保存 " + items.Count + " 条"
                      + (ok ? "：" : "（写盘失败！）")
                      + SceneHotspots.OverrideFilePath
                      + "  |  镜像：" + SceneHotspots.OverrideMirrorPath);
        }
    }
}
