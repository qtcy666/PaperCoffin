using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 全局「剧情 / 模态静止」的唯一真源（用户反馈 #1 / #8）。
    ///
    /// 只要屏幕下方正在显示剧情文字（含排队中的下一句），或任意模态面板
    /// （背包 / 机关盒 / 看书 / 天平 / 结局选择等）打开，整个游戏世界就完全静止：
    /// 纸灵不游荡、香不燃尽、电话与心气倒计时不走；热点与四芒星隐藏且不可点击。
    ///
    /// 设计取舍：
    /// ① 不使用 <c>Time.timeScale = 0</c>。字幕、面板淡入淡出、祖籍书剧情、
    ///    跳脸演出乃至四芒星都用 <c>unscaledDeltaTime</c>，timeScale 归零会连
    ///    这些「剧情自己要播的东西」一起冻住，反而卡死流程。
    /// ② 只 gate 各玩法管理器自己的 <c>Update()</c>，公开 <c>Tick(float dt)</c>
    ///    保持原样 —— PlayMode 测试大量手动驱动 Tick，不受暂停影响。
    /// ③ <c>Application.isBatchMode</c> 下不启用（测试环境没有自举字幕层与界面演出），
    ///    但保留 <see cref="Simulated"/> 供测试显式验证暂停门控。
    /// </summary>
    public static class GamePauseContext
    {
        /// <summary>测试钩子：置 true 可强制进入静止态，验证各 Update 门控。</summary>
        public static bool Simulated { get; set; }

        private static bool scaleSequenceHold;

        /// <summary>
        /// #6：天平正确组合后的「置换演出锁」。命中答案起画面完全不可控制，
        /// 直到置换产物的物品提示出现才由 <c>ScalePanel</c> 释放。
        /// 与剧情 / 模态暂停共用同一套 gate，但它是**强制**的：
        /// 即使面板已经关闭、字幕队列已空，也不会提前恢复控制。
        /// </summary>
        public static bool ScaleSequenceHold
        {
            get { return scaleSequenceHold; }
        }

        public static void HoldForScaleSequence()
        {
            scaleSequenceHold = true;
        }

        public static void ReleaseScaleSequence()
        {
            scaleSequenceHold = false;
        }

        /// <summary>场景复位 / 测试清理：一次性清掉全部强制锁。</summary>
        public static void ResetAll()
        {
            Simulated = false;
            scaleSequenceHold = false;
        }

        /// <summary>当前是否处于剧情 / 模态静止。</summary>
        public static bool IsPaused
        {
            get
            {
                if (Simulated)
                {
                    return true;
                }

                // 置换演出锁必须放在 batchmode 短路之前，否则测试环境里锁形同虚设。
                if (scaleSequenceHold)
                {
                    return true;
                }

                // 批处理（流水线 / PlayMode 测试）里没有字幕层运行，也没有真实的界面演出，
                // 直接放行，保证既有回归基线不受影响。
                if (Application.isBatchMode)
                {
                    return false;
                }

                // 所有屏幕下方剧情文字都算「剧情中」，不只是开场硬性剧情。
                if (StoryNarrator.HasPendingLines || StoryNarrator.HotspotsLocked)
                {
                    return true;
                }

                var ui = UIManager.Active;
                return ui != null && ui.IsModalOpen;
            }
        }

        /// <summary>剧情文字是否正在显示（供 UI 层做避让 / 隐藏）。</summary>
        public static bool IsNarrating
        {
            get { return !Application.isBatchMode && StoryNarrator.HasPendingLines; }
        }
    }
}
