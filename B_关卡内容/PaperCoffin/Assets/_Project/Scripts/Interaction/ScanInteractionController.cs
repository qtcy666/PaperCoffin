using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 纯脑机扫描交互（剧本 v3.1 三模式 · 仲裁 G-1 / E-4）：
    /// 不依赖鼠标 / 眨眼，自动轮流高亮当前房间的可交互热点，按确认键执行。
    ///
    /// - 仅当 <see cref="GameModeSettings.ScanEnabled"/>（纯脑机）时工作；其余模式整个禁用。
    /// - 每 <see cref="scanInterval"/> 秒（默认 2.2s）轮到下一个可用热点并点亮高亮，复用悬停视觉。
    /// - 确认键（默认空格 / 回车，过渡眨眼）触发当前高亮热点的交互。
    /// - 模态面板（书 / 机关盒 / 天平）打开、或纸灵对峙进行中时暂停扫描，避免空格误触身后热点。
    /// - 依赖 <see cref="ScreenRoomPresenter.GetAvailableHotspots"/> 取得当前房间可用热点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScanInteractionController : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("房间热点呈现层（提供当前房间可用热点列表）")]
        [SerializeField]
        private ScreenRoomPresenter presenter;

        [Tooltip("界面管理器（模态面板门控）")]
        [SerializeField]
        private UIManager uiManager;

        [Tooltip("状态管理器（读阶段，仅游玩期扫描）")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("节奏")]
        [Tooltip("每个热点高亮停留时长（秒）。到点自动轮到下一个")]
        [SerializeField]
        private float scanInterval = 2.2f;

        [Tooltip("确认键（过渡眨眼 / 空格）")]
        [SerializeField]
        private KeyCode confirmKey = KeyCode.Space;

        [Tooltip("备用确认键（回车）")]
        [SerializeField]
        private KeyCode alternateConfirmKey = KeyCode.Return;

        private readonly List<ScreenHotspotButton> targets = new List<ScreenHotspotButton>();
        private int index = -1;
        private float timer;
        private ScreenHotspotButton highlighted;

        private void Start()
        {
            // 模式在进游戏前已定，纯脑机才启用本控制器；其余模式永不扫描。
            enabled = GameModeSettings.ScanEnabled;
            if (enabled)
            {
                timer = scanInterval;
            }
        }

        private void Update()
        {
            if (!enabled || !GameModeSettings.ScanEnabled)
            {
                ClearHighlight();
                return;
            }

            var canScan = stateManager == null || stateManager.CurrentPhase == Phase.Playing;
            var blocked = (uiManager != null && uiManager.IsModalOpen) || StandoffController.IsStandoffActive;

            if (!canScan || blocked)
            {
                // 暂停扫描（不累计计时），并收起高亮，避免穿透到身后热点。
                ClearHighlight();
                timer = scanInterval;
                return;
            }

            timer -= Time.unscaledDeltaTime;
            if (timer <= 0f)
            {
                Advance();
                timer = scanInterval;
            }

            if (Input.GetKeyDown(confirmKey) || Input.GetKeyDown(alternateConfirmKey))
            {
                ConfirmCurrent();
            }
        }

        /// <summary>刷新可用热点并轮到下一个，点亮高亮。</summary>
        private void Advance()
        {
            if (presenter == null)
            {
                return;
            }

            var fresh = presenter.GetAvailableHotspots();
            targets.Clear();
            targets.AddRange(fresh);

            if (targets.Count == 0)
            {
                ClearHighlight();
                index = -1;
                return;
            }

            index = (index + 1) % targets.Count;
            HighlightCurrent();
        }

        private void HighlightCurrent()
        {
            if (highlighted != null)
            {
                highlighted.SetScanHighlight(false);
                highlighted = null;
            }

            if (index < 0 || index >= targets.Count)
            {
                return;
            }

            highlighted = targets[index];
            if (highlighted != null)
            {
                highlighted.SetScanHighlight(true);
            }
        }

        private void ClearHighlight()
        {
            if (highlighted != null)
            {
                highlighted.SetScanHighlight(false);
                highlighted = null;
            }
        }

        /// <summary>确认当前高亮热点：执行其交互（与点击走同一业务路径）。</summary>
        private void ConfirmCurrent()
        {
            if (highlighted == null || presenter == null)
            {
                return;
            }

            var target = highlighted.Target;
            if (target == null || !target.IsAvailable)
            {
                return;
            }

            if (uiManager != null && uiManager.IsModalOpen)
            {
                return;
            }

            presenter.Invoke(target);
        }
    }
}
