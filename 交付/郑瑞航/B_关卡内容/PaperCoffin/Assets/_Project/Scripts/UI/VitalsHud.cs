using PaperCoffin.Game.Core;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 常驻状态条：心气 / 积温 / 当前房间香火。
    /// 只读 GameState 与 IncenseManager，不参与任何结算；数值仍由原管理器负责。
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

        private float nextRefresh;

        public void Bind(GameStateManager gsm, IncenseManager incense, TMP_Text target)
        {
            stateManager = gsm;
            incenseManager = incense;
            label = target;
            Refresh();
        }

        private void OnEnable()
        {
            GameEvents.ComposureChanged += HandleComposureChanged;
            GameEvents.WarmthChanged += HandleWarmthChanged;
            GameEvents.IncenseChanged += HandleIncenseChanged;
            GameEvents.ItemAcquired += HandleItemChanged;
            GameEvents.SaveLoaded += HandleSaveLoaded;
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

            label.text = "心气 " + Hearts(state.composure)
                         + "   积温 " + Mathf.RoundToInt(state.warmth)
                         + "   " + incense;
        }

        private static string Hearts(int composure)
        {
            var filled = Mathf.Clamp(composure, 0, GameState.MaxComposure);
            return new string('\u25CF', filled) + new string('\u25CB', GameState.MaxComposure - filled);
        }

        private static string FormatTime(float seconds)
        {
            var total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (total / 60).ToString("0") + ":" + (total % 60).ToString("00");
        }
    }
}
