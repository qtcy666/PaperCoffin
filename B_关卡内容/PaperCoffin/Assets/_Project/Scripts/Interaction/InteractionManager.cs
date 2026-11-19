using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 交互的唯一入口。每帧从相机朝指针方向发一条射线，
    /// 命中 <see cref="IInteractable"/> 就做悬停反馈，左键点击则执行交互。
    ///
    /// 第一人称：射线用真正的 3D 碰撞体，只有门/道具挂 BoxCollider，
    /// 墙与地板不挂碰撞体，所以不会挡住点击。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteractionManager : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("状态管理器。只用于读阶段与上报交互统计")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("实现 IPointerSource 的组件（LegacyPointerSource）")]
        [SerializeField]
        private MonoBehaviour pointerSourceBehaviour;

        [Tooltip("用于把屏幕坐标转成射线的第一人称相机")]
        [SerializeField]
        private Camera interactionCamera;

        [Tooltip("光标反馈。留空则不换光标形态")]
        [SerializeField]
        private CursorFeedback cursorFeedback;

        [Tooltip("界面管理器。用于在模态面板（阅读 / 机关盒）打开时收走手点击。留空则不做门控")]
        [SerializeField]
        private UIManager uiManager;

        [Tooltip("只在这些层上找交互物，避免命中背景与装饰")]
        [SerializeField]
        private LayerMask interactableLayerMask = ~0;

        [Tooltip("射线最长距离（米）。房间最大边长 16 米，留足余量")]
        [SerializeField]
        private float maxDistance = 60f;

        private IPointerSource pointer;
        private IInteractable hovered;

        /// <summary>当前悬停的交互物，没有则为 null。</summary>
        public IInteractable Hovered
        {
            get { return hovered; }
        }

        private void Awake()
        {
            pointer = pointerSourceBehaviour as IPointerSource;
            if (pointer == null)
            {
                Debug.LogError(
                    "[PaperCoffin] InteractionManager 未注入 IPointerSource（应指向 LegacyPointerSource），交互已禁用。",
                    this);
                enabled = false;
                return;
            }

            if (interactionCamera == null)
            {
                Debug.LogError("[PaperCoffin] InteractionManager 未注入相机，无法把鼠标坐标转成世界坐标，交互已禁用。", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            GameEvents.PhaseChanged += HandlePhaseChanged;
        }

        private void OnDisable()
        {
            GameEvents.PhaseChanged -= HandlePhaseChanged;
            ClearHover();
        }

        /// <summary>
        /// 校准期（界面 A）零输入：把自己整个关掉，采样 30 秒期间点击不会有任何反应。
        ///
        /// 注意这里刻意**不在 OnEnable 里读当前阶段**来同步状态：
        /// Awake/OnEnable 的执行顺序不保证，若先于 GameStateManager.Awake 读到默认值
        /// 会把自己误关且再也收不到后续事件。真正的启用依赖 GameStateManager.Start
        /// 发出的首次 PhaseChanged（一定晚于所有 OnEnable）。
        /// </summary>
        private void HandlePhaseChanged(Phase phase)
        {
            var shouldRun = phase == Phase.Playing;
            if (gameObject.activeSelf != shouldRun)
            {
                gameObject.SetActive(shouldRun);
            }
        }

        private void Update()
        {
            if (pointer == null || interactionCamera == null)
            {
                return;
            }

            // 纯脑机扫描模式（G-1 / E-4）：世界点击归 ScanInteractionController，关闭射线点击。
            if (GameModeSettings.ScanEnabled)
            {
                return;
            }

            // 热点定位模式：点击全部归定位器，绝不开门 / 开抽屉。
            if (PaperCoffin.Game.World.HotspotCalibrator.Active)
            {
                if (hovered != null)
                {
                    ClearHover();
                }

                return;
            }

            // 双保险：阶段不是游玩时不处理任何输入。
            if (stateManager != null && stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            // 模态面板（阅读 / 机关盒）打开时，手点击归面板：面板里的按钮自己处理，
            // 而面板之外的空白点击也不该顺手把旁边的门推开。
            // 同时清掉悬停态，免得画面里还留着一个高亮在被面板盖住的交互物上。
            if (uiManager != null && uiManager.IsModalOpen)
            {
                if (hovered != null)
                {
                    ClearHover();
                }

                return;
            }

            var ray = interactionCamera.ScreenPointToRay(pointer.ScreenPosition);
            RaycastHit hit;
            var hasHit = Physics.Raycast(ray, out hit, maxDistance, interactableLayerMask,
                QueryTriggerInteraction.Collide);

            var candidate = hasHit ? hit.collider.GetComponentInParent<IInteractable>() : null;
            if (candidate != null && !candidate.IsAvailable)
            {
                candidate = null;
            }

            SetHovered(candidate);

            if (hovered != null && pointer.LeftDownThisFrame)
            {
                hovered.Interact();

                if (stateManager != null)
                {
                    stateManager.NotifyInteraction(hovered.InteractionId);
                }
            }
        }

        private void SetHovered(IInteractable candidate)
        {
            if (!ReferenceEquals(hovered, candidate))
            {
                if (hovered != null)
                {
                    hovered.OnHoverExit();
                }

                hovered = candidate;

                if (hovered != null)
                {
                    hovered.OnHoverEnter();
                }

                UpdateCursor();
            }
        }

        private void ClearHover()
        {
            if (hovered != null)
            {
                hovered.OnHoverExit();
                hovered = null;
            }

            UpdateCursor();
        }

        private void UpdateCursor()
        {
            if (cursorFeedback == null)
            {
                return;
            }

            if (hovered == null)
            {
                cursorFeedback.SetState(CursorState.Default);
                return;
            }

            var provider = hovered as IHoverCursorProvider;
            cursorFeedback.SetState(provider != null ? provider.CursorState : CursorState.Interactable);
        }
    }
}
