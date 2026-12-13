using System;
using PaperCoffin.EEG;
using PaperCoffin.Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 让校准场景能读到真实 fear_probability：幂等地在 Calibration.unity 里装一个
    /// AthenaReceiver 并接给 <see cref="CalibrationOverlay"/>。
    ///
    /// 原场景只有 MockStressSource + StressDirector，两段校准拿不到原始概率，
    /// 个体基线（静息均值 / 深呼吸 95 分位）就无从计算。
    /// 只加接收器，不改压力源接线：无服务时凡人之路与模拟源路径完全照旧。
    ///
    /// 菜单：Paper Coffin → EEG → 安装校准基线 (Calibration)
    /// 批处理：-executeMethod PaperCoffin.Editor.InstallCalibrationBaseline.RunAll
    /// </summary>
    public static class InstallCalibrationBaseline
    {
        private const string ScenePath = "Assets/_Project/Scenes/Calibration.unity";
        private const string ObjectName = "Athena EEG (Calibration)";
        private const string Endpoint = "ws://127.0.0.1:18767";

        [MenuItem("Paper Coffin/EEG/安装校准基线 (Calibration)")]
        public static void RunAll()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("打不开场景: " + ScenePath);

            var overlay = UnityEngine.Object.FindFirstObjectByType<CalibrationOverlay>(FindObjectsInactive.Include);
            if (overlay == null) throw new InvalidOperationException("Calibration 缺少 CalibrationOverlay");

            var go = GameObject.Find(ObjectName);
            if (go == null) go = new GameObject(ObjectName);
            var receiver = go.GetComponent<AthenaReceiver>();
            if (receiver == null) receiver = go.AddComponent<AthenaReceiver>();
            receiver.endpoint = Endpoint;
            // 编辑器 / Development Build 允许回放模式，便于用发布包 --demo/--replay 自检。
            receiver.allowDevelopmentReplay = true;

            var so = new SerializedObject(overlay);
            var prop = so.FindProperty("athenaReceiver");
            if (prop == null) throw new InvalidOperationException("CalibrationOverlay 缺少 athenaReceiver 字段");
            prop.objectReferenceValue = receiver;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(receiver);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("场景保存失败: " + ScenePath);

            Debug.Log(string.Format(
                "CALIB_BASELINE_INSTALL=OK scene={0} object={1} endpoint={2} replay={3}",
                ScenePath, ObjectName, receiver.endpoint, receiver.allowDevelopmentReplay));
        }
    }
}
