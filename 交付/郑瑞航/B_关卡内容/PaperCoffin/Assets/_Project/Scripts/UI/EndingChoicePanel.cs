using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 结局二选一（MMVP 5.8）：为纸人点睛——画圆睛 / 画闭睛。
    /// 由 UIManager.OpenEndingChoice 驱动，选择回调带上 endingId（circular / closed）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndingChoicePanel : MonoBehaviour, IModalPanel
    {
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private Button circularButton;

        [SerializeField]
        private Button closedButton;

        private Action<string> onChosen;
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

            if (circularButton != null)
            {
                circularButton.onClick.RemoveAllListeners();
                circularButton.onClick.AddListener(delegate { Choose("circular"); });
            }

            if (closedButton != null)
            {
                closedButton.onClick.RemoveAllListeners();
                closedButton.onClick.AddListener(delegate { Choose("closed"); });
            }
        }

        public void Open(Action<string> chosen)
        {
            onChosen = chosen;
            isOpen = true;
            group.blocksRaycasts = true;
            group.interactable = true;
        }

        public void Close()
        {
            isOpen = false;
            onChosen = null;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Choose(string endingId)
        {
            var callback = onChosen;
            Close();
            callback?.Invoke(endingId);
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
