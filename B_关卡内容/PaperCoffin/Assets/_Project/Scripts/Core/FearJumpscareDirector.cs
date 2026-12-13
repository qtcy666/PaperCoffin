using System;
using PaperCoffin.EEG;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 恐惧驱动的随机跳脸：拾取物品 / 打开阅读面板时按「高恐惧区间概率」触发纸人跳脸。
    ///
    /// 概率曲线（用户 2026-12-12 明确口径）：
    ///   Stress01 &lt; onset(默认 0.70) → 0%，完全不触发；
    ///   onset → 1.00 线性升到 maxChance(默认 0.08 = 8%)。
    /// 不是"基础 8%"，也不是"压力越高超过 8%"。
    ///
    /// 接线入口（两个，覆盖"捡东西 + 看书"）：
    ///   GameEvents.ItemAcquired（GameStateManager.AddItem 成功时才发）
    ///   GameEvents.ReadableOpened（UIManager.OpenReadable 真正打开面板后才发）
    /// 祖籍书 book_ancestral 有自己的剧情跳脸，这里显式跳过，避免同场叠两次。
    ///
    /// 演出：全屏暗幕 + 透明纸人从画面底部猛然上冲，停顿后淡出。
    /// 材质 raycastTarget = true 只在演出期间挡住点击，不改变物品 / 面板 / 存档状态。
    /// </summary>
    [AddComponentMenu("PaperCoffin/Fear/Fear Jumpscare Director")]
    public sealed class FearJumpscareDirector : MonoBehaviour, ISceneUiRebindable, ISceneEventReattachable
    {
        public const string EvidenceTag = "[Fear jumpscare]";
        public const string ResourceSpritePath = "PaperDoll_Jumpscare";
        public const string ScriptedBookId = "book_ancestral";

        [Header("注入")]
        [SerializeField] private StressDirector stressDirector;

        [Header("概率曲线：高恐惧区间 0 → maxChance")]
        [Tooltip("恐惧低于此值完全不触发（与压力条 70% 口径一致）")]
        [SerializeField, Range(0f, 1f)] private float fearOnset = 0.70f;

        [Tooltip("恐惧满格时的触发概率上限")]
        [SerializeField, Range(0f, 1f)] private float maxChance = 0.08f;

        [Tooltip("两次随机跳脸之间的最短间隔（秒），避免连续拾取时叠吓")]
        [SerializeField] private float cooldownSeconds = 3f;

        [Header("演出")]
        [SerializeField] private float rushSeconds = 0.12f;
        [SerializeField] private float holdSeconds = 0.42f;
        [SerializeField] private float fadeSeconds = 0.22f;
        [SerializeField] private float darkVeilAlpha = 0.82f;

        private static FearJumpscareDirector instance;
        private static bool spawned;

        private GameObject overlay;
        private RectTransform face;
        private Image veil;
        private Sprite faceSprite;
        private bool overlayBuilt;

        private bool inStandoff;
        private bool playing;
        private float lastTriggerTime = -999f;
        private float stageTime;
        private int stage; // 0 idle, 1 rush, 2 hold, 3 fade

        /// <summary>
        /// 测试钩子：≥0 时覆盖 Stress01 读数，绕开场景里 AthenaFearBinding 对 EegFearContribution 的清零。
        /// 正式运行保持 -1，永远读真实压力。
        /// </summary>
        [NonSerialized] public float DebugStressOverride = -1f;

        /// <summary>测试钩子：≥0 时覆盖冷却秒数，便于高频投掷统计。</summary>
        [NonSerialized] public float DebugCooldownOverride = -1f;

        /// <summary>
        /// 演示钩子：开启后「高恐惧区间翻东西 / 看书」的触发概率临时变成 100%，
        /// 并跳过两次跳脸之间的冷却，方便录演示视频时每次交互都稳定出效果。
        /// 只影响概率与冷却，不改 onset、演出时长、素材与任何游戏状态；默认关闭。
        /// </summary>
        [NonSerialized] public bool DemoForceChance100;

        // 测试 / 证据用只读快照
        private int triggerCount;
        private int checkedCount;
        private float lastStress;
        private float lastChance;
        private float lastRoll;
        private string lastSource = "-";

        public static FearJumpscareDirector Instance { get { return instance; } }
        public int TriggerCount { get { return triggerCount; } }
        public int CheckedCount { get { return checkedCount; } }
        public float LastStress { get { return lastStress; } }
        public float LastChance { get { return lastChance; } }
        public float LastRoll { get { return lastRoll; } }
        public string LastSource { get { return lastSource; } }
        public bool IsPlaying { get { return stage != 0; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (spawned) return;
            spawned = true;
            var go = new GameObject("FearJumpscareDirector", typeof(FearJumpscareDirector));
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            instance = this;
            RebindToScene();
            SceneUiRebinder.Register(this);
            SceneUiRebinder.RegisterEvents(this);
        }

        /// <summary>GameEvents.Clear() 之后重挂订阅。</summary>
        public void ReattachSceneEvents()
        {
            Unsubscribe();
            Subscribe();
        }

        /// <summary>换场景后重取压力源与当前阶段，避免 Calibration 首发缓存失效。</summary>
        public void RebindToScene()
        {
            if (stressDirector == null) stressDirector = FindFirstObjectByType<StressDirector>();
            var state = FindFirstObjectByType<GameStateManager>();
            playing = state == null || state.CurrentPhase == Phase.Playing;
        }

        private void OnDestroy()
        {
            SceneUiRebinder.Unregister(this);
            SceneUiRebinder.UnregisterEvents(this);
            if (instance == this) instance = null;
            spawned = false;
            Unsubscribe();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            Hide();
        }

        private void Subscribe()
        {
            GameEvents.ItemAcquired += OnItemAcquired;
            GameEvents.ReadableOpened += OnReadableOpened;
            GameEvents.PhaseChanged += OnPhaseChanged;
            GameEvents.StandoffStarted += OnStandoffStarted;
            GameEvents.StandoffEnded += OnStandoffEnded;
        }

        private void Unsubscribe()
        {
            GameEvents.ItemAcquired -= OnItemAcquired;
            GameEvents.ReadableOpened -= OnReadableOpened;
            GameEvents.PhaseChanged -= OnPhaseChanged;
            GameEvents.StandoffStarted -= OnStandoffStarted;
            GameEvents.StandoffEnded -= OnStandoffEnded;
        }

        private void OnPhaseChanged(Phase phase) { playing = phase == Phase.Playing; }
        private void OnStandoffStarted() { inStandoff = true; Hide(); }
        private void OnStandoffEnded() { inStandoff = false; }

        private void OnItemAcquired(string itemId)
        {
            TryRoll("pickup:" + itemId);
        }

        private void OnReadableOpened(string readableId)
        {
            // 祖籍书已有专属剧情跳脸（AncestralBookSequence），这里让位，避免同场叠两次。
            if (string.Equals(readableId, ScriptedBookId, StringComparison.Ordinal))
            {
                Debug.Log(EvidenceTag + " skip reason=scripted_book source=read:" + readableId);
                return;
            }

            TryRoll("read:" + readableId);
        }

        /// <summary>测试入口：显式掷一次，返回是否触发。</summary>
        public bool TryRoll(string source)
        {
            checkedCount++;
            lastSource = source;
            lastStress = DebugStressOverride >= 0f
                ? Mathf.Clamp01(DebugStressOverride)
                : (stressDirector != null ? Mathf.Clamp01(stressDirector.Stress01) : 0f);
            lastChance = ChanceAt(lastStress);
            lastRoll = UnityEngine.Random.value;

            var elapsed = Time.unscaledTime - lastTriggerTime;
            var cooldown = DebugCooldownOverride >= 0f ? DebugCooldownOverride : cooldownSeconds;
            // 演示模式跳过冷却，保证连续翻东西时每一次都能出效果。
            if (lastChance <= 0f || lastRoll >= lastChance || (!DemoForceChance100 && elapsed < cooldown))
            {
                Debug.Log(EvidenceTag + " roll source=" + source + " stress=" + lastStress.ToString("F3") +
                          " chance=" + lastChance.ToString("F4") + " roll=" + lastRoll.ToString("F4") +
                          " triggered=False cooldown=" + (elapsed < cooldown));
                return false;
            }

            if (!playing || inStandoff)
            {
                Debug.Log(EvidenceTag + " roll source=" + source + " stress=" + lastStress.ToString("F3") +
                          " chance=" + lastChance.ToString("F4") + " triggered=False gated=" +
                          (!playing ? "phase" : "standoff"));
                return false;
            }

            lastTriggerTime = Time.unscaledTime;
            triggerCount++;
            Play();
            Debug.Log(EvidenceTag + " roll source=" + source + " stress=" + lastStress.ToString("F3") +
                      " chance=" + lastChance.ToString("F4") + " roll=" + lastRoll.ToString("F4") +
                      " triggered=True count=" + triggerCount);
            return true;
        }

        /// <summary>纯映射：压力低于 onset 为 0，到 1.0 线性升到 maxChance。</summary>
        public float ChanceAt(float stress01)
        {
            var s = Mathf.Clamp01(stress01);
            if (s <= fearOnset) return 0f;
            // 演示钩子：只把「高恐惧区间」的概率抬到 100%，onset 以下依然不触发，
            // 不把平时低压力的拾取也变成跳脸。
            if (DemoForceChance100) return 1f;
            return maxChance * Mathf.InverseLerp(fearOnset, 1f, s);
        }

        /// <summary>演示快捷键用：切换「高恐惧翻物 100% 跳脸」，不弹任何界面提示。</summary>
        public void ToggleDemoForceChance100()
        {
            DemoForceChance100 = !DemoForceChance100;
            Debug.Log(EvidenceTag + " DEMO_FORCE_CHANCE=" + (DemoForceChance100 ? "100%" : "OFF") +
                      " · 仅演示用，不改冻结模型/阈值判定。");
        }

        private void Play()
        {
            EnsureOverlay();
            if (overlay == null) return;

            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();
            if (veil != null) veil.color = new Color(0f, 0f, 0f, darkVeilAlpha);
            if (face != null)
            {
                face.anchoredPosition = new Vector2(0f, -face.sizeDelta.y);
                face.localScale = Vector3.one;
            }

            stage = 1;
            stageTime = 0f;
            HorrorSfxDirector.PlayJumpscare();
        }

        private void Update()
        {
            if (stage == 0) return;
            var dt = Time.unscaledDeltaTime;
            stageTime += dt;

            if (stage == 1)
            {
                var k = Mathf.Clamp01(stageTime / Mathf.Max(0.01f, rushSeconds));
                // ease-out：猛地窜上来
                var eased = 1f - (1f - k) * (1f - k);
                if (face != null) face.anchoredPosition = new Vector2(0f, Mathf.Lerp(-face.sizeDelta.y, 0f, eased));
                if (k >= 1f) { stage = 2; stageTime = 0f; }
            }
            else if (stage == 2)
            {
                if (stageTime >= holdSeconds) { stage = 3; stageTime = 0f; }
            }
            else
            {
                var k = Mathf.Clamp01(stageTime / Mathf.Max(0.01f, fadeSeconds));
                if (veil != null) veil.color = new Color(0f, 0f, 0f, darkVeilAlpha * (1f - k));
                if (face != null) face.anchoredPosition = new Vector2(0f, -face.sizeDelta.y * k);
                if (k >= 1f) Hide();
            }
        }

        private void Hide()
        {
            stage = 0;
            stageTime = 0f;
            if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
        }

        private void EnsureOverlay()
        {
            if (overlayBuilt) return;
            overlayBuilt = true;

            var canvas = FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
            if (canvas == null)
            {
                Debug.LogWarning(EvidenceTag + " 找不到 Canvas，随机跳脸降级为不显示。", this);
                return;
            }

            faceSprite = Resources.Load<Sprite>(ResourceSpritePath);
            if (faceSprite == null)
            {
                Debug.LogWarning(EvidenceTag + " 找不到素材 Resources/" + ResourceSpritePath + "，随机跳脸降级为不显示。", this);
                return;
            }

            overlay = new GameObject("FearJumpscare", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(canvas.transform, false);
            var overlayRt = (RectTransform)overlay.transform;
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            veil = overlay.GetComponent<Image>();
            veil.color = new Color(0f, 0f, 0f, darkVeilAlpha);
            veil.raycastTarget = true; // 演出期间挡住所有点击

            var faceGO = new GameObject("PaperDoll", typeof(RectTransform), typeof(Image));
            faceGO.transform.SetParent(overlay.transform, false);
            face = (RectTransform)faceGO.transform;
            face.anchorMin = new Vector2(0.5f, 0f);
            face.anchorMax = new Vector2(0.5f, 0f);
            face.pivot = new Vector2(0.5f, 0f);
            face.anchoredPosition = Vector2.zero;
            // 素材 1536×960：按 1080 高的 1.05 倍缩放，纸人从底部冲到画面中央
            face.sizeDelta = new Vector2(1536f * 1.05f, 960f * 1.05f);
            var faceImage = faceGO.GetComponent<Image>();
            faceImage.sprite = faceSprite;
            faceImage.preserveAspect = true;
            faceImage.raycastTarget = false;

            overlay.SetActive(false);
        }
    }
}
