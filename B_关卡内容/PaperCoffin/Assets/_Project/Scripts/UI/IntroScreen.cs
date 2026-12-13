using System.Text;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 主菜单（开局界面）：标题 + 新游戏 / 继续游戏 / 退出 + 上一次存档摘要。
    ///
    /// 设计取舍：
    /// ① 它是**场景内的一个面板**，不是独立场景——换场景会丢 GameState，
    ///    而这个工程的状态全在 Mansion 场景里，独立主菜单场景反而要额外做状态迁移。
    /// ② 打开期间计入 <see cref="UIManager.IsModalOpen"/>，交互层自然不接收世界点击，
    ///    玩家不会在没开始游戏时误点到门或道具。
    /// ③ 批处理/自动化测试（<see cref="Application.isBatchMode"/>）自动跳过，
    ///    否则 139 条 PlayMode 用例会全被这块面板挡住。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IntroScreen : MonoBehaviour, IModalPanel
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private SaveManager saveManager;

        [SerializeField]
        private UIManager uiManager;

        [Header("界面")]
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private TMP_Text titleText;

        [SerializeField]
        private TMP_Text subtitleText;

        [SerializeField]
        private TMP_Text saveSummaryText;

        [SerializeField]
        private Button newGameButton;

        [SerializeField]
        private Button continueButton;

        [SerializeField]
        private Button quitButton;

        [SerializeField]
        private Slider volumeSlider;

        [SerializeField]
        private float fadeDuration = 0.28f;

        /// <summary>主音量的 PlayerPrefs 键（也供设置面板复用）。</summary>
        public const string VolumePrefKey = "master_volume";

        /// <summary>主音量默认值。</summary>
        public const float DefaultVolume = 0.8f;

        private bool isOpen;
        private bool dismissed;
        private float alpha01;

        /// <summary>点下「新游戏 / 继续游戏」后等待模式选择的意图（G-1：先选模式再执行）。</summary>
        private int pendingIntent;

        /// <summary>待执行意图：1 = 新游戏，2 = 继续。</summary>
        private const int IntentNew = 1;
        private const int IntentContinue = 2;

        /// <summary>
        /// 是否「已经在游戏里」被薄壳场景送进来（走廊 → 区域）。
        /// 这种加载不是启动游戏，弹主菜单会把玩家踢回标题，必须在 Awake 里先记下来
        /// （GameStateManager.Start 会消费掉 BootIntent，到 Start 再问就晚了）。
        /// </summary>
        private bool enteringFromGameplay;

        /// <summary>玩家在菜单里做了什么（测试用）：new / continue / quit / auto。</summary>
        public string LastAction { get; private set; } = string.Empty;

        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        /// <summary>是否已被关掉（选择过开局方式，或自动跳过）。</summary>
        public bool IsDismissed
        {
            get { return dismissed; }
        }

        /// <summary>当前显示的存档摘要（测试用）。</summary>
        public string SaveSummary
        {
            get { return saveSummaryText != null ? saveSummaryText.text : string.Empty; }
        }

        /// <summary>「继续游戏」按钮是否可用（没有存档时置灰）。</summary>
        public bool CanContinue
        {
            get { return continueButton != null && continueButton.interactable; }
        }

        /// <summary>批处理 / 自动化环境下不弹主菜单，直接进游戏。</summary>
        public static bool ShouldAutoSkip
        {
            get { return Application.isBatchMode; }
        }

        private void Awake()
        {
            enteringFromGameplay = BootIntent.HasPending;

            if (group != null)
            {
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
            }

            if (newGameButton != null)
            {
                newGameButton.onClick.RemoveAllListeners();
                // 返回 bool 的入口不能直接塞给 UnityAction，这里包一层（返回值给测试用）。
                // G-1：点击后先弹模式选择，选定后再真正开始。
                newGameButton.onClick.AddListener(delegate { BeginWithModeSelect(IntentNew); });
            }

            if (continueButton != null)
            {
                continueButton.onClick.RemoveAllListeners();
                continueButton.onClick.AddListener(delegate { BeginWithModeSelect(IntentContinue); });
            }

            if (quitButton != null)
            {
                quitButton.onClick.RemoveAllListeners();
                quitButton.onClick.AddListener(Quit);
            }

            if (volumeSlider != null)
            {
                // 先取持久化值，再挂回调：避免初始化时把 0.8 默认值当成「玩家改了音量」写回。
                volumeSlider.SetValueWithoutNotify(GetStoredVolume());
                volumeSlider.onValueChanged.RemoveAllListeners();
                volumeSlider.onValueChanged.AddListener(ApplyVolume);
                ApplyVolume(GetStoredVolume());
            }

            ApplyBalancedLayout();
        }

        /// <summary>
        /// 主菜单双栏布局（1920×1080 参考分辨率、中心为原点）。
        ///
        /// 旧版把标题、副标题、存档摘要、三个按钮、音量条全堆在 x=0 的一条
        /// 竖线上，1080p 下中间挤成一坨、两侧大片空黑。这里改成左栏放品牌信息、
        /// 右栏放操作，音量条与页脚各自落到下方，字号层级不动、按钮尺寸不变，
        /// 只调 RectTransform，运行时生效且编辑器与发布版完全一致。
        /// </summary>
        private void ApplyBalancedLayout()
        {
            var root = group != null ? group.transform : transform;

            // 左栏：品牌信息
            Place(root, "Title", new Vector2(-420f, 250f), new Vector2(760f, 140f));
            Place(root, "Subtitle", new Vector2(-420f, 156f), new Vector2(760f, 44f));
            Place(root, "SubtitleEn", new Vector2(-420f, 112f), new Vector2(760f, 34f));
            Place(root, "Divider", new Vector2(-420f, 76f), new Vector2(420f, 2f));
            Place(root, "SaveSummary", new Vector2(-420f, -20f), new Vector2(720f, 100f));

            // 右栏：操作
            Place(root, "NewGame", new Vector2(440f, 205f), new Vector2(340f, 64f));
            Place(root, "Continue", new Vector2(440f, 121f), new Vector2(340f, 64f));
            Place(root, "Quit", new Vector2(440f, 37f), new Vector2(340f, 64f));
            Place(root, "VolumeLabel", new Vector2(170f, -86f), new Vector2(140f, 36f));
            Place(root, "VolumeSlider", new Vector2(480f, -86f), new Vector2(460f, 30f));

            // 页脚：底部居中，与两栏拉开距离
            Place(root, "Footer", new Vector2(0f, -480f), new Vector2(1200f, 30f));
        }

        private static void Place(Transform root, string childName, Vector2 position, Vector2 size)
        {
            var child = root.Find(childName);
            var rt = child != null ? child as RectTransform : null;
            if (rt == null) return;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        /// <summary>读取持久化的主音量（无记录返回默认值）。</summary>
        public static float GetStoredVolume()
        {
            return PlayerPrefs.GetFloat(VolumePrefKey, DefaultVolume);
        }

        /// <summary>
        /// 应用主音量并持久化。走 <see cref="AudioListener.volume"/>（全局），
        /// 自适应音频层（BGM/心跳）自然受控，无需各自改音量。
        /// </summary>
        public void ApplyVolume(float value)
        {
            var clamped = Mathf.Clamp01(value);
            AudioListener.volume = clamped;
            PlayerPrefs.SetFloat(VolumePrefKey, clamped);
        }

        private void Start()
        {
            // ① 自动化测试：不能弹菜单；② 从走廊薄壳进区域：玩家已经在游戏里，也不弹。
            if (ShouldAutoSkip || enteringFromGameplay)
            {
                LastAction = "auto";
                dismissed = true;
                isOpen = false;
                alpha01 = 0f;
                if (group != null)
                {
                    group.alpha = 0f;
                    group.interactable = false;
                    group.blocksRaycasts = false;
                }

                return;
            }

            Show();
        }

        /// <summary>打开主菜单并刷新存档摘要。</summary>
        public void Show()
        {
            dismissed = false;
            isOpen = true;
            RefreshSummary();

            if (group != null)
            {
                group.blocksRaycasts = true;
                group.interactable = true;
            }
        }

        /// <summary>直接关掉（不做任何状态操作）。</summary>
        public void Dismiss(string action)
        {
            LastAction = action;
            dismissed = true;
            isOpen = false;

            if (group != null)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        /// <summary>「新游戏」：删档 + 状态重置 + 落回起始房间 + 开场旁白。</summary>
        public bool StartNewGame()
        {
            if (stateManager == null)
            {
                Debug.LogError("[PaperCoffin] IntroScreen 未注入 GameStateManager，无法开始新游戏。", this);
                return false;
            }

            if (saveManager != null)
            {
                saveManager.DeleteSave();
            }

            if (!stateManager.StartNewRun())
            {
                return false;
            }

            if (uiManager != null)
            {
                uiManager.CloseAllPanels();
                uiManager.ShowNotice("……你在一间陌生的卧室里醒来。");
            }

            PlayOpeningNarration();
            Dismiss("new");
            return true;
        }

        /// <summary>
        /// G-1：点击「新游戏 / 继续游戏」后先弹剧本三模式选择，选定后再执行原意图。
        /// 模式选择面板未接线（测试 / 批处理）时直接沿用上次模式执行，不阻塞。
        /// </summary>
        public void BeginWithModeSelect(int intent)
        {
            pendingIntent = intent;
            if (uiManager == null)
            {
                ExecutePendingIntent();
                return;
            }

            // 弹模式选择前先把开始界面收起：否则开始界面（同 HudCanvas、后绘制）会盖在
            // 模式面板之上并拦截射线，导致「出现的界面在开始界面之下、无法开始游戏」。
            // 选定模式后由 StartNewGame / ContinueGame 正式 Dismiss。
            HideForModeSelect();
            uiManager.OpenModeSelect(delegate { ExecutePendingIntent(); });
        }

        /// <summary>
        /// 弹模式选择期间暂退场：关掉开始界面的视觉与射线拦截，让模式面板独占交互。
        /// 不置 dismissed（尚未真正开局），选定后由 ExecutePendingIntent 走正式流程。
        /// </summary>
        private void HideForModeSelect()
        {
            isOpen = false;
            if (group != null)
            {
                group.alpha = 0f;
                alpha01 = 0f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        private void ExecutePendingIntent()
        {
            var intent = pendingIntent;
            pendingIntent = 0;
            if (intent == IntentContinue)
            {
                ContinueGame();
            }
            else
            {
                StartNewGame();
            }
        }

        /// <summary>
        /// G-3 开场八句分镜（剧本 intro_bedroom）+ A-1 教学提示（交互键按左键）。
        /// 走 StoryNarrator 字幕队列，不阻塞操作。
        /// </summary>
        private static void PlayOpeningNarration()
        {
            // 开场硬性剧情开始：先锁定热点与四芒星，播完（队列归零）后再解锁。
            StoryNarrator.BeginOpening();
            StoryNarrator.Enqueue("头很沉。像在水底憋了很久的气，忽然被人捞上来。");
            StoryNarrator.Enqueue("我睁开眼——天花板是陌生的，雕着看不懂的花纹。");
            StoryNarrator.Enqueue("这里是哪儿？我……又是谁？", "我");
            StoryNarrator.Enqueue("屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。");
            StoryNarrator.Enqueue("床脚还躺着一具骷髅，骨头上缠着没烧干净的红纸。");
            StoryNarrator.Enqueue("它们是什么？为什么……我会和这些东西睡在一起？", "低语");
            StoryNarrator.Enqueue("……你终于，醒了。", "纸灵");
            StoryNarrator.Enqueue("香灰落下，像有人在黑暗里，轻轻叹了口气。");
            StoryNarrator.Enqueue("【提示】仔细观察房间里的每一样东西。纸人、骷髅、箱笼——线索不会自己开口说话。点击【左键】可以拾取和查看物品。");
        }

        /// <summary>「继续游戏」：跨会话读档，并把表现层搬到存档所在房间。</summary>
        public bool ContinueGame()
        {
            if (saveManager == null || !saveManager.LoadForContinue())
            {
                // 存档损坏/被删：把按钮置灰，玩家只能开新游戏，而不是点一下没反应。
                RefreshSummary();
                if (uiManager != null)
                {
                    uiManager.ShowNotice("存档读不出来，只能重新开始。");
                }

                return false;
            }

            if (stateManager != null)
            {
                stateManager.RestoreRoomFromState();
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice("你回到了上次插香的地方。");
            }

            Dismiss("continue");
            return true;
        }

        public void Quit()
        {
            LastAction = "quit";
            Debug.Log("[PaperCoffin] 从主菜单退出。");
            Application.Quit();
        }

        private void Update()
        {
            var target = isOpen ? 1f : 0f;
            if (group == null || Mathf.Approximately(alpha01, target))
            {
                return;
            }

            var step = fadeDuration <= 0.001f ? 1f : Time.unscaledDeltaTime / fadeDuration;
            alpha01 = Mathf.MoveTowards(alpha01, target, step);
            group.alpha = alpha01;

            if (alpha01 <= 0.001f)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        /// <summary>刷新「继续游戏」可用性与摘要文本。</summary>
        public void RefreshSummary()
        {
            var data = saveManager != null ? saveManager.Peek() : null;
            var hasSave = data != null;

            if (continueButton != null)
            {
                continueButton.interactable = hasSave;
            }

            if (saveSummaryText != null)
            {
                saveSummaryText.text = hasSave ? BuildSummary(data) : "（还没有存档）";
            }
        }

        private string BuildSummary(SaveManager.SaveData data)
        {
            var sb = new StringBuilder();
            sb.Append("上次停在：").Append(DisplayRoom(data.currentRoomId));

            if (!string.IsNullOrEmpty(data.lastIncenseRoomId))
            {
                sb.Append("　·　最近插香：").Append(DisplayRoom(data.lastIncenseRoomId));
            }

            sb.Append('\n');
            sb.Append("心气 ").Append(data.composure).Append(" / ")
                .Append(data.composureCap > 0 ? data.composureCap : GameState.MaxComposure);

            var visited = data.visitedRooms != null ? data.visitedRooms.Count : 0;
            sb.Append("　·　已探访 ").Append(visited).Append(" 处");
            return sb.ToString();
        }

        private string DisplayRoom(string roomId)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return "未知";
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var room = layout != null ? layout.FindRoom(roomId) : null;
            return room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : roomId;
        }
    }
}
