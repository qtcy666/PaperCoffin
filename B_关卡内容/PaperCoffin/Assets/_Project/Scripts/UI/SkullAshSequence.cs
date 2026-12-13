using PaperCoffin.Game.Core;
using PaperCoffin.Game.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 电话事件尾段的画面表现：骷髅头（正式道具贴图）→ 玩家点击 → 跳脸遮屏
    /// → 遮屏期间把贴图换成骨粉 → 玩家再点一次才收集。
    ///
    /// 设计取舍：与 GameplayPolish 一样在场景加载后自举、全部引用可空保护，
    /// 不改动 Mansion.unity 的接线；状态与结算全在 <see cref="PhoneEventController"/>，
    /// 本组件只负责显示与把点击转发过去。缺 Canvas / 缺素材库时静默退场，不拖累核心玩法。
    /// </summary>
    [AddComponentMenu("PaperCoffin/SkullAshSequence")]
    public sealed class SkullAshSequence : MonoBehaviour, ISceneUiRebindable
    {
        private const string PhoneRoomId = "central_corridor";

        private static bool spawned;

        private GameStateManager stateManager;
        private UIManager uiManager;
        private PhoneEventController phone;
        private Canvas rootCanvas;

        private Sprite skullSprite;
        private Sprite ashSprite;
        private Sprite scareSprite;

        private Image itemImage;
        private Button itemButton;
        private TMP_Text itemLabel;
        private GameObject jumpscareOverlay;
        private RectTransform scareFace;
        private bool built;
        private float nextRebind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (spawned)
            {
                return;
            }

            spawned = true;
            var go = new GameObject("SkullAshSequence", typeof(SkullAshSequence));
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            SceneUiRebinder.Register(this);
            RebindToScene();
        }

        private void OnDestroy()
        {
            SceneUiRebinder.Unregister(this);
            spawned = false;
        }

        /// <summary>
        /// 随场景重建骷髅头 / 骨粉点击层。
        /// 发布版在 Calibration 首发时缓存的 phone / uiManager 全是 null，
        /// 换到 Mansion 后 Update 直接 return —— 电话事件结算出 SkullRevealed 却
        /// 屏幕上没有骷髅头，正是「提示出现一个骷髅头，但根本没有出现」的根因。
        /// </summary>
        public void RebindToScene()
        {
            var canvas = RuntimeUiCanvas.Resolve();
            if (canvas == null) return;
            if (rootCanvas == canvas && phone != null && uiManager != null
                && itemImage != null && jumpscareOverlay != null) return;

            DestroyUi();
            rootCanvas = canvas;
            stateManager = FindFirstObjectByType<GameStateManager>();
            uiManager = FindFirstObjectByType<UIManager>();
            phone = FindFirstObjectByType<PhoneEventController>();
            LoadSprites();
            BuildUi();
            built = true;
        }

        private void DestroyUi()
        {
            if (itemImage != null) Destroy(itemImage.gameObject);
            if (jumpscareOverlay != null) Destroy(jumpscareOverlay.gameObject);
            itemImage = null;
            itemButton = null;
            itemLabel = null;
            jumpscareOverlay = null;
            scareFace = null;
        }

        private void LoadSprites()
        {
            var library = uiManager != null ? uiManager.ArtLibrary : null;
            if (library == null)
            {
                Debug.LogWarning("[PaperCoffin] SkullAshSequence 取不到 ItemArtLibrary，骷髅头贴图不可用。");
                return;
            }

            // 正式道具素材（此前骷髅头只有 3D 占位色块，从未绑定贴图）。
            skullSprite = library.Find("item_skull");
            ashSprite = library.Find("item_bone_dust");
            scareSprite = library.Find("item_corpse_awake");
            if (scareSprite == null)
            {
                scareSprite = skullSprite;
            }

            if (skullSprite == null || ashSprite == null)
            {
                Debug.LogWarning("[PaperCoffin] SkullAshSequence 缺少 item_skull / item_bone_dust 素材。");
            }
        }

        private void BuildUi()
        {
            // ① 可点击的道具图：放在画面下部（电话下方），中央走廊里才显示。
            var itemGO = new GameObject("SkullOrAsh", typeof(RectTransform), typeof(Image), typeof(Button));
            itemGO.transform.SetParent(rootCanvas.transform, false);
            var itemRt = (RectTransform)itemGO.transform;
            itemRt.anchorMin = new Vector2(0.5f, 0f);
            itemRt.anchorMax = new Vector2(0.5f, 0f);
            itemRt.pivot = new Vector2(0.5f, 0f);
            itemRt.anchoredPosition = new Vector2(180f, 96f);
            itemRt.sizeDelta = new Vector2(176f, 176f);
            itemRt.SetSiblingIndex(20);

            itemImage = itemGO.GetComponent<Image>();
            itemImage.preserveAspect = true;
            itemImage.raycastTarget = true;
            itemImage.color = Color.white;

            itemButton = itemGO.GetComponent<Button>();
            itemButton.targetGraphic = itemImage;
            itemButton.onClick.AddListener(HandleItemClicked);

            // ② 名称 / 操作提示（悬停反馈），文本字体走中文字体，避免方框。
            var labelGO = new GameObject("Label", typeof(TextMeshProUGUI));
            labelGO.transform.SetParent(itemGO.transform, false);
            var labelRt = (RectTransform)labelGO.transform;
            labelRt.anchorMin = new Vector2(0.5f, 0f);
            labelRt.anchorMax = new Vector2(0.5f, 0f);
            labelRt.pivot = new Vector2(0.5f, 1f);
            labelRt.anchoredPosition = new Vector2(0f, -8f);
            labelRt.sizeDelta = new Vector2(260f, 40f);
            itemLabel = labelGO.GetComponent<TextMeshProUGUI>();
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null)
            {
                itemLabel.font = font;
            }

            itemLabel.fontSize = 20f;
            itemLabel.alignment = TextAlignmentOptions.Center;
            itemLabel.color = new Color(0.95f, 0.90f, 0.78f, 1f);
            itemLabel.raycastTarget = false;
            itemGO.SetActive(false);

            // ③ 跳脸遮罩：全屏黑 + 中央惊吓图，遮屏期间挡住所有点击。
            var overlay = new GameObject("SkullJumpscare", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(rootCanvas.transform, false);
            var overlayRt = (RectTransform)overlay.transform;
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            var overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0f, 0f, 0f, 0.97f);
            overlayImage.raycastTarget = true;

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
            overlay.transform.SetAsLastSibling();
            overlay.SetActive(false);
        }

        private void Update()
        {
            // 兜底：即使重绑定广播没赶上（场景内组件晚一帧才建好），也主动补一次引用。
            if ((phone == null || uiManager == null || itemImage == null || jumpscareOverlay == null)
                && Time.unscaledTime >= nextRebind)
            {
                nextRebind = Time.unscaledTime + 0.5f;
                RebindToScene();
            }

            if (!built || phone == null)
            {
                return;
            }

            var stage = phone.Stage;
            var inPhoneRoom = stateManager == null || stateManager.State == null
                              || string.IsNullOrEmpty(stateManager.State.currentRoomId)
                              || string.Equals(stateManager.State.currentRoomId, PhoneRoomId,
                                  System.StringComparison.Ordinal);

            var showItem = inPhoneRoom
                           && (stage == PhoneStage.SkullRevealed || stage == PhoneStage.BoneAshReady);
            var showOverlay = phone.JumpscareActive;

            if (jumpscareOverlay != null && jumpscareOverlay.activeSelf != showOverlay)
            {
                jumpscareOverlay.SetActive(showOverlay);
                if (showOverlay)
                {
                    jumpscareOverlay.transform.SetAsLastSibling();
                    scareFace.localScale = Vector3.one * 1.45f; // 扑上来的一瞬
                    HorrorSfxDirector.PlayJumpscare();
                }
            }

            if (showOverlay && scareFace != null)
            {
                var s = scareFace.localScale.x;
                scareFace.localScale = Vector3.one * Mathf.MoveTowards(s, 1f, Time.unscaledDeltaTime / 0.18f);
            }

            if (itemImage == null)
            {
                return;
            }

            var itemGO = itemImage.gameObject;
            if (itemGO.activeSelf != showItem)
            {
                itemGO.SetActive(showItem);
            }

            if (!showItem)
            {
                return;
            }

            var isAsh = stage == PhoneStage.BoneAshReady;
            var sprite = isAsh ? ashSprite : skullSprite;
            // 「遮挡期间替换」：ClickSkull 的同一帧 stage 已变成 BoneAshReady，
            // 此时遮罩盖在最上层，玩家看到的是遮罩结束后地上的骨粉。
            itemImage.sprite = sprite;
            itemImage.enabled = sprite != null;
            itemLabel.text = isAsh ? "骨粉 · 点击收集" : "骷髅头 · 点击查看";

            var modal = uiManager != null && uiManager.IsModalOpen;
            itemButton.interactable = !modal && !phone.JumpscareActive;
        }

        private void HandleItemClicked()
        {
            if (phone == null || phone.JumpscareActive)
            {
                return;
            }

            if (phone.Stage == PhoneStage.SkullRevealed)
            {
                phone.ClickSkull();
                return;
            }

            if (phone.Stage == PhoneStage.BoneAshReady)
            {
                phone.CollectBoneAsh();
            }
        }
    }
}
