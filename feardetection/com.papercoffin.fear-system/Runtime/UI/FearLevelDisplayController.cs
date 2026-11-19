using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.EEG
{
    public sealed class FearLevelDisplayController : MonoBehaviour
    {
        public Image indicator;
        public Text levelLabel, sourceLabel;
        public int Level { get; private set; } = -1;
        public Color DisplayColor => indicator.color;
        public void SetFearLevelFromEEG(int level) { Render(level, "EEG"); }
        public void SetFearLevelFromButton(int level) { Render(level, "MANUAL TEST"); }
        public void SetUnknownFromEEG() { Render(-1, "EEG"); }
        public void SetSimulationLabel(bool simulated) { if (simulated) sourceLabel.text = "SIMULATED EEG TEST"; }
        void Awake() { Render(-1, "EEG"); }
        void Render(int level, string source)
        {
            if (level < -1 || level > 2) return;
            Level = level;
            ColorUtility.TryParseHtmlString(level == 0 ? "#16A34A" : level == 1 ? "#EAB308" : level == 2 ? "#DC2626" : "#6B7280", out var color);
            indicator.color = color;
            levelLabel.text = level < 0 ? "UNKNOWN" : "LEVEL " + level;
            sourceLabel.text = source;
        }
    }
}
