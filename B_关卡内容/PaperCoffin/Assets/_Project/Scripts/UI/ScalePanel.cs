using System.Collections;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 天平特写面板（MMVP 5.3）：两端槽位 + 候选材料按钮 + 置换。
    /// 置换成功先跳脸（纸人挡屏），在遮屏期间调用 <see cref="ScaleManager.TryTransmute"/> 完成换物，
    /// 避免「跳脸结束后道具当着玩家面变化」的穿帮。
    /// 置换出完整的书时自动打开阅读（末页即机关解法）；之后可按 R 重读。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScalePanel : MonoBehaviour, IScalePanel
    {
        [Header("注入")]
        [SerializeField]
        private ScaleManager scaleManager;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Header("面板")]
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private TMP_Text slotAText;

        [SerializeField]
        private TMP_Text slotBText;

        [SerializeField]
        private TMP_Text hintText;

        [SerializeField]
        private Button[] itemButtons = new Button[0];

        [SerializeField]
        private TMP_Text[] itemLabels = new TMP_Text[0];

        [SerializeField]
        private string[] itemIds = new string[0];

        [SerializeField]
        private Button slotAButton;

        [SerializeField]
        private Button slotBButton;

        [SerializeField]
        private Button transmuteButton;

        [SerializeField]
        private Button closeButton;

        [Header("跳脸")]
        [SerializeField]
        private GameObject jumpscareOverlay;

        [SerializeField]
        private float jumpscareSeconds = 0.7f;

        [SerializeField]
        private float fadeDuration = 0.2f;

        private IPointerSource pointer;
        private bool isOpen;
        private float alpha01;
        private int openedFrame = -1;
        private bool busy;

        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        private void Awake()
        {
            if (group == null || scaleManager == null)
            {
                Debug.LogError("[PaperCoffin] ScalePanel 未接线（group / scaleManager），天平面板关闭。", this);
                enabled = false;
                return;
            }

            pointer = pointerSourceBehaviour as IPointerSource;
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            for (var i = 0; i < itemButtons.Length; i++)
            {
                var index = i;
                if (itemButtons[i] != null)
                {
                    itemButtons[i].onClick.RemoveAllListeners();
                    itemButtons[i].onClick.AddListener(delegate { OnItem(index); });
                }
            }

            if (slotAButton != null)
            {
                slotAButton.onClick.RemoveAllListeners();
                slotAButton.onClick.AddListener(delegate { OnSlot(0); });
            }

            if (slotBButton != null)
            {
                slotBButton.onClick.RemoveAllListeners();
                slotBButton.onClick.AddListener(delegate { OnSlot(1); });
            }

            if (transmuteButton != null)
            {
                transmuteButton.onClick.RemoveAllListeners();
                transmuteButton.onClick.AddListener(OnTransmute);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Close);
            }

            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }
        }

        public void Open()
        {
            if (!enabled)
            {
                return;
            }

            isOpen = true;
            busy = false;
            openedFrame = Time.frameCount;
            scaleManager.ClearSlots();
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            if (hintText != null)
            {
                hintText.text = "口诀：置等价之筹于衡之一端，以所欲得之物之一分置于他端。";
            }

            group.blocksRaycasts = true;
            group.interactable = true;
            Refresh();
        }

        public void Close()
        {
            isOpen = false;
            busy = false;
            scaleManager.ClearSlots();
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Update()
        {
            if (isOpen && !busy && pointer != null && Time.frameCount != openedFrame)
            {
                if (pointer.EscapeDownThisFrame || pointer.RightDownThisFrame)
                {
                    Close();
                }
            }

            var target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target))
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeDuration));
                group.alpha = alpha01;
            }
        }

        private void OnItem(int index)
        {
            if (busy || index < 0 || index >= itemIds.Length)
            {
                return;
            }

            string message;
            scaleManager.Place(itemIds[index], out message);
            if (hintText != null && !string.IsNullOrEmpty(message))
            {
                hintText.text = message;
            }

            Refresh();
        }

        private void OnSlot(int slot)
        {
            if (busy)
            {
                return;
            }

            scaleManager.TakeBack(slot);
            Refresh();
        }

        private void OnTransmute()
        {
            if (busy)
            {
                return;
            }

            StartCoroutine(TransmuteRoutine());
        }

        private IEnumerator TransmuteRoutine()
        {
            busy = true;

            // 先验证配方有效，无效则不跳脸（跳脸是成功的演出，不是惩罚）。
            var layout = stateManager != null ? stateManager.Layout : null;
            var recipe = layout != null ? layout.FindScaleRecipe(scaleManager.SlotA, scaleManager.SlotB) : null;
            if (recipe == null)
            {
                string message;
                scaleManager.TryTransmute(out _, out message);
                if (hintText != null)
                {
                    hintText.text = message;
                }

                busy = false;
                Refresh();
                yield break;
            }

            // ① 纸人挡屏。
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(true);
            }

            yield return new WaitForSeconds(jumpscareSeconds);

            // ② 遮屏期间完成道具替换。
            string output;
            string error;
            var ok = scaleManager.TryTransmute(out output, out error);

            yield return new WaitForSeconds(0.35f);
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            busy = false;
            if (!ok)
            {
                if (hintText != null)
                {
                    hintText.text = error;
                }

                Refresh();
                yield break;
            }

            var item = layout.FindItem(output);
            if (hintText != null)
            {
                hintText.text = "得到了 " + (item != null ? item.displayName : output) + "。";
            }

            Refresh();

            // 完整的书直接翻开读（末页即机关解法）。
            if (output == "book_complete" && uiManager != null)
            {
                Close();
                uiManager.OpenReadable("book_complete");
            }
        }

        private void Refresh()
        {
            if (slotAText != null)
            {
                slotAText.text = NameOf(scaleManager.SlotA);
            }

            if (slotBText != null)
            {
                slotBText.text = NameOf(scaleManager.SlotB);
            }

            var state = stateManager != null ? stateManager.State : null;
            for (var i = 0; i < itemButtons.Length; i++)
            {
                var id = i < itemIds.Length ? itemIds[i] : null;
                var count = state != null && id != null ? state.ItemCount(id) : 0;
                if (i < itemLabels.Length && itemLabels[i] != null)
                {
                    itemLabels[i].text = NameOf(id) + " ×" + count;
                }

                if (itemButtons[i] != null)
                {
                    itemButtons[i].interactable = !busy && count > 0;
                }
            }

            if (transmuteButton != null)
            {
                transmuteButton.interactable = !busy && scaleManager.SlotA != null && scaleManager.SlotB != null;
            }
        }

        private string NameOf(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return "（空）";
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(itemId) : null;
            return item != null ? item.displayName : itemId;
        }
    }
}
