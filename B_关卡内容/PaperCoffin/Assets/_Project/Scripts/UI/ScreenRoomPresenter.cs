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

        private readonly List<RoomViewArt.Page> pages = new List<RoomViewArt.Page>();

        /// <summary>套过美术叠图配置后的热点（只在重建时算一次，不逐帧分配）。</summary>
        private readonly List<RoomViewArt.Hotspot> effectiveSpots = new List<RoomViewArt.Hotspot>();
        private string currentRoomId;
        private int pageIndex;
        private Coroutine fadeRoutine;
        private float nextTurnTime;
        private bool debugHotspots;
        private bool wasBlockedByModal;
        /// <summary>剧情 / 模态静止时 hotspotLayer 整体失活（热点与四芒星一起隐藏）。</summary>
        private bool hotspotsHidden;
        private readonly HashSet<string> enteredRooms = new HashSet<string>(System.StringComparer.Ordinal);

        /// <summary>模态面板打开时热点不响应。</summary>
        public bool IsBlockedByModal
        {
            get { return uiManager != null && uiManager.IsModalOpen; }
        }

        /// <summary>
        /// 当前房间的可用热点（纯脑机扫描控制器 G-1 / E-4 用）。
        /// 仅返回激活且目标仍可交互的热点，房间切换 / 拾取后列表会随之变化。
        /// </summary>
        public ScreenHotspotButton[] GetAvailableHotspots()
        {
            if (hotspotLayer == null)
            {
                return new ScreenHotspotButton[0];
            }

            var all = hotspotLayer.GetComponentsInChildren<ScreenHotspotButton>(true);
            var result = new System.Collections.Generic.List<ScreenHotspotButton>();
            for (var i = 0; i < all.Length; i++)
            {
                var button = all[i];
                if (button == null || !button.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var target = button.Target;
                if (target != null && target.IsAvailable)
                {
                    result.Add(button);
                }
            }

            return result.ToArray();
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
            // #7：把「指针指向的物品名」放到剧情文字之上、缺物提醒之下。
            // 放在代码里而不是手改场景，是因为 Mansion.unity 由 MansionBuilder 重建，
            // 序列化坐标会在下次重建时丢失。
            BottomTextLayout.Apply(hoverLabel, BottomTextLayout.HoverCenterY,
                BottomTextLayout.HoverWidth, BottomTextLayout.HoverHeight);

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
            // #1 / #8：只要有剧情文字或任意模态面板打开，世界完全静止。
            // 热点与四芒星整体失活（hotspotLayer 一关，子物体四芒星随之隐藏且不吃射线）。
            var paused = GamePauseContext.IsPaused;
            if (paused != hotspotsHidden)
            {
                hotspotsHidden = paused;
                ApplyHotspotGate();
            }

            if (pageGroup != null)
            {
                // 暂停时连翻页 / 世界点击一起收走，避免「剧情中点门换房」。
                var blocked = paused || IsBlockedByModal;
                pageGroup.blocksRaycasts = !blocked;
                pageGroup.interactable = !blocked;

                // 面板 / 剧情开始时指针不会进入/离开热点，必须主动清掉悬停态；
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

            // 翻页箭头是 Page 的兄弟节点，不在 pageGroup 里，需单独禁掉，
            // 否则剧情 / 看书时仍能靠左右箭头换视向，破坏「完全静止」。
            var allowTurn = !paused && pages.Count > 1;
            if (leftArrow != null)
            {
                leftArrow.interactable = allowTurn;
            }

            if (rightArrow != null)
            {
                rightArrow.interactable = allowTurn;
            }

            if (paused || IsBlockedByModal)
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

            // 视向切换只保留明确的主动操作：A/D、←/→ 与屏幕左右箭头。
            // 「鼠标移到画面边缘自动探头」已移除——玩家点边缘热点时极易误触翻页。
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

            // 美术可在 StreamingAssets/Props/hotspot_overlay.json 里改坐标 / 关热点，
            // 不用改代码、不用重建场景。没有该文件时就是代码默认值。
            HotspotOverlay.Apply(page, effectiveSpots);

            // 创建顺序 = uGUI 同层内的射线优先级（后建者在上层）。
            // 大热区（整面墙的门洞、柜体）先建，小热区（钥匙、纸条）后建，
            // 否则小物件被大热区吞掉，表现为「看得见、点不中」。
            SortForCreation(effectiveSpots);

            var targets = ResolveTargets();

            for (var i = 0; i < effectiveSpots.Count; i++)
            {
                var spot = effectiveSpots[i];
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

            // 剧情 / 模态静止时，即便刚建好热点也要整体隐藏（含四芒星）。
            ApplyHotspotGate();
        }

        /// <summary>
        /// 剧情文字显示中或模态面板打开时隐藏 / 结束后恢复全部热点与四芒星。
        /// 直接开关 hotspotLayer 的激活态：四芒星是热点的子物体，随之一起隐藏；
        /// 失活后既不渲染也不接收射线，满足「看不到也点不到」。
        /// </summary>
        private void ApplyHotspotGate()
        {
            if (hotspotLayer == null)
            {
                return;
            }

            // 保证热点层在 Page 内始终压在背景之上（运行时若有其它动态层插进来也不被盖住）。
            hotspotLayer.SetAsLastSibling();
            hotspotLayer.gameObject.SetActive(!hotspotsHidden);
        }

        /// <summary>
        /// 按「面积从大到小」排序，供热点创建使用。
        ///
        /// uGUI 中同层级的 Graphic 命中判定取最后绘制者，也就是**后创建的在上层**。
        /// 所以大热区必须先建、小热区后建；同面积时按 id、再按坐标排序，
        /// 保证热区配置（hotspot_overlay.json）改动后重建顺序仍然稳定，不会出现
        /// 「同一份数据两次运行命中对象不同」的偶发现象。
        /// </summary>
        public static void SortForCreation(List<RoomViewArt.Hotspot> spots)
        {
            if (spots == null || spots.Count < 2)
            {
                return;
            }

            spots.Sort(CompareForCreation);
        }

        private static int CompareForCreation(RoomViewArt.Hotspot a, RoomViewArt.Hotspot b)
        {
            if (ReferenceEquals(a, b))
            {
                return 0;
            }

            if (a == null)
            {
                return 1;
            }

            if (b == null)
            {
                return -1;
            }

            var areaA = Mathf.Max(0f, a.uv.width) * Mathf.Max(0f, a.uv.height);
            var areaB = Mathf.Max(0f, b.uv.width) * Mathf.Max(0f, b.uv.height);
            if (!Mathf.Approximately(areaA, areaB))
            {
                // 面积大的排前面（先建）。
                return areaB.CompareTo(areaA);
            }

            var byId = string.CompareOrdinal(a.id ?? string.Empty, b.id ?? string.Empty);
            if (byId != 0)
            {
                return byId;
            }

            var byY = b.uv.y.CompareTo(a.uv.y);
            if (byY != 0)
            {
                return byY;
            }

            return a.uv.x.CompareTo(b.uv.x);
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
                var glint = HotspotGlint.Create(rt);
                // 四芒星始终保持正常闪烁（玩家靠它发现可交互物），不受 F1 调试开关影响。
                // F1 只控制矩形命中框的色块显示。revealed 默认即 true，这里显式写清语义。
                glint.SetRevealed(true);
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
            // 四芒星常亮闪烁、不随 F1 隐藏：悬停文字与手型光标也不受影响。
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

        /// <summary>
        /// 当前房间激活的全部交互物（按 InteractionId 索引）。
        ///
        /// 同名 InteractionId 可能有多处实例（例如「灵眼」在起始卧室与书房各一颗，
        /// 两处的 pickupId 不同但 InteractionId 都是 pickup_eye_spirit）。旧实现「先到先得」
        /// 会把书房热点绑到别处的实例上：一旦那处已拾取，书房的灵眼热点直接不生成，
        /// 表现为「看得见四芒星却点不到 / 拿不到灵眼」（用户反馈 #5）。
        /// 这里改为按「属于当前房间 + 仍可交互」打分，永远绑定最合适的那个实例。
        /// </summary>
        private Dictionary<string, IInteractable> ResolveTargets()
        {
            var map = new Dictionary<string, IInteractable>(System.StringComparer.Ordinal);
            var scores = new Dictionary<string, int>(System.StringComparer.Ordinal);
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
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                var score = ScoreTarget(behaviour, interactable);
                int best;
                if (!scores.TryGetValue(id, out best) || score > best)
                {
                    scores[id] = score;
                    map[id] = interactable;
                }
            }

            return map;
        }

        /// <summary>优先级：当前房间的实例 &gt; 别处实例；仍可交互 &gt; 已拾取。</summary>
        private int ScoreTarget(MonoBehaviour behaviour, IInteractable target)
        {
            var score = target.IsAvailable ? 2 : 0;

            var view = behaviour.GetComponentInParent<RoomView>(true);
            if (view != null && string.Equals(view.RoomId, currentRoomId, System.StringComparison.Ordinal))
            {
                score += 8;
            }

            return score;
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
