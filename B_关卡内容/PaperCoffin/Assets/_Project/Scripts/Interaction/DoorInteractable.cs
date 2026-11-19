using System;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using PaperCoffin.Game.Audio;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 门。三分支行为：
    /// <list type="bullet">
    /// <item>可通行：直接过去</item>
    /// <item>上锁：无钥匙则门旁飘出「缺：XXX」，有钥匙则自动开门并通行</item>
    /// <item>封死：门旁飘出「红纸封死，撕不开」（大门 D14；闭睛结局拿到大门钥匙后可出宅，C-7）</item>
    /// </list>
    ///
    /// 本组件是「一侧热区」。一扇门的两端各挂一个同 <c>door</c> 引用的实例，
    /// 目标房间由「玩家当前所在的那一端」反推，因此与生成器造 14 还是 28 个热区无关。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorInteractable : MonoBehaviour, IInteractable, IHoverCursorProvider
    {
        [Header("注入")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("这扇门的定义")]
        [SerializeField]
        private DoorDefinition door;

        [Tooltip("锁门提示飘字。不属于任何区域根，切区域时不被连带禁用")]
        [SerializeField]
        private WorldHintLabel hintLabel;

        [Tooltip("飘字位置锚点。留空则用本物体位置")]
        [SerializeField]
        private Transform hintAnchor;

        [Tooltip("悬停高亮（可选）")]
        [SerializeField]
        private HoverHighlight highlight;

        [Tooltip("开启确认框（confirmOpen 的门需要）。留空则跳过确认直接开")]
        [SerializeField]
        private UIManager uiManager;

        /// <summary>门的 id。</summary>
        public string InteractionId
        {
            get { return door != null ? door.doorId : name; }
        }

        /// <summary>玩家必须正好站在这扇门的某一端才可交互。</summary>
        public bool IsAvailable
        {
            get { return door != null && stateManager != null && stateManager.State != null && ResolveTargetRoom() != null; }
        }

        /// <summary>光标形态：按锁类型给出。</summary>
        public CursorState CursorState
        {
            get
            {
                // 属性名与枚举名同名，必须全限定，否则这里解析到的是属性自身。
                if (door == null || stateManager == null)
                {
                    return PaperCoffin.Game.Interaction.CursorState.Interactable;
                }

                if (door.lockKind == LockKind.Sealed)
                {
                    // C-7：拿到大门钥匙的封死门 = 可出宅，光标给可交互形态。
                    if (stateManager.HasItem("key_gate"))
                    {
                        return PaperCoffin.Game.Interaction.CursorState.Interactable;
                    }

                    return PaperCoffin.Game.Interaction.CursorState.Sealed;
                }

                if (door.lockKind == LockKind.Key && !stateManager.HasKey(door.requiredItemId))
                {
                    return PaperCoffin.Game.Interaction.CursorState.Locked;
                }

                return PaperCoffin.Game.Interaction.CursorState.Interactable;
            }
        }

        /// <summary>执行交互。</summary>
        public void Interact()
        {
            if (door == null || stateManager == null || stateManager.State == null)
            {
                return;
            }

            var target = ResolveTargetRoom();
            if (target == null)
            {
                Debug.LogError("[PaperCoffin] 门 " + door.doorId + " 与当前所在区域不匹配，无法通行。", this);
                return;
            }

            // MMVP 边界：未开放区对玩家不可交互（纸灵可通行）。
            if (door.sealedForPlayer)
            {
                ShowHint("这里过不去");
                HorrorSfxDirector.PlayDoorBlocked();
                return;
            }

            // 钥匙门禁统一前置校验（用户反馈：没拿到中堂钥匙仍然能打开中堂门）。
            // 之前只在 LockKind.Key 的分支内检查一次，而「禁忌之门」走的是异步确认框：
            // 回调在若干帧之后才执行，期间状态可能已变化；同时数据一旦把 lockKind 配成 None，
            // 门禁会被整个绕过。这里按「门定义了必需钥匙」直接判定，不依赖 lockKind。
            if (RequiresKey() && !stateManager.HasKey(door.requiredItemId))
            {
                ShowHint("缺：" + ResolveRequiredItemName());
                HorrorSfxDirector.PlayDoorBlocked();
                return;
            }

            switch (door.lockKind)
            {
                case LockKind.None:
                    PassThrough(target);
                    break;

                case LockKind.Key:
                    if (!stateManager.HasKey(door.requiredItemId))
                    {
                        ShowHint("缺：" + ResolveRequiredItemName());
                        HorrorSfxDirector.PlayDoorBlocked();
                        return;
                    }

                    // 禁忌之门（中堂 D06）：先弹开启确认，确认后才开锁通行并降基态积温。
                    if (door.confirmOpen && uiManager != null
                        && !stateManager.HasFlag("confirm_open_" + door.doorId))
                    {
                        var targetRoom = target;
                        uiManager.OpenConfirm("打开禁忌之门，纸灵将嗔怒无常——而且你的心气将更难回复（基态积温永久下降一阶）。是否开启？", delegate
                        {
                            // 确认框是异步的：真正放行的这一刻必须重新验钥匙，
                            // 否则「打开框 → 期间钥匙被消耗 / 回档 → 点确定」会凭空开门。
                            if (RequiresKey() && !stateManager.HasKey(door.requiredItemId))
                            {
                                ShowHint("缺：" + ResolveRequiredItemName());
                                HorrorSfxDirector.PlayDoorBlocked();
                                return;
                            }

                            stateManager.SetFlag("confirm_open_" + door.doorId);
                            if (door.dropsWarmthBaseline)
                            {
                                GameEvents.RaiseHallConfirmed();
                            }

                            stateManager.SetDoorOpen(door.doorId, true);
                            PassThrough(targetRoom);
                        });
                        return;
                    }

                    // 有钥匙：自动开门并通行。
                    stateManager.SetDoorOpen(door.doorId, true);
                    PassThrough(target);
                    break;

                case LockKind.Sealed:
                    // C-7（按剧本）：闭睛结局拿到「大门钥匙」后，红纸封死的大门可以出宅（D14）。
                    if (stateManager.HasItem("key_gate"))
                    {
                        stateManager.SetDoorOpen(door.doorId, true);
                        PassThrough(target);
                        break;
                    }

                    ShowHint("红纸封死，撕不开");
                    HorrorSfxDirector.PlayDoorBlocked();
                    break;

                default:
                    Debug.LogError("[PaperCoffin] 门 " + door.doorId + " 的 lockKind 取值非法：" + (int)door.lockKind, this);
                    break;
            }
        }

        /// <summary>指针进入。</summary>
        public void OnHoverEnter()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(true);
            }
        }

        /// <summary>指针离开。</summary>
        public void OnHoverExit()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(false);
            }
        }

        /// <summary>按当前所在区域反推门的另一端。玩家不在任何一端时返回 null。</summary>
        private RoomDefinition ResolveTargetRoom()
        {
            var state = stateManager != null ? stateManager.State : null;
            var currentRoomId = state != null ? state.currentRoomId : null;

            if (string.IsNullOrEmpty(currentRoomId) || door == null)
            {
                return null;
            }

            if (door.roomA != null && string.Equals(door.roomA.roomId, currentRoomId, StringComparison.Ordinal))
            {
                return door.roomB;
            }

            if (door.roomB != null && string.Equals(door.roomB.roomId, currentRoomId, StringComparison.Ordinal))
            {
                return door.roomA;
            }

            return null;
        }

        /// <summary>通行。状态改动交给 <see cref="GameStateManager"/>，表现交给 RoomPresenter。</summary>
        private void PassThrough(RoomDefinition target)
        {
            if (target == null)
            {
                return;
            }

            HorrorSfxDirector.PlayDoorCreak();
            stateManager.MoveTo(target.roomId, door.doorId);
        }

        /// <summary>
        /// 这扇门是否要求钥匙。以「是否配置了 requiredItemId」为准，
        /// 而不是只看 lockKind —— 数据配错时也不能绕过门禁。
        /// </summary>
        private bool RequiresKey()
        {
            return door != null
                   && !string.IsNullOrEmpty(door.requiredItemId)
                   && (door.lockKind == LockKind.Key || door.confirmOpen);
        }

        /// <summary>门禁需求物的显示名，取不到时回落到 id，保证提示不为空。</summary>
        private string ResolveRequiredItemName()
        {
            if (door == null || string.IsNullOrEmpty(door.requiredItemId))
            {
                return "钥匙";
            }

            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(door.requiredItemId) : null;

            if (item != null && !string.IsNullOrEmpty(item.displayName))
            {
                return item.displayName;
            }

            return door.requiredItemId;
        }

        private void ShowHint(string message)
        {
            if (hintLabel == null)
            {
                Debug.LogWarning("[PaperCoffin] 门 " + (door != null ? door.doorId : name) + " 未绑定飘字，提示「" + message + "」未显示。", this);
                return;
            }

            hintLabel.Show(message, hintAnchor != null ? hintAnchor.position : transform.position);
        }
    }
}
