using PaperCoffin.Game.Core;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// T4.8｜祠堂机关盒面板（奋斗目标 R7）。
    ///
    /// 规则：四颗瞳眼，槽位顺序恒为 [左上, 右上, 左下, 右下]；
    /// 点第一颗选中（高亮），点第二颗把两者位置对调。**不给即时对错反馈**，
    /// 摆错无限重试、零惩罚；摆对则开盖、给奖励、留一句世界文字、随后自动关闭，并锁死不可再动。
    ///
    /// 数据在 <c>GameState.puzzleLayouts</c>（布局）与 <c>GameState.solvedPuzzles</c>（已解）里，
    /// 面板只是它的视图——面板被销毁重建也不会丢状态。
    ///
    /// 生成器约束（Phase 6）：<see cref="frameAnchors"/> 必须按 [左上, 右上, 左下, 右下] 顺序填，
    /// 且四颗瞳眼与四个锚点必须是同一个父 RectTransform 的直接子物体
    /// （交换动画直接比 <c>anchoredPosition</c>）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PuzzleBoxPanel : MonoBehaviour, IPuzzleBoxPanel
    {
        [System.Serializable]
        public struct EyePieceVisual
        {
            [Tooltip("这颗瞳眼的身份。面板靠它认位置，交换只交换位置不交换身份")]
            public EyeKind kind;

            [Tooltip("整颗瞳眼的容器")]
            public RectTransform root;

            [Tooltip("眼白/底色块，选中高亮改它的颜色")]
            public Graphic eyeShape;

            [Tooltip("瞳孔色块。可选，仅用于以后做瞳形差异")]
            public Graphic pupilShape;

            [Tooltip("瞳眼名称标签。留空则自动填 EyeKindText.Describe(kind)")]
            public TMP_Text nameLabel;
        }

        [Header("注入")]
        [Tooltip("实现 IPointerSource 的组件（骨架期为 LegacyPointerSource）")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Tooltip("Screen Space Camera 画布才需要；Overlay 画布留空")]
        [SerializeField]
        private Camera uiCamera;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private CanvasGroup group;

        [Tooltip("面板本体。点它以外即关闭")]
        [SerializeField]
        private RectTransform panelRect;

        [Tooltip("操作提示文字。只说明怎么操作，不提示对错")]
        [SerializeField]
        private TMP_Text usageHintText;

        [Tooltip("世界飘字（成功后「盒中有一把钥匙——钥匙上刻着「中堂」」，D-3 按剧本）")]
        [SerializeField]
        private WorldHintLabel worldHintLabel;

        [Tooltip("世界飘字锚点，一般是机关盒本体")]
        [SerializeField]
        private Transform hintAnchor;

        [Tooltip("盒盖。成功后绕 Z 轴转开；留空则跳过开盖动画")]
        [SerializeField]
        private Transform lidVisual;

        [Header("四瞳眼")]
        [Tooltip("四个固定槽位，顺序恒为 [左上, 右上, 左下, 右下]")]
        [SerializeField]
        private RectTransform[] frameAnchors = new RectTransform[PuzzleDefinition.SlotCount];

        [Tooltip("四颗瞳眼图形，身份由 kind 决定")]
        [SerializeField]
        private EyePieceVisual[] pieces = new EyePieceVisual[PuzzleDefinition.SlotCount];

        [Header("外观")]
        // 瞳眼已换成正式道具素材（灵眼贴图），常态保持原色，不再用灰白染色把贴图压暗。
        [SerializeField]
        private Color normalColor = new Color(1f, 1f, 1f, 1f);

        [SerializeField]
        private Color selectedColor = new Color(1f, 0.92f, 0.62f, 1f);

        [Tooltip("选中高亮的收敛速度")]
        [SerializeField]
        private float glowSpeed = 8f;

        [Header("时序（秒）")]
        [Tooltip("交换位移的平滑时间")]
        [SerializeField]
        private float moveSmoothTime = 0.12f;

        [SerializeField]
        private float fadeDuration = 0.3f;

        [Tooltip("摆对之后多久自动关闭面板")]
        [SerializeField]
        private float solvedCloseDelay = 1.2f;

        [SerializeField]
        private float lidOpenAngle = -75f;

        [SerializeField]
        private float lidOpenDuration = 0.6f;

        [Header("文案")]
        [SerializeField]
        private string usageHint = "点两颗瞳眼交换位置";

        [SerializeField]
        private string rewardMessage = "盒中有一把钥匙——钥匙上刻着「中堂」";

        private IPointerSource pointer;
        private PuzzleDefinition puzzle;
        private EyeKind[] layout;
        private Vector2[] pieceTargets;
        private int[] pieceSlots;
        private float[] pieceGlow;
        private int selectedSlot = -1;
        private bool isOpen;
        private bool solved;
        private bool solvePending;
        private bool lidAnimating;
        private float lidProgress;
        private float closeTimer = -1f;
        private float alpha01;
        private bool wired;

        /// <summary>
        /// 打开的那一帧。理由同 <c>ReadablePanel</c>：
        /// 面板由本帧的左键点击打开，脚本执行顺序不保证，
        /// 若不挡住当帧输入，点击会被当成「点面板外」立刻关掉（甚至立刻选中一颗瞳眼）。
        /// </summary>
        private int openedFrame = -1;

        /// <summary>是否处于打开（或正在淡出）状态。</summary>
        public bool IsOpen
        {
            get { return isOpen || alpha01 > 0.01f; }
        }

        /// <summary>当前选中的槽位（0-3），未选中为 -1。供调试层读取。</summary>
        public int SelectedSlot
        {
            get { return selectedSlot; }
        }

        /// <summary>本局是否已解开。</summary>
        public bool IsSolved
        {
            get { return solved; }
        }

        /// <summary>
        /// EyeKind → 正式机关眼素材 id（用户反馈 #2「对号入座」）。
        /// 四张图语义：无瞳 blank / 圆瞳 round / 闭瞳 shut / 竖瞳 slit（红）。
        /// 旧实现四颗瞳眼一律用 item_eye_wet，导致「上错素材、四颗长得一样」。
        /// </summary>
        public static string EyeArtIdFor(EyeKind kind)
        {
            switch (kind)
            {
                case EyeKind.Vertical:
                    return "ui_puzzle_eye_slit";
                case EyeKind.Round:
                    return "ui_puzzle_eye_round";
                case EyeKind.Closed:
                    return "ui_puzzle_eye_shut";
                case EyeKind.Blank:
                    return "ui_puzzle_eye_blank";
                default:
                    return null;
            }
        }

        /// <summary>
        /// 运行时把四颗瞳眼换成对应素材。放在代码里而不是手改场景：
        /// Mansion.unity 由 MansionBuilder 重建，序列化引用会在下次重建时漂移；
        /// 这里与 Builder 双保险，保证「已生成的场景」和「重建后的场景」都正确。
        /// </summary>
        private void ApplyEyeSprites()
        {
            if (pieces == null)
            {
                return;
            }

            var ui = UIManager.Active != null ? UIManager.Active : FindAnyObjectByType<UIManager>();
            var library = ui != null ? ui.ArtLibrary : null;
            if (library == null)
            {
                return;
            }

            for (var i = 0; i < pieces.Length; i++)
            {
                var image = pieces[i].eyeShape as Image;
                if (image == null)
                {
                    continue;
                }

                var sprite = library.FindUi(EyeArtIdFor(pieces[i].kind));
                if (sprite == null)
                {
                    continue;
                }

                image.sprite = sprite;
                image.preserveAspect = true;
                image.type = Image.Type.Simple;
                image.color = normalColor;
            }
        }

        private void Awake()
        {
            if (group == null || stateManager == null || panelRect == null)
            {
                Debug.LogError("[PaperCoffin] PuzzleBoxPanel 未接线（group / stateManager / panelRect），机关盒面板关闭。", this);
                enabled = false;
                return;
            }

            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null)
            {
                Debug.LogError("[PaperCoffin] PuzzleBoxPanel 未注入可用的 IPointerSource，机关盒面板关闭。", this);
                enabled = false;
                return;
            }

            if (frameAnchors == null || frameAnchors.Length != PuzzleDefinition.SlotCount)
            {
                Debug.LogError("[PaperCoffin] PuzzleBoxPanel 的 frameAnchors 必须是 " + PuzzleDefinition.SlotCount + " 个。", this);
                enabled = false;
                return;
            }

            if (pieces == null || pieces.Length != PuzzleDefinition.SlotCount)
            {
                Debug.LogWarning("[PaperCoffin] PuzzleBoxPanel 的 pieces 数量不是 " + PuzzleDefinition.SlotCount + "，缺失的瞳眼将被隐藏。", this);
            }

            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            if (usageHintText != null)
            {
                usageHintText.text = usageHint;
            }

            wired = true;
            ApplyEyeSprites();
            HideAllPieces();
        }

        /// <summary>打开机关盒。</summary>
        public void Open(PuzzleDefinition definition)
        {
            if (!enabled || !wired)
            {
                return;
            }

            if (definition == null)
            {
                Debug.LogError("[PaperCoffin] PuzzleBoxPanel.Open 收到空定义。", this);
                return;
            }

            var state = stateManager.State;
            if (state == null)
            {
                Debug.LogError("[PaperCoffin] PuzzleBoxPanel 拿不到 GameState。", this);
                return;
            }

            puzzle = definition;
            layout = EnsureLayout(state, definition);
            solved = state.IsPuzzleSolved(definition.puzzleId);
            solvePending = false;
            selectedSlot = -1;
            closeTimer = -1f;
            isOpen = true;
            openedFrame = Time.frameCount;

            if (solved && lidVisual != null)
            {
                // 已经开过的盒子保持开盖状态。
                lidProgress = 1f;
                ApplyLid();
            }

            // UIManager.Awake 与面板 Awake 的执行顺序不保证；打开时再贴一次，
            // 避免首次打开恰好发生在 ArtLibrary 注入之前而退回占位图。
            ApplyEyeSprites();
            RefreshPieces();
            SnapPieces();

            if (usageHintText != null)
            {
                usageHintText.text = usageHint;
            }

            group.blocksRaycasts = true;
            group.interactable = true;
        }

        /// <summary>关闭面板。</summary>
        public void Close()
        {
            if (!isOpen)
            {
                return;
            }

            isOpen = false;
            selectedSlot = -1;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;

            if (isOpen)
            {
                HandleInput();

                if (closeTimer >= 0f)
                {
                    closeTimer -= dt;
                    if (closeTimer <= 0f)
                    {
                        closeTimer = -1f;
                        Close();
                    }
                }
            }

            AnimatePieces(dt);
            AnimateGlow(dt);
            AnimateLid(dt);

            if (solvePending && PiecesSettled())
            {
                solvePending = false;
                ApplySolved();
            }

            var target = isOpen ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target))
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, dt / Mathf.Max(0.01f, fadeDuration));
                group.alpha = alpha01;
            }
        }

        // ── 输入 ──────────────────────────────────────────────────────────────

        private void HandleInput()
        {
            if (pointer == null || Time.frameCount == openedFrame)
            {
                return;
            }

            var closeRequested = pointer.EscapeDownThisFrame || pointer.RightDownThisFrame;

            if (!closeRequested && pointer.LeftDownThisFrame)
            {
                var insidePanel = RectTransformUtility.RectangleContainsScreenPoint(panelRect, pointer.ScreenPosition, uiCamera);

                if (!insidePanel)
                {
                    closeRequested = true;
                }
                else if (!solved)
                {
                    var slot = HitSlot(pointer.ScreenPosition);
                    if (slot >= 0)
                    {
                        OnSlotClicked(slot);
                    }
                }
            }

            if (closeRequested)
            {
                Close();
            }
        }

        private int HitSlot(Vector2 screenPoint)
        {
            for (var i = 0; i < frameAnchors.Length; i++)
            {
                var anchor = frameAnchors[i];
                if (anchor != null && RectTransformUtility.RectangleContainsScreenPoint(anchor, screenPoint, uiCamera))
                {
                    return i;
                }
            }

            return -1;
        }

        private void OnSlotClicked(int slot)
        {
            if (solved || layout == null)
            {
                return;
            }

            if (selectedSlot < 0)
            {
                selectedSlot = slot;
                return;
            }

            if (selectedSlot == slot)
            {
                selectedSlot = -1;
                return;
            }

            SwapSlots(selectedSlot, slot);
            selectedSlot = -1;
        }

        private void SwapSlots(int a, int b)
        {
            if (a < 0 || b < 0 || a >= layout.Length || b >= layout.Length)
            {
                return;
            }

            SwapSlots(layout, a, b);

            RefreshPieces();

            HorrorSfxDirector.PlayPuzzleSwap();

            if (MatchesSolution())
            {
                solved = true;
                solvePending = true;
            }
        }

        /// <summary>
        /// 交换两个槽位。**纯函数**（不动视图、不判定对错），面板与验收测试共用同一份实现，
        /// 避免「测试里复刻一份规则」这种自欺欺人的写法。
        /// </summary>
        public static void SwapSlots(EyeKind[] slots, int a, int b)
        {
            if (slots == null || a < 0 || b < 0 || a >= slots.Length || b >= slots.Length || a == b)
            {
                return;
            }

            var tmp = slots[a];
            slots[a] = slots[b];
            slots[b] = tmp;
        }

        /// <summary>逐项比对布局与解。**纯函数**，长度不一致直接判否（不做兜底猜测）。</summary>
        public static bool MatchesSolution(EyeKind[] slots, EyeKind[] solution)
        {
            if (slots == null || solution == null || slots.Length != solution.Length)
            {
                return false;
            }

            for (var i = 0; i < solution.Length; i++)
            {
                if (slots[i] != solution[i])
                {
                    return false;
                }
            }

            return true;
        }

        // ── 状态 ──────────────────────────────────────────────────────────────

        private EyeKind[] EnsureLayout(GameState state, PuzzleDefinition definition)
        {
            EyeKind[] existing;
            if (state.puzzleLayouts.TryGetValue(definition.puzzleId, out existing) &&
                existing != null && existing.Length == PuzzleDefinition.SlotCount)
            {
                return existing;
            }

            var created = new EyeKind[PuzzleDefinition.SlotCount];
            var initial = definition.initialLayout;

            for (var i = 0; i < created.Length; i++)
            {
                created[i] = initial != null && i < initial.Length ? initial[i] : (EyeKind)i;
            }

            if (initial == null || initial.Length != PuzzleDefinition.SlotCount)
            {
                Debug.LogWarning("[PaperCoffin] 谜题 " + definition.puzzleId + " 的 initialLayout 不是 " + PuzzleDefinition.SlotCount + " 项，已用枚举顺序兜底。", this);
            }

            state.puzzleLayouts[definition.puzzleId] = created;
            return created;
        }

        private bool MatchesSolution()
        {
            var solution = puzzle != null ? puzzle.solution : null;

            if (solution == null || solution.Length != PuzzleDefinition.SlotCount)
            {
                Debug.LogError("[PaperCoffin] 谜题 " + (puzzle != null ? puzzle.puzzleId : "?") + " 的 solution 不是 " + PuzzleDefinition.SlotCount + " 项，永远解不开。", this);
                return false;
            }

            return MatchesSolution(layout, solution);
        }

        private void ApplySolved()
        {
            var state = stateManager.State;

            if (state != null)
            {
                stateManager.NotifyPuzzleSolved(puzzle.puzzleId);

                // 奖励是中堂钥匙，TryAcquire 会顺带广播 ItemAcquired。
                if (!string.IsNullOrEmpty(puzzle.rewardItemId) && !stateManager.TryAcquire(puzzle.rewardItemId))
                {
                    Debug.LogWarning("[PaperCoffin] 机关盒奖励发放失败 rewardItemId = " + puzzle.rewardItemId, this);
                }
            }

            if (worldHintLabel != null && hintAnchor != null)
            {
                worldHintLabel.ShowAt(rewardMessage, hintAnchor);
            }
            else
            {
                Debug.LogWarning("[PaperCoffin] 机关盒解开但世界飘字未接线（worldHintLabel / hintAnchor）。", this);
            }

            if (lidVisual != null)
            {
                lidAnimating = true;
            }

            closeTimer = solvedCloseDelay;
        }

        // ── 视图 ──────────────────────────────────────────────────────────────

        private void RefreshPieces()
        {
            if (pieces == null || layout == null)
            {
                return;
            }

            if (pieceTargets == null || pieceTargets.Length != pieces.Length)
            {
                pieceTargets = new Vector2[pieces.Length];
                pieceSlots = new int[pieces.Length];
                pieceGlow = new float[pieces.Length];
            }

            for (var p = 0; p < pieces.Length; p++)
            {
                var piece = pieces[p];
                var slot = IndexOfKind(layout, piece.kind);

                pieceSlots[p] = slot;

                if (piece.root == null)
                {
                    continue;
                }

                var valid = slot >= 0 && slot < frameAnchors.Length && frameAnchors[slot] != null;
                piece.root.gameObject.SetActive(valid);

                if (!valid)
                {
                    continue;
                }

                pieceTargets[p] = frameAnchors[slot].anchoredPosition;

                if (piece.nameLabel != null && string.IsNullOrEmpty(piece.nameLabel.text))
                {
                    piece.nameLabel.text = EyeKindText.Describe(piece.kind);
                }
            }
        }

        private void SnapPieces()
        {
            if (pieces == null || pieceTargets == null)
            {
                return;
            }

            for (var p = 0; p < pieces.Length && p < pieceTargets.Length; p++)
            {
                var root = pieces[p].root;
                if (root != null && root.gameObject.activeSelf)
                {
                    root.anchoredPosition = pieceTargets[p];
                    pieceGlow[p] = 0f;
                }
            }
        }

        private void HideAllPieces()
        {
            if (pieces == null)
            {
                return;
            }

            for (var p = 0; p < pieces.Length; p++)
            {
                if (pieces[p].root != null)
                {
                    pieces[p].root.gameObject.SetActive(false);
                }
            }
        }

        private void AnimatePieces(float dt)
        {
            if (pieces == null || pieceTargets == null)
            {
                return;
            }

            var k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, moveSmoothTime));

            for (var p = 0; p < pieces.Length && p < pieceTargets.Length; p++)
            {
                var root = pieces[p].root;
                if (root == null || !root.gameObject.activeSelf)
                {
                    continue;
                }

                var current = root.anchoredPosition;
                if ((current - pieceTargets[p]).sqrMagnitude > 0.0004f)
                {
                    root.anchoredPosition = Vector2.Lerp(current, pieceTargets[p], k);
                }
            }
        }

        private void AnimateGlow(float dt)
        {
            if (pieces == null)
            {
                return;
            }

            var step = dt * Mathf.Max(0.01f, glowSpeed);

            for (var p = 0; p < pieces.Length; p++)
            {
                if (pieceGlow == null || p >= pieceGlow.Length)
                {
                    return;
                }

                var piece = pieces[p];
                if (piece.root == null || !piece.root.gameObject.activeSelf)
                {
                    continue;
                }

                var wanted = pieceSlots != null && p < pieceSlots.Length && pieceSlots[p] == selectedSlot ? 1f : 0f;
                pieceGlow[p] = Mathf.MoveTowards(pieceGlow[p], wanted, step);

                if (piece.eyeShape != null)
                {
                    piece.eyeShape.color = Color.Lerp(normalColor, selectedColor, pieceGlow[p]);
                }

                piece.root.localScale = Vector3.one * Mathf.Lerp(1f, 1.08f, pieceGlow[p]);
            }
        }

        private void AnimateLid(float dt)
        {
            if (!lidAnimating || lidVisual == null)
            {
                return;
            }

            lidProgress = Mathf.MoveTowards(lidProgress, 1f, dt / Mathf.Max(0.01f, lidOpenDuration));
            ApplyLid();

            if (lidProgress >= 1f)
            {
                lidAnimating = false;
            }
        }

        private void ApplyLid()
        {
            var eased = Mathf.SmoothStep(0f, 1f, lidProgress);
            lidVisual.localRotation = Quaternion.Euler(0f, 0f, lidOpenAngle * eased);
        }

        private bool PiecesSettled()
        {
            if (pieces == null || pieceTargets == null)
            {
                return true;
            }

            for (var p = 0; p < pieces.Length && p < pieceTargets.Length; p++)
            {
                var root = pieces[p].root;
                if (root == null || !root.gameObject.activeSelf)
                {
                    continue;
                }

                if ((root.anchoredPosition - pieceTargets[p]).sqrMagnitude > 4f)
                {
                    return false;
                }
            }

            return true;
        }

        private static int IndexOfKind(EyeKind[] kinds, EyeKind kind)
        {
            if (kinds == null)
            {
                return -1;
            }

            for (var i = 0; i < kinds.Length; i++)
            {
                if (kinds[i] == kind)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
