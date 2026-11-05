using System.Collections;
using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 房间画面控制器：固定机位、全屏插画、屏幕空间热点。
    ///
    /// 一次「房间 + 视向」= 一张 16:9 插画 + 一组 UV 热点。
    /// 换房 / 换视向只做两件事：换图、按 UV 重建热点；不再有任何 3D 相机、碰撞体或朝向计算，
    /// 所以不会出现「转到画面外」或「看着门点不到」。
    ///
    /// 视向切换（A/D、←/→、屏幕左右箭头）用于查看房间的不同墙面；
    /// 每扇门只出现在它所在那面墙的页里，点门即走到相邻房间。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenRoomPresenter : MonoBehaviour
    {
        [Header("数据")]
        [SerializeField] private RoomViewArt art;
        [SerializeField] private MansionLayout layout;

        [Header("注入")]
        [SerializeField] private GameStateManager stateManager;
        [SerializeField] private UIManager uiManager;

        [Tooltip("房间表现层。换房有 0.25s 黑场，热点必须等新房间真正激活后再建")]
        [SerializeField] private RoomPresenter roomPresenter;

        [Header("画面")]
        [SerializeField] private Image background;
        [SerializeField] private RectTransform hotspotLayer;
        [SerializeField] private CanvasGroup pageGroup;
        [SerializeField] private Button leftArrow;
        [SerializeField] private Button rightArrow;
        [SerializeField] private TMP_Text roomLabel;
        [SerializeField] private TMP_Text pageLabel;
        [SerializeField] private TMP_Text hoverLabel;

        [Header("时序")]
        [SerializeField] private float fadeInDuration = 0.16f;
        [SerializeField] private float turnCooldown = 0.22f;

        [Tooltip("鼠标移到画面边缘时自动朝该方向探头转头（多视角房间才生效）")]
        [SerializeField] private float edgePeekThreshold = 0.07f;

        private readonly List<RoomViewArt.Page> pages = new List<RoomViewArt.Page>();
        private string currentRoomId;
        private int pageIndex;
        private Coroutine fadeRoutine;
        private float nextTurnTime;
        private bool debugHotspots;
        private bool wasBlockedByModal;
        private readonly HashSet<string> enteredRooms = new HashSet<string>(System.StringComparer.Ordinal);

        /// <summary>模态面板打开时热点不响应。</summary>
        public bool IsBlockedByModal
        {
            get { return uiManager != null && uiManager.IsModalOpen; }
        }

        /// <summary>当前页（没有画面时为 null）。</summary>
        public RoomViewArt.Page CurrentPage
        {
            get { return pageIndex >= 0 && pageIndex < pages.Count ? pages[pageIndex] : null; }
        }

        /// <summary>底部悬停文字（测试与调试用）。</summary>
        public string HoverText
        {
            get { return hoverLabel != null ? hoverLabel.text : string.Empty; }
        }

        /// <summary>全屏背景 Image（测试与调试用）。</summary>
        public Image Background
        {
            get { return background; }
        }

        public string CurrentRoomId
        {
            get { return currentRoomId; }
        }

        /// <summary>当前房间的视向页数（没有画面时为 0）。</summary>
        public int PageCount
        {
            get { return pages.Count; }
        }

        /// <summary>当前页码（0 基）。</summary>
        public int PageIndex
        {
            get { return pageIndex; }
        }

        private void OnEnable()
        {
            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.SaveLoaded += HandleSaveLoaded;
        }

        private void OnDisable()
        {
            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
        }

        private void HandleSaveLoaded()
        {
            // 死亡回档把背包 / flags / 钥匙回滚后，已拾取点位可能重新出现。
            if (CurrentPage != null)
            {
                RebuildHotspots(CurrentPage);
            }
        }

        private void Start()
        {
            if (leftArrow != null)
            {
                leftArrow.onClick.AddListener(() => Turn(-1));
            }

            if (rightArrow != null)
            {
                rightArrow.onClick.AddListener(() => Turn(1));
            }

            // GameStateManager 的首次落地一般早于 Start（Awake/OnEnable 顺序不保证），
            // 这里补一次渲染，保证进游戏就有画面。
            if (stateManager != null && stateManager.State != null &&
                !string.IsNullOrEmpty(stateManager.State.currentRoomId) &&
                string.IsNullOrEmpty(currentRoomId))
            {
                var roomId = stateManager.State.currentRoomId;
                RenderRoom(roomId, RoomViewArt.Facing.North);
                if (isActiveAndEnabled)
                {
                    StartCoroutine(RebuildAfterRoomActivates(roomId));
                }
            }
        }

        private void Update()
        {
            if (pageGroup != null)
            {
                var blocked = IsBlockedByModal;
                pageGroup.blocksRaycasts = !blocked;
                pageGroup.interactable = !blocked;

                // 面板打开时指针不会进入/离开热点，必须主动清掉悬停态；
                // 否则「残缺的钥匙」「天平」会一直留在面板后面的底部文字上。
                if (blocked != wasBlockedByModal)
                {
                    if (blocked)
                    {
                        ClearHoverState();
                    }

                    wasBlockedByModal = blocked;
                }
            }

            if (IsBlockedByModal)
            {
                return;
            }

            // F1：把所有热点描成半透明色块（门红 / 道具绿），用于核对位置。
            if (Input.GetKeyDown(KeyCode.F1))
            {
                debugHotspots = !debugHotspots;
                ApplyDebug();
            }

            var axis = Input.GetAxisRaw("Horizontal");
            if (Mathf.Abs(axis) > 0.5f && Time.unscaledTime >= nextTurnTime && pages.Count > 1)
            {
                Turn(axis > 0f ? 1 : -1);
            }

            // 手感 1：鼠标移到画面边缘时给一下「探头」转头（仍定机位，不脱离固定视角）。
            // 仅在真实有鼠标时生效（无鼠标的环境 = 测试/主机，不自动转头）。
            if (Input.mousePresent && pages.Count > 1 && Time.unscaledTime >= nextTurnTime)
            {
                var px = Input.mousePosition.x / Mathf.Max(1f, Screen.width);
                if (px < edgePeekThreshold)
                {
                    Turn(-1);
                }
                else if (px > 1f - edgePeekThreshold)
                {
                    Turn(1);
                }
            }
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            // 进门首屏显示「站在门口往屋里看」的页：来路门在身后。
            // 不能显示画着来路门的那一页——那等于刚进门就回头看，玩家会失去方向感。
            // 原路返回由切视向（← →）承担：转身即可看到来路门。
            RenderRoom(toRoomId, -1, viaDoorId);

            if (pages.Count > 1 && !string.IsNullOrEmpty(viaDoorId) &&
                enteredRooms.Add(toRoomId) && uiManager != null)
            {
                uiManager.ShowNotice("\u2190 \u2192 切换视向");
            }

            // 换房有 0.25s 黑场：等新房间真正激活后再补建一次热点。
            // 切视向（Turn）不需要，房间一直是激活的。
            if (isActiveAndEnabled)
            {
                StartCoroutine(RebuildAfterRoomActivates(toRoomId));
            }
        }

        /// <summary>渲染一个房间。preferredFacing &lt; 0 表示由数据挑第一页。</summary>
        public void RenderRoom(string roomId, int preferredFacing, string entryDoorId = null)
        {
            currentRoomId = roomId;
            pages.Clear();

            if (art != null)
            {
                pages.AddRange(art.PagesFor(roomId));
            }

            if (pages.Count == 0)
            {
                Debug.LogError("[PaperCoffin] 房间 " + roomId + " 没有画面数据（RoomViewArt 缺页）。", this);
                ShowEmpty(roomId);
                return;
            }

            var index = 0;

            // 0) 先看明确的进门视向规则（走查修订：走廊一扇门会出现在多张视向页里，
            //    通用算法「取第一张含门页的反面」会随页序漂移）。命中即按指定视向挑页。
            var forcedFacing = !string.IsNullOrEmpty(entryDoorId)
                ? EntryFacingPolicy.Resolve(roomId, entryDoorId)
                : -1;

            if (forcedFacing >= 0)
            {
                for (var i = 0; i < pages.Count; i++)
                {
                    if (pages[i].facing == forcedFacing)
                    {
                        index = i;
                        break;
                    }
                }
            }
            // 1) 有来路门：首屏应是「站在门口往屋里看」，而不是「站在屋里回头看门」。
            //    先找画着来路门的那一页，它代表玩家面朝入口墙；正确首屏是它的反面视向。
            else if (!string.IsNullOrEmpty(entryDoorId))
            {
                var entryFacing = -1;
                for (var i = 0; i < pages.Count; i++)
                {
                    if (HasSpot(pages[i], entryDoorId))
                    {
                        entryFacing = pages[i].facing;
                        break;
                    }
                }

                if (entryFacing >= 0)
                {
                    var forward = RoomViewArt.Facing.Opposite(entryFacing);
                    var forwardFound = false;
                    for (var i = 0; i < pages.Count; i++)
                    {
                        if (pages[i].facing == forward)
                        {
                            index = i;
                            forwardFound = true;
                            break;
                        }
                    }

                    // 没有正对页时（单门房间，或占位房间只画了有门的墙），
                    // 退一步：选一页不画来路门的，至少不是一进门就盯着门口。
                    if (!forwardFound)
                    {
                        for (var i = 0; i < pages.Count; i++)
                        {
                            if (!HasSpot(pages[i], entryDoorId))
                            {
                                index = i;
                                break;
                            }
                        }
                    }
                }
            }
            // 2) 否则按朝向挑；再不行就用第一页。
            else if (preferredFacing >= 0)
            {
                for (var i = 0; i < pages.Count; i++)
                {
                    if (pages[i].facing == preferredFacing)
                    {
                        index = i;
                        break;
                    }
                }
            }

            ShowPage(index);
        }

        private static bool HasSpot(RoomViewArt.Page page, string spotId)
        {
            if (page == null || page.spots == null)
            {
                return false;
            }

            for (var i = 0; i < page.spots.Length; i++)
            {
                var spot = page.spots[i];
                if (spot != null && string.Equals(spot.id, spotId, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 换房时 RoomPresenter 会先淡出 0.25s 再激活新房间，本方法同步执行时
        /// 新房间的交互物还是 inactive（FindObjects 找不到），首屏热点会是空的。
        /// 等新房间真正激活后再重建一次。
        /// </summary>
        private IEnumerator RebuildAfterRoomActivates(string roomId)
        {
            var deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var current = roomPresenter != null ? roomPresenter.CurrentRoom : null;
                if (current != null && string.Equals(current.RoomId, roomId, System.StringComparison.Ordinal))
                {
                    break;
                }

                yield return null;
            }

            // 再等一帧，让 RoomView.SetActive 生效。
            yield return null;

            if (string.Equals(currentRoomId, roomId, System.StringComparison.Ordinal) && CurrentPage != null)
            {
                RebuildHotspots(CurrentPage);
            }
        }

        /// <summary>在当前房间的多张视向页之间切换。</summary>
        public void Turn(int delta)
        {
            if (pages.Count <= 1)
            {
                return;
            }

            nextTurnTime = Time.unscaledTime + turnCooldown;
            pageIndex = (pageIndex + delta + pages.Count) % pages.Count;
            ShowPage(pageIndex);
        }

        private void ShowPage(int index)
        {
            pageIndex = index;
            var page = pages[index];

            if (background != null)
            {
                background.sprite = page.sprite;
                background.enabled = page.sprite != null;
                background.color = page.sprite != null
                    ? Color.white
                    : new Color(0.03f, 0.03f, 0.04f, 1f);
            }

            RebuildHotspots(page);
            UpdateChrome(page);

            if (fadeRoutine != null)
            {
                StopCoroutine(fadeRoutine);
            }

            if (isActiveAndEnabled && pageGroup != null)
            {
                fadeRoutine = StartCoroutine(FadeIn());
            }
            else if (pageGroup != null)
            {
                pageGroup.alpha = 1f;
            }
        }

        private IEnumerator FadeIn()
        {
            pageGroup.alpha = 0f;
            var t = 0f;
            while (t < fadeInDuration)
            {
                t += Time.unscaledDeltaTime;
                pageGroup.alpha = Mathf.Clamp01(t / fadeInDuration);
                yield return null;
            }

            pageGroup.alpha = 1f;
            fadeRoutine = null;
        }

        private void ShowEmpty(string roomId)
        {
            pages.Clear();
            pageIndex = 0;
            if (background != null)
            {
                background.sprite = null;
                background.enabled = true;
                background.color = new Color(0.03f, 0.03f, 0.04f, 1f);
            }

            ClearHotspots();
            if (roomLabel != null)
            {
                roomLabel.text = ResolveRoomName(roomId);
            }

            if (pageLabel != null)
            {
                pageLabel.text = "缺少画面";
            }

            SetArrowsVisible(false);
        }

        private void UpdateChrome(RoomViewArt.Page page)
        {
            if (roomLabel != null)
            {
                roomLabel.text = ResolveRoomName(page.roomId);
            }

            if (pageLabel != null)
            {
                pageLabel.text = pages.Count > 1
                    ? (pageIndex + 1) + " / " + pages.Count + "  ·  " + RoomViewArt.Facing.ToName(page.facing)
                    : string.Empty;
            }

            SetArrowsVisible(pages.Count > 1);
        }

        private void SetArrowsVisible(bool visible)
        {
            if (leftArrow != null)
            {
                leftArrow.gameObject.SetActive(visible);
            }

            if (rightArrow != null)
            {
                rightArrow.gameObject.SetActive(visible);
            }
        }

        private string ResolveRoomName(string roomId)
        {
            var room = layout != null ? layout.FindRoom(roomId) : null;
            return room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : roomId;
        }

        // ───────────────────────────── 热点 ─────────────────────────────

        private void ClearHotspots()
        {
            if (hotspotLayer == null)
            {
                return;
            }

            for (var i = hotspotLayer.childCount - 1; i >= 0; i--)
            {
                Destroy(hotspotLayer.GetChild(i).gameObject);
            }
        }

        private void RebuildHotspots(RoomViewArt.Page page)
        {
            // 旧热点即将销毁，OnPointerExit 不保证会触发；先清掉悬停文字与高亮。
            ClearHoverState();
            ClearHotspots();

            if (hotspotLayer == null || page == null || page.spots == null)
            {
                return;
            }

            var targets = ResolveTargets();

            for (var i = 0; i < page.spots.Length; i++)
            {
                var spot = page.spots[i];
                if (spot == null || string.IsNullOrEmpty(spot.id))
                {
                    continue;
                }

                IInteractable target;
                if (!targets.TryGetValue(spot.id, out target))
                {
                    continue;
                }

                if (!target.IsAvailable)
                {
                    continue;
                }

                CreateHotspot(spot, target);
            }
        }

        private void CreateHotspot(RoomViewArt.Hotspot spot, IInteractable target)
        {
            var go = new GameObject("Hotspot_" + spot.id, typeof(RectTransform), typeof(Image),
                typeof(ScreenHotspotButton));
            var rt = (RectTransform)go.transform;
            rt.SetParent(hotspotLayer, false);

            var rect = spot.uv;
            // 用归一化锚点定位，保证背景被 AspectRatioFitter 缩放/裁切后，
            // 热点仍然贴在插画的同一处（绝对像素坐标会随屏幕比例错位）。
            rt.anchorMin = new Vector2(rect.x, rect.y);
            rt.anchorMax = new Vector2(rect.x + rect.width, rect.y + rect.height);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var image = go.GetComponent<Image>();
            image.raycastTarget = true;

            var button = go.GetComponent<ScreenHotspotButton>();
            button.Configure(this, target, ResolveLabel(spot, target), image);
            var isDoor = string.Equals(spot.kind, "door", System.StringComparison.Ordinal);
            button.SetDebugColor(isDoor
                ? new Color(1f, 0.28f, 0.20f, 0.30f)
                : new Color(0.30f, 1f, 0.55f, 0.30f));
            button.SetDebug(debugHotspots);

            // 互动提示：除「去别的地方的门」以外，所有可交互热点中央挂一枚
            // 偶尔闪一下的白色四芒星。门热点不加，免得每个门口都在闪。
            if (!isDoor)
            {
                HotspotGlint.Create(rt);
            }
        }

        private void ApplyDebug()
        {
            if (hotspotLayer == null)
            {
                return;
            }

            var all = hotspotLayer.GetComponentsInChildren<ScreenHotspotButton>(true);
            for (var i = 0; i < all.Length; i++)
            {
                all[i].SetDebug(debugHotspots);
            }
        }

        private string ResolveLabel(RoomViewArt.Hotspot spot, IInteractable target)
        {
            // 门用目标房间名；拾取/读物/盒子/机关用中文显示名；都没有才退回内部 id。
            if (string.Equals(spot.kind, "door", System.StringComparison.Ordinal))
            {
                var door = layout != null ? layout.FindDoor(spot.id) : null;
                if (door != null)
                {
                    var other = door.roomA != null && door.roomA.roomId == currentRoomId ? door.roomB : door.roomA;
                    if (other != null && !string.IsNullOrEmpty(other.displayName))
                    {
                        return other.displayName;
                    }
                }
            }

            var pickup = target as PickupInteractable;
            if (pickup != null)
            {
                var item = layout != null ? layout.FindItem(pickup.ItemId) : null;
                return item != null && !string.IsNullOrEmpty(item.displayName) ? item.displayName : spot.id;
            }

            var readable = target as ReadableInteractable;
            if (readable != null)
            {
                return ReadableLabel(readable.InteractionId);
            }

            var chest = target as ChestInteractable;
            if (chest != null)
            {
                return chest.DisplayName;
            }

            if (target is ScaleInteractable)
            {
                return "天平";
            }

            if (target is IncenseBurnerInteractable)
            {
                return "香炉";
            }

            if (target is PuzzleBoxInteractable)
            {
                return "机关盒";
            }

            if (target is PhoneInteractable)
            {
                return "电话";
            }

            if (target is RitualInteractable)
            {
                return "仪式台";
            }

            return spot.id;
        }

        private static string ReadableLabel(string readableId)
        {
            switch (readableId)
            {
                case "readable_note": return "纸条";
                case "note_main_hall": return "纸条";
                case "booklet_scale": return "天平口诀";
                case "book_broken": return "残缺的书";
                case "book_broken_ancestral": return "残缺的书";
                case "book_complete": return "完整的书";
                case "book_wuling": return "物灵考";
                case "book_dressing_room": return "日记";
                default: return readableId;
            }
        }

        /// <summary>当前房间激活的全部交互物（按 InteractionId 索引）。</summary>
        private Dictionary<string, IInteractable> ResolveTargets()
        {
            var map = new Dictionary<string, IInteractable>(System.StringComparer.Ordinal);
            var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (var i = 0; i < all.Length; i++)
            {
                var behaviour = all[i];
                if (behaviour == null)
                {
                    continue;
                }

                var interactable = behaviour as IInteractable;
                if (interactable == null)
                {
                    continue;
                }

                var id = interactable.InteractionId;
                if (string.IsNullOrEmpty(id) || map.ContainsKey(id))
                {
                    continue;
                }

                // 门热点一扇门两端各一个实例；只有当前房间那个是激活的，这里天然只收到一个。
                map[id] = interactable;
            }

            return map;
        }

        // ───────────────────────────── 对外 ─────────────────────────────

        /// <summary>点击热点：执行交互并上报统计。</summary>
        public void Invoke(IInteractable target)
        {
            if (target == null || !target.IsAvailable)
            {
                return;
            }

            target.Interact();

            if (stateManager != null)
            {
                stateManager.NotifyInteraction(target.InteractionId);
            }

            // 拾取 / 开门 / 打开面板后，旧热点可能已被隐藏或销毁；
            // 不能依赖 OnPointerExit，否则底部会残留「残缺的钥匙 / 天平」等文字。
            ClearHoverState();

            // 拾取后立即刷新：已拿走的点位会因 IsAvailable=false 从画面上消失。
            if (CurrentPage != null)
            {
                RebuildHotspots(CurrentPage);
            }
        }

        /// <summary>清空底部悬停文字和所有热点的悬停高亮。</summary>
        private void ClearHoverState()
        {
            ShowHover(null);

            if (hotspotLayer == null)
            {
                return;
            }

            var all = hotspotLayer.GetComponentsInChildren<ScreenHotspotButton>(true);
            for (var i = 0; i < all.Length; i++)
            {
                if (all[i] != null)
                {
                    all[i].ClearHover();
                }
            }
        }

        /// <summary>悬停名称（传 null 清空）。</summary>
        public void ShowHover(string label)
        {
            if (hoverLabel == null)
            {
                return;
            }

            hoverLabel.text = string.IsNullOrEmpty(label) ? string.Empty : label;
        }
    }
}
