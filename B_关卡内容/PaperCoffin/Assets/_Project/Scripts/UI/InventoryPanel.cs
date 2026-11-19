using System;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 独立背包面板。只读 <see cref="GameState.items"/>，不参与拾取与消耗结算；
    /// 物品数量仍由 <see cref="GameStateManager"/> 唯一维护。
    ///
    /// 打开方式：HUD 左下角「背包」按钮，或按 B。关闭：B / Esc / 面板关闭按钮。
    /// 面板打开时必须计入 <see cref="UIManager.IsModalOpen"/>，否则背景画面热点会被误点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryPanel : MonoBehaviour, IInventoryPanel
    {
        // 物品行不再按「全物品表下标」摆位：只按当前持有的顺序连续排布，
        // 否则中间没拿到的物品会留下空位，后段道具会被挤到面板外（反馈 #5）。
        private const float RowBandTop = 176f;
        private const float RowBandHeight = 352f;
        private const float PreferredRowStep = 44f;
        private const int MaxVisibleRows = 12;

        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [Tooltip("实现 IPointerSource 的组件；只用于 Esc，留空时仍可用键盘 Escape")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [SerializeField]
        private CanvasGroup group;

        [Header("面板")]
        [SerializeField]
        private Button toggleButton;

        [SerializeField]
        private Button closeButton;

        [Tooltip("背包「阅读」按钮：选中可在背包打开阅读的道具时显示（祠堂残书）")]
        [SerializeField]
        private Button readButton;

        [Tooltip("没有物品时显示")]
        [SerializeField]
        private TMP_Text emptyText;

        [Tooltip("右侧物品说明")]
        [SerializeField]
        private TMP_Text detailText;

        [Header("物品行（由 MansionBuilder 按 MansionLayout.items 生成）")]
        [SerializeField]
        private Button[] itemButtons = new Button[0];

        [SerializeField]
        private TMP_Text[] itemLabels = new TMP_Text[0];

        [SerializeField]
        private string[] itemIds = new string[0];

        [Header("时序")]
        [SerializeField]
        private float fadeDuration = 0.12f;

        private IPointerSource pointer;
        private bool isOpen;
        private float alpha01;
        private int openedFrame = -1;
        private string selectedItemId;

        /// <summary>是否打开或正在淡出。淡出期间仍算打开，防止背景热点被误点。</summary>
        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        /// <summary>当前选中的物品 id（没有选中返回空）。</summary>
        public string SelectedItemId
        {
            get { return selectedItemId; }
        }

        /// <summary>右侧说明文本（测试与调试用）。</summary>
        public string DetailText
        {
            get { return detailText != null ? detailText.text : string.Empty; }
        }

        private void Awake()
        {
            if (group == null || stateManager == null)
            {
                Debug.LogError("[PaperCoffin] InventoryPanel 未接线（group / stateManager），背包面板关闭。", this);
                enabled = false;
                return;
            }

            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null && pointerSourceBehaviour != null)
            {
                Debug.LogWarning("[PaperCoffin] InventoryPanel 的 pointerSourceBehaviour 未实现 IPointerSource，Esc 仍可用。", this);
            }

            if (toggleButton != null)
            {
                toggleButton.onClick.RemoveAllListeners();
                toggleButton.onClick.AddListener(HandleToggleRequested);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Close);
            }

            // 物品行此前完全没绑监听，点上去没有任何反应；绑定后才能选中并看到「阅读」入口。
            for (var i = 0; i < itemButtons.Length; i++)
            {
                var index = i;
                if (itemButtons[index] == null || index >= itemIds.Length)
                {
                    continue;
                }

                itemButtons[index].onClick.RemoveAllListeners();
                itemButtons[index].onClick.AddListener(delegate { SelectItem(itemIds[index]); });
            }

            if (readButton != null)
            {
                readButton.onClick.RemoveAllListeners();
                readButton.onClick.AddListener(HandleReadRequested);
                readButton.gameObject.SetActive(false);
            }

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void OnEnable()
        {
            GameEvents.ItemAcquired += HandleItemChanged;
            GameEvents.SaveLoaded += HandleSaveLoaded;
            GameEvents.PhaseChanged += HandlePhaseChanged;
            Refresh();
        }

        private void OnDisable()
        {
            GameEvents.ItemAcquired -= HandleItemChanged;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
            GameEvents.PhaseChanged -= HandlePhaseChanged;
        }

        private void Update()
        {
            UpdateFade();

            if (stateManager == null)
            {
                return;
            }

            if (!isOpen)
            {
                if (CanOpen() && Input.GetKeyDown(KeyCode.B))
                {
                    Toggle();
                }

                return;
            }

            if (Time.frameCount == openedFrame)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.B)
                || Input.GetKeyDown(KeyCode.Escape)
                || pointer != null && pointer.EscapeDownThisFrame)
            {
                Close();
            }
        }

        /// <summary>打开/关闭切换。HUD 按钮与 B 键都走这里。</summary>
        public void Toggle()
        {
            if (isOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        /// <summary>打开背包。只允许在 Playing 阶段、没有其他模态面板时打开。</summary>
        public void Open()
        {
            if (isOpen || stateManager == null || stateManager.State == null || stateManager.Layout == null)
            {
                return;
            }

            if (stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            if (uiManager != null && uiManager.IsModalOpen)
            {
                return;
            }

            isOpen = true;
            openedFrame = Time.frameCount;
            selectedItemId = null;
            Refresh();

            group.blocksRaycasts = true;
            group.interactable = true;
        }

        /// <summary>关闭背包。淡出期间 IsOpen 仍为 true，交互层继续屏蔽背景。</summary>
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

        /// <summary>选中一件已持有物品，并在右侧显示说明。</summary>
        public void SelectItem(string itemId)
        {
            if (stateManager == null || stateManager.Layout == null || stateManager.State == null)
            {
                return;
            }

            var item = stateManager.Layout.FindItem(itemId);
            if (item == null || stateManager.ItemCount(itemId) <= 0)
            {
                return;
            }

            selectedItemId = itemId;
            RefreshSelection();
        }

        /// <summary>
        /// 道具 → 背包可读的 ReadableDefinition id。
        /// 祠堂两本残书合并后，book_broken 既是可置换的材料，也是可在背包翻开的读物。
        /// 以后若有别的道具需要背包阅读，只需在这里加一条映射。
        /// </summary>
        private static string ReadableIdOf(string itemId)
        {
            if (string.Equals(itemId, "book_broken", StringComparison.Ordinal))
            {
                return "book_broken_ancestral";
            }

            // C-8：祖籍书入手后可在背包重读（首次自动翻开的剧情跳脸只演一次）。
            if (string.Equals(itemId, "book_ancestral", StringComparison.Ordinal))
            {
                return "book_ancestral";
            }

            return null;
        }

        /// <summary>「阅读」按钮当前是否可见（测试与调试用）。</summary>
        public bool ReadButtonVisible
        {
            get { return readButton != null && readButton.gameObject.activeSelf; }
        }

        /// <summary>在背包里翻开合并后的残书：先收起背包，再打开阅读面板，避免两个模态抢输入。</summary>
        private void HandleReadRequested()
        {
            if (stateManager == null || string.IsNullOrEmpty(selectedItemId))
            {
                return;
            }

            var readableId = ReadableIdOf(selectedItemId);
            if (readableId == null || stateManager.ItemCount(selectedItemId) <= 0)
            {
                return;
            }

            Close();
            if (uiManager != null)
            {
                uiManager.OpenReadable(readableId);
            }
        }

        /// <summary>该物品行是否可见（数量大于 0）。测试用。</summary>
        public bool IsItemVisible(string itemId)
        {
            var index = Array.IndexOf(itemIds, itemId);
            return index >= 0
                   && itemButtons != null
                   && index < itemButtons.Length
                   && itemButtons[index] != null
                   && itemButtons[index].gameObject.activeSelf;
        }

        /// <summary>某物品行的当前文字。测试与调试用。</summary>
        public string ItemLabelText(string itemId)
        {
            var index = Array.IndexOf(itemIds, itemId);
            if (index < 0 || itemLabels == null || index >= itemLabels.Length || itemLabels[index] == null)
            {
                return string.Empty;
            }

            return itemLabels[index].text;
        }

        /// <summary>空背包提示是否显示。测试用。</summary>
        public bool EmptyHintVisible
        {
            get { return emptyText != null && emptyText.gameObject.activeSelf; }
        }

        private bool CanOpen()
        {
            return stateManager.CurrentPhase == Phase.Playing
                   && (uiManager == null || !uiManager.IsModalOpen);
        }

        private void HandleToggleRequested()
        {
            if (uiManager != null)
            {
                uiManager.ToggleInventory();
                return;
            }

            Toggle();
        }

        private void HandleItemChanged(string itemId)
        {
            Refresh();
        }

        private void HandleSaveLoaded()
        {
            Refresh();
        }

        private void HandlePhaseChanged(Phase phase)
        {
            if (phase != Phase.Playing)
            {
                Close();
            }

            Refresh();
        }

        private void Refresh()
        {
            if (stateManager == null || stateManager.Layout == null || stateManager.State == null)
            {
                return;
            }

            var layout = stateManager.Layout;
            var state = stateManager.State;
            var anyVisible = false;

            // 先数出实际持有的件数，再把它们连续排列，避免空行把道具挤出面板。
            var visibleCount = 0;
            for (var i = 0; i < itemIds.Length; i++)
            {
                var def = layout.FindItem(itemIds[i]);
                if (def != null && state.ItemCount(itemIds[i]) > 0)
                {
                    visibleCount++;
                }
            }

            var rowCount = Mathf.Min(visibleCount, MaxVisibleRows);
            var rowStep = rowCount <= 1
                ? PreferredRowStep
                : Mathf.Min(PreferredRowStep, RowBandHeight / (rowCount - 1));

            var visibleIndex = 0;
            for (var i = 0; i < itemIds.Length; i++)
            {
                var itemId = itemIds[i];
                var item = layout.FindItem(itemId);
                var count = state.ItemCount(itemId);
                var visible = item != null && count > 0;

                var button = i < itemButtons.Length ? itemButtons[i] : null;
                var label = i < itemLabels.Length ? itemLabels[i] : null;

                if (button != null)
                {
                    button.gameObject.SetActive(visible);
                    if (visible)
                    {
                        ApplyRowLayout(button, visibleIndex, rowStep);
                        EnsureRowIcon(button, itemId);
                        visibleIndex++;
                    }
                }

                if (visible && label != null)
                {
                    label.text = FormatItem(item, count);
                    // 给右侧图标留出空间，长名称也不会压在图标上。
                    label.margin = new Vector4(14f, 0f, 48f, 0f);
                    anyVisible = true;
                }
            }

            if (emptyText != null)
            {
                emptyText.gameObject.SetActive(!anyVisible);
            }

            if (selectedItemId != null && state.ItemCount(selectedItemId) <= 0)
            {
                selectedItemId = null;
            }

            RefreshSelection();
        }

        private void RefreshSelection()
        {
            if (stateManager == null || stateManager.Layout == null || stateManager.State == null)
            {
                return;
            }

            var normal = new Color(0.92f, 0.90f, 0.86f, 1f);
            var highlight = new Color(1f, 0.82f, 0.42f, 1f);

            for (var i = 0; i < itemIds.Length; i++)
            {
                var label = i < itemLabels.Length ? itemLabels[i] : null;
                if (label == null)
                {
                    continue;
                }

                label.color = string.Equals(itemIds[i], selectedItemId, StringComparison.Ordinal)
                    ? highlight
                    : normal;
            }

            // 放在 detailText 的空值 return 之前，保证任何分支下按钮显隐都正确。
            if (readButton != null)
            {
                readButton.gameObject.SetActive(ReadableIdOf(selectedItemId) != null);
            }

            if (detailText == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(selectedItemId))
            {
                detailText.text = "选择一件物品查看说明。";
                return;
            }

            var item = stateManager.Layout.FindItem(selectedItemId);
            if (item == null)
            {
                detailText.text = "选择一件物品查看说明。";
                return;
            }

            var kind = item.isKey ? "钥匙" : "物品";
            var description = string.IsNullOrEmpty(item.description) ? "没有更多说明。" : item.description;
            detailText.text = item.displayName + "\n\n" + kind + "\n\n" + description;
        }

        private static string FormatItem(ItemDefinition item, int count)
        {
            var suffix = item.isKey ? "  [钥匙]" : string.Empty;
            return item.displayName + " ×" + count + suffix;
        }

        /// <summary>把可见行按连续序号放进面板左侧的列表区。</summary>
        private static void ApplyRowLayout(Button row, int index, float step)
        {
            var rt = row.GetComponent<RectTransform>();
            if (rt == null)
            {
                return;
            }

            rt.anchoredPosition = new Vector2(42f, RowBandTop - index * step);
            rt.sizeDelta = new Vector2(420f, Mathf.Max(32f, step - 4f));
        }

        /// <summary>
        /// 运行时补齐物品行图标：即使场景重建后还没跑 ItemArtBinder，也能显示正式美术。
        /// 编辑器预挂的 ArtIcon 会被直接复用并刷新。
        /// </summary>
        private void EnsureRowIcon(Button row, string itemId)
        {
            var library = uiManager != null ? uiManager.ArtLibrary : UIManager.Active != null ? UIManager.Active.ArtLibrary : null;
            if (library == null)
            {
                return;
            }

            var sprite = library.ResolveItemIcon(itemId);
            var iconTransform = row.transform.Find("ArtIcon");
            Image icon;
            if (iconTransform == null)
            {
                var go = new GameObject("ArtIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(row.transform, false);
                go.transform.SetAsFirstSibling();
                iconTransform = go.transform;
                var iconRt = (RectTransform)iconTransform;
                iconRt.anchorMin = new Vector2(1f, 0.5f);
                iconRt.anchorMax = new Vector2(1f, 0.5f);
                iconRt.pivot = new Vector2(0.5f, 0.5f);
                iconRt.anchoredPosition = new Vector2(-26f, 0f);
                iconRt.sizeDelta = new Vector2(36f, 36f);
                icon = go.GetComponent<Image>();
            }
            else
            {
                icon = iconTransform.GetComponent<Image>();
            }

            if (icon == null)
            {
                return;
            }

            icon.gameObject.SetActive(sprite != null);
            if (sprite == null)
            {
                return;
            }

            icon.sprite = sprite;
            icon.color = Color.white;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        private void UpdateFade()
        {
            var target = isOpen ? 1f : 0f;
            if (Mathf.Approximately(alpha01, target))
            {
                return;
            }

            alpha01 = Mathf.MoveTowards(alpha01, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeDuration));
            group.alpha = alpha01;
        }
    }
}
