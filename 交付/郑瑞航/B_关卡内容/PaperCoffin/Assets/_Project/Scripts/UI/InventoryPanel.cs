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
                }

                if (visible && label != null)
                {
                    label.text = FormatItem(item, count);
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
