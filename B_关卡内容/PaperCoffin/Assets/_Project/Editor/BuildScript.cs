using System.Linq;
using PaperCoffin.Game.UI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// Windows 构建入口（菜单与 batchmode 共用）。
    ///
    /// 存在的理由：分辨率/全屏这类设置在**构建产物**里才看得出来，
    /// 编辑器 Game 视图永远按窗口大小渲染，改 PlayerSettings 也验证不到。
    /// 构建前强制跑一次显示策略，保证产物带上最新的默认分辨率与原生全屏开关。
    /// </summary>
    public static class BuildScript
    {
        private const string OutputPath = "Builds/PaperCoffin.exe";

        [MenuItem("Paper Coffin/构建 Windows 版本", priority = 90)]
        public static void BuildWindows()
        {
            var scenes = EditorBuildSettings.scenes
                .Where(s => s != null && s.enabled)
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                Debug.LogError("BUILD_FAIL 没有启用中的场景，先执行一键重建流水线。");
                return;
            }

            // 构建前对齐显示设置（只改工程设置，不改场景）。
            PlayerSettings.defaultScreenWidth = DisplayBootstrap.WindowedWidth;
            PlayerSettings.defaultScreenHeight = DisplayBootstrap.WindowedHeight;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;

            var report = BuildPipeline.BuildPlayer(scenes, OutputPath,
                BuildTarget.StandaloneWindows64, BuildOptions.None);

            var summary = report.summary;
            Debug.Log("BUILD_RESULT=" + summary.result +
                      " size_mb=" + (summary.totalSize / (1024f * 1024f)).ToString("0.0") +
                      " errors=" + summary.totalErrors +
                      " time=" + summary.totalTime);

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("BUILD_FAIL 见上方编译/打包错误。");
            }
        }
    }
}
