using PaperCoffin.Game.UI;
using PaperCoffin.Game.Audio;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>电话事件阶段。</summary>
    public enum PhoneStage
    {
        Idle,
        WaitingToRing,
        Ringing,
        Approach,
        Standoff,
        SkullRevealed,
        BoneAshReady,
        Done
    }

    /// <summary>
    /// 电话事件（MMVP 5.5）：
    /// 首次进祠堂 10s → 中央走廊电话响（响铃中祠堂盒子锁 + 积温下降）→
    /// 玩家到中央走廊接听 → 纸灵从书房方向走进来 → 强制教学对峙（1 分区、禁蜡烛）→
    /// 对峙结束电话下出现骷髅头 → **玩家点击骷髅头**先触发跳脸，
    /// 跳脸遮挡期间把骷髅头替换成骨粉 → **玩家再点击骨粉**才收集入包 → 纸灵解锁全图。
    ///
    /// 骷髅头不再随时间自动变骨粉，骨粉也不再自动进背包；两次都是玩家的主动操作。
    /// 本类只负责状态与结算，画面表现（正式贴图、跳脸遮罩）由 <see cref="SkullAshSequence"/> 承担。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PhoneEventController : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private StandoffController standoffController;

        [SerializeField]
        private GhostDirector ghostDirector;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private GameObject skullVisual;

        [Header("配置")]
        [SerializeField]
        private string triggerRoomId = "ancestral_hall";

        [SerializeField]
        private string phoneRoomId = "central_corridor";

        [SerializeField]
        private string ghostComeFromRoomId = "study";

        [SerializeField]
        private float ringDelay = 10f;

        [SerializeField]
        private float approachSeconds = 2.5f;

        [Tooltip("跳脸遮挡时长。遮挡期间完成骷髅→骨粉的替换，玩家看不到穿帮")]
        [SerializeField]
        private float jumpscareSeconds = 0.7f;

        /// <summary>当前阶段。</summary>
        public PhoneStage Stage { get; private set; }

        /// <summary>跳脸遮罩是否生效（表现层据此遮屏，同时冻结两次点击）。</summary>
        public bool JumpscareActive { get; private set; }

        private float timer;
        private float jumpscareRemain;

        public void Bind(GameStateManager gsm, StandoffController standoff, GhostDirector ghost,
            GameObject skull = null)
        {
            stateManager = gsm;
            standoffController = standoff;
            ghostDirector = ghost;
            if (skull != null)
            {
                skullVisual = skull;
            }
        }

        private void Awake()
        {
            if (skullVisual != null)
            {
                skullVisual.SetActive(false);
            }

            if (standoffController != null)
            {
                standoffController.Finished += HandleStandoffFinished;
            }

            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.SaveLoaded += SyncFromState;
        }

        private void OnDestroy()
        {
            if (standoffController != null)
            {
                standoffController.Finished -= HandleStandoffFinished;
            }

            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.SaveLoaded -= SyncFromState;
        }

        private void Start()
        {
            // 死亡回档 / 读档后 flags 会回滚，阶段也要跟着回滚，避免卡在「已收骨粉」。
            SyncFromState();
        }

        private void Update()
        {
            if (stateManager == null || stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            // #1 / #8：剧情 / 模态期间电话响铃、接听后逼近、跳脸等倒计时全部暂停。
            if (GamePauseContext.IsPaused)
            {
                return;
            }

            Tick(Time.deltaTime);
        }

        /// <summary>推进事件计时。Update 自动调用；测试可手动驱动。</summary>
        public void Tick(float dt)
        {
            if (jumpscareRemain > 0f)
            {
                jumpscareRemain -= dt;
                if (jumpscareRemain <= 0f)
                {
                    jumpscareRemain = 0f;
                    JumpscareActive = false;
                }
            }

            switch (Stage)
            {
                case PhoneStage.WaitingToRing:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        StartRinging();
                    }

                    break;

                case PhoneStage.Approach:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        // 纸灵走进中央走廊 → 强制教学对峙。
                        if (ghostDirector != null)
                        {
                            ghostDirector.MoveTo(phoneRoomId);
                        }

                        standoffController.BeginStandoff(phoneRoomId, true);
                        Stage = PhoneStage.Standoff;
                    }

                    break;

                // SkullRevealed / BoneAshReady 不再随时间推进：
                // 必须等玩家点骷髅头、再点骨粉，Tick 既不自动换物也不自动发道具。
            }
        }

        /// <summary>
        /// 玩家点击骷髅头。先起跳脸；在同一帧就把状态切到「骨粉待收集」，
        /// 表现层会在遮罩盖住画面的那一帧把贴图换成骨粉，实现「遮挡期间替换」。
        /// 这里绝不 AddItem。
        /// </summary>
        public bool ClickSkull()
        {
            if (Stage != PhoneStage.SkullRevealed || JumpscareActive)
            {
                return false;
            }

            JumpscareActive = true;
            jumpscareRemain = jumpscareSeconds;
            Stage = PhoneStage.BoneAshReady;
            if (stateManager != null)
            {
                stateManager.SetFlag("bone_ash_ready");
            }

            return true;
        }

        /// <summary>玩家点击骨粉：这一刻才真正收集入包并解锁全图。</summary>
        public bool CollectBoneAsh()
        {
            if (Stage != PhoneStage.BoneAshReady || JumpscareActive || stateManager == null)
            {
                return false;
            }

            if (!stateManager.AddItem("bone_ash", 1))
            {
                if (uiManager != null)
                {
                    uiManager.ShowNotice("无法拾取。");
                }

                return false;
            }

            stateManager.SetFlag("ghost_released");
            Stage = PhoneStage.Done;
            if (skullVisual != null)
            {
                skullVisual.SetActive(false);
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice("骷髅头在你眼前碎成了粉。有什么东西，从关着它的房间里出来了。");
            }

            return true;
        }

        /// <summary>按持久化状态恢复阶段（读档 / 死亡回档后不会卡流程）。</summary>
        private void SyncFromState()
        {
            if (stateManager == null || stateManager.State == null)
            {
                return;
            }

            if (stateManager.HasItem("bone_ash") || stateManager.HasFlag("ghost_released"))
            {
                Stage = PhoneStage.Done;
                JumpscareActive = false;
                jumpscareRemain = 0f;
                if (skullVisual != null)
                {
                    skullVisual.SetActive(false);
                }

                return;
            }

            if (stateManager.HasFlag("bone_ash_ready"))
            {
                Stage = PhoneStage.BoneAshReady;
                JumpscareActive = false;
                jumpscareRemain = 0f;
                return;
            }

            if (Stage == PhoneStage.Idle && stateManager.HasFlag("phone_answered"))
            {
                Stage = PhoneStage.SkullRevealed;
            }
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            if (Stage != PhoneStage.Idle || toRoomId != triggerRoomId
                || stateManager == null || stateManager.HasFlag("phone_answered"))
            {
                return;
            }

            Stage = PhoneStage.WaitingToRing;
            timer = ringDelay;
        }

        private void StartRinging()
        {
            Stage = PhoneStage.Ringing;
            stateManager.SetFlag("phone_ringing");
            GameEvents.RaisePhoneRingStarted();
            if (uiManager != null)
            {
                uiManager.ShowNotice("中央走廊的电话响了。铃声里，像有什么在很低地吼。");
            }
        }

        /// <summary>接听电话（中央走廊电话交互物调用）。</summary>
        public void AnswerPhone()
        {
            if (Stage != PhoneStage.Ringing)
            {
                if (Stage == PhoneStage.Idle || Stage == PhoneStage.WaitingToRing)
                {
                    if (uiManager != null)
                    {
                        uiManager.ShowNotice("电话安静得反常。");
                    }
                }

                return;
            }

            Stage = PhoneStage.Approach;
            timer = approachSeconds;
            stateManager.ClearFlag("phone_ringing");
            GameEvents.RaisePhoneRingStopped();
            stateManager.SetFlag("phone_answered");

            // 纸灵从书房方向缓缓走来（不是「出现」，是「走进来」）。
            if (ghostDirector != null)
            {
                ghostDirector.MoveTo(ghostComeFromRoomId);
                HorrorSfxDirector.PlayPhoneApproach();
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice("你接起电话。听筒里没有声音，可走廊那头，有什么正慢慢走过来。");
            }
        }

        private void HandleStandoffFinished(StandoffOutcome outcome)
        {
            if (Stage != PhoneStage.Standoff)
            {
                return;
            }

            // 胜或败流程都继续（失败已付出心气代价，不卡主线）：电话下出现骷髅头，
            // 之后完全交给玩家点击，不再有任何自动倒计时。
            Stage = PhoneStage.SkullRevealed;
            Debug.Log("[PaperCoffin] SKULL_REVEAL=OK outcome=" + outcome
                      + " 首次对峙结束后无条件出现骷髅头（胜/败一致）。");
            // 旧的「骷髅头」3D 占位色块不再出场：它就是贴图缺失的那一块，
            // 若与正式贴图同时显示会出现两个骷髅头。正式 item_skull / item_bone_dust
            // 贴图、跳脸遮罩与两次点击统一由 SkullAshSequence 在 HUD 层承担。
            if (skullVisual != null)
            {
                skullVisual.SetActive(false);
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice("电话下方的地上，多了一颗骷髅头。");
            }
        }
    }
}
