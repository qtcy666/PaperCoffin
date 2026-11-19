using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PaperCoffin.EEG;

namespace PaperCoffin.EditorTools
{
    [InitializeOnLoad]
    public static class AthenaChecksCli
    {
        static AthenaChecksCli()
        {
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.delayCall += () => { if (EditorApplication.isPlaying && SessionState.GetBool("AthenaAcceptance", false)) Setup(); };
        }
        static double start;
        static AthenaReceiver receiver;
        static FearLevelDisplayController sampleDisplay;
        static bool received, fear, neutral, unknown;
        public static void Run()
        {
            SessionState.SetBool("AthenaAcceptance", true);
            EditorApplication.isPlaying = true;
        }
        public static void RunSample()
        {
            EditorSceneManager.OpenScene("Assets/BasicUnityIntegration/BasicFearDemo.unity");
            SessionState.SetBool("FearSystemSampleAcceptance", true);
            Run();
        }
        static void Changed(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("AthenaAcceptance", false)) return;
            Setup();
        }
        static void Setup()
        {
            if (receiver) return;
            if (SessionState.GetBool("FearSystemSampleAcceptance", false))
            {
                receiver = UnityEngine.Object.FindAnyObjectByType<AthenaReceiver>();
                sampleDisplay = UnityEngine.Object.FindAnyObjectByType<FearLevelDisplayController>();
                if (!receiver || !sampleDisplay)
                {
                    Debug.LogError("Sample did not initialize a receiver and a display.");
                    EditorApplication.Exit(1);
                    return;
                }
                for (int level = 0; level <= 2; level++)
                {
                    sampleDisplay.SetFearLevelFromButton(level);
                    if (sampleDisplay.Level != level || sampleDisplay.sourceLabel.text != "MANUAL TEST")
                        throw new InvalidOperationException("Sample manual input failed.");
                }
                start = EditorApplication.timeSinceStartup;
                EditorApplication.update += Tick;
                return;
            }
            var root = new GameObject("Fear system WebSocket acceptance");
            root.SetActive(false);
            receiver = root.AddComponent<AthenaReceiver>();
            receiver.showOverlay = false;
            receiver.atmosphereLight = root.AddComponent<Light>();
            receiver.atmosphereLight.intensity = 1f;
            root.SetActive(true);
            CheckStateGuards();
            start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }
        static void CheckStateGuards()
        {
            var field = typeof(AthenaReceiver).GetField("latest", BindingFlags.Instance | BindingFlags.NonPublic);
            var update = typeof(AthenaReceiver).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0;
            var m = new AthenaState { protocol_version=1, seq=10, session_id="test-fixture", mode="simulate",
                state="fear", model_version="test-fixture", feature_version="muse-logpower-v1", valid=true,
                sent_at=now, window_end=now };
            Action<string> check = expected => { field.SetValue(receiver,m); update.Invoke(receiver,null);
                if (receiver.State != expected) throw new Exception("State guard: expected " + expected); };
            check("fear");
            m.seq=9; m.state="nonfear"; check("fear");
            m.seq=11; m.sent_at=now-1; check("unknown");
            m.seq=12; m.sent_at=now; m.protocol_version=99; check("unknown");
            m.seq=13; m.protocol_version=1; m.model_version="unavailable"; check("unknown");
            m.seq=14; m.model_version="test-fixture"; m.state="nonfear"; check("non_fear");
            m.seq=15; m.valid=false; check("unknown");
            File.WriteAllText("FEAR_SYSTEM_UNITY_GUARDS.txt", "PASS: old sequence, stale message, unknown version, unavailable model, invalid quality, recovery. Synthetic test fixtures only.");
        }
        static void Tick()
        {
            if (receiver && (receiver.Mode == "simulate" || receiver.Mode == "replay"))
            {
                received = true;
                if (sampleDisplay && sampleDisplay.sourceLabel.text == "SIMULATED EEG TEST")
                {
                    fear |= sampleDisplay.Level == 2;
                    neutral |= sampleDisplay.Level == 0;
                    unknown |= sampleDisplay.Level == -1;
                }
                else if (!sampleDisplay)
                {
                    fear |= receiver.State == "fear" && receiver.atmosphereLight.intensity > 1.1f;
                    neutral |= receiver.State == "non_fear" && receiver.atmosphereLight.intensity < 1.1f;
                    unknown |= receiver.State == "unknown" && receiver.atmosphereLight.intensity < 1.1f;
                }
            }
            if (EditorApplication.timeSinceStartup-start < 12) return;
            bool passed = received && fear && neutral && unknown;
            string result = !passed ? $"FAIL: received={received}, fear={fear}, neutral={neutral}, unknown={unknown}, final state={receiver.State}, display={sampleDisplay?.Level}, source={sampleDisplay?.sourceLabel.text}" :
                sampleDisplay ? "PASS: sample manual input and WebSocket levels 0/2/unknown" :
                "PASS: Python WebSocket -> Unity fear/non_fear/unknown and smooth light response; scripted simulation only";
            File.WriteAllText("FEAR_SYSTEM_UNITY_RESULT.txt", result);
            SessionState.SetBool("AthenaAcceptance", false);
            SessionState.SetBool("FearSystemSampleAcceptance", false);
            Debug.Log(result);
            EditorApplication.Exit(passed ? 0 : 1);
        }
    }
}


