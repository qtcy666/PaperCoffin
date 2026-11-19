using PaperCoffin.Game.Audio;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// C-8（按剧本）祖籍书剧情（自举组件，与 SkullAshSequence 同款）：
    /// 《残缺的祖籍》入手后先只翻开书；获得提示延后到玩家合上书之后 → 3 秒内无法合上 →
    /// 主角认出「沈知微」这个名字 → 跳脸（与电话骷髅同一张惊吓图）→
    /// 「头好痛……」→ 剧情走完，书可自由合上、也可从背包重读。
    ///
    /// 缺 Canvas / 面板未接线时静默退场（保留拾取与提示），不拖累主流程。
    /// 注意：
    /// ① 不按 Application.isBatchMode 跳过——PlayMode 测试以 -batchmode 运行，但仍需本序列自举；
    /// ② 不在 Awake 里按 Canvas/面板是否存在做自毁：HudCanvas/ReadablePanel 是在
    ///    RuntimeInitializeOnLoadMethod(AfterSceneLoad) 之后才搭建的，Awake 此刻查不到它们会误杀自举。
    ///    真正的「无 UI」降级由 BeginInternal / UIManager.OpenReadable / EnsureOverlay 在触发时优雅处理。
    /// </summary>
    [AddComponentMenu("PaperCoffin/AncestralBookSequence")]
    public sealed class AncestralBookSequence : MonoBehaviour
    {
        private const string ReadableId = "book_ancestral";
        private const string ScareSpriteId = "item_corpse_awake";
        // #6：原 3s 对十几行的《祖籍》残页太短，玩家来不及看到「沈知微 / 名册残破」。
        private const float ReadLockSeconds = 4.5f;
        private const float ScareSeconds = 0.85f;

        private enum Stage
        {
            Idle,
            Reading,
            Scare
        }

        private static AncestralBookSequence instance;
        private static bool spawned;

        private Stage stage;
        private float timer;
        private ReadablePanel panel;
        private UIManager uiManager;

        private GameObject jumpscareOverlay;
        private RectTransform scareFace;
        private bool overlayBuilt;
        private bool pendingAcquiredPopup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            // 不做 Application.isBatchMode 跳过（见类注释）：PlayMode 测试与正式游玩都靠本自举，
            // 真正的「无 UI」降级由 Awake 的 Canvas 检查负责。
            if (spawned)
            {
                return;
            }

            spawned = true;
            var go = new GameObject("AncestralBookSequence", typeof(AncestralBookSequence));
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            // 自举单例。不在 Awake 里按 Canvas/面板是否存在做自毁：
            // UI（HudCanvas / ReadablePanel）是在 RuntimeInitializeOnLoadMethod(AfterSceneLoad)
            // 之后才由场景/引导逻辑搭建的，Awake 此刻查不到它们会误杀自举。
            // 真正的「无 UI」降级改由 BeginInternal / OpenReadable / EnsureOverlay 在触发时优雅处理。
            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            spawned = false;
        }

        /// <summary>由 <see cref="Interaction.WallEyeInteractable"/> 在拾取后调用：翻开祖籍书并开始剧情。</summary>
        public static void Begin(GameStateManager stateManager, UIManager uiManager)
        {
            if (instance == null)
            {
                return;
            }

            instance.uiManager = uiManager;
            instance.BeginInternal();
        }

        private void BeginInternal()
        {
            if (uiManager == null)
            {
                return;
            }

            // 拾取事件会先弹出「获得物品」；这里压掉，等书合上再补。
            pendingAcquiredPopup = true;
            if (HudItemBar.Active != null)
            {
                HudItemBar.Active.HidePopup();
            }

            uiManager.OpenReadable(ReadableId);
            panel = FindAnyObjectByType<ReadablePanel>(FindObjectsInactive.Include);

            // #6：必须确认「书真的翻开且正文非空」才继续剧情。
            // 旧实现只判 panel != null：一旦 OpenReadable 找不到 book_ancestral 定义、
            // 或正文为空，玩家看不到任何残缺内容，3s 后却仍被全屏黑底跳脸糊一下
            // —— 这正是用户说的「未显示书中残缺内容，虽有卡顿疑似 bug」。
            if (panel == null || !panel.IsOpen || !panel.HasContent)
            {
                Debug.LogError("[PaperCoffin] 祖籍书未成功呈现正文，跳过跳脸演出。readableId = " +
                               ReadableId, this);
                FlushAcquiredPopup();
                Abort();
                return;
            }

            // 提前把跳脸遮罩建好：避免 4.5s 后第一次 ShowScare 时同帧生成贴图造成卡顿。
            EnsureOverlay();

            panel.CloseLockSeconds = 999f;
            timer = ReadLockSeconds;
            stage = Stage.Reading;
        }

        private void Update()
        {
            // 合上书之后再补「获得物品」提示；即使剧情已经演完也要检查。
            if (pendingAcquiredPopup && (panel == null || !panel.IsOpen))
            {
                FlushAcquiredPopup();
            }

            if (stage == Stage.Idle)
            {
                return;
            }

            var dt = Time.unscaledDeltaTime;

            // 面板被外部关闭（死亡回档 / 关闭全部模态）：剧情中止，收掉遮罩与锁。
            if (panel != null && !panel.IsOpen)
            {
                Abort();
                return;
            }

            timer -= dt;
            if (stage == Stage.Reading)
            {
                if (timer <= 0f)
                {
                    // 3s 读完：主角认出自己的名字 → 跳脸。
                    StoryNarrator.Enqueue("沈知微……这个名字，为什么这么眼熟？", "我");
                    ProceduralSfx.PlayGrowl(0.8f);
                    ShowScare();
                    timer = ScareSeconds;
                    stage = Stage.Scare;
                }

                return;
            }

            if (stage == Stage.Scare)
            {
                if (scareFace != null)
                {
                    var s = scareFace.localScale.x;
                    scareFace.localScale = Vector3.one * Mathf.MoveTowards(s, 1f, dt / 0.18f);
                }

                if (timer <= 0f)
                {
                    HideScare();
                    StoryNarrator.Enqueue("头好痛……", "我");
                    if (panel != null)
                    {
                        panel.CloseLockSeconds = 0f;
                    }

                    stage = Stage.Idle;
                }
            }
        }

        /// <summary>玩家合上书后才弹出拾取反馈；没有 HUD 时退回底部短提示。</summary>
        private void FlushAcquiredPopup()
        {
            if (!pendingAcquiredPopup)
            {
                return;
            }

            pendingAcquiredPopup = false;
            var bar = HudItemBar.Active;
            if (bar != null)
            {
                bar.ShowAcquiredPopup("book_ancestral");
            }
            else if (uiManager != null)
            {
                uiManager.ShowNotice("获得《残缺的祖籍》——它已收入行囊，可随时翻阅。");
            }
        }

        private void Abort()
        {
            HideScare();
            if (panel != null)
            {
                panel.CloseLockSeconds = 0f;
            }

            stage = Stage.Idle;
        }

        private void ShowScare()
        {
            EnsureOverlay();
            if (jumpscareOverlay == null)
            {
                return;
            }

            jumpscareOverlay.SetActive(true);
            jumpscareOverlay.transform.SetAsLastSibling();
            HorrorSfxDirector.PlayJumpscare();
            if (scareFace != null)
            {
                scareFace.localScale = Vector3.one * 1.45f; // 扑上来的一瞬
            }
        }

        private void HideScare()
        {
            if (jumpscareOverlay != null && jumpscareOverlay.activeSelf)
            {
                jumpscareOverlay.SetActive(false);
            }
        }

        /// <summary>懒建跳脸遮罩：全屏黑 + 中央惊吓图（与 SkullAshSequence 同素材、同规格）。</summary>
        private void EnsureOverlay()
        {
            if (overlayBuilt)
            {
                return;
            }

            overlayBuilt = true;
            var canvas = FindAnyObjectByType<Canvas>(FindObjectsInactive.Include);
            if (canvas == null)
            {
                return;
            }

            var library = uiManager != null ? uiManager.ArtLibrary : null;
            var scareSprite = library != null ? library.Find(ScareSpriteId) : null;

            var overlay = new GameObject("AncestralJumpscare", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(canvas.transform, false);
            var overlayRt = (RectTransform)overlay.transform;
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            var overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0f, 0f, 0f, 0.97f);
            overlayImage.raycastTarget = true; // 遮屏期间挡住所有点击

            var faceGO = new GameObject("Face", typeof(RectTransform), typeof(Image));
            faceGO.transform.SetParent(overlay.transform, false);
            scareFace = (RectTransform)faceGO.transform;
            scareFace.anchorMin = new Vector2(0.5f, 0.5f);
            scareFace.anchorMax = new Vector2(0.5f, 0.5f);
            scareFace.pivot = new Vector2(0.5f, 0.5f);
            scareFace.anchoredPosition = Vector2.zero;
            scareFace.sizeDelta = new Vector2(720f, 720f);
            var faceImage = faceGO.GetComponent<Image>();
            faceImage.sprite = scareSprite;
            faceImage.preserveAspect = true;
            faceImage.raycastTarget = false;

            jumpscareOverlay = overlay;
            overlay.SetActive(false);
        }
    }
}
