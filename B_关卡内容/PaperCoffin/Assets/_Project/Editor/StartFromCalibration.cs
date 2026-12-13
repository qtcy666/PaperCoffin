using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 编辑器里「打开游戏就要先测量」的便捷入口。
    ///
    /// BuildSettings 的第一个场景本来就是 Calibration.unity（正式构建开场必测），
    /// 但在编辑器里从 Mansion 场景按 Play 会跳过校准，导致这一局没有个体档案。
    /// 这个菜单把 Play 启动场景显式指向 Calibration，方便按真实开局顺序验收。
    /// </summary>
    public static class StartFromCalibration
    {
        private const string CalibrationPath = "Assets/_Project/Scenes/Calibration.unity";

        [MenuItem("Paper Coffin/EEG/从校准场景开始运行（开场即测基线）", priority = 60)]
        public static void Run()
        {
            var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(CalibrationPath);
            if (asset == null)
            {
                Debug.LogError("找不到校准场景：" + CalibrationPath);
                return;
            }

            EditorSceneManager.playModeStartScene = asset;
            Debug.Log("[PaperCoffin] PLAY_FROM_CALIBRATION=OK 启动场景=" + CalibrationPath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Paper Coffin/EEG/恢复默认 Play 启动场景", priority = 61)]
        public static void Clear()
        {
            EditorSceneManager.playModeStartScene = null;
            Debug.Log("[PaperCoffin] PLAY_START_SCENE=CLEARED");
        }
    }
}
