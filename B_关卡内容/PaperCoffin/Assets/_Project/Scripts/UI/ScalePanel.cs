using System.Collections;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 天平特写面板（用户反馈 #3 / #6 重做）。
    ///
    /// 交互从「点按钮选材料」改为「从屏幕下方物品栏把物品拖到左/右盘」：
    /// 盘面由 <see cref="ScalePhysicsView"/> 负责三态素材与伪 3D 物理落盘，
    /// 本面板负责把盘面同步回 <see cref="ScaleManager"/> 的两槽、判定配方并演出。
    ///
    /// 规则：任意持有物品都能拖上盘自由组合，重量决定平衡/倾斜（灵眼 2、其余 1）；
    /// **只有配方能解开**。命中答案后立刻置 <c>GamePauseContext.HoldForScaleSequence()</c>，
    /// 画面完全不可控制，直到置换产物的「获得物品」弹窗出现才释放。
    ///
    /// 旧的按钮链路（OnItem / OnSlot / OnTransmute）与 <see cref="ScaleManager"/> 的
    /// Place/TakeBack/TryTransmute 全部保留，只是按钮在 Awake 里隐藏 —— 既有
    /// ScaleTests 直接驱动 ScaleManager，不受 UI 重做影响。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScalePanel : MonoBehaviour, IScalePanel
    {
        [Header("注入")]
        [SerializeField]
        private ScaleManager scaleManager;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Header("面板")]
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private TMP_Text slotAText;

        [SerializeField]
        private TMP_Text slotBText;

        [SerializeField]
        private TMP_Text hintText;

        [SerializeField]
        private Button[] itemButtons = new Button[0];

        [SerializeField]
        private TMP_Text[] itemLabels = new TMP_Text[0];

        [SerializeField]
        private string[] itemIds = new string[0];

        [SerializeField]
        private Button slotAButton;

        [SerializeField]
        private Button slotBButton;

        [SerializeField]
        private Button transmuteButton;

        [SerializeField]
        private Button closeButton;

        [Header("跳脸（保留接线，拖拽版不再遮挡弹窗）")]
        [SerializeField]
        private GameObject jumpscareOverlay;

        [SerializeField]
        private float jumpscareSeconds = 0.7f;

        [SerializeField]
        private float fadeDuration = 0.2f;

        // 黑白像素跳脸：抖动处理过的纸面具 + 滚动的电视雪花，复刻参考例图的老式黑白电视观感。
        private const string BwScareResource = "Jumpscare_BW_PaperMask";
        private const string TvNoiseResource = "TVNoise_Overlay";
        private RawImage scareNoise;
        private float scareNoiseClock;

        /// <summary>面板上移量：新版去掉黑色面板板并返回键移到左上，物品栏也下移到最底部，无需再整体上移。</summary>
        private const float PanelLiftY = 0f;

        /// <summary>凑齐两盘后等倾斜动画演完再判定配方。</summary>
        private const float AutoSolveDelay = 0.8f;

        private IPointerSource pointer;
        private ScalePhysicsView physics;
        private RectTransform panelRect;
        private Vector2 panelBasePosition;
        private bool isOpen;
        private float alpha01;
        private int openedFrame = -1;
        private bool busy;
        private bool sequenceRunning;
        private bool suppressAutoSolve;
        private float autoSolveTimer = -1f;

        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        /// <summary>物理盘面（测试与调试用）。</summary>
        public ScalePhysicsView Physics
        {
            get { return physics; }
        }

        private void Awake()
        {
            if (group == null || scaleManager == null)
            {
                Debug.LogError("[PaperCoffin] ScalePanel 未接线（group / scaleManager），天平面板关闭。", this);
                enabled = false;
                return;
            }

            pointer = pointerSourceBehaviour as IPointerSource;
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            for (var i = 0; i < itemButtons.Length; i++)
            {
                var index = i;
                if (itemButtons[i] != null)
                {
                    itemButtons[i].onClick.RemoveAllListeners();
                    itemButtons[i].onClick.AddListener(delegate { OnItem(index); });
                }
            }

            if (slotAButton != null)
            {
                slotAButton.onClick.RemoveAllListeners();
                slotAButton.onClick.AddListener(delegate { OnSlot(0); });
            }

            if (slotBButton != null)
            {
                slotBButton.onClick.RemoveAllListeners();
                slotBButton.onClick.AddListener(delegate { OnSlot(1); });
            }

            if (transmuteButton != null)
            {
                transmuteButton.onClick.RemoveAllListeners();
                transmuteButton.onClick.AddListener(OnTransmute);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Close);
            }

            if (jumpscareOverlay != null)
            {
                PrepareJumpscareOverlay();
                jumpscareOverlay.SetActive(false);
            }

            ApplyMinimalScaleLook();
            BuildPhysicsView();
        }

        /// <summary>
        /// 用户反馈需求 1：天平界面不要黑色背景板和提示，只留一个天平（且放大，见 ScalePhysicsView），
        /// 返回键移到靠近左上角。场景由 MansionBuilder 重建，故用运行时查找处理这些非注入引用。
        /// </summary>
        private void ApplyMinimalScaleLook()
        {
            // 全屏黑色遮罩：隐藏（保留 GameObject，避免其它按名查找处空引用）。
            var backdrop = transform.Find("Backdrop");
            if (backdrop != null)
            {
                backdrop.gameObject.SetActive(false);
            }

            // 深灰主体板：关掉它的 Image，只保留 Panel 作为布局容器（天平物理盘面挂在其上）。
            // 注意：此时 BuildPhysicsView 尚未执行，panelRect 还未赋值，故在此按名查找。
            var panel = transform.Find("Panel") as RectTransform;
            if (panel != null)
            {
                var board = panel.GetComponent<Image>();
                if (board != null)
                {
                    board.enabled = false;
                }

                var title = panel.Find("Title");
                if (title != null)
                {
                    title.gameObject.SetActive(false);
                }
            }

            // 提示文字：隐藏（不再显示拖拽说明 / 重量提示）。
            if (hintText != null)
            {
                hintText.gameObject.SetActive(false);
            }

            // 返回键：从 Panel 中移到本根节点下，锚定左上角 (0,1)。
            if (closeButton != null)
            {
                closeButton.transform.SetParent(transform, false);
                var rt = closeButton.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(48f, -48f);
                rt.sizeDelta = new Vector2(200f, 64f);

                var label = closeButton.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.text = "← 返回";
                }
            }
        }

        /// <summary>
        /// 跳脸层移到 Canvas 最上层，并补齐正式惊吓图。
        /// 钥匙与完整书共用同一层、同一时长，保证内容与时机完全一致。
        /// </summary>
        private void PrepareJumpscareOverlay()
        {
            var canvas = jumpscareOverlay.GetComponentInParent<Canvas>();
            if (canvas != null && jumpscareOverlay.transform.parent != canvas.transform)
            {
                jumpscareOverlay.transform.SetParent(canvas.transform, false);
            }

            jumpscareOverlay.transform.SetAsLastSibling();

            var face = jumpscareOverlay.transform.Find("ScareFace") as RectTransform;
            if (face == null)
            {
                var libraryForFace = uiManager != null ? uiManager.ArtLibrary : null;
                var sprite = libraryForFace != null ? libraryForFace.Find("item_corpse_awake") : null;
                if (sprite == null)
                {
                    return;
                }

                var faceGo = new GameObject("ScareFace", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                faceGo.transform.SetParent(jumpscareOverlay.transform, false);
                face = (RectTransform)faceGo.transform;
                face.anchorMin = new Vector2(0.5f, 0.5f);
                face.anchorMax = new Vector2(0.5f, 0.5f);
                face.pivot = new Vector2(0.5f, 0.5f);
                face.anchoredPosition = Vector2.zero;
                face.sizeDelta = new Vector2(1100f, 620f);
                var image = faceGo.GetComponent<Image>();
                image.sprite = sprite;
                image.preserveAspect = true;
                image.raycastTarget = false;
                faceGo.transform.SetAsFirstSibling();
            }

            // ★ 无论场景构建器给了哪张图，都换成黑白抖动版本；只留红眼/血丝做血色点缀。
            var bwSprite = Resources.Load<Sprite>(BwScareResource);
            if (bwSprite != null)
            {
                var faceImage = face.GetComponent<Image>();
                if (faceImage != null)
                {
                    faceImage.sprite = bwSprite;
                    faceImage.color = Color.white;
                    faceImage.preserveAspect = true;
                }
            }
            else
            {
                Debug.LogWarning("[PaperCoffin] 找不到 Resources/" + BwScareResource + "，天平跳脸退回原图。");
            }

            // 电视雪花层压在惊吓图之上，滚动 UV 让噪点每帧都在动。
            var noise = jumpscareOverlay.transform.Find("StaticNoise") as RectTransform;
            if (noise == null)
            {
                var noiseGo = new GameObject("StaticNoise", typeof(RectTransform), typeof(RawImage));
                noiseGo.transform.SetParent(jumpscareOverlay.transform, false);
                noise = (RectTransform)noiseGo.transform;
                noise.anchorMin = Vector2.zero;
                noise.anchorMax = Vector2.one;
                noise.offsetMin = Vector2.zero;
                noise.offsetMax = Vector2.zero;
                var raw = noiseGo.GetComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>(TvNoiseResource);
                // 雪花只保留 10% 不透明度（原 0.62），避免糊住黑白纸面具。
                raw.color = new Color(1f, 1f, 1f, FearNoiseTuning.Alpha);
                raw.raycastTarget = false;
            }

            scareNoise = noise.GetComponent<RawImage>();
            noise.SetAsLastSibling();
        }

        private void ShowScaleJumpscare()
        {
            if (jumpscareOverlay == null)
            {
                return;
            }

            jumpscareOverlay.transform.SetAsLastSibling();
            jumpscareOverlay.SetActive(true);
            if (scareNoise != null && scareNoise.texture != null)
            {
                scareNoise.color = new Color(1f, 1f, 1f, FearNoiseTuning.Alpha);
                scareNoise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
                scareNoiseClock = 0f;
            }
        }

        private void HideScaleJumpscare()
        {
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (physics != null)
            {
                physics.Changed -= HandlePhysicsChanged;
            }
        }

        /// <summary>
        /// 运行时搭建物理盘面。不写进场景序列化：Mansion.unity 由 MansionBuilder 重建，
        /// 手改的层级会在下次重建时丢失。
        /// </summary>
        private void BuildPhysicsView()
        {
            panelRect = transform.Find("Panel") as RectTransform;
            panelBasePosition = panelRect != null ? panelRect.anchoredPosition : Vector2.zero;

            // 旧按钮式选材 UI 全部收起（引用保留，兼容既有接线与测试）。
            HideLegacyButtons();

            physics = ScalePhysicsView.Create(transform, uiManager != null ? uiManager : FindAnyObjectByType<UIManager>());
            physics.Changed += HandlePhysicsChanged;

            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.transform.SetAsLastSibling();
            }
        }

        private void HideLegacyButtons()
        {
            if (slotAButton != null) slotAButton.gameObject.SetActive(false);
            if (slotBButton != null) slotBButton.gameObject.SetActive(false);
            if (transmuteButton != null) transmuteButton.gameObject.SetActive(false);
            if (itemButtons != null)
            {
                for (var i = 0; i < itemButtons.Length; i++)
                {
                    if (itemButtons[i] != null)
                    {
                        itemButtons[i].gameObject.SetActive(false);
                    }
                }
            }
        }

        public void Open()
        {
            if (!enabled)
            {
                return;
            }

            isOpen = true;
            busy = false;
            openedFrame = Time.frameCount;
            scaleManager.ClearSlots();
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            if (physics != null)
            {
                physics.ApplySprites();
                physics.Poke();
                physics.AcceptsDrops = true;
                suppressAutoSolve = true;
                physics.Clear();
                suppressAutoSolve = false;
            }

            // 上移面板，给底部物品栏腾出拖拽空间。
            if (panelRect != null)
            {
                panelRect.anchoredPosition = panelBasePosition + new Vector2(0f, PanelLiftY);
            }

            autoSolveTimer = -1f;
            if (hintText != null)
            {
                hintText.text = "把下方物品栏里的物品拖到天平两端。灵眼重 2，其余重 1。";
            }

            group.blocksRaycasts = true;
            group.interactable = true;
            Refresh();
        }

        public void Close()
        {
            isOpen = false;
            busy = false;
            autoSolveTimer = -1f;
            scaleManager.ClearSlots();

            if (panelRect != null)
            {
                panelRect.anchoredPosition = panelBasePosition;
            }

            if (physics != null)
            {
                physics.AcceptsDrops = false;
                suppressAutoSolve = true;
                physics.Clear();
                suppressAutoSolve = false;
            }

            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            // 面板关闭不该把演出锁留在世界上；但置换演出仍在进行时，
            // 必须由协程等「产物提示出现」才释放，不能因为关面板提前恢复控制。
            if (!sequenceRunning)
            {
                GamePauseContext.ReleaseScaleSequence();
            }

            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Update()
        {
            if (isOpen && !busy && pointer != null && Time.frameCount != openedFrame)
            {
                if (pointer.EscapeDownThisFrame || pointer.RightDownThisFrame)
                {
                    Close();
                }
            }

            if (autoSolveTimer >= 0f && !busy)
            {
                autoSolveTimer -= Time.unscaledDeltaTime;
                if (autoSolveTimer <= 0f)
                {
                    autoSolveTimer = -1f;
                    StartCoroutine(TransmuteRoutine());
                }
            }

            var target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target))
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeDuration));
                group.alpha = alpha01;
            }

            // 跳脸期间让白噪持续滚动，才有老电视雪花那种"活"的渗人感。
            if (scareNoise != null && scareNoise.texture != null &&
                jumpscareOverlay != null && jumpscareOverlay.activeSelf)
            {
                scareNoiseClock += Time.unscaledDeltaTime;
                if (scareNoiseClock >= FearNoiseTuning.ScrollInterval(0.045f))
                {
                    scareNoiseClock = 0f;
                    scareNoise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
                }
            }
        }

        /// <summary>盘面变化：同步两槽 → 刷新提示 → 命中配方则排一个延迟自动演出。</summary>
        private void HandlePhysicsChanged()
        {
            if (physics == null || !isOpen || suppressAutoSolve)
            {
                return;
            }

            scaleManager.ClearSlots();
            string a, b;
            if (physics.TryGetPair(out a, out b))
            {
                string ignored;
                scaleManager.PlaceAt(a, 0, out ignored);
                scaleManager.PlaceAt(b, 1, out ignored);
            }

            var left = physics.LeftWeight;
            var right = physics.RightWeight;
            var balance = left == right ? "两端等重，天平平衡" : (left > right ? "左端更重" : "右端更重");
            if (hintText != null)
            {
                hintText.text = "左 " + left + " / 右 " + right + " —— " + balance
                                + "。口诀：置等价之筹于衡之一端，以所欲得之物之一分置于他端。";
            }

            Refresh();

            var recipe = FindRecipeForCurrentPair();
            autoSolveTimer = recipe != null ? AutoSolveDelay : -1f;
        }

        private ScaleRecipeDefinition FindRecipeForCurrentPair()
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout == null || physics == null)
            {
                return null;
            }

            string a, b;
            if (!physics.TryGetPair(out a, out b))
            {
                return null;
            }

            return layout.FindScaleRecipe(a, b);
        }

        // ── 旧按钮链路（保留兼容，默认隐藏） ────────────────────────────────

        private void OnItem(int index)
        {
            if (busy || index < 0 || index >= itemIds.Length)
            {
                return;
            }

            string message;
            scaleManager.Place(itemIds[index], out message);
            if (hintText != null && !string.IsNullOrEmpty(message))
            {
                hintText.text = message;
            }

            Refresh();
        }

        private void OnSlot(int slot)
        {
            if (busy || physics == null)
            {
                return;
            }

            scaleManager.TakeBack(slot);
            physics.TakeBack(slot);
            Refresh();
        }

        private void OnTransmute()
        {
            if (busy)
            {
                return;
            }

            StartCoroutine(TransmuteRoutine());
        }

        // ── 置换演出 ────────────────────────────────────────────────────────

        private IEnumerator TransmuteRoutine()
        {
            var recipe = FindRecipeForCurrentPair();
            if (recipe == null)
            {
                string message;
                scaleManager.TryTransmute(out _, out message);
                if (hintText != null)
                {
                    hintText.text = message;
                }

                yield break;
            }

            busy = true;
            sequenceRunning = true;
            autoSolveTimer = -1f;

            // ① 命中答案：立刻夺取全部控制权，直到产物提示出现。
            GamePauseContext.HoldForScaleSequence();

            // 跳脸「噔」+ 全屏惊吓图：完整钥匙与完整的书共用同一层、同一时机。
            ShowScaleJumpscare();
            HorrorSfxDirector.PlayJumpscare();

            // ② 遮屏期间完成置换，玩家只感到一次顿挫，不会看到物品凭空交换。
            yield return new WaitForSecondsRealtime(jumpscareSeconds);
            HideScaleJumpscare();

            string output;
            string error;
            var ok = scaleManager.TryTransmute(out output, out error);
            // TryTransmute 内部 AddItem 会触发 GameEvents.ItemAcquired → 获得物品弹窗。

            // ③ 等弹窗确实出现（HUD 缺失时补一次），这是恢复控制的唯一条件。
            var guard = 0f;
            while (!HudItemBar.IsItemPopupVisible && guard < 0.6f)
            {
                guard += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!HudItemBar.IsItemPopupVisible && HudItemBar.Active != null && ok)
            {
                HudItemBar.Active.ShowAcquiredPopup(output);
            }

            GamePauseContext.ReleaseScaleSequence();
            sequenceRunning = false;
            busy = false;

            if (!ok)
            {
                if (hintText != null)
                {
                    hintText.text = error;
                }

                Refresh();
                yield break;
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(output) : null;
            if (hintText != null)
            {
                hintText.text = "得到了 " + (item != null ? item.displayName : output) + "。";
            }

            if (physics != null)
            {
                suppressAutoSolve = true;
                physics.Clear();
                suppressAutoSolve = false;
            }

            Refresh();

            // 置换消耗了两件材料，但 TryConsumeItem 不发 ItemAcquired 事件；
            // 手动刷一次，否则底部物品栏会一直显示已被消耗的物品。
            if (HudItemBar.Active != null)
            {
                HudItemBar.Active.Refresh();
            }

            // 完整的书直接翻开读（末页即机关解法）。
            if (output == "book_complete" && uiManager != null)
            {
                Close();
                uiManager.OpenReadable("book_complete");
            }
        }

        private void Refresh()
        {
            if (slotAText != null)
            {
                slotAText.text = NameOf(scaleManager.SlotA);
            }

            if (slotBText != null)
            {
                slotBText.text = NameOf(scaleManager.SlotB);
            }

            var state = stateManager != null ? stateManager.State : null;
            for (var i = 0; i < itemButtons.Length; i++)
            {
                var id = i < itemIds.Length ? itemIds[i] : null;
                var count = state != null && id != null ? state.ItemCount(id) : 0;
                if (i < itemLabels.Length && itemLabels[i] != null)
                {
                    itemLabels[i].text = NameOf(id) + " ×" + count;
                }

                if (itemButtons[i] != null)
                {
                    itemButtons[i].interactable = !busy && count > 0;
                }
            }

            if (transmuteButton != null)
            {
                transmuteButton.interactable = !busy && scaleManager.SlotA != null && scaleManager.SlotB != null;
            }
        }

        private string NameOf(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return "（空）";
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(itemId) : null;
            return item != null ? item.displayName : itemId;
        }
    }
}
