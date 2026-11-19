using PaperCoffin.EEG;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.FearSystem.Samples
{
    // Attach to an empty GameObject in a new scene. The sample creates its own display.
    public sealed class BasicFearDemo : MonoBehaviour
    {
        public string endpoint = "ws://127.0.0.1:8765";
        FearLevelDisplayController display;

        void Awake()
        {
            var source = new GameObject("EEG receiver");
            source.SetActive(false);
            source.transform.SetParent(transform);
            var receiver = source.AddComponent<AthenaReceiver>();
            receiver.endpoint = endpoint;
            source.SetActive(true);

            var panel = new GameObject("Fear display", typeof(RectTransform), typeof(Canvas));
            panel.SetActive(false);
            panel.transform.SetParent(transform);
            panel.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            display = panel.AddComponent<FearLevelDisplayController>();
            display.indicator = Add<Image>(panel.transform, "Indicator", 80, 48);
            display.levelLabel = Label(panel.transform, "Level", 90);
            display.sourceLabel = Label(panel.transform, "Source", 118);
            var adapter = panel.AddComponent<EEGFearLevelAdapter>();
            adapter.display = display;
            adapter.source = receiver;
            panel.SetActive(true);
        }

        static T Add<T>(Transform parent, string title, float top, float height) where T : Graphic
        {
            var element = new GameObject(title, typeof(RectTransform));
            var rect = element.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(12, -top);
            rect.sizeDelta = new Vector2(220, height);
            return element.AddComponent<T>();
        }

        static Text Label(Transform parent, string title, float top)
        {
            var label = Add<Text>(parent, title, top, 26);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.alignment = TextAnchor.MiddleCenter;
            return label;
        }

        void OnGUI()
        {
            for (int level = 0; level < 3; level++)
                if (GUI.Button(new Rect(12 + 75 * level, 42, 70, 27), "Level " + level))
                    display.SetFearLevelFromButton(level);
        }
    }
}
