using System.Collections.Generic;
using PaperCoffin.EEG;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 会话统计采集器。挂在府邸场景的 <c>[Managers]</c> 下，全程静默记录。
    ///
    /// 铁律：界面 C 的数字必须来自这里，**不虚构、不估算**。
    /// 实现要点是「按时间加权积分」而不是「每帧平均」——
    /// 后者在帧率波动时会把平均值拉偏，而长会话里帧率一定会波动。
    ///
    /// 只依赖 <see cref="StressDirector"/> 与 <see cref="GameStateManager"/>，
    /// 不认识的组件通过 <see cref="NotifyAmbientChange"/> 主动上报。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionRecorder : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("压力来源。缺省时脚本停用（不猜、不补）")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("游戏状态。区域序列从它读")]
        [SerializeField]
        private GameStateManager stateManager;

        private float sumStressSeconds;
        private float sampledSeconds;
        private float peakStress;
        private float peakTimeSeconds;
        private int ambientChangeCount;

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] SessionRecorder 未注入 StressDirector，统计关闭。", this);
                enabled = false;
                return;
            }

            if (stateManager == null)
            {
                Debug.LogWarning("[PaperCoffin] SessionRecorder 未注入 GameStateManager，区域序列将为空。", this);
            }
        }

        private void Update()
        {
            // 用 unscaledDeltaTime：结束画面把 timeScale 降下来之后，统计仍要如实推进。
            var dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            var stress = stressDirector.Stress;
            sumStressSeconds += stress * dt;
            sampledSeconds += dt;

            if (stress > peakStress)
            {
                peakStress = stress;
                peakTimeSeconds = SessionClock.ElapsedSeconds;
            }
        }

        /// <summary>供 <c>AmbientController</c> 上报一次环境变化（强度跨过阈值算一次）。</summary>
        public void NotifyAmbientChange()
        {
            ambientChangeCount++;
        }

        /// <summary>当前平均压力（0-100）。没有采样到就是 0，不猜。</summary>
        public float AverageStress
        {
            get { return sampledSeconds > 0.01f ? sumStressSeconds / sampledSeconds : 0f; }
        }

        /// <summary>打包成界面 C 用的摘要。每次调用都按当前数据现算。</summary>
        public SessionSummary BuildSummary()
        {
            var summary = new SessionSummary();
            summary.totalDurationSeconds = SessionClock.ElapsedSeconds;
            summary.averageStress = Mathf.Clamp01(AverageStress * 0.01f);
            summary.peakStress = Mathf.Clamp01(peakStress * 0.01f);
            summary.peakStressTimeSeconds = peakTimeSeconds;
            summary.ambientChangeCount = ambientChangeCount;
            summary.roomSequence = BuildRoomSequence();
            return summary;
        }

        private string[] BuildRoomSequence()
        {
            if (stateManager == null || stateManager.State == null)
            {
                return new string[0];
            }

            var visited = stateManager.State.visitedRooms;
            if (visited == null || visited.Count == 0)
            {
                return new string[0];
            }

            // 防御性去重：同一区域连续出现两次对摘要没有意义（正常路径不会发生）。
            var result = new List<string>(visited.Count);
            for (var i = 0; i < visited.Count; i++)
            {
                var id = visited[i];
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                if (result.Count > 0 && string.Equals(result[result.Count - 1], id, System.StringComparison.Ordinal))
                {
                    continue;
                }

                result.Add(id);
            }

            return result.ToArray();
        }
    }
}
