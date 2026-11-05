using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.EditorTools
{
    // ========== MVP 场景生成与构建 ==========
    public static class MVPBuilder
    {
        public const string ScenePath = "Assets/Scenes/MVPMain.unity";

        [MenuItem("PaperCoffin/Build/MVP Scene + Mac Build")]
        public static void BuildSceneAndBuild()
        {
            BuildScene();
            BuildMac();
        }

        [MenuItem("PaperCoffin/Build/MVP Scene Only")]
        public static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 相机
            var camGo = new GameObject("Main Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.01f, 0.01f);
            cam.orthographic = true;
            cam.orthographicSize = 5.4f;   // 1080/2 /100
            cam.transform.position = new Vector3(0, 0, -10);
            camGo.tag = "MainCamera";
            // 启动对象
            var boot = new GameObject("MVPBoot");
            boot.AddComponent<PaperCoffin.MVP.MVPBoot>();
            // 保存
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[MVPBuilder] 场景已生成: " + ScenePath);
        }

        [MenuItem("PaperCoffin/Build/MVP Windows Build")]
        public static void BuildWindows()
        {
            BuildScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/PaperCoffin_MVP/PaperCoffin_MVP.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log("BUILD_OK Windows 包已生成: " + rep.summary.outputPath + " 大小 " + rep.summary.totalSize / 1048576f + "MB");
            }
            else
            {
                Debug.LogError("BUILD_FAILED: " + rep.summary.result);
            }
        }

        [MenuItem("PaperCoffin/Build/MVP Mac Build")]
        public static void BuildMac()
        {
            BuildScene();
            // 只包含 MVP 场景
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/macOS/PaperCoffin_MVP.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log("BUILD_OK MVP 包已生成: " + rep.summary.outputPath + " 大小 " + rep.summary.totalSize / 1048576f + "MB");
            }
            else
            {
                Debug.LogError("BUILD_FAILED: " + rep.summary.result);
            }
        }

        // ========== 融合版 v3 出包 ==========
        [MenuItem("PaperCoffin/Build/v3 Mac Build")]
        public static void BuildV3Mac()
        {
            BuildScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/v3.1/macOS/PaperCoffin_Fusion_v3.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
                Debug.Log("BUILD_OK v3 Mac: " + rep.summary.outputPath + " 大小 " + rep.summary.totalSize / 1048576f + "MB");
            else
                Debug.LogError("BUILD_FAILED v3 Mac: " + rep.summary.result);
        }

        [MenuItem("PaperCoffin/Build/v3 Windows Build")]
        public static void BuildV3Windows()
        {
            BuildScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/v3.1/Windows/PaperCoffin_Fusion_v3/PaperCoffin_Fusion_v3.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
                Debug.Log("BUILD_OK v3 Windows: " + rep.summary.outputPath + " 大小 " + rep.summary.totalSize / 1048576f + "MB");
            else
                Debug.LogError("BUILD_FAILED v3 Windows: " + rep.summary.result);
        }
    }
}