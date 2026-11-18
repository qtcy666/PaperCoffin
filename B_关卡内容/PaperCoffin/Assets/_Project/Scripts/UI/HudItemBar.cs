using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 屏幕下方常驻物品栏 + 获得物品弹窗（用户反馈 #4 / #5）。
    ///
    /// 背包面板 <see cref="InventoryPanel"/> 完整保留，这里只是「不用打开背包也能看见」
    /// 的一排图标；同一份 <c>GameState.items</c> 数据，由 <see cref="GameEvents.ItemAcquired"/>
    /// 驱动刷新，绝不另开一份状态。
    ///
    /// 同时这里也是 #6 天平拖拽的**源**：每个格子挂 <see cref="ScaleItemDragSource"/>，
    /// 拖出来的图标经 <see cref="ScaleDragContext"/> 广播到天平托盘。
    ///
    /// 布局（用户反馈需求 2）：物品栏放到屏幕中央最下方 y=60（覆盖约 18~102），
    /// 底部三层文字整体上移让位（剧情 170 / 物品提示 248 / 缺物提醒 308）。
    /// 位置写死在代码里而不是手改场景，因为 Mansion.unity 由 MansionBuilder 重建。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HudItemBar : MonoBehaviour
    {
        public const float BarCenterY = 60f;
        public const float BarWidth = 1080f;
        public const float BarHeight = 84f;
        public const int MaxSlots = 9;
        private const float SlotWidth = 104f;
        private const float SlotHeight = 76f;
        private const float SlotGap = 8f;
        private const float PopupSeconds = 3.4f;

        private static HudItemBar instance;

        /// <summary>当前生效的物品栏（场景卸载时清空）。</summary>
        public static HudItemBar Active
        {
            get { return instance; }
        }

        /// <summary>获得物品弹窗是否可见。#6 的「恢复控制」以此为界。</summary>
        public static bool IsItemPopupVisible
        {
            get { return instance != null && instance.popupVisible; }
        }

        private sealed class SlotView
        {
            public GameObject root;
            public Image icon;
            public TMP_Text name;
            public TMP_Text count;
            public ScaleItemDragSource drag;
        }

        private GameStateManager stateManager;
        private UIManager uiManager;
        private Canvas canvas;
        private RectTransform canvasRt;
        private readonly List<SlotView> slotViews = new List<SlotView>();
        private readonly List<string> visibleIds = new List<string>();

        private CanvasGroup popupGroup;
        private Image popupIcon;
        private TMP_Text popupName;
        private TMP_Text popupDesc;
        private Image dragGhost;
        private float popupRemain;
        private bool popupVisible;
        private bool wired;

        /// <summary>当前物品栏里可见的物品 id（按物品表顺序）。测试用。</summary>
        public string[] VisibleItemIds
        {
            get { return visibleIds.ToArray(); }
        }

        /// <summary>弹窗当前显示的标题。测试用。</summary>
        public string PopupTitle
        {
            get { return popupName != null ? popupName.text : string.Empty; }
        }

        /// <summary>弹窗当前显示的说明。测试用。</summary>
        public string PopupDescription
        {
            get { return popupDesc != null ? popupDesc.text : string.Empty; }
        }

        /// <summary>
        /// 幂等创建。由 <see cref="UIManager.Awake"/> 调用，不走
        /// RuntimeInitializeOnLoadMethod —— PlayMode 测试加载场景时后者不一定触发。
        /// </summary>
        public static HudItemBar Ensure(UIManager ui)
        {
            if (instance != null)
            {
                return instance;
            }

            var canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Canvas target = null;
            for (var i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].name == "HudCanvas")
                {
                    target = canvases[i];
                    break;
                }
            }

            if (target == null && canvases.Length > 0)
            {
                target = canvases[0];
            }

            if (target == null)
            {
                return null;
            }

            var go = new GameObject("HudItemBar", typeof(RectTransform), typeof(HudItemBar));
            go.transform.SetParent(target.transform, false);
            var bar = go.GetComponent<HudItemBar>();
            instance = bar;
            bar.Initialize(ui, target);
            return bar;
        }

        private void OnDestroy()
        {
            GameEvents.ItemAcquired -= HandleItemAcquired;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
            GameEvents.PhaseChanged -= HandlePhaseChanged;
            ScaleDragContext.Cancelled -= HideDragGhost;
            if (instance == this)
            {
                instance = null;
            }
        }

        private void Initialize(UIManager ui, Canvas target)
        {
            uiManager = ui;
            canvas = target;
            canvasRt = (RectTransform)canvas.transform;
            stateManager = ui != null ? ui.StateManagerForHud : FindAnyObjectByType<GameStateManager>();

            var barRt = (RectTransform)transform;
            barRt.anchorMin = new Vector2(0.5f, 0f);
            barRt.anchorMax = new Vector2(0.5f, 0f);
            barRt.pivot = new Vector2(0.5f, 0.5f);
            barRt.anchoredPosition = new Vector2(0f, BarCenterY);
            barRt.sizeDelta = new Vector2(BarWidth, BarHeight);

            // 背景本身绝不吃射线：上一轮 #5 的教训就是全宽运行时 UI 盖住热点。
            var bg = gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.05f, 0.07f, 0.62f);
            bg.raycastTarget = false;

            var slotsGo = new GameObject("Slots", typeof(RectTransform));
            slotsGo.transform.SetParent(transform, false);
            var slotsRt = (RectTransform)slotsGo.transform;
            slotsRt.anchorMin = new Vector2(0.5f, 0.5f);
            slotsRt.anchorMax = new Vector2(0.5f, 0.5f);
            slotsRt.pivot = new Vector2(0.5f, 0.5f);
            slotsRt.anchoredPosition = Vector2.zero;
            slotsRt.sizeDelta = new Vector2(BarWidth, SlotHeight);

            for (var i = 0; i < MaxSlots; i++)
            {
                slotViews.Add(BuildSlot(slotsRt, i));
            }

            BuildPopup();
            BuildDragGhost();

            GameEvents.ItemAcquired += HandleItemAcquired;
            GameEvents.SaveLoaded += HandleSaveLoaded;
            GameEvents.PhaseChanged += HandlePhaseChanged;
            ScaleDragContext.Cancelled += HideDragGhost;

            wired = true;
            Refresh();
        }

        private SlotView BuildSlot(RectTransform parent, int index)
        {
            var go = new GameObject("Slot_" + index, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var x = (index - (MaxSlots - 1) * 0.5f) * (SlotWidth + SlotGap);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(SlotWidth, SlotHeight);

            var frame = go.GetComponent<Image>();
            frame.color = new Color(0.16f, 0.15f, 0.14f, 0.90f);
            frame.raycastTarget = true; // 格子本身要能接收拖拽

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(rt, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 8f);
            iconRt.sizeDelta = new Vector2(46f, 46f);
            var icon = iconGo.GetComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var name = MakeText(rt, "Name", 13f, new Vector2(0f, -25f), new Vector2(SlotWidth - 6f, 18f));
            var count = MakeText(rt, "Count", 13f, new Vector2(SlotWidth * 0.5f - 12f, SlotHeight * 0.5f - 10f),
                new Vector2(28f, 18f));
            count.alignment = TextAlignmentOptions.TopRight;

            var drag = go.AddComponent<ScaleItemDragSource>();
            drag.Bind(this);

            var view = new SlotView
            {
                root = go,
                icon = icon,
                name = name,
                count = count,
                drag = drag
            };
            go.SetActive(false);
            return view;
        }

        private void BuildPopup()
        {
            var go = new GameObject("ItemAcquiredPopup", typeof(RectTransform), typeof(CanvasGroup),
                typeof(Image), typeof(Button));
            go.transform.SetParent(canvasRt, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 40f);
            rt.sizeDelta = new Vector2(560f, 400f);
            rt.SetAsLastSibling();

            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.07f, 0.065f, 0.07f, 0.96f);
            bg.raycastTarget = true;

            popupGroup = go.GetComponent<CanvasGroup>();
            popupGroup.alpha = 0f;
            popupGroup.blocksRaycasts = false;
            popupGroup.interactable = false;

            var button = go.GetComponent<Button>();
            button.onClick.AddListener(HidePopup);

            var iconGo = new GameObject("BigIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(rt, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 92f);
            iconRt.sizeDelta = new Vector2(148f, 148f);
            popupIcon = iconGo.GetComponent<Image>();
            popupIcon.preserveAspect = true;
            popupIcon.raycastTarget = false;

            popupName = MakeText(rt, "ItemName", 30f, new Vector2(0f, -6f), new Vector2(500f, 48f));
            popupDesc = MakeText(rt, "ItemDesc", 19f, new Vector2(0f, -92f), new Vector2(490f, 140f));
            popupDesc.alignment = TextAlignmentOptions.Top;

            var tip = MakeText(rt, "Tip", 14f, new Vector2(0f, -170f), new Vector2(500f, 24f));
            tip.text = "点击关闭";
            tip.color = new Color(0.62f, 0.60f, 0.56f, 1f);
        }

        private void BuildDragGhost()
        {
            var go = new GameObject("ScaleDragGhost", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvasRt, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(96f, 96f);
            dragGhost = go.GetComponent<Image>();
            dragGhost.preserveAspect = true;
            dragGhost.raycastTarget = false; // 拖动中的图标绝不能吃掉拖放射线
            dragGhost.color = new Color(1f, 1f, 1f, 0.92f);
            go.SetActive(false);
        }

        private static TMP_Text MakeText(Transform parent, string objectName, float size,
            Vector2 position, Vector2 sizeDelta)
        {
            var go = new GameObject(objectName, typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = sizeDelta;

            var text = go.GetComponent<TextMeshProUGUI>();
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null)
            {
                text.font = font;
            }

            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(0.94f, 0.91f, 0.86f, 1f);
            text.raycastTarget = false;
            return text;
        }

        private void Update()
        {
            if (!wired || !popupVisible)
            {
                return;
            }

            popupRemain -= Time.unscaledDeltaTime;
            if (popupRemain <= 0f)
            {
                HidePopup();
            }
        }

        /// <summary>按物品表顺序刷新格子；数量归零的自动消失。</summary>
        public void Refresh()
        {
            visibleIds.Clear();
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout != null && stateManager.State != null && layout.items != null)
            {
                for (var i = 0; i < layout.items.Length && visibleIds.Count < MaxSlots; i++)
                {
                    var def = layout.items[i];
                    if (def == null || string.IsNullOrEmpty(def.itemId))
                    {
                        continue;
                    }

                    if (stateManager.ItemCount(def.itemId) > 0)
                    {
                        visibleIds.Add(def.itemId);
                    }
                }
            }

            var library = uiManager != null ? uiManager.ArtLibrary : null;
            for (var i = 0; i < slotViews.Count; i++)
            {
                var view = slotViews[i];
                var visible = i < visibleIds.Count;
                view.root.SetActive(visible);
                view.drag.itemId = visible ? visibleIds[i] : null;
                if (!visible)
                {
                    continue;
                }

                var id = visibleIds[i];
                var def = layout != null ? layout.FindItem(id) : null;
                var sprite = library != null ? library.ResolveItemIcon(id) : null;
                view.icon.sprite = sprite;
                view.icon.color = sprite != null
                    ? Color.white
                    : (def != null ? def.placeholderColor : new Color(0.8f, 0.75f, 0.4f, 1f));
                view.icon.gameObject.SetActive(sprite != null || def != null);
                view.name.text = def != null ? def.displayName : id;
                view.count.text = "×" + stateManager.ItemCount(id);
            }
        }

        /// <summary>显示获得物品弹窗（名称 / 介绍 / 图片）。不计入模态，避免自我暂停。</summary>
        public void ShowAcquiredPopup(string itemId)
        {
            if (!wired || string.IsNullOrEmpty(itemId))
            {
                return;
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var def = layout != null ? layout.FindItem(itemId) : null;
            var library = uiManager != null ? uiManager.ArtLibrary : null;
            var sprite = library != null ? library.ResolveItemIcon(itemId) : null;

            popupName.text = def != null ? def.displayName : itemId;
            popupDesc.text = def != null && !string.IsNullOrEmpty(def.description)
                ? def.description
                : "一件来路不明的物件。";
            popupIcon.sprite = sprite;
            popupIcon.color = sprite != null
                ? Color.white
                : (def != null ? def.placeholderColor : Color.white);

            popupVisible = true;
            popupRemain = PopupSeconds;
            popupGroup.alpha = 1f;
            popupGroup.blocksRaycasts = true;
            popupGroup.interactable = true;
        }

        public void HidePopup()
        {
            popupVisible = false;
            popupRemain = 0f;
            if (popupGroup != null)
            {
                popupGroup.alpha = 0f;
                popupGroup.blocksRaycasts = false;
                popupGroup.interactable = false;
            }
        }

        // ── 拖拽源支持 ──────────────────────────────────────────────────────

        public void ShowDragGhost(string itemId, Vector2 screenPosition)
        {
            if (dragGhost == null)
            {
                return;
            }

            var library = uiManager != null ? uiManager.ArtLibrary : null;
            dragGhost.sprite = library != null ? library.ResolveItemIcon(itemId) : null;
            dragGhost.gameObject.SetActive(true);
            dragGhost.transform.SetAsLastSibling();
            MoveDragGhost(screenPosition);
        }

        public void MoveDragGhost(Vector2 screenPosition)
        {
            if (dragGhost == null || !dragGhost.gameObject.activeSelf)
            {
                return;
            }

            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screenPosition, null, out local))
            {
                ((RectTransform)dragGhost.transform).anchoredPosition = local;
            }
        }

        public void HideDragGhost()
        {
            if (dragGhost != null)
            {
                dragGhost.gameObject.SetActive(false);
            }
        }

        private void HandleItemAcquired(string itemId)
        {
            Refresh();
            ShowAcquiredPopup(itemId);
        }

        private void HandleSaveLoaded()
        {
            Refresh();
        }

        private void HandlePhaseChanged(Phase phase)
        {
            if (phase != Phase.Playing)
            {
                HidePopup();
                HideDragGhost();
            }

            Refresh();
        }
    }

    /// <summary>
    /// 物品栏格子的拖拽源。拖起时把 itemId 交给 <see cref="ScaleDragContext"/>，
    /// 松手时广播屏幕坐标，由天平托盘自行判定命中。
    /// </summary>
    public sealed class ScaleItemDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string itemId;
        private HudItemBar owner;

        public void Bind(HudItemBar bar)
        {
            owner = bar;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            // 置换演出锁定期间禁止再拖，保证「画面无法被控制」。
            if (string.IsNullOrEmpty(itemId) || GamePauseContext.ScaleSequenceHold)
            {
                return;
            }

            ScaleDragContext.Begin(itemId);
            if (owner != null)
            {
                owner.ShowDragGhost(itemId, eventData.position);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!ScaleDragContext.IsDragging || owner == null)
            {
                return;
            }

            owner.MoveDragGhost(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!ScaleDragContext.IsDragging)
            {
                return;
            }

            var id = ScaleDragContext.ItemId;
            if (owner != null)
            {
                owner.HideDragGhost();
            }

            ScaleDragContext.Drop(id, eventData.position);
        }
    }
}
