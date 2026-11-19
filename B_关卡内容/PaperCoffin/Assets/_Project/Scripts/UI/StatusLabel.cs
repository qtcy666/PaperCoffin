using PaperCoffin.EEG;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 B｜状态标签（心电图正上方）：<c>[ Status: Calm ]</c> / <c>[ Status: Alert ]</c>。
    ///
    /// 阈值为表现层自定（进入 55 / 退出 40，带滞回），刻意不复用 EEG 包的
    /// <c>StressDirector.IsPanic</c>（75 / 60，那是「惊吓」而不是「紧张」）：
    /// 氛围灯在 40-60 区间已经开始变红，若标签到 75 才翻字，两者会互相矛盾。
    ///
    /// 颜色与文字都用 <c>Mathf.Lerp</c> 过渡，没有单帧跳变。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StatusLabel : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [SerializeField]
        private TMP_Text label;

        [Header("阈值（带滞回）")]
        [Tooltip("压力到达这里进入 Alert")]
        [SerializeField]
        private float alertEnter = 55f;

        [Tooltip("压力回落到这里退出 Alert")]
        [SerializeField]
        private float alertExit = 40f;

        [Header("表现")]
        [SerializeField]
        private Color calmColor = new Color(0.78f, 0.78f, 0.78f, 1f);

        [SerializeField]
        private Color alertColor = new Color(0.85f, 0.22f, 0.22f, 1f);

        [Tooltip("颜色过渡速度（越大越快），仍为逐帧插值")]
        [SerializeField]
        private float colorLerpSpeed = 6f;

        private const string CalmText = "[ Status: Calm ]";
        private const string AlertText = "[ Status: Alert ]";

        private bool isAlert;
        private float blend;

        /// <summary>当前是否 Alert。</summary>
        public bool IsAlert
        {
            get { return isAlert; }
        }

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] StatusLabel 未注入 StressDirector，标签关闭。", this);
                enabled = false;
                return;
            }

            if (label == null)
            {
                Debug.LogError("[PaperCoffin] StatusLabel 未注入 TMP_Text，标签关闭。", this);
                enabled = false;
                return;
            }

            label.text = CalmText;
            label.color = calmColor;
        }

        private void Update()
        {
            var stress = stressDirector.Stress;

            if (!isAlert && stress >= alertEnter)
            {
                isAlert = true;
            }
            else if (isAlert && stress <= alertExit)
            {
                isAlert = false;
            }

            var target = isAlert ? AlertText : CalmText;
            if (!string.Equals(label.text, target, System.StringComparison.Ordinal))
            {
                label.text = target;
            }

            blend = Mathf.MoveTowards(blend, isAlert ? 1f : 0f, colorLerpSpeed * Time.unscaledDeltaTime);
            label.color = Color.Lerp(calmColor, alertColor, blend);
        }
    }
}
