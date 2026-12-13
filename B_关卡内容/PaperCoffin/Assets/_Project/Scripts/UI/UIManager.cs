using PaperCoffin.Game.Core;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>模态面板的共同契约：交互层靠它判断「现在点击归面板还是归世界」。</summary>
    public interface IModalPanel
    {
        bool IsOpen { get; }
    }

    /// <summary>阅读面板对外契约。实装为 <c>ReadablePanel</c>。</summary>
    public interface IReadablePanel : IModalPanel
    {
        void Open(ReadableDefinition readable);
        void Close();
    }

    /// <summary>机关盒面板对外契约。实装为 <c>PuzzleBoxPanel</c>。</summary>
    public interface IPuzzleBoxPanel : IModalPanel
    {
        void Open(PuzzleDefinition puzzle);
        void Close();
    }

    /// <summary>天平面板对外契约。实装为 <c>ScalePanel</c>。</summary>
    public interface IScalePanel : IModalPanel
    {
        void Open();
        void Close();
    }

    /// <summary>独立背包面板对外契约。实装为 <c>InventoryPanel</c>。</summary>
    public interface IInventoryPanel : IModalPanel
    {
        void Open();
        void Close();
    }

    /// <summary>
    /// 界面 D 降级提示条对外契约。
    /// <see cref="SetVisible"/> 是外部强制开关；正常路径由提示条自己监测断连驱动。
    /// </summary>
    public interface IDegradedBanner
    {
        bool IsVisible { get; }
        void SetVisible(bool visible);
    }

    /// <summary>界面 C 结束画面对外契约。</summary>
    public interface IEndScreen
    {
        void Show(SessionSummary summary);

        /// <summary>带结局 id 的收束（点睛演出：圆睛 / 闭睛文案不同）。</summary>
        void ShowEnding(SessionSummary summary, string endingId);
    }

    /// <summary>
    /// UI 的统一入口。所有界面开关都从这里走，交互层不认识任何具体面板。
    ///
    /// Phase 4 起四个子面板全部接线：两个模态面板（阅读 / 机关盒）、
    /// 降级提示条（界面 D）、结束画面（界面 C）。
    /// 未接线的面板会打一条明确警告而不是静默失败。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIManager : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("状态管理器。阶段切换由它持有唯一真源")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("道具 / 图标 / UI 素材库（ItemArtLibrary.asset）。由 MansionBuilder 注入，供界面取正式 Sprite")]
        [SerializeField]
        private ItemArtLibrary artLibrary;

        /// <summary>正式美术素材库；没有接线时返回 null（界面仍可用程序化占位图）。</summary>
        public ItemArtLibrary ArtLibrary => artLibrary;

        /// <summary>
        /// 供运行时自举的 HUD（<see cref="HudItemBar"/>）取状态管理器。
        /// 不直接暴露 public 字段，避免外部绕过 GameStateManager 的封装。
        /// </summary>
        public GameStateManager StateManagerForHud => stateManager;

        [Header("子面板（Phase 4 接线）")]
        [Tooltip("实现 IReadablePanel 的组件（主卧室书）")]
        [SerializeField]
        private MonoBehaviour readablePanelBehaviour;

        [Tooltip("实现 IPuzzleBoxPanel 的组件（祠堂机关盒）")]
        [SerializeField]
        private MonoBehaviour puzzleBoxPanelBehaviour;

        [Tooltip("实现 IScalePanel 的组件（起始卧室天平）")]
        [SerializeField]
        private MonoBehaviour scalePanelBehaviour;

        [Tooltip("实现 IInventoryPanel 的组件（独立背包）")]
        [SerializeField]
        private MonoBehaviour inventoryPanelBehaviour;

        [Tooltip("凝视对峙面板（由 StandoffController 驱动开关）")]
        [SerializeField]
        private MonoBehaviour standoffPanelBehaviour;

        [Tooltip("通用确认框（中堂开启确认）")]
        [SerializeField]
        private MonoBehaviour confirmPanelBehaviour;

        [Tooltip("结局二选一面板（仪式收尾）")]
        [SerializeField]
        private MonoBehaviour endingChoicePanelBehaviour;

        [Tooltip("模式选择面板（新游戏 / 继续后弹出，剧本三模式）")]
        [SerializeField]
        private MonoBehaviour modeSelectPanelBehaviour;

        [Tooltip("主菜单（新游戏 / 继续 / 退出）。打开期间世界点击被拦住")]
        [SerializeField]
        private MonoBehaviour introScreenBehaviour;

        [Tooltip("实现 IDegradedBanner 的组件（界面 D）")]
        [SerializeField]
        private MonoBehaviour degradedBannerBehaviour;

        [Tooltip("实现 IEndScreen 的组件（界面 C）")]
        [SerializeField]
        private MonoBehaviour endScreenBehaviour;

        [Tooltip("非模态提示条（插香 / 拾取 / 教学短文本）")]
        [SerializeField]
        private NoticeBoard noticeBoard;

        private IReadablePanel readablePanel;
        private IPuzzleBoxPanel puzzleBoxPanel;
        private IScalePanel scalePanel;
        private IInventoryPanel inventoryPanel;
        private IModalPanel standoffPanel;
        private ConfirmPanel confirmPanel;
        private EndingChoicePanel endingChoicePanel;
        private ModeSelectPanel modeSelectPanel;
        private IntroScreen introScreen;
        private IDegradedBanner degradedBanner;
        private IEndScreen endScreen;

        /// <summary>
        /// 当前场景里的 UI 入口（<see cref="GamePauseContext"/> 用它读模态状态）。
        /// 每帧 FindObjectOfType 太贵，这里用 Awake / OnDestroy 维护单例引用。
        /// </summary>
        public static UIManager Active { get; private set; }

        /// <summary>是否有模态面板打开。打开时交互层不接收世界点击。</summary>
        public bool IsModalOpen
        {
            get
            {
                if (readablePanel != null && readablePanel.IsOpen)
                {
                    return true;
                }

                return puzzleBoxPanel != null && puzzleBoxPanel.IsOpen
                       || scalePanel != null && scalePanel.IsOpen
                       || inventoryPanel != null && inventoryPanel.IsOpen
                       || standoffPanel != null && standoffPanel.IsOpen
                       || confirmPanel != null && confirmPanel.IsOpen
                       || endingChoicePanel != null && endingChoicePanel.IsOpen
                       || modeSelectPanel != null && modeSelectPanel.IsOpen
                       || introScreen != null && introScreen.IsOpen;
            }
        }

        private void Awake()
        {
            Active = this;

            readablePanel = readablePanelBehaviour as IReadablePanel;
            puzzleBoxPanel = puzzleBoxPanelBehaviour as IPuzzleBoxPanel;
            scalePanel = scalePanelBehaviour as IScalePanel;
            inventoryPanel = inventoryPanelBehaviour as IInventoryPanel;
            standoffPanel = standoffPanelBehaviour as IModalPanel;
            confirmPanel = confirmPanelBehaviour as ConfirmPanel;
            endingChoicePanel = endingChoicePanelBehaviour as EndingChoicePanel;
            modeSelectPanel = modeSelectPanelBehaviour as ModeSelectPanel;
            introScreen = introScreenBehaviour as IntroScreen;
            degradedBanner = degradedBannerBehaviour as IDegradedBanner;
            endScreen = endScreenBehaviour as IEndScreen;

            WarnIfMiswired(readablePanelBehaviour, readablePanel, "IReadablePanel");
            WarnIfMiswired(puzzleBoxPanelBehaviour, puzzleBoxPanel, "IPuzzleBoxPanel");
            WarnIfMiswired(scalePanelBehaviour, scalePanel, "IScalePanel");
            WarnIfMiswired(inventoryPanelBehaviour, inventoryPanel, "IInventoryPanel");
            WarnIfMiswired(standoffPanelBehaviour, standoffPanel, "IModalPanel(Standoff)");
            WarnIfMiswired(confirmPanelBehaviour, confirmPanel, "ConfirmPanel");
            WarnIfMiswired(endingChoicePanelBehaviour, endingChoicePanel, "EndingChoicePanel");
            WarnIfMiswired(modeSelectPanelBehaviour, modeSelectPanel, "ModeSelectPanel");
            WarnIfMiswired(introScreenBehaviour, introScreen, "IntroScreen");
            WarnIfMiswired(degradedBannerBehaviour, degradedBanner, "IDegradedBanner");
            WarnIfMiswired(endScreenBehaviour, endScreen, "IEndScreen");

            // #4 / #5 / #6：屏幕下方常驻物品栏、获得物品弹窗、天平拖拽源。
            // 由这里创建而不是 RuntimeInitializeOnLoadMethod —— PlayMode 测试
            // 加载场景时后者不一定触发，从场景里必然存在的 UIManager 拉起最可靠。
            HudItemBar.Ensure(this);
        }

        private void OnDestroy()
        {
            if (Active == this)
            {
                Active = null;
            }
        }

        private void WarnIfMiswired(MonoBehaviour behaviour, object resolved, string interfaceName)
        {
            // 只有「填了引用但类型不对」才是配置错误；留空是允许的（该面板未启用）。
            if (behaviour != null && resolved == null)
            {
                Debug.LogError(
                    "[PaperCoffin] " + behaviour.name + " 没有实现 " + interfaceName + "，该面板不可用。",
                    behaviour);
            }
        }

        /// <summary>切换阶段。唯一真源是 <see cref="GameStateManager"/>。</summary>
        public void SetPhase(Phase phase)
        {
            if (stateManager == null)
            {
                Debug.LogError("[PaperCoffin] UIManager 未注入 GameStateManager，无法切换阶段。", this);
                return;
            }

            stateManager.SetPhase(phase);
        }

        /// <summary>打开可阅读物。骨架期只有主卧室书。</summary>
        public void OpenReadable(string readableId)
        {
            if (readablePanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 阅读面板尚未接线，忽略 OpenReadable(" + readableId + ")。", this);
                return;
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var readable = layout != null ? layout.FindReadable(readableId) : null;
            if (readable == null)
            {
                Debug.LogError("[PaperCoffin] 找不到可阅读物 readableId = " + readableId, this);
                return;
            }

            readablePanel.Open(readable);
            GameEvents.RaiseReadableOpened(readableId);
        }

        /// <summary>打开机关盒面板。</summary>
        public void OpenPuzzleBox(string puzzleId)
        {
            if (puzzleBoxPanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 机关盒面板尚未接线，忽略 OpenPuzzleBox(" + puzzleId + ")。", this);
                return;
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var puzzle = layout != null ? layout.FindPuzzle(puzzleId) : null;
            if (puzzle == null)
            {
                Debug.LogError("[PaperCoffin] 找不到谜题 puzzleId = " + puzzleId, this);
                return;
            }

            puzzleBoxPanel.Open(puzzle);
        }

        /// <summary>打开天平面板（起始卧室）。</summary>
        public void OpenScale()
        {
            if (scalePanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 天平面板尚未接线，忽略 OpenScale。", this);
                return;
            }

            scalePanel.Open();
        }

        /// <summary>打开独立背包。已有其他模态面板时不会叠加打开。</summary>
        public void OpenInventory()
        {
            if (inventoryPanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 背包面板尚未接线，忽略 OpenInventory。", this);
                return;
            }

            if (inventoryPanel.IsOpen || IsModalOpen)
            {
                return;
            }

            inventoryPanel.Open();
        }

        /// <summary>切换独立背包（HUD 按钮与 B 键）。</summary>
        public void ToggleInventory()
        {
            if (inventoryPanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 背包面板尚未接线，忽略 ToggleInventory。", this);
                return;
            }

            if (inventoryPanel.IsOpen)
            {
                inventoryPanel.Close();
                return;
            }

            OpenInventory();
        }

        /// <summary>通用确认框：文本 + 确定回调（取消无回调）。</summary>
        public void OpenConfirm(string text, System.Action onConfirm)
        {
            if (confirmPanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 确认框尚未接线，忽略 OpenConfirm。", this);
                return;
            }

            confirmPanel.Open(text, onConfirm);
        }

        /// <summary>结局二选一：回调带上 endingId（circular / closed）。</summary>
        public void OpenEndingChoice(System.Action<string> onChosen)
        {
            if (endingChoicePanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 结局面板尚未接线，忽略 OpenEndingChoice。", this);
                return;
            }

            endingChoicePanel.Open(onChosen);
        }

        /// <summary>模式选择（G-1）：新游戏 / 继续前弹出，回调带选定模式。</summary>
        public void OpenModeSelect(System.Action<GameModeSettings.Mode> onChosen)
        {
            if (modeSelectPanel == null)
            {
                Debug.LogWarning("[PaperCoffin] 模式选择面板尚未接线，跳过选择并沿用上次的模式。", this);
                onChosen?.Invoke(GameModeSettings.Current);
                return;
            }

            modeSelectPanel.Open(onChosen);
        }

        /// <summary>收起所有模态面板。切换阶段或结束会话前调用。</summary>
        public void CloseAllPanels()
        {
            if (readablePanel != null && readablePanel.IsOpen)
            {
                readablePanel.Close();
            }

            if (puzzleBoxPanel != null && puzzleBoxPanel.IsOpen)
            {
                puzzleBoxPanel.Close();
            }

            if (scalePanel != null && scalePanel.IsOpen)
            {
                scalePanel.Close();
            }

            if (inventoryPanel != null && inventoryPanel.IsOpen)
            {
                inventoryPanel.Close();
            }
        }

        /// <summary>界面 D：显示/隐藏降级提示条。</summary>
        public void ShowDegraded(bool visible)
        {
            if (degradedBanner == null)
            {
                Debug.LogWarning("[PaperCoffin] 降级提示条尚未接线，忽略 ShowDegraded(" + visible + ")。", this);
                return;
            }

            degradedBanner.SetVisible(visible);
        }

        /// <summary>
        /// 界面 C：结束本次会话。先收面板，再把阶段推到 <see cref="Phase.Ended"/>——
        /// 阶段一变，交互层就自己关掉，玩家无法再回到游戏里。
        /// </summary>
        public void ShowEnd(SessionSummary summary)
        {
            CloseAllPanels();

            if (stateManager != null && stateManager.CurrentPhase != Phase.Ended)
            {
                SetPhase(Phase.Ended);
            }

            if (endScreen == null)
            {
                Debug.LogWarning("[PaperCoffin] 结束画面尚未接线，摘要无法显示。", this);
                return;
            }

            endScreen.Show(summary);
        }

        /// <summary>
        /// 界面 C 的结局版本：先收面板、推阶段，再让结束画面按结局 id 播不同的收束演出。
        /// 结局 id 目前只有 <c>circular</c>（圆睛）与 <c>closed</c>（闭睛）。
        /// </summary>
        public void ShowEnding(SessionSummary summary, string endingId)
        {
            CloseAllPanels();

            if (stateManager != null && stateManager.CurrentPhase != Phase.Ended)
            {
                SetPhase(Phase.Ended);
            }

            if (endScreen == null)
            {
                Debug.LogWarning("[PaperCoffin] 结束画面尚未接线，结局演出无法播放。", this);
                return;
            }

            endScreen.ShowEnding(summary, endingId);
        }

        /// <summary>显示一条短提示（插香 / 拾取 / 缺材料 / 教学）。不进入模态栈。</summary>
        public void ShowNotice(string text)
        {
            if (noticeBoard != null)
            {
                noticeBoard.Show(text);
                HorrorSfxDirector.PlayNotice();
            }
            else
            {
                Debug.LogWarning("[PaperCoffin] ShowNotice 缺少 NoticeBoard 引用。", this);
            }
        }
    }
}
