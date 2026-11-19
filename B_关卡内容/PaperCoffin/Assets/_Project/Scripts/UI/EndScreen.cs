using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 C｜结束画面。
    ///
    /// 流程：画面 <c>Mathf.Lerp</c> 淡到全黑（≥1.5 秒）→ 居中收束文案（2-4 行）→
    /// 真实会话摘要 → 两个按钮（重新开始 / 退出）。
    ///
    /// 铁律：摘要里每一个数字都来自 <see cref="SessionRecorder"/> 的真实采样，
    /// 缺项显示为 0 而不是编一个好看的数。
    ///
    /// 「不可返回游戏」由阶段保证：<c>UIManager.ShowEnd</c> 会把阶段推到
    /// <see cref="Phase.Ended"/>，交互层随即自行关闭，这里无需再控输入。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndScreen : MonoBehaviour, IEndScreen
    {
        [Header("注入")]
        [Tooltip("用于把区域 id 翻成中文显示名。可为空（则显示 id）")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("全屏黑幕。初始 alpha 必须为 0，且放在画布最后一个兄弟位（盖住 HUD）")]
        [SerializeField]
        private Image blackOverlay;

        [Tooltip("点睛瞬间的闪白层（可选）。没有它演出仍可播，只是少了那一下。")]
        [SerializeField]
        private Image flashOverlay;

        [Tooltip("文案与按钮所在的容器")]
        [SerializeField]
        private CanvasGroup contentGroup;

        [SerializeField]
        private TMP_Text titleText;

        [SerializeField]
        private TMP_Text summaryText;

        [SerializeField]
        private Button restartButton;

        [SerializeField]
        private Button quitButton;

        [Header("时序（秒）")]
        [Tooltip("淡到全黑所需时长，验收要求 ≥1.5")]
        [SerializeField]
        private float fadeToBlackDuration = 1.8f;

        [Tooltip("文案淡入时长")]
        [SerializeField]
        private float contentFadeDuration = 0.6f;

        [Header("文案")]
        [Tooltip("默认收束文案（无结局 id 时使用，2-4 行）")]
        [SerializeField]
        private string[] closingLines = { "香火断了。", "宅子里又安静下来。" };

        [Tooltip("圆睛结局（F-1 按剧本）：替身结局——灵还弟弟、灵眼入眶")]
        [SerializeField]
        private string[] circularLines =
        {
            "你撕下纸人，把灵还进弟弟的身体。",
            "他醒了，喊你『姐姐』。",
            "你笑了笑，把那颗干枯的灵眼放进自己的眼眶里。"
        };

        [Tooltip("闭睛结局（F-2 按目前实际：文案不变，出宅动作由大门封印交互补全）")]
        [SerializeField]
        private string[] closedLines = { "你为纸人点上闭睛。", "香火升起，宅子终于安静。" };

        [Tooltip("点睛闪白时长（秒）")]
        [SerializeField]
        private float flashDuration = 0.45f;

        [Tooltip("摘要里最多列出几个区域名，超出用「…」收尾")]
        [SerializeField]
        private int maxRoomNamesInSummary = 8;

        [Header("按钮目标")]
        [SerializeField]
        private string calibrationSceneName = "Calibration";

        private bool shown;

        /// <summary>本次结局 id（circular / closed）；空串表示没有走仪式结局。</summary>
        public string EndingId { get; private set; } = string.Empty;

        /// <summary>当前标题文本（测试用）。</summary>
        public string TitleText
        {
            get { return titleText != null ? titleText.text : string.Empty; }
        }

        /// <summary>是否已经展示过。展示后不再接受第二次触发。</summary>
        public bool IsShown
        {
            get { return shown; }
        }

        private void Awake()
        {
            if (blackOverlay != null)
            {
                var c = blackOverlay.color;
                c.a = 0f;
                blackOverlay.color = c;
                blackOverlay.raycastTarget = false;
            }

            if (flashOverlay != null)
            {
                var f = flashOverlay.color;
                f.a = 0f;
                flashOverlay.color = f;
                flashOverlay.raycastTarget = false;
            }

            if (contentGroup != null)
            {
                contentGroup.alpha = 0f;
                contentGroup.interactable = false;
                contentGroup.blocksRaycasts = false;
            }

            if (titleText != null)
            {
                titleText.text = BuildTitle(string.Empty);
            }

            if (summaryText != null)
            {
                summaryText.text = string.Empty;
            }

            // 按钮在代码里接线：生成器不需要拖 OnClick，也不怕场景重建丢引用。
            if (restartButton != null)
            {
                restartButton.onClick.RemoveAllListeners();
                restartButton.onClick.AddListener(Restart);
            }
            else
            {
                Debug.LogWarning("[PaperCoffin] EndScreen 未注入 restartButton。", this);
            }

            if (quitButton != null)
            {
                quitButton.onClick.RemoveAllListeners();
                quitButton.onClick.AddListener(Quit);
            }
            else
            {
                Debug.LogWarning("[PaperCoffin] EndScreen 未注入 quitButton。", this);
            }
        }

        /// <summary>展示结束画面。重复调用只生效一次。</summary>
        public void Show(SessionSummary summary)
        {
            ShowInternal(summary, string.Empty);
        }

        /// <summary>
        /// 带结局 id 的收束：圆睛 / 闭睛用不同文案，并先播一下点睛闪白。
        /// </summary>
        public void ShowEnding(SessionSummary summary, string endingId)
        {
            ShowInternal(summary, string.IsNullOrEmpty(endingId) ? string.Empty : endingId);
        }

        private void ShowInternal(SessionSummary summary, string endingId)
        {
            if (shown)
            {
                return;
            }

            if (blackOverlay == null || contentGroup == null)
            {
                Debug.LogError("[PaperCoffin] EndScreen 未接线（blackOverlay / contentGroup），无法展示。", this);
                return;
            }

            shown = true;
            EndingId = endingId;

            if (titleText != null)
            {
                titleText.text = BuildTitle(endingId);
            }

            if (summaryText != null)
            {
                summaryText.text = BuildSummary(summary);
            }

            // 全屏黑幕此时开始挡点击，防止玩家在黑屏期间点到场景里的东西。
            blackOverlay.raycastTarget = true;
            StartCoroutine(PlayRoutine());
        }

        private System.Collections.IEnumerator PlayRoutine()
        {
            // ① 点睛闪白：先亮一下再退掉，给「落笔」一个明确的瞬间。
            yield return PlayFlash();

            // ② 淡到全黑：用 unscaledDeltaTime，结束画面不受 timeScale 影响。
            var t = 0f;
            var duration = Mathf.Max(0.01f, fadeToBlackDuration);
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                SetBlackAlpha(Mathf.Clamp01(t / duration));
                yield return null;
            }

            SetBlackAlpha(1f);

            // ③ 文案淡入
            t = 0f;
            var contentDuration = Mathf.Max(0.01f, contentFadeDuration);
            while (t < contentDuration)
            {
                t += Time.unscaledDeltaTime;
                contentGroup.alpha = Mathf.Clamp01(t / contentDuration);
                yield return null;
            }

            contentGroup.alpha = 1f;
            contentGroup.interactable = true;
            contentGroup.blocksRaycasts = true;
        }

        private System.Collections.IEnumerator PlayFlash()
        {
            if (flashOverlay == null)
            {
                yield break;
            }

            var duration = Mathf.Max(0.01f, flashDuration);
            var t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                var k = 1f - Mathf.Clamp01(t / duration);
                // 平方衰减：一开始很亮，退得干脆，不会糊成一片灰。
                SetFlashAlpha(k * k);
                yield return null;
            }

            SetFlashAlpha(0f);
        }

        private void SetFlashAlpha(float alpha)
        {
            if (flashOverlay == null)
            {
                return;
            }

            var c = flashOverlay.color;
            c.a = Mathf.Clamp01(alpha);
            flashOverlay.color = c;
        }

        private void SetBlackAlpha(float alpha)
        {
            var c = blackOverlay.color;
            c.r = 0f;
            c.g = 0f;
            c.b = 0f;
            c.a = alpha;
            blackOverlay.color = c;
        }

        private string BuildTitle(string endingId)
        {
            var lines = SelectLines(endingId);
            if (lines == null || lines.Length == 0)
            {
                return string.Empty;
            }

            var copy = new string[lines.Length];
            for (var i = 0; i < lines.Length; i++)
            {
                copy[i] = lines[i];
            }

            return string.Join("\n", copy);
        }

        private string[] SelectLines(string endingId)
        {
            if (string.Equals(endingId, "circular", System.StringComparison.Ordinal) &&
                circularLines != null && circularLines.Length > 0)
            {
                return circularLines;
            }

            if (string.Equals(endingId, "closed", System.StringComparison.Ordinal) &&
                closedLines != null && closedLines.Length > 0)
            {
                return closedLines;
            }

            return closingLines;
        }

        private string BuildSummary(SessionSummary summary)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("会话时长 ").Append(FormatClock(summary.totalDurationSeconds));
            sb.Append('\n');

            sb.Append("平均压力 ").Append(Mathf.RoundToInt(summary.averageStress * 100f)).Append('%');
            sb.Append('\n');

            sb.Append("压力峰值 ").Append(Mathf.RoundToInt(summary.peakStress * 100f)).Append('%');
            sb.Append(" @ ").Append(FormatClock(summary.peakStressTimeSeconds));
            sb.Append('\n');

            sb.Append("环境变化 ").Append(summary.ambientChangeCount).Append(" 次");
            sb.Append('\n');

            sb.Append("走过的区域 ").Append(DescribeRooms(summary.roomSequence));
            return sb.ToString();
        }

        private string DescribeRooms(string[] roomIds)
        {
            if (roomIds == null || roomIds.Length == 0)
            {
                return "无记录";
            }

            var limit = Mathf.Clamp(maxRoomNamesInSummary, 1, 32);
            var parts = new System.Collections.Generic.List<string>(roomIds.Length);

            for (var i = 0; i < roomIds.Length && i < limit; i++)
            {
                parts.Add(DisplayName(roomIds[i]));
            }

            var text = string.Join(" → ", parts);
            if (roomIds.Length > limit)
            {
                text += " → …（共 " + roomIds.Length + " 处）";
            }

            return text;
        }

        private string DisplayName(string roomId)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return "?";
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var room = layout != null ? layout.FindRoom(roomId) : null;
            return room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : roomId;
        }

        private static string FormatClock(float seconds)
        {
            var total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        private void Restart()
        {
            if (string.IsNullOrEmpty(calibrationSceneName))
            {
                Debug.LogError("[PaperCoffin] EndScreen 未配置 calibrationSceneName，无法重新开始。", this);
                return;
            }

            // 重载校准场景 = 新的一轮会话。阶段与状态都不跨场景，天然干净。
            SceneManager.LoadScene(calibrationSceneName);
        }

        private void Quit()
        {
            Debug.Log("[PaperCoffin] 退出游戏。");

            // 编辑器里 Application.Quit() 是空操作，这是预期行为（骨架期用 F2 反复验收）。
            Application.Quit();
        }
    }
}
