using System;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 模式选择面板（剧本 v3.1 三模式，仲裁 G-1）：点击「新游戏 / 继续游戏」后弹出。
    ///
    /// - 纯鼠标：鼠标凝视 + 键盘转头，无需任何设备。
    /// - 两者辅助：脑机压力联动氛围，鼠标点击交互。
    /// - 纯脑机：自动轮流高亮可交互项，确认键确认（本版空格过渡眨眼）。
    ///
    /// 三档选择都只是「设定操作口径」——校准在启动场景统一完成，这里不再二次进场景。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModeSelectPanel : MonoBehaviour, IModalPanel
    {
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private Button mouseButton;

        [SerializeField]
        private Button assistButton;

        [SerializeField]
        private Button bciButton;

        private Action<GameModeSettings.Mode> onChosen;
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

            Bind(mouseButton, GameModeSettings.Mode.Mouse);
            Bind(assistButton, GameModeSettings.Mode.Assist);
            Bind(bciButton, GameModeSettings.Mode.Bci);
        }

        public void Open(Action<GameModeSettings.Mode> chosen)
        {
            onChosen = chosen;
            isOpen = true;

            // 同 Canvas 下后绘制者在上层：把本面板提到 HudCanvas 最后一个子节点，
            // 确保盖在可能存在的其他面板（如主菜单 IntroScreen）之上，否则会被开始界面遮住、点不到。
            var rt = transform as RectTransform;
            if (rt != null && rt.parent != null)
            {
                rt.SetAsLastSibling();
            }

            if (group != null)
            {
                group.blocksRaycasts = true;
                group.interactable = true;
            }
        }

        public void Close()
        {
            isOpen = false;
            onChosen = null;
            if (group != null)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        private void Bind(Button button, GameModeSettings.Mode mode)
        {
            if (button == null)
            {
                return;
            }

            var captured = mode;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate { Choose(captured); });
        }

        private void Choose(GameModeSettings.Mode mode)
        {
            GameModeSettings.Select(mode);
            var callback = onChosen;
            Close();
            callback?.Invoke(mode);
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
