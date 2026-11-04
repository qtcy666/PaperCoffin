using PaperCoffin.EEG;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 B｜音频状态标签（左下角）：<c>[ Audio: Whispers (Active) ]</c>。
    ///
    /// 骨架期还没有音频系统，所以这里的 Active 表示的是
    /// 「若音频层已接线，耳语层此刻应当正在播放」——判据与状态标签同源（压力阈值，带滞回），
    /// 保证画面上的两处提示不会互相矛盾。
    /// 音频阶段接入后，只需把 <see cref="isActive"/> 的来源换成真实的音频层状态，其余不动。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioStatusLabel : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [SerializeField]
        private TMP_Text label;

        [Header("阈值（带滞回）")]
        [Tooltip("压力到达这里视为耳语层活跃")]
        [SerializeField]
        private float activeEnter = 50f;

        [Tooltip("压力回落到这里视为耳语层安静")]
        [SerializeField]
        private float activeExit = 35f;

        [Header("表现")]
        [SerializeField]
        private Color idleColor = new Color(0.55f, 0.55f, 0.55f, 1f);

        [SerializeField]
        private Color activeColor = new Color(0.80f, 0.78f, 0.72f, 1f);

        [SerializeField]
        private float colorLerpSpeed = 5f;

        private const string IdleText = "[ Audio: Whispers (Idle) ]";
        private const string ActiveText = "[ Audio: Whispers (Active) ]";

        private bool isActive;
        private float blend;

        /// <summary>当前是否活跃。</summary>
        public bool IsActive
        {
            get { return isActive; }
        }

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] AudioStatusLabel 未注入 StressDirector，标签关闭。", this);
                enabled = false;
                return;
            }

            if (label == null)
            {
                Debug.LogError("[PaperCoffin] AudioStatusLabel 未注入 TMP_Text，标签关闭。", this);
                enabled = false;
                return;
            }

            label.text = IdleText;
            label.color = idleColor;
        }

        private void Update()
        {
            var stress = stressDirector.Stress;

            if (!isActive && stress >= activeEnter)
            {
                isActive = true;
            }
            else if (isActive && stress <= activeExit)
            {
                isActive = false;
            }

            var target = isActive ? ActiveText : IdleText;
            if (!string.Equals(label.text, target, System.StringComparison.Ordinal))
            {
                label.text = target;
            }

            blend = Mathf.MoveTowards(blend, isActive ? 1f : 0f, colorLerpSpeed * Time.unscaledDeltaTime);
            label.color = Color.Lerp(idleColor, activeColor, blend);
        }
    }
}
