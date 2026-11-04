using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 通用确认框（中堂开启确认等）：一段文本 + 确定 / 取消。
    /// 由 UIManager.OpenConfirm 驱动，确认回调只执行一次。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConfirmPanel : MonoBehaviour, IModalPanel
    {
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private TMP_Text bodyText;

        [SerializeField]
        private Button confirmButton;

        [SerializeField]
        private Button cancelButton;

        private Action onConfirm;
        private bool isOpen;
        private float alpha01;

        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        private void Awake()
        {
            if (group != null)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveAllListeners();
                confirmButton.onClick.AddListener(delegate
                {
                    var callback = onConfirm;
                    Close();
                    callback?.Invoke();
                });
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveAllListeners();
                cancelButton.onClick.AddListener(Close);
            }
        }

        public void Open(string text, Action confirm)
        {
            if (bodyText != null)
            {
                bodyText.text = text;
            }

            onConfirm = confirm;
            isOpen = true;
            group.blocksRaycasts = true;
            group.interactable = true;
        }

        public void Close()
        {
            isOpen = false;
            onConfirm = null;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Update()
        {
            var target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target) && group != null)
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, Time.unscaledDeltaTime / 0.15f);
                group.alpha = alpha01;
            }
        }
    }
}
