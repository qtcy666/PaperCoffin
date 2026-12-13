using System.Collections;
using System.Collections.Generic;
using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 单句旁白/字幕系统（剧本 v3.1 对齐项 G-3 / G-7 / E-2 / C-8 / F-4 的承载层）。
    ///
    /// 设计：
    /// - 自举（与 GameplayPolish 同款）：场景加载后挂到 Canvas 下，不进 Builder 接线表。
    /// - 非阻塞：字幕显示在底部中央，不拦截输入、不算模态。
    /// - 队列 FIFO：每条按「时长 = max(hold, 字数 × 0.09s + 0.8s)」停留，播完自动下一条。
    /// - 说话人前缀（主角 / 低语 / 纸灵…）用不同颜色区分（剧本 DialogueMood 的简化映射）。
    /// - batchmode / 无 Canvas 时静默退场，测试与流水线不受影响。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StoryNarrator : MonoBehaviour, ISceneUiRebindable
    {
        private static bool spawned;

        /// <summary>硬性剧情（开场旁白）是否正在播放。播放期间锁定热点与四芒星。</summary>
        private static bool openingPlaying;

        /// <summary>
        /// 开场旁白未播完时为 true；ScreenRoomPresenter 据此隐藏全部热点与四芒星。
        /// 附加「旁白层确实在运行」的条件：如果字幕层因缺 Canvas 降级（enabled=false），
        /// 队列永远不会 Advance，openingPlaying 会永久卡在 true —— 既隐藏热点，
        /// 也会让 #1 的全局暂停永远不解除。
        /// </summary>
        public static bool HotspotsLocked
        {
            get { return openingPlaying && instance != null && instance.isActiveAndEnabled; }
        }

        /// <summary>开场旁白开始：锁定热点与四芒星，直到旁白队列播完（见 Advance 的归零分支）。</summary>
        public static void BeginOpening()
        {
            // 批处理 / 测试（isBatchMode）下没有旁白层运行，队列永不 Advance，
            // openingPlaying 会永远卡在 true，导致热点被永久隐藏。此处直接跳过锁定，
            // 由 ScreenRoomPresenter 的 Gate 保持热点可见（与无旁白的实际预期一致）。
            if (Application.isBatchMode)
            {
                return;
            }

            openingPlaying = true;
        }

        private struct Line
        {
            public string Speaker;
            public string Text;
            public float Hold;

            public Line(string speaker, string text, float hold)
            {
                Speaker = speaker;
                Text = text;
                Hold = hold;
            }
        }

        private readonly Queue<Line> queue = new Queue<Line>();
        private Line current;
        private float remain;
        private bool showing;

        private CanvasGroup group;
        private TMP_Text label;

        /// <summary>当前是否有字幕在显示（含排队）。测试与调试用。</summary>
        public bool HasLines
        {
            get { return showing || queue.Count > 0; }
        }

        /// <summary>排队中的行数（不含当前行）。测试用。</summary>
        public int PendingCount
        {
            get { return queue.Count; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (spawned || Application.isBatchMode)
            {
                // 批处理（流水线 / 测试）不建字幕层，避免 TMP 字体依赖与无谓的 UI 资源。
                spawned = true;
                return;
            }

            spawned = true;
            var go = new GameObject("StoryNarrator", typeof(StoryNarrator));
            DontDestroyOnLoad(go);
        }

        /// <summary>入队一行旁白。speaker 为空 = 旁白；holdSeconds &lt;= 0 时按时长公式自动计算。</summary>
        public static void Enqueue(string line, string speaker = null, float holdSeconds = 0f)
        {
            var narrator = Instance;
            if (narrator == null || string.IsNullOrEmpty(line))
            {
                return;
            }

            narrator.queue.Enqueue(new Line(speaker, line, holdSeconds));
            if (!narrator.showing)
            {
                narrator.Advance();
            }
        }

        /// <summary>是否还有字幕在显示或排队（静态视图；F-4 分镜协程等待用）。batchmode 恒为 false。</summary>
        public static bool HasPendingLines
        {
            get
            {
                // 直接读缓存实例：逐帧查询不该有「顺手创建 GameObject」的副作用；
                // 且字幕层降级时不能再让全局暂停被一个永远排不空的队列卡死。
                return instance != null && instance.isActiveAndEnabled && instance.HasLines;
            }
        }

        /// <summary>清空队列并立即收起当前行（读档 / 死亡回档 / 结束时调用）。</summary>
        public static void ClearAll()
        {
            var narrator = Instance;
            if (narrator == null)
            {
                return;
            }

            narrator.queue.Clear();
            narrator.current = default;
            narrator.remain = 0f;
            narrator.showing = false;
            if (narrator.group != null)
            {
                narrator.group.alpha = 0f;
            }
        }

        private static StoryNarrator instance;
        private static StoryNarrator Instance
        {
            get
            {
                if (instance == null)
                {
                    // 游戏内在代码（非自举路径，例如测试或手动创建）第一次调用时补建。
                    if (Application.isBatchMode)
                    {
                        return null;
                    }

                    var go = new GameObject("StoryNarrator", typeof(StoryNarrator));
                    DontDestroyOnLoad(go);
                    instance = go.GetComponent<StoryNarrator>();
                }

                return instance;
            }
        }

        private void Awake()
        {
            instance = this;
            SceneUiRebinder.Register(this);
            BuildSubtitleLayer(RuntimeUiCanvas.Resolve());
        }

        private void OnDestroy()
        {
            SceneUiRebinder.Unregister(this);
            if (instance == this)
            {
                instance = null;
            }
        }

        /// <summary>
        /// 随场景重建字幕层。发布版首发是 Calibration，字幕层原本挂在
        /// CalibrationCanvas 下、换场景时被销毁，导致开场八句分镜与后续说明全都不显示。
        /// </summary>
        public void RebindToScene()
        {
            var canvas = RuntimeUiCanvas.Resolve();
            if (canvas == null) return;
            if (group != null && label != null && group.transform.IsChildOf(canvas.transform)) return;

            if (group != null) Destroy(group.gameObject);
            group = null;
            label = null;
            enabled = true;
            BuildSubtitleLayer(canvas);

            // 重建后把正在播的那一行补回画面，避免换场景瞬间字幕空一拍。
            if (showing && label != null)
            {
                label.text = string.IsNullOrEmpty(current.Speaker)
                    ? current.Text
                    : current.Speaker + "：" + current.Text;
                label.color = SpeakerColor(current.Speaker);
                group.alpha = 1f;
            }
        }

        private void BuildSubtitleLayer(Canvas canvas)
        {
            if (canvas == null)
            {
                enabled = false;
                return;
            }

            var go = new GameObject("Subtitle", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            // 底部三层文字栈（用户反馈 #7），从下到上：
            //   剧情文字   y =   6 ~ 110（此处）
            //   物品提示   y = 119 ~ 153（HoverLabel，见 ScreenRoomPresenter.LayoutBottomLabels）
            //   缺物提醒   y = 158 ~ 234（NoticeBoard，见 NoticeBoard.LayoutBottomLabel）
            // 旧值 y=96 / 高 120（实际占 36~156）与 HoverLabel 的 86 完全重合。
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, BottomTextLayout.StoryCenterY);
            rt.sizeDelta = new Vector2(BottomTextLayout.StoryWidth, BottomTextLayout.StoryHeight);

            group = go.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            label = go.AddComponent<TextMeshProUGUI>();
            var chineseFont = ChineseFontBootstrap.ChineseFont;
            if (chineseFont != null)
            {
                label.font = chineseFont;
            }

            label.fontSize = 24;
            // 长台词（房间初见旁白约百字）在 1100×104 的三行内自动缩字号，
            // 避免溢出到上层的物品提示 / 缺物提醒文字。
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 24f;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            label.raycastTarget = false;
        }

        private void Advance()
        {
            if (queue.Count == 0)
            {
                showing = false;
                if (group != null)
                {
                    group.alpha = 0f;
                }

                // 开场旁白播完：解锁热点与四芒星。
                if (openingPlaying)
                {
                    openingPlaying = false;
                }

                return;
            }

            current = queue.Dequeue();
            showing = true;
            var hold = current.Hold;
            if (hold <= 0f)
            {
                var body = string.IsNullOrEmpty(current.Speaker)
                    ? current.Text
                    : current.Speaker + "：" + current.Text;
                hold = 0.8f + body.Length * 0.09f;
            }

            remain = hold;

            if (label != null)
            {
                label.text = string.IsNullOrEmpty(current.Speaker)
                    ? current.Text
                    : current.Speaker + "：" + current.Text;
                label.color = SpeakerColor(current.Speaker);
            }

            if (group != null)
            {
                group.alpha = 1f;
            }
        }

        private void Update()
        {
            if (!showing)
            {
                return;
            }

            remain -= Time.unscaledDeltaTime;
            if (remain <= 0f)
            {
                Advance();
                return;
            }

            // 纯鼠标 / 辅助模式下，任意按键或鼠标按键可快速跳到下一条对白（硬性剧情 / 普通台词通用）。
            // 纯脑机模式不响应：空格已被扫描确认占用，且脑机无「按键」输入。
            if (!GameModeSettings.ScanEnabled && Input.anyKeyDown)
            {
                Advance();
            }
        }

        /// <summary>说话人 → 字幕颜色（剧本 DialogueMood 简化映射）。</summary>
        private static Color SpeakerColor(string speaker)
        {
            if (string.IsNullOrEmpty(speaker))
            {
                return new Color(0.82f, 0.78f, 0.70f, 1f);          // 旁白·旧纸色
            }

            switch (speaker)
            {
                case "我":
                case "主角":
                    return new Color(0.95f, 0.93f, 0.88f, 1f);      // 主角·米白
                case "低语":
                    return new Color(0.55f, 0.68f, 0.66f, 1f);      // 低语·青灰
                case "纸灵":
                    return new Color(0.80f, 0.28f, 0.24f, 1f);      // 纸灵·血红
                default:
                    return new Color(0.90f, 0.86f, 0.80f, 1f);
            }
        }
    }
}
