using System.IO;
using System.Linq;
using PaperCoffin.Game.UI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// Windows / macOS 双平台构建入口（菜单与 batchmode 共用）。
    ///
    /// 存在的理由：分辨率/全屏这类设置在**构建产物**里才看得出来，
    /// 编辑器 Game 视图永远按窗口大小渲染，改 PlayerSettings 也验证不到。
    /// 构建前强制跑一次显示策略，保证产物带上最新的默认分辨率与原生全屏开关。
    ///
    /// 构建完成后会把可调配置模板拷到产物根目录（exe / .app 同级），
    /// 玩家/组长直接改文本即可调整对峙参数，无需重新编译。
    /// </summary>
    public static class BuildScript
    {
        private const string OutputPathWin = "Builds/PaperCoffin.exe";
        private const string OutputPathMac = "Builds/PaperCoffin.app";
        private const string TuningTemplate = "Assets/StreamingAssets/confrontation_tuning.default.json";
        private const string TuningFileName = "confrontation_tuning.json";

        [MenuItem("Paper Coffin/构建 Windows 版本", priority = 90)]
        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, OutputPathWin);
        }

        [MenuItem("Paper Coffin/构建 macOS 版本（需 Mac Build Support）", priority = 91)]
        public static void BuildMac()
        {
            Build(BuildTarget.StandaloneOSX, OutputPathMac);
        }

        private static void Build(BuildTarget target, string outputPath)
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

            var report = BuildPipeline.BuildPlayer(scenes, outputPath, target, BuildOptions.None);

            var summary = report.summary;
            Debug.Log("BUILD_RESULT=" + summary.result +
                      " target=" + target +
                      " size_mb=" + (summary.totalSize / (1024f * 1024f)).ToString("0.0") +
                      " errors=" + summary.totalErrors +
                      " time=" + summary.totalTime);

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("BUILD_FAIL 见上方编译/打包错误。");
                return;
            }

            CopyTuningTemplate(outputPath);
        }

        /// <summary>把默认配置模板拷到产物根目录，已存在则不覆盖（保留玩家改动）。</summary>
        private static void CopyTuningTemplate(string outputPath)
        {
            var dir = Path.GetDirectoryName(outputPath);
            if (string.IsNullOrEmpty(dir)) return;
            var target = Path.Combine(dir, TuningFileName);
            if (File.Exists(target))
            {
                Debug.Log("[对峙调参] 产物已有配置文件，保留不改：" + target);
                return;
            }
            if (!File.Exists(TuningTemplate))
            {
                Debug.LogWarning("[对峙调参] 找不到模板 " + TuningTemplate + "，跳过复制。");
                return;
            }
            try
            {
                Directory.CreateDirectory(dir);
                File.Copy(TuningTemplate, target);
                Debug.Log("[对峙调参] 已复制配置模板：" + target);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[对峙调参] 复制配置模板失败：" + e.Message);
            }
        }
    }
}
