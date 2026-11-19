using UnityEngine;

namespace PaperCoffin.EEG
{
    public sealed class EEGFearLevelAdapter : MonoBehaviour
    {
        public FearLevelDisplayController display;
        public AthenaReceiver source;
        AthenaReceiver receiver;
        void OnEnable()
        {
            receiver = source ? source : FindFirstObjectByType<AthenaReceiver>();
            if (!receiver) return;
            receiver.FearLevelReceived += Apply;
            Apply(receiver.Level, receiver.Simulated);
        }
        void OnDisable() { if (receiver) receiver.FearLevelReceived -= Apply; }
        void Apply(int level, bool simulated)
        {
            if (level < 0) display.SetUnknownFromEEG();
            else display.SetFearLevelFromEEG(level);
            display.SetSimulationLabel(simulated);
        }
    }
}
