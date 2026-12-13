using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 录制演示视频用的隐藏快捷键（不弹任何开启提示，只在日志里留痕）：
    ///   F6：切换「高恐惧翻东西 / 看书 100% 跳脸」（FearJumpscareDirector.DemoForceChance100）。
    ///   F7：无视 15s 遭遇冷却，立刻开始一场普通 3D 对峙。
    ///
    /// 两条都只调用既有逻辑的公开入口：
    /// - 跳脸仍走 FearJumpscareDirector.TryRoll 的原演出链路，只是概率与冷却被临时改写；
    /// - 对峙仍走 StandoffController.BeginStandoff → GameEvents.StandoffStarted，
    ///   Ghost3DConfrontationDirector 按上升沿接管表现，结算也走原 ForceFinish 路径。
    /// 不改冻结模型、服务协议、阈值判定和正式流程，校准场景内无效。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DemoShortcuts : MonoBehaviour
    {
        private const string CalibrationScene = "Calibration";

        [Header("演示键（无需提示）")]
        [SerializeField] private KeyCode forceStandoffKey = KeyCode.F7;
        [SerializeField] private KeyCode forceJumpscareKey = KeyCode.F6;

        public static DemoShortcuts Instance { get; private set; }

        public bool DemoChance100 =>
            FearJumpscareDirector.Instance != null && FearJumpscareDirector.Instance.DemoForceChance100;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("[DemoShortcuts]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<DemoShortcuts>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Input.GetKeyDown(forceJumpscareKey))
            {
                var jumpscare = FearJumpscareDirector.Instance;
                if (jumpscare != null) jumpscare.ToggleDemoForceChance100();
            }

            if (Input.GetKeyDown(forceStandoffKey))
            {
                ForceStandoff();
            }
        }

        /// <summary>
        /// 无视遭遇冷却立刻开一场对峙。已在场中对峙时什么都不做（避免重入把表现层打乱）。
        /// 供 F7 与测试直接调用。
        /// </summary>
        public bool ForceStandoff()
        {
            if (SceneManager.GetActiveScene().name == CalibrationScene)
            {
                Debug.Log("[DemoShortcut] STANDOFF_FORCE=SKIP 校准场景禁用。");
                return false;
            }

            var state = FindFirstObjectByType<GameStateManager>();
            if (state == null || state.CurrentPhase != Phase.Playing)
            {
                Debug.Log("[DemoShortcut] STANDOFF_FORCE=SKIP 非游玩阶段。");
                return false;
            }

            var standoff = FindFirstObjectByType<StandoffController>();
            if (standoff == null)
            {
                Debug.Log("[DemoShortcut] STANDOFF_FORCE=SKIP 场景里没有 StandoffController。");
                return false;
            }

            if (standoff.Active)
            {
                Debug.Log("[DemoShortcut] STANDOFF_FORCE=SKIP 已在对峙中。");
                return false;
            }

            var roomId = state.State != null ? state.State.currentRoomId : null;
            standoff.BeginStandoff(roomId, false);
            Debug.Log("[DemoShortcut] STANDOFF_FORCE=OK room=" + roomId +
                      " · 演示快捷键绕过遭遇冷却，结算仍走原路径。");
            return true;
        }
    }
}
