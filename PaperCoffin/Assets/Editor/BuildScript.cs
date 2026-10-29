using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PaperCoffin.EditorTools
{
    /// <summary>
    /// 《纸灵》一键出包脚本。
    /// 菜单：纸灵 → 构建。
    /// 命令行：
    ///   Unity -batchmode -quit -projectPath PaperCoffin \
    ///     -executeMethod PaperCoffin.EditorTools.BuildScript.BuildMacCLI -logFile -
    /// </summary>
    public static class BuildScript
    {
        private const string MacOutput = "Builds/macOS/PaperCoffin.app";
        private const string WinOutput = "Builds/Windows/PaperCoffin.exe";

        [MenuItem("纸灵/构建/构建 macOS 版", false, 10)]
        public static void BuildMac() => Build(MacOutput, BuildTarget.StandaloneOSX, false);

        [MenuItem("纸灵/构建/构建 Windows 版（需装 Windows 模块）", false, 11)]
        public static void BuildWindows() => Build(WinOutput, BuildTarget.StandaloneWindows64, false);

        public static void BuildMacCLI() => Build(MacOutput, BuildTarget.StandaloneOSX, true);

        public static void BuildWindowsCLI() => Build(WinOutput, BuildTarget.StandaloneWindows64, true);

        private static void Build(string outputPath, BuildTarget target, bool cli)
        {
            // 1. 收集 Build Settings 里启用的场景
            var scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled)
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                Debug.LogError("[Build] 失败：Build Settings 里没有任何启用的场景。");
                if (cli) EditorApplication.Exit(1);
                else EditorUtility.DisplayDialog("纸灵 · 构建", "Build Settings 里没有启用的场景。", "好");
                return;
            }

            Debug.Log($"[Build] 平台 {target}，场景 {scenes.Length} 个：{string.Join(", ", scenes)}");

            // 2. 输出目录
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // 3. 构建
            var report = BuildPipeline.BuildPlayer(scenes, outputPath, target, BuildOptions.None);
            var summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[Build] 成功：{outputPath} | 大小 {summary.totalSize / 1024f / 1024f:F1} MB | 耗时 {summary.totalTime}");
                Debug.Log($"[Build] BUILD_OK {outputPath} {summary.totalSize / 1024f / 1024f:F1}MB");
                if (!cli) EditorUtility.RevealInFinder(outputPath);
            }
            else
            {
                Debug.LogError($"[Build] 失败：{summary.result} | 错误 {summary.totalErrors} 个 | 输出 {outputPath}");
                Debug.LogError("[Build] BUILD_FAILED " + summary.result);
            }

            if (cli) EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
