using PaperCoffin.EEG;
using UnityEngine;

namespace PaperCoffin.FearSystem.Samples
{
    [RequireComponent(typeof(AthenaReceiver))]
    public sealed class BasicFearDemo : MonoBehaviour
    {
        AthenaReceiver receiver;
        bool eegTint;
        bool gameTint;

        void OnEnable()
        {
            receiver = GetComponent<AthenaReceiver>();
            receiver.StateChanged += OnFearChanged;
            OnFearChanged(receiver.Current);
        }

        void OnDisable()
        {
            if (receiver != null)
                receiver.StateChanged -= OnFearChanged;
            eegTint = false;
        }

        void OnFearChanged(FearReading reading)
        {
            eegTint = reading.State == FearState.FEAR;
            Debug.Log($"[Athena sample] seq={reading.Sequence} state={reading.State} "
                + $"reason={reading.UnknownReason} EEG tint={(eegTint ? "on" : "off")}");
        }

        void OnGUI()
        {
            if (eegTint)
                Paint(new Rect(0, 0, Screen.width, Screen.height), new Color(1, .12f, .08f, .30f));
            if (gameTint)
                Paint(new Rect(Screen.width - 40, 0, 40, Screen.height), new Color(.18f, .5f, 1, .9f));
            if (GUI.Button(new Rect(16, 16, 240, 34), "Toggle independent game stripe"))
                gameTint = !gameTint;
            var current = receiver.Current;
            string detail = current.Probability.HasValue ? $"p={current.Probability.Value:F3}" : current.UnknownReason;
            GUI.Box(new Rect(16, 57, 355, 32), $"{current.State}  {detail}  seq={current.Sequence}");
        }

        static void Paint(Rect bounds, Color color)
        {
            var saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = saved;
        }
    }
}
