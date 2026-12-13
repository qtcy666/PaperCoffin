using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 跨场景的会话时钟与校准基线。
    ///
    /// 校准（<c>Calibration.unity</c>）与府邸（<c>Mansion.unity</c>）是两个场景，
    /// 校准结果必须活着走到府邸里：否则界面 C 的「总时长」只能从进府邸开始算，
    /// 少掉的正是玩家最紧张的那 30 秒。
    ///
    /// 用静态类而不是 <c>DontDestroyOnLoad</c> 常驻物体：这里只有几个数值，
    /// 没有生命周期需求，也不会在场景切换时留下悬空引用。
    /// </summary>
    public static class SessionClock
    {
        /// <summary>未校准过的基线哨兵值（正常基线一定在 0-100）。</summary>
        public const float EmptyBaseline = -1f;

        /// <summary>会话开始时刻（<c>Time.realtimeSinceStartup</c> 口径）。</summary>
        public static float StartTime { get; private set; }

        /// <summary>校准得到的静息基线（压力 0-100）。</summary>
        public static float BaselineStress { get; private set; }

        /// <summary>是否已经落过基线。</summary>
        public static bool HasBaseline { get; private set; }

        /// <summary>会话已进行的秒数（含校准阶段）。</summary>
        public static float ElapsedSeconds
        {
            get { return Mathf.Max(0f, Time.realtimeSinceStartup - StartTime); }
        }

        /// <summary>开始一次新会话。校准界面进入采样时调用。</summary>
        public static void Begin()
        {
            StartTime = Time.realtimeSinceStartup;
            BaselineStress = EmptyBaseline;
            HasBaseline = false;
            // 新会话不能沿用上一局的个体恐惧档案（阈值是个人 + 当次佩戴状态相关的）。
            FearBaselineProfile.Clear();
        }

        /// <summary>落下静息基线。校准通过时调用。</summary>
        public static void SetBaseline(float stress)
        {
            BaselineStress = Mathf.Clamp(stress, 0f, 100f);
            HasBaseline = true;
        }
    }
}
