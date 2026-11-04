using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// F1 调试数字层 + F2 强制结束会话。
    ///
    /// 存在的理由：界面 B 的验收口径明确要求「数字只在 F1 调试层」——
    /// 玩家看到的是氛围灯和状态标签，开发者看到的是原始数值。
    /// 没有这层，调 Mock 曲线时只能靠肉眼猜压力值，等于没法验收。
    ///
    /// F2 是骨架期唯一能走到界面 C 的入口（真正的结局分支属于 Phase 8 之后的范畴），
    /// 所以它同时承担「验收结束画面」的职责，并且**只在游玩阶段生效**——
    /// 校准期按 F2 不应该产出任何东西（那时候还没有会话可结束）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugOverlay : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [SerializeField]
        private StressDirector stressDirector;

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private SessionRecorder sessionRecorder;

        [SerializeField]
        private AmbientController ambientController;

        [Tooltip("用于 F2 触发结束画面")]
        [SerializeField]
        private UIManager uiManager;

        [Tooltip("心电图。可选，用于显示理智值")]
        [SerializeField]
        private EcgGraph ecgGraph;

        [Header("数字层")]
        [Tooltip("整个数字块的根。留空则用 debugText 所在对象")]
        [SerializeField]
        private GameObject debugLayer;

        [SerializeField]
        private TMP_Text debugText;

        [Tooltip("开始是否显示")]
        [SerializeField]
        private bool visibleOnStart;

        [Tooltip("刷新间隔（秒）。不需要每帧刷，读的人眼也跟不上")]
        [SerializeField]
        private float refreshInterval = 0.25f;

        private IPointerSource pointer;
        private bool visible;
        private float timer;

        /// <summary>数字层当前是否可见。</summary>
        public bool IsVisible
        {
            get { return visible; }
        }

        private void Awake()
        {
            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null)
            {
                Debug.LogError("[PaperCoffin] DebugOverlay 未注入 IPointerSource，调试层关闭。", this);
                enabled = false;
                return;
            }

            if (debugLayer == null && debugText != null)
            {
                debugLayer = debugText.gameObject;
            }

            if (debugLayer == null)
            {
                Debug.LogError("[PaperCoffin] DebugOverlay 未接线（debugLayer / debugText）。", this);
                enabled = false;
                return;
            }

            if (debugText != null)
            {
                debugText.raycastTarget = false;
            }

            visible = visibleOnStart;
            debugLayer.SetActive(visible);

            if (visible)
            {
                Refresh();
            }
        }

        private void Update()
        {
            if (pointer.DebugLayerDownThisFrame)
            {
                Toggle();
            }

            if (pointer.ForceEndDownThisFrame)
            {
                ForceEndSession();
            }

            if (!visible)
            {
                return;
            }

            timer += Time.unscaledDeltaTime;
            if (timer >= Mathf.Max(0.02f, refreshInterval))
            {
                timer = 0f;
                Refresh();
            }
        }

        private void Toggle()
        {
            visible = !visible;

            if (debugLayer != null)
            {
                debugLayer.SetActive(visible);
            }

            if (visible)
            {
                Refresh();
            }
        }

        /// <summary>F2：把当前会话按真实数据收尾。游玩阶段之外不动作。</summary>
        public void ForceEndSession()
        {
            if (stateManager != null && stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            if (uiManager == null || sessionRecorder == null)
            {
                Debug.LogError("[PaperCoffin] DebugOverlay 无法结束会话（缺少 uiManager / sessionRecorder）。", this);
                return;
            }

            Debug.Log("[PaperCoffin] F2：强制结束会话。");
            uiManager.ShowEnd(sessionRecorder.BuildSummary());
        }

        private void Refresh()
        {
            if (debugText == null)
            {
                return;
            }

            var sb = new System.Text.StringBuilder(320);

            sb.Append("F1 DEBUG   F2 END\n");

            if (stressDirector != null)
            {
                sb.Append("stress     ").Append(stressDirector.Stress.ToString("0.0"));
                sb.Append("  (").Append(stressDirector.Stress01.ToString("0.00")).Append(")\n");
                sb.Append("panic      ").Append(stressDirector.IsPanic).Append('\n');
                sb.Append("connected  ").Append(stressDirector.IsConnected).Append('\n');
                sb.Append("usable     ").Append(stressDirector.HasUsableSignal).Append('\n');
                sb.Append("mode       ").Append(stressDirector.ModeDescription).Append('\n');
            }
            else
            {
                sb.Append("stress     <未接线>\n");
            }

            if (stateManager != null)
            {
                var state = stateManager.State;
                sb.Append("phase      ").Append(stateManager.CurrentPhase).Append('\n');
                sb.Append("room       ").Append(state != null ? state.currentRoomId : "<无状态>").Append('\n');
                sb.Append("visited    ").Append(state != null ? state.visitedRooms.Count : 0).Append('\n');
            }
            else
            {
                sb.Append("phase      <未接线>\n");
            }

            sb.Append("baseline   ");
            sb.Append(SessionClock.HasBaseline ? SessionClock.BaselineStress.ToString("0.0") : "none");
            sb.Append('\n');

            sb.Append("elapsed    ").Append(FormatClock(SessionClock.ElapsedSeconds)).Append('\n');

            if (sessionRecorder != null)
            {
                sb.Append("avgStress  ").Append(sessionRecorder.AverageStress.ToString("0.0")).Append('\n');
            }

            if (ambientController != null)
            {
                sb.Append("ambient    ").Append(ambientController.AmbientChanges).Append('\n');
            }

            if (ecgGraph != null)
            {
                sb.Append("sanity     ").Append(ecgGraph.Sanity.ToString("0.00"));
                sb.Append("  avg ").Append(ecgGraph.AverageSanity.ToString("0.00")).Append('\n');
            }

            debugText.text = sb.ToString();
        }

        private static string FormatClock(float seconds)
        {
            var total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }
    }
}
