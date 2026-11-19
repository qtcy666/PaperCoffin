using System;
using System.Linq;
using PaperCoffin.EEG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.FearSystem.Editor
{
    public static class PackageChecks
    {
        public static void Run()
        {
            var panel = new GameObject("Fear system check");
            panel.SetActive(false);
            try
            {
                var display = panel.AddComponent<FearLevelDisplayController>();
                display.indicator = new GameObject("Indicator").AddComponent<Image>();
                display.levelLabel = new GameObject("Level").AddComponent<Text>();
                display.sourceLabel = new GameObject("Source").AddComponent<Text>();
                foreach (var graphic in new Graphic[] { display.indicator, display.levelLabel, display.sourceLabel })
                    graphic.transform.SetParent(panel.transform);
                string[] colors = { "#16A34A", "#EAB308", "#DC2626" };
                for (int level = 0; level < colors.Length; level++)
                {
                    display.SetFearLevelFromButton(level);
                    Verify(display, level, colors[level], "MANUAL TEST");
                    display.SetFearLevelFromEEG(level);
                    Verify(display, level, colors[level], "EEG");
                }
                display.SetUnknownFromEEG();
                display.SetSimulationLabel(true);
                Verify(display, -1, "#6B7280", "SIMULATED EEG TEST");
                Debug.Log("FEAR_SYSTEM_PASS: dual input, levels 0/1/2, unknown, simulated source");
            }
            finally { UnityEngine.Object.DestroyImmediate(panel); }
        }

        public static void CheckScene()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-fearCheckScene");
            if (index < 0 || index + 1 >= args.Length)
                throw new ArgumentException("Supply -fearCheckScene with a scene asset path.");
            var scene = EditorSceneManager.OpenScene(args[index + 1]);
            var display = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<FearLevelDisplayController>(true)).Single();
            var adapter = display.GetComponent<EEGFearLevelAdapter>();
            if (!adapter || adapter.display != display)
                throw new InvalidOperationException("The scene adapter is not wired to the display.");
            string[] colors = { "#16A34A", "#EAB308", "#DC2626" };
            var buttons = display.GetComponentsInChildren<Button>(true);
            for (int level = 0; level < colors.Length; level++)
            {
                int testedLevel = level;
                var button = buttons.Single(item => item.name == "Level" + testedLevel);
                if (button.onClick.GetPersistentTarget(0) != display ||
                    button.onClick.GetPersistentMethodName(0) != nameof(display.SetFearLevelFromButton))
                    throw new InvalidOperationException("Broken persistent button binding.");
                button.onClick.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.EditorAndRuntime);
                button.onClick.Invoke();
                Verify(display, level, colors[level], "MANUAL TEST");
            }
            Debug.Log("FEAR_SYSTEM_SCENE_PASS: serialized controller, adapter and all three button bindings");
        }

        public static void CreateSampleScene()
        {
            var sampleType = TypeCache.GetTypesDerivedFrom<MonoBehaviour>()
                .Single(type => type.FullName == "PaperCoffin.FearSystem.Samples.BasicFearDemo");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            new GameObject("Basic Fear Demo").AddComponent(sampleType);
            if (!EditorSceneManager.SaveScene(scene, "Assets/BasicUnityIntegration/BasicFearDemo.unity"))
                throw new InvalidOperationException("Could not save the sample scene.");
            Debug.Log("FEAR_SYSTEM_SAMPLE_PASS: sample scene saved");
        }

        static void Verify(FearLevelDisplayController display, int level, string color, string source)
        {
            ColorUtility.TryParseHtmlString(color, out var expected);
            if (display.Level != level || display.DisplayColor != expected || display.sourceLabel.text != source ||
                display.levelLabel.text != (level < 0 ? "UNKNOWN" : "LEVEL " + level))
                throw new InvalidOperationException("Unexpected fear display state");
        }
    }
}
