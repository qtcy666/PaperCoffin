using PaperCoffin.Game.UI;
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
        Done
    }

    /// <summary>
    /// 电话事件（MMVP 5.5）：
    /// 首次进祠堂 10s → 中央走廊电话响（响铃中祠堂盒子锁 + 积温下降）→
    /// 玩家到中央走廊接听 → 纸灵从书房方向走进来 → 强制教学对峙（1 分区、禁蜡烛）→
    /// 对峙结束电话下出现骷髅头 → 跳脸 → 骷髅变骨粉 → 纸灵解锁全图。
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

        [SerializeField]
        private float skullRevealDelay = 1.2f;

        /// <summary>当前阶段。</summary>
        public PhoneStage Stage { get; private set; }

        private float timer;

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
        }

        private void OnDestroy()
        {
            if (standoffController != null)
            {
                standoffController.Finished -= HandleStandoffFinished;
            }

            GameEvents.RoomChanged -= HandleRoomChanged;
        }

        private void Update()
        {
            if (stateManager == null || stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            Tick(Time.deltaTime);
        }

        /// <summary>推进事件计时。Update 自动调用；测试可手动驱动。</summary>
        public void Tick(float dt)
        {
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

                case PhoneStage.SkullRevealed:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        TransmuteSkullToAsh();
                    }

                    break;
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

            // 胜或败流程都继续（失败已付出心气代价，不卡主线）：电话下出现骷髅头。
            Stage = PhoneStage.SkullRevealed;
            timer = skullRevealDelay;
            if (skullVisual != null)
            {
                skullVisual.SetActive(true);
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice("电话下方的地上，多了一颗骷髅头。");
            }
        }

        private void TransmuteSkullToAsh()
        {
            // 跳脸期间骷髅头被换成骨粉（演出占位由文本承担，终稿换全屏跳脸）。
            if (skullVisual != null)
            {
                skullVisual.SetActive(false);
            }

            stateManager.AddItem("bone_ash", 1);
            stateManager.SetFlag("ghost_released");
            Stage = PhoneStage.Done;

            if (uiManager != null)
            {
                uiManager.ShowNotice("骷髅头在你眼前碎成了粉。有什么东西，从关着它的房间里出来了。");
            }
        }
    }
}
