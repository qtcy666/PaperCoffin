using System.Collections;
using System.Collections.Generic;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 中堂仪式台（MMVP 5.8）：红纸 + 蜡烛 + 骨粉 + 毛笔四件齐全才能举行仪式。
    /// 缺件提示「好像还少了点东西」（F-5：附还缺明细）；
    /// 齐备 → F-4（按剧本）先播「撞门 → 门碎 → 掷蜡烛 → 金锁 → 血泪」分镜，再开结局二选一。
    /// 圆睛 → 立即结束画面（替身结局）；
    /// 闭睛 → C-7（按剧本）获得「大门钥匙」，去大门撕开封印出宅后才进结束画面。
    /// endingId 经 GameEvents.EndingChosen 全局可订阅。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RitualInteractable : MonoBehaviour, IInteractable
    {
        private static readonly string[] RequiredItems = { "red_paper", "candle", "bone_ash", "brush" };

        /// <summary>仪式完成标志（与 CompleteRitual 共用，避免各处硬编码 "ritual_done"）。</summary>
        public const string RitualDoneFlag = "ritual_done";

        /// <summary>
        /// 仪式必需的四件材料（只读视图）。
        ///
        /// 对外暴露的唯一目的是让编辑器期的「通关链校验」与这里共用同一份清单：
        /// 如果校验器自己再抄一份 id，改动时必然漏改，校验就会变成"永远通过"的假保险。
        /// </summary>
        public static IReadOnlyList<string> RequiredItemIds
        {
            get { return RequiredItems; }
        }

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private SessionRecorder sessionRecorder;

        [SerializeField]
        private HoverHighlight highlight;

        public string InteractionId
        {
            get { return "ritual_site"; }
        }

        public bool IsAvailable
        {
            get { return stateManager != null && !stateManager.HasFlag("ritual_done"); }
        }

        public void Interact()
        {
            if (stateManager == null || uiManager == null)
            {
                return;
            }

            if (stateManager.HasFlag("ritual_done"))
            {
                uiManager.ShowNotice("仪式已经完成。");
                return;
            }

            var missing = GetMissingItems();
            if (missing.Count > 0)
            {
                // F-5（按剧本 + 告诉玩家还缺什么）：保留「好像还少了点东西」+ 明细。
                uiManager.ShowNotice("好像还少了点东西（还缺：" + string.Join("、", missing.ToArray()) + "）。");
                return;
            }

            // F-4（按剧本）：材料齐备先播高潮分镜（撞门 → 门碎 → 掷蜡烛 → 金锁 → 血泪），再开抉择。
            if (climaxPlaying)
            {
                return;
            }

            StartCoroutine(PlayClimaxThenChoose());
        }

        /// <summary>高潮分镜播放中（测试用）：避免分镜期间重复触发。</summary>
        public bool ClimaxPlaying
        {
            get { return climaxPlaying; }
        }

        private bool climaxPlaying;

        /// <summary>
        /// F-4（按剧本 s8_4）：六句高潮分镜走完再弹结局选择。
        /// 分镜期间字幕层持续显示（StoryNarrator），怪吼用程序合成音点缀两声。
        /// 协程可能因切房间（组件被禁用）而中断——队列未清空时重触发只等待、不重复入队。
        /// </summary>
        private IEnumerator PlayClimaxThenChoose()
        {
            climaxPlaying = true;
            if (!StoryNarrator.HasPendingLines)
            {
                StoryNarrator.Enqueue("骨粉、红纸、蜡烛、毛笔——都齐了。阵眼处，血色符号开始微微发烫。");
                StoryNarrator.Enqueue("放好物品，正要用蜡烛点火——屋外突然传来一声极近的吼叫。你先扑过去关门，门闩刚刚落下，身后火苗已经舔上蜡烛。", "我");
                StoryNarrator.Enqueue("纸灵在撞门。一下，两下——门板上的裂痕在扩大。仪式还没有进行完。", "我");
                HorrorSfxDirector.PlayRitualBeat();
                ProceduralSfx.PlayGrowl(0.9f);
                StoryNarrator.Enqueue("「轰——」门碎了。纸灵闯进来，红纸翻涌如浪，房间摇摇欲坠。");
                HorrorSfxDirector.PlayRitualBeat();
                ProceduralSfx.PlayGrowl(1.0f);
                StoryNarrator.Enqueue("纸灵抓住你的手腕，红纸勒出细细的血痕。它喉咙里滚出半截人声——「……还……我……」「……点睛……」", "我");
                StoryNarrator.Enqueue("千钧一发，你把手中的蜡烛掷向纸灵。火光在它身上炸开——同一刻，一道金色的锁从血色符号中腾起，牢牢锁住了它。", "我");
                StoryNarrator.Enqueue("你捡起毛笔，一步步走到纸灵面前。正要下笔——它半张纸脸，流下了一行血色的眼泪。", "我");
            }

            // 等分镜播完（队列清空）再开抉择，避免选择框打断演出。
            while (StoryNarrator.HasPendingLines)
            {
                yield return null;
            }

            climaxPlaying = false;
            uiManager.OpenEndingChoice(CompleteRitual);
        }

        private void OnDisable()
        {
            // 切房间禁用本组件时分镜协程会被中断；复位标记，回来重触发时只继续等待、不卡死。
            climaxPlaying = false;
        }

        /// <summary>还缺哪些仪式材料（全部齐备时为空）。</summary>
        public List<string> GetMissingItems()
        {
            var missing = new List<string>();
            if (stateManager == null)
            {
                return missing;
            }

            foreach (var itemId in RequiredItems)
            {
                if (!stateManager.HasItem(itemId))
                {
                    missing.Add(NameOf(itemId));
                }
            }

            return missing;
        }

        /// <summary>
        /// 选定结局：消耗四件材料、记录结局。
        /// 圆睛（circular）→ 替身结局，直接进结束画面；
        /// 闭睛（closed）→ C-7（按剧本）获得「大门钥匙」，去大门撕开封印出宅后才进结束画面（F-2）。
        /// </summary>
        public void CompleteRitual(string endingId)
        {
            foreach (var itemId in RequiredItems)
            {
                stateManager.TryConsumeItem(itemId, 1);
            }

            stateManager.SetFlag("ritual_done");
            GameEvents.RaiseEndingChosen(endingId);

            if (string.Equals(endingId, "closed", System.StringComparison.Ordinal))
            {
                // C-7 / F-2：闭睛结局的收尾 = 拿大门钥匙出宅。仪式台不再直接结束会话。
                // 核心状态变更（发放钥匙）不依赖 uiManager，保证无 UI 注入的测试 / 边缘路径也正确。
                stateManager.AddItem("key_gate", 1);
                if (uiManager != null)
                {
                    uiManager.ShowNotice("拾取：大门钥匙");
                    StoryNarrator.Enqueue("火光熄了。不知何时，脚边多了一把冰凉的铁钥匙——该走了。");
                }

                return;
            }

            // 圆睛 → 结局·替身：仪式台直接收束（文案按 endingId 由结束画面选择）。
            if (uiManager == null)
            {
                return;
            }

            if (sessionRecorder != null)
            {
                uiManager.ShowEnding(sessionRecorder.BuildSummary(), endingId);
            }
            else
            {
                // 没有会话统计时仍然收束，只是摘要为空。
                uiManager.ShowEnding(default(SessionSummary), endingId);
            }
        }

        private string NameOf(string itemId)
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            var item = layout != null ? layout.FindItem(itemId) : null;
            return item != null ? item.displayName : itemId;
        }

        public void OnHoverEnter()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(true);
            }
        }

        public void OnHoverExit()
        {
            if (highlight != null)
            {
                highlight.SetHighlighted(false);
            }
        }
    }
}
