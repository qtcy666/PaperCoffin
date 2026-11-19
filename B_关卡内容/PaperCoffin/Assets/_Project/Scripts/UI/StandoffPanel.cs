using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 凝视对峙面板（MMVP 4.5 / 7.x）：闪烁分区 + 注视进度 + 倒计时 + 蜡烛。
    ///
    /// 注视输入（降级）：鼠标落在哪个分区即注视哪区（无 EEG 时的降级判定）；
    /// 分区按 12/13/15Hz 闪烁，被注视时调制幅度 60%、未被注视 15%（你看对了的反馈）。
    /// 面板由 <see cref="StandoffController"/> 驱动开关，不经 UIManager.OpenX。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StandoffPanel : MonoBehaviour, IModalPanel
    {
        [Header("注入")]
        [SerializeField]
        private StandoffController controller;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Header("面板")]
        [SerializeField]
        private CanvasGroup group;

        [SerializeField]
        private RectTransform[] zoneRects = new RectTransform[0];

        [SerializeField]
        private Image[] zoneImages = new Image[0];

        [SerializeField]
        private Image[] zoneProgressBars = new Image[0];

        [SerializeField]
        private TMP_Text timerText;

        [SerializeField]
        private TMP_Text messageText;

        [SerializeField]
        private Button candleButton;

        [SerializeField]
        private GameObject jumpscareOverlay;

        [Header("纸灵脸部（组员 v3.1 素材，8 种缝线组合）")]
        [Tooltip("缝线崩开状态对应的全屏脸图。索引 = FaceIndex(左眼,右眼,额缝)：0=base，1=open_1，2=open_2，3=open_12，4=open_3，5=open_13，6=open_23，7=open_123")]
        [SerializeField]
        private Sprite[] faceSprites = new Sprite[0];

        [SerializeField]
        private Image faceImage;

        [SerializeField]
        private float faceAlpha = 0.85f;

        [SerializeField]
        private float[] zoneFrequencies = { 12f, 13f, 15f };

        [Header("纯脑机扫描（E-4）")]
        [Tooltip("自动轮流高亮分区的间隔（秒）。按空格锁定当前分区")]
        [SerializeField]
        private float scanZoneInterval = 0.8f;

        private float bciScanTimer;
        private int bciScanIndex;
        private bool bciLock;

        private IPointerSource pointer;
        private int shownStandoffId = -1;
        private float alpha01;
        private float jumpscareAt = -1f;
        private float overlayRemain;

        [Tooltip("非教学对峙开局，前几秒显示机制说明（把视线停在闪烁处）")]
        [SerializeField]
        private float introHintSeconds = 3f;

        private float introTimer;
        private static bool candleHintShown;

        public bool IsOpen
        {
            get { return controller != null && controller.Active || alpha01 > 0.01f; }
        }

        /// <summary>
        /// 缝线状态 → 脸图索引。约定（与构建器装载顺序一致）：
        /// bit0=左眼窝(1)、bit1=右眼窝(2)、bit2=额缝(3)；0 为 base。
        /// </summary>
        public static int FaceIndex(bool leftEye, bool rightEye, bool forehead)
        {
            return (forehead ? 4 : 0) | (rightEye ? 2 : 0) | (leftEye ? 1 : 0);
        }

        private void Awake()
        {
            pointer = pointerSourceBehaviour as IPointerSource;
            if (group != null)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            if (candleButton != null)
            {
                candleButton.onClick.RemoveAllListeners();
                candleButton.onClick.AddListener(delegate
                {
                    if (controller != null)
                    {
                        controller.UseCandle();
                    }
                });
            }

            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            var active = controller != null && controller.Active;

            // 3D 对峙新玩法：表现层与判定层全部交给 Ghost3DConfrontationDirector。
            // 本面板仍需保持 IsOpen == controller.Active（让 UIManager.IsModalOpen 冻结 2D 世界），
            // 但不显示任何 2D 闪烁点 / 脸图，也不驱动 controller.Tick（避免 2D 判定抢先结算）。
            var use3D = controller != null && controller.Use3DConfrontation;
            if (use3D && group != null && (group.blocksRaycasts || group.interactable))
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            // 用「场次序号」而不是 Active 布尔量判断是否换了一局：
            // 遭遇冷却缺失时，纸灵可能在同一帧里先结算旧对峙、再立刻开新对峙，
            // 面板根本没机会观察到 Active=false。只看布尔量会跳过 OnBegin/OnEnd，
            // 上一局（教学单区）停用的左右两只「眼睛」就不会恢复，三区永远凑不齐 → 必定失败。
            var currentId = active ? controller.StandoffId : -1;
            if (currentId >= 0 && currentId != shownStandoffId)
            {
                if (shownStandoffId >= 0)
                {
                    OnEnd();
                }

                OnBegin();
                shownStandoffId = currentId;
            }
            else if (currentId < 0 && shownStandoffId >= 0)
            {
                OnEnd();
                shownStandoffId = -1;
            }

            if (active && !use3D)
            {
                TickStandoff(dt);
            }

            if (overlayRemain > 0f)
            {
                overlayRemain -= dt;
                if (jumpscareOverlay != null && jumpscareOverlay.activeSelf)
                {
                    // 跳脸放大冲击快速回落到 1.0，强调「扑上来」的一瞬。
                    var s = jumpscareOverlay.transform.localScale.x;
                    jumpscareOverlay.transform.localScale = Vector3.one * Mathf.MoveTowards(s, 1f, dt / 0.18f);
                }

                if (overlayRemain <= 0f && jumpscareOverlay != null)
                {
                    jumpscareOverlay.SetActive(false);
                }
            }

            // 3D 模式：整块 2D 面板保持全透明，绝不遮挡黑空间与 3D 纸灵。
            var target = active && !use3D ? 1f : 0f;
            if (!Mathf.Approximately(alpha01, target) && group != null)
            {
                alpha01 = Mathf.MoveTowards(alpha01, target, dt / 0.2f);
                group.alpha = alpha01;
            }
        }

        private void OnBegin()
        {
            group.blocksRaycasts = true;
            group.interactable = true;
            jumpscareAt = controller.Remaining - Random.Range(6f, 14f);
            overlayRemain = 0f;
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            // 每局都按本局的分区数重设显隐：教学 1 区会停用左右两区，
            // 下一局（普通 3 区）必须恢复，否则「三个眼睛」少两个、永远打不通。
            for (var i = 0; i < zoneRects.Length; i++)
            {
                var show = i < controller.ZoneCount;
                if (zoneRects[i] != null)
                {
                    zoneRects[i].gameObject.SetActive(show);
                }
            }

            // 脸图回到 base：上一局崩开的缝线不带到这一局。
            SetFaceSprite(0);

            if (candleButton != null)
            {
                candleButton.gameObject.SetActive(!controller.Tutorial);
                candleButton.interactable = !controller.Tutorial
                    && stateManager != null && stateManager.HasItem("candle")
                    && !stateManager.HasFlag(StandoffController.CandleChargeFlag);
            }

            if (messageText != null)
            {
                messageText.text = controller.Tutorial
                    ? "不要闭眼。看着它。"
                    : (GameModeSettings.ScanEnabled
                        ? "（纯脑机）分区会自动轮流高亮，按空格锁定当前分区，直到它崩开。"
                        : "盯住每一处闪烁，直到它崩开。");
            }

            // 纯脑机扫描重置（E-4）。
            bciScanIndex = 0;
            bciScanTimer = scanZoneInterval;
            bciLock = false;

            // 引导 3：非教学对峙开局，先给一句机制说明，避免新手第一次莫名其妙被打。
            introTimer = controller.Tutorial ? 0f : introHintSeconds;
        }

        private void OnEnd()
        {
            group.blocksRaycasts = false;
            group.interactable = false;
            if (jumpscareOverlay != null)
            {
                jumpscareOverlay.SetActive(false);
            }

            if (messageText != null && controller != null)
            {
                messageText.text = controller.Outcome == StandoffOutcome.Win
                    ? "纸灵退去了。"
                    : (string.IsNullOrEmpty(controller.LastFailureReason)
                        ? "它扑了上来。"
                        : controller.LastFailureReason);
            }
        }

        /// <summary>按索引设置脸图；素材缺失时保持当前图（不闪空）。</summary>
        private void SetFaceSprite(int index)
        {
            if (faceImage == null || faceSprites == null
                || index < 0 || index >= faceSprites.Length
                || faceSprites[index] == null)
            {
                return;
            }

            faceImage.sprite = faceSprites[index];
            faceImage.color = new Color(1f, 1f, 1f, faceAlpha);
        }

        /// <summary>
        /// 缝线驱动换脸：分区注视满 <see cref="StandoffController.GazePerZone"/> 即视为崩开。
        /// 分区约定：0=中央（额缝）、1=左（左眼窝）、2=右（右眼窝）。
        /// </summary>
        private void UpdateFace()
        {
            if (faceImage == null || faceSprites == null || faceSprites.Length == 0 || controller == null)
            {
                return;
            }

            var progress = controller.ZoneProgress;
            if (progress == null)
            {
                return;
            }

            var threshold = controller.GazePerZone;
            var left = progress.Length > 1 && progress[1] >= threshold;
            var right = progress.Length > 2 && progress[2] >= threshold;
            var forehead = progress.Length > 0 && progress[0] >= threshold;
            SetFaceSprite(FaceIndex(left, right, forehead));
        }

        private void TickStandoff(float dt)
        {
            // ① 注视分区。
            // 纯脑机（E-4）：无指针，改为自动轮流高亮分区，空格锁定当前分区；
            // 其余模式（降级）：鼠标悬停即注视。
            var zone = -1;
            if (GameModeSettings.ScanEnabled)
            {
                bciScanTimer -= dt;
                if (!bciLock && bciScanTimer <= 0f)
                {
                    bciScanIndex = controller.ZoneCount > 0
                        ? (bciScanIndex + 1) % controller.ZoneCount
                        : 0;
                    bciScanTimer = scanZoneInterval;
                }

                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
                {
                    bciLock = !bciLock;
                }

                zone = bciScanIndex;
            }
            else if (pointer != null)
            {
                // 手感 2：命中用「圆形」而不是整块矩形——缝合口 / 眼睛若是圆形或斜置，
                // 矩形命中框会与视觉错位，玩家「看着眼睛却没累计进度」。这里取区域短边一半为半径，
                // 只有指针落在区域中心圆内才算注视到该区。
                for (var i = 0; i < controller.ZoneCount && i < zoneRects.Length; i++)
                {
                    if (zoneRects[i] == null || !zoneRects[i].gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    Vector2 local;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            zoneRects[i], pointer.ScreenPosition, null, out local))
                    {
                        var size = zoneRects[i].rect.size;
                        var radius = Mathf.Min(size.x, size.y) * 0.5f;
                        if (local.x * local.x + local.y * local.y <= radius * radius)
                        {
                            zone = i;
                            break;
                        }
                    }
                }
            }

            // C = 举蜡烛（教学禁用，由控制器判定）。
            if (Input.GetKeyDown(KeyCode.C) && controller != null)
            {
                controller.UseCandle();
            }

            controller.Tick(dt, zone);
            if (!controller.Active)
            {
                return; // 本帧已结算
            }

            // ② 随机跳脸（阶段内一次，豁免窗口由控制器负责）。
            if (jumpscareAt > 0f && controller.Remaining <= jumpscareAt)
            {
                controller.TriggerJumpscare();
                // 音效 3：跳脸不只是「白块亮一下」。给一下屏幕血色一闪 + 跳脸瞬间的放大冲击，
                // 让「突然扑上来」更有重量（美术终稿前先用这层保底的演出）。
                GameEvents.RaiseDamageFlash();
                if (jumpscareOverlay != null)
                {
                    jumpscareOverlay.SetActive(true);
                    jumpscareOverlay.transform.localScale = Vector3.one * 1.25f;
                }

                overlayRemain = 0.55f;
                jumpscareAt = -1f;
            }

            // ③ 分区闪烁与进度。
            for (var i = 0; i < controller.ZoneCount; i++)
            {
                if (i < zoneImages.Length && zoneImages[i] != null)
                {
                    var fixated = i == zone;
                    var amplitude = fixated ? 0.60f : 0.15f;
                    var frequency = i < zoneFrequencies.Length ? zoneFrequencies[i] : 13f;
                    var wave = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * frequency);
                    var alpha = 1f - amplitude * wave;
                    zoneImages[i].color = new Color(0.82f, 0.78f, 0.72f, alpha);
                }

                if (i < zoneProgressBars.Length && zoneProgressBars[i] != null)
                {
                    zoneProgressBars[i].fillAmount = Mathf.Clamp01(controller.ZoneProgress[i] / 3f);
                }
            }

            UpdateFace();

            if (timerText != null)
            {
                timerText.text = Mathf.CeilToInt(Mathf.Max(0f, controller.Remaining)) + " s";
            }

            if (messageText != null && !controller.Tutorial)
            {
                // 引导 3 / 手感 3：开局前几秒先讲机制；并只在第一次非教学对峙提示一次举蜡烛。
                if (introTimer > 0f)
                {
                    introTimer -= dt;
                    var hint = "把视线停在闪烁处，别移开。";
                    if (!candleHintShown && stateManager != null && stateManager.HasItem("candle")
                        && !stateManager.HasFlag(StandoffController.CandleChargeFlag))
                    {
                        candleHintShown = true;
                        hint += " 按 C 或点蜡烛按钮可驱散纸灵。";
                    }

                    messageText.text = hint;
                }
                else if (controller.GraceActive)
                {
                    messageText.text = "别眨眼，撑住。";
                }
                else if (controller.Distraction > 1f)
                {
                    messageText.text = "看别处了！盯住闪烁区！";
                }
                else if (stateManager != null && stateManager.HasItem("candle")
                         && stateManager.HasFlag(StandoffController.CandleChargeFlag))
                {
                    messageText.text = "蜡烛还在包里，但已经驱不动它了。盯住每一处闪烁。";
                }
                else
                {
                    messageText.text = "盯住每一处闪烁，直到它崩开。";
                }
            }
        }
    }
}
