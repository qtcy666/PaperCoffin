using System;
using System.IO;
using System.Text;
using PaperCoffin.EEG;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 实验会话记录：把「每一秒的压力 / 心气 / 积温 / 房间」与「每一个关键事件」
    /// 写成 CSV，供课程报告与实验复现使用。
    ///
    /// 与 <see cref="SessionRecorder"/> 的分工：
    /// - <see cref="SessionRecorder"/> 是**内存统计**，供结局页显示（均值、峰值、房间序列）；
    /// - 本类是**落盘流水**，供事后分析（每秒一行 + 事件行）。
    /// 两者都只读真实数据，不估算、不补值。
    ///
    /// 三条硬约束：
    /// ① 只在真正的玩家包里写盘：批处理（测试）与编辑器（除非显式允许）直接停用，
    ///    否则 PlayMode 测试会把用户目录写满，且测试不再纯净；
    /// ② 任何 IO 异常都只降级为「停止记录 + 一条警告」，绝不影响玩法与帧率；
    /// ③ 事件名与列口径集中在 <see cref="SessionCsv"/>，本类只管采样与订阅。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionLogWriter : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("压力来源（0-100）。缺省时脚本停用：记录里没有压力列就失去实验价值")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("游戏状态（房间 / 心气 / 积温）。缺省时这三列留空，但不影响记录")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("采样")]
        [Tooltip("采样间隔（秒）。默认 1 秒一行，与课程报告的统计口径一致")]
        [SerializeField]
        private float sampleInterval = 1f;

        [Tooltip("编辑器里是否也记录。默认关闭：避免调试时反复写用户目录")]
        [SerializeField]
        private bool allowInEditor;

        /// <summary>是否正在记录。</summary>
        public bool IsActive { get; private set; }

        /// <summary>当前会话文件路径（未开始时为空）。</summary>
        public string FilePath { get; private set; }

        /// <summary>结束时生成的摘要（未结束为 null）。</summary>
        public string LastSummary { get; private set; }

        /// <summary>已写入的采样行数（不含事件行）。</summary>
        public int SampleCount { get; private set; }

        /// <summary>已写入的事件行数（不含 session_start / session_end）。</summary>
        public int EventCount { get; private set; }

        private float startRealtime;
        private float nextSampleAt;
        private float stressSum;
        private float stressPeak;
        private bool started;
        private bool subscribed;

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] SessionLogWriter 未注入 StressDirector，CSV 记录关闭。", this);
                enabled = false;
                return;
            }

            if (stateManager == null)
            {
                Debug.LogWarning("[PaperCoffin] SessionLogWriter 未注入 GameStateManager，房间/心气/积温列将为空。", this);
            }

            if (Application.isBatchMode)
            {
                // 测试与 CI 一律不写盘。
                enabled = false;
                return;
            }

            if (Application.isEditor && !allowInEditor)
            {
                Debug.Log("[PaperCoffin] SessionLogWriter 在编辑器中默认不记录（可在 Inspector 勾选 allowInEditor）。", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            // GameStateManager.Awake 会调用 GameEvents.Clear()（静态事件跨场景残留的清理），
            // 因此不能在 OnEnable 里订阅——那一刻可能还没被清空，订阅会被随后的 Clear 抹掉。
            // 真正的订阅放在 Start（所有 Awake 之后）；这里是「运行中被重新启用」的补订阅。
            if (started)
            {
                Subscribe();
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Start()
        {
            started = true;
            Subscribe();
            Begin();
        }

        private void Update()
        {
            if (!IsActive)
            {
                return;
            }

            var elapsed = Elapsed;
            if (elapsed < nextSampleAt)
            {
                return;
            }

            nextSampleAt = elapsed + Mathf.Max(0.25f, sampleInterval);
            WriteRow("sample", string.Empty, elapsed);
        }

        private void OnApplicationQuit()
        {
            End("quit");
        }

        private void OnDestroy()
        {
            Unsubscribe();
            End("destroy");
        }

        private void Subscribe()
        {
            if (subscribed)
            {
                return;
            }

            subscribed = true;
            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.DoorOpened += HandleDoorOpened;
            GameEvents.ItemAcquired += HandleItemAcquired;
            GameEvents.PuzzleSolved += HandlePuzzleSolved;
            GameEvents.IncensePlaced += HandleIncensePlaced;
            GameEvents.StandoffStarted += HandleStandoffStarted;
            GameEvents.StandoffEnded += HandleStandoffEnded;
            GameEvents.GhostAttacked += HandleGhostAttacked;
            GameEvents.PlayerDied += HandlePlayerDied;
            GameEvents.EndingChosen += HandleEndingChosen;
            GameEvents.SaveLoaded += HandleSaveLoaded;
            GameEvents.PhoneRingStarted += HandlePhoneRingStarted;
            GameEvents.SessionEnded += HandleSessionEnded;
        }

        private void Unsubscribe()
        {
            if (!subscribed)
            {
                return;
            }

            subscribed = false;
            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.DoorOpened -= HandleDoorOpened;
            GameEvents.ItemAcquired -= HandleItemAcquired;
            GameEvents.PuzzleSolved -= HandlePuzzleSolved;
            GameEvents.IncensePlaced -= HandleIncensePlaced;
            GameEvents.StandoffStarted -= HandleStandoffStarted;
            GameEvents.StandoffEnded -= HandleStandoffEnded;
            GameEvents.GhostAttacked -= HandleGhostAttacked;
            GameEvents.PlayerDied -= HandlePlayerDied;
            GameEvents.EndingChosen -= HandleEndingChosen;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
            GameEvents.PhoneRingStarted -= HandlePhoneRingStarted;
            GameEvents.SessionEnded -= HandleSessionEnded;
        }

        /// <summary>开始一次记录。目录不可写时安静失败，不影响游戏。</summary>
        public void Begin()
        {
            if (IsActive || !enabled)
            {
                return;
            }

            startRealtime = Time.realtimeSinceStartup;
            nextSampleAt = 0f;
            SampleCount = 0;
            EventCount = 0;
            stressSum = 0f;
            stressPeak = 0f;
            LastSummary = null;

            try
            {
                var directory = Path.Combine(Application.persistentDataPath, SessionCsv.DirectoryName);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                FilePath = Path.Combine(directory, SessionCsv.BuildFileName(DateTime.Now));
                File.WriteAllText(FilePath, SessionCsv.Header + "\n", new UTF8Encoding(false));
                IsActive = true;
                WriteRow("session_start", ModeLabel, 0f);
                Debug.Log("[SESSION] 开始记录：" + FilePath);
            }
            catch (Exception e)
            {
                IsActive = false;
                Debug.LogWarning("[SESSION] 无法创建记录文件，本次不记录：" + e.Message);
            }
        }

        /// <summary>结束记录并生成摘要。重复调用无副作用。</summary>
        public string End(string result)
        {
            if (!IsActive)
            {
                return LastSummary;
            }

            var elapsed = Elapsed;
            IsActive = false;

            // 先写结束行再加统计，避免把 session_end 计入事件数之外的行。
            WriteRowCore("session_end", result ?? string.Empty, elapsed);

            var average = SampleCount > 0 ? stressSum / SampleCount : 0f;
            LastSummary = SessionCsv.BuildSummary(elapsed, SampleCount, average, stressPeak, EventCount, FilePath);
            Debug.Log("[SESSION] " + LastSummary);
            return LastSummary;
        }

        /// <summary>会话已进行的秒数（自本组件 Start 起，与 SessionClock 解耦）。</summary>
        public float Elapsed
        {
            get { return Mathf.Max(0f, Time.realtimeSinceStartup - startRealtime); }
        }

        /// <summary>CSV 的 mode 列：编辑器 / 独立包。用于区分实验数据来源。</summary>
        public static string ModeLabel
        {
            get { return Application.isEditor ? "editor" : "standalone"; }
        }

        private void WriteRow(string eventName, string detail, float elapsed)
        {
            if (!IsActive)
            {
                return;
            }

            WriteRowCore(eventName, detail, elapsed);
        }

        private void WriteRowCore(string eventName, string detail, float elapsed)
        {
            if (string.IsNullOrEmpty(FilePath))
            {
                return;
            }

            var state = stateManager != null ? stateManager.State : null;
            var stress = stressDirector != null ? Mathf.Clamp(stressDirector.Stress, 0f, 100f) : 0f;
            var room = state != null ? state.currentRoomId : string.Empty;
            var composure = state != null ? state.composure : 0;
            var warmth = state != null ? state.warmth : 0f;

            if (string.Equals(eventName, "sample", StringComparison.Ordinal))
            {
                SampleCount++;
                stressSum += stress;
                if (stress > stressPeak)
                {
                    stressPeak = stress;
                }
            }
            else if (!string.Equals(eventName, "session_start", StringComparison.Ordinal)
                && !string.Equals(eventName, "session_end", StringComparison.Ordinal))
            {
                EventCount++;
            }

            var line = SessionCsv.FormatRow(elapsed, eventName, detail, room, stress, composure, warmth, ModeLabel);

            try
            {
                File.AppendAllText(FilePath, line + "\n", new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                // 磁盘满 / 文件被占用：停止记录即可，不要每帧重试刷日志。
                IsActive = false;
                Debug.LogWarning("[SESSION] 写入失败，已停止记录：" + e.Message);
            }
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            WriteRow("enter", string.IsNullOrEmpty(viaDoorId) ? toRoomId : toRoomId + "@" + viaDoorId, Elapsed);
        }

        private void HandleDoorOpened(string doorId)
        {
            WriteRow("door", doorId, Elapsed);
        }

        private void HandleItemAcquired(string itemId)
        {
            WriteRow("pickup", itemId, Elapsed);
        }

        private void HandlePuzzleSolved(string puzzleId)
        {
            WriteRow("puzzle", puzzleId, Elapsed);
        }

        private void HandleIncensePlaced(string roomId)
        {
            WriteRow("incense", roomId, Elapsed);
        }

        private void HandleStandoffStarted()
        {
            WriteRow("standoff_start", string.Empty, Elapsed);
        }

        private void HandleStandoffEnded()
        {
            WriteRow("standoff_end", string.Empty, Elapsed);
        }

        private void HandleGhostAttacked(int remainingComposure)
        {
            WriteRow("ghost_hit", remainingComposure.ToString(), Elapsed);
        }

        private void HandlePlayerDied()
        {
            WriteRow("death", string.Empty, Elapsed);
        }

        private void HandleSaveLoaded()
        {
            WriteRow("load", string.Empty, Elapsed);
        }

        private void HandlePhoneRingStarted()
        {
            WriteRow("phone_ring", string.Empty, Elapsed);
        }

        private void HandleEndingChosen(string endingId)
        {
            WriteRow("ending", endingId, Elapsed);
            End("ending=" + endingId);
        }

        private void HandleSessionEnded(SessionSummary summary)
        {
            End("summary");
        }
    }
}
