using System;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 模式选择面板（两模式）：点击「新游戏 / 继续游戏」后弹出。
    ///
    /// - 纯鼠标：鼠标凝视 + 键盘转头，无需任何设备。
    /// - 两者辅助（二者混合）：脑机压力联动氛围，鼠标点击交互。
    ///
    /// 已废弃的第三模式「纯脑机 / 纯脑电（空格扫描确认）」不再出现在界面里。
    /// 两档选择都只是「设定操作口径」——校准在启动场景统一完成，这里不再二次进场景。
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
            ApplyBalancedLayout();
        }

        /// <summary>
        /// 修复两个按钮越出灰色面板：它们以 (0.5, 0) 锚在 Panel 底边、pivot=(0.5,0)，
        /// 旧 anchoredPosition 分别是 y=10 / y=-74 —— 后者整块落在 Panel 下边界之外，
        /// 前者也压在底边上。这里按 Panel 实际高度把两枚 74 高的按钮排进面板内：
        /// 底部留 30px、两按钮间隔 18px，标题/说明区仍留在上半部。
        /// </summary>
        private void ApplyBalancedLayout()
        {
            var panel = mouseButton != null ? mouseButton.transform.parent as RectTransform : null;
            if (panel == null) panel = assistButton != null ? assistButton.transform.parent as RectTransform : null;
            if (panel == null) return;

            var height = panel.rect.height > 10f ? panel.rect.height : 460f;
            var buttonHeight = mouseButton != null ? ((RectTransform)mouseButton.transform).rect.height : 74f;
            if (buttonHeight <= 1f) buttonHeight = 74f;
            var bottomPad = 36f;
            var gap = 18f;

            var lower = bottomPad;
            var upper = bottomPad + buttonHeight + gap;
            // 面板不够高时压缩间隔，保证两枚按钮都在框内。
            if (upper + buttonHeight > height - 16f)
            {
                gap = Mathf.Max(6f, height - 16f - bottomPad - 2f * buttonHeight);
                upper = bottomPad + buttonHeight + gap;
            }

            PlaceBottomAnchored(assistButton, lower);
            PlaceBottomAnchored(mouseButton, upper);
        }

        private static void PlaceBottomAnchored(Button button, float y)
        {
            if (button == null) return;
            var rt = button.transform as RectTransform;
            if (rt == null) return;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, y);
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
