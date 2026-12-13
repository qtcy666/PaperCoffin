using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 常驻状态条：心气 / 积温（心火图） / 当前房间香火。
    /// 只读 GameState 与 IncenseManager，不参与任何结算；数值仍由原管理器负责。
    ///
    /// 积温呈现：不再显示数字，改为 <c>ui_heart_flame</c> 素材的心火图。
    /// 满积温 100% 时整张素材全亮；每下降 1% 就从图片上端裁掉 1%
    /// （Image.Type.Filled + Vertical + Origin.Bottom，fillAmount = warmth/WarmthMax）；
    /// 积温归零时整张素材不显示。素材缺失才退回旧的数字口径，避免 HUD 一片空白。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VitalsHud : MonoBehaviour
    {
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private IncenseManager incenseManager;

        [SerializeField]
        private TMP_Text label;

        [Tooltip("积温心火素材（ui_heart_flame）。留空时退回旧的积温数字显示")]
        [SerializeField]
        private Sprite warmFlameSprite;

        private Image warmFlame;
        private float nextRefresh;

        /// <summary>当前心火填充比例（0-1）；素材缺失时为 -1（走数字兜底）。</summary>
        public float WarmFlameFill => warmFlame != null ? warmFlame.fillAmount : -1f;

        public void Bind(GameStateManager gsm, IncenseManager incense, TMP_Text target)
        {
            stateManager = gsm;
            incenseManager = incense;
            label = target;
            EnsureWarmFlame();
            Refresh();
        }

        private void OnEnable()
        {
            GameEvents.ComposureChanged += HandleComposureChanged;
            GameEvents.WarmthChanged += HandleWarmthChanged;
            GameEvents.IncenseChanged += HandleIncenseChanged;
            GameEvents.ItemAcquired += HandleItemChanged;
            GameEvents.SaveLoaded += HandleSaveLoaded;
            EnsureWarmFlame();
        }

        private void OnDisable()
        {
            GameEvents.ComposureChanged -= HandleComposureChanged;
            GameEvents.WarmthChanged -= HandleWarmthChanged;
            GameEvents.IncenseChanged -= HandleIncenseChanged;
            GameEvents.ItemAcquired -= HandleItemChanged;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + 0.2f;
            Refresh();
        }

        private void HandleComposureChanged(int value)
        {
            Refresh();
        }

        private void HandleWarmthChanged(float value)
        {
            Refresh();
        }

        private void HandleIncenseChanged(string roomId)
        {
            Refresh();
        }

        private void HandleItemChanged(string itemId)
        {
            Refresh();
        }

        private void HandleSaveLoaded()
        {
            Refresh();
        }

        /// <summary>
        /// 运行时建心火 Image。放在 HUD 右端，避开左侧心气与香火文字；
        /// 从底部向上填充，fillAmount 减小时上端被裁掉，正合「积温下降 = 心火上端削减」。
        /// </summary>
        private void EnsureWarmFlame()
        {
            if (warmFlame != null || warmFlameSprite == null)
            {
                return;
            }

            var go = new GameObject("WarmFlame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-6f, 0f);
            rt.sizeDelta = new Vector2(40f, 40f);

            warmFlame = go.GetComponent<Image>();
            warmFlame.sprite = warmFlameSprite;
            warmFlame.type = Image.Type.Filled;
            warmFlame.fillMethod = Image.FillMethod.Vertical;
            warmFlame.fillOrigin = (int)Image.OriginVertical.Bottom;
            warmFlame.fillAmount = 1f;
            warmFlame.raycastTarget = false;
        }

        private void Refresh()
        {
            if (label == null || stateManager == null || stateManager.State == null)
            {
                return;
            }

            var state = stateManager.State;
            var roomId = state.currentRoomId;
            var room = stateManager.Layout != null ? stateManager.Layout.FindRoom(roomId) : null;
            var burning = incenseManager != null ? incenseManager.BurningCount(roomId) : 0;

            string incense;
            if (burning > 0)
            {
                float remain;
                state.incenseRemain.TryGetValue(roomId, out remain);
                incense = "香火 " + burning + " 支 " + FormatTime(remain);
            }
            else if (room != null && room.everBurningIncense > 0)
            {
                incense = "香火 常燃";
            }
            else
            {
                incense = "香火 无";
            }

            EnsureWarmFlame();
            if (warmFlame != null)
            {
                warmFlame.fillAmount = Mathf.Clamp01(state.warmth / GameState.WarmthMax);
                label.text = "心气 " + Hearts(state.composure) + "     香火 " + incense;
            }
            else
            {
                // 素材缺失兜底：保留旧的数字口径，积温信息不丢。
                label.text = "心气 " + Hearts(state.composure)
                             + "   积温 " + Mathf.RoundToInt(state.warmth)
                             + "   " + incense;
            }
        }

        private static string Hearts(int composure)
        {
            var filled = Mathf.Clamp(composure, 0, GameState.MaxComposure);
            return new string('●', filled) + new string('○', GameState.MaxComposure - filled);
        }

        private static string FormatTime(float seconds)
        {
            var total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (total / 60).ToString("0") + ":" + (total % 60).ToString("00");
        }
    }
}
