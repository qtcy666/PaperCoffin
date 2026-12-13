using System;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把「真实脑机概率 → 压力值」这条链路幂等地装进玩家实际游玩的 Mansion.unity。
    ///
    /// 只在 "Athena EEG" 对象上新增 AthenaStressSource + StressSourceArbiter 并接线；
    /// **不改 StressDirector.source 的静态接线**（默认仍是 Mock），运行时由仲裁器按
    /// 模式与实时信号质量决定是否接管，所以「凡人之路 / 无服务 / 答辩保底」行为不变。
    ///
    /// 菜单：Paper Coffin → EEG → 安装实时脑电源 (Mansion)
    /// 批处理：-executeMethod PaperCoffin.Editor.InstallLiveStressSource.RunAll
    /// </summary>
    public static class InstallLiveStressSource
    {
        private const string ScenePath = "Assets/_Project/Scenes/Mansion.unity";
        private const string ObjectName = "Athena EEG";
        private const string Endpoint = "ws://127.0.0.1:18767";

        [MenuItem("Paper Coffin/EEG/安装实时脑电源 (Mansion)")]
        public static void RunAll()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("打不开场景: " + ScenePath);

            var director = UnityEngine.Object.FindFirstObjectByType<StressDirector>(FindObjectsInactive.Include);
            var mock = UnityEngine.Object.FindFirstObjectByType<MockStressSource>(FindObjectsInactive.Include);
            var bridge = UnityEngine.Object.FindFirstObjectByType<WebSocketStressSource>(FindObjectsInactive.Include);
            if (director == null || mock == null)
                throw new InvalidOperationException("Mansion 缺少 StressDirector / MockStressSource");

            GameObject go = GameObject.Find(ObjectName);
            if (go == null) go = new GameObject(ObjectName);

            var receiver = go.GetComponent<AthenaReceiver>();
            if (receiver == null) receiver = go.AddComponent<AthenaReceiver>();
            receiver.endpoint = Endpoint;
            receiver.allowDevelopmentReplay = true;

            var live = go.GetComponent<AthenaStressSource>();
            if (live == null) live = go.AddComponent<AthenaStressSource>();
            var arbiter = go.GetComponent<StressSourceArbiter>();
            if (arbiter == null) arbiter = go.AddComponent<StressSourceArbiter>();
            var binding = go.GetComponent<AthenaFearBinding>();
            if (binding == null) binding = go.AddComponent<AthenaFearBinding>();

            var liveSo = new SerializedObject(live);
            Assign(liveSo, "receiver", receiver);
            liveSo.ApplyModifiedPropertiesWithoutUndo();

            var arbiterSo = new SerializedObject(arbiter);
            Assign(arbiterSo, "director", director);
            Assign(arbiterSo, "live", live);
            Assign(arbiterSo, "mock", mock);
            if (bridge != null) Assign(arbiterSo, "bridge", bridge);
            arbiterSo.ApplyModifiedPropertiesWithoutUndo();

            var bindingSo = new SerializedObject(binding);
            Assign(bindingSo, "receiver", receiver);
            Assign(bindingSo, "stressDirector", director);
            Assign(bindingSo, "sourceArbiter", arbiter);
            bindingSo.ApplyModifiedPropertiesWithoutUndo();

            // 默认接线保持原样：无服务时仍走 Mock（凡人之路 / 答辩保底）。
            mock.enabled = true;
            EditorUtility.SetDirty(receiver);
            EditorUtility.SetDirty(live);
            EditorUtility.SetDirty(arbiter);
            EditorUtility.SetDirty(binding);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("场景保存失败: " + ScenePath);

            var receivers = UnityEngine.Object.FindObjectsByType<AthenaReceiver>(FindObjectsSortMode.None);
            Debug.Log(string.Format(
                "LIVE_SOURCE_INSTALL=OK scene={0} object={1} receivers={2} endpoint={3} " +
                "directorSource={4} live={5} arbiter={6} mockEnabled={7}",
                ScenePath, ObjectName, receivers.Length, receiver.endpoint,
                director.Source != null ? director.Source.GetType().Name : "null",
                live.GetType().Name, arbiter.GetType().Name, mock.enabled));
        }

        private static void Assign(SerializedObject so, string field, UnityEngine.Object value)
        {
            var p = so.FindProperty(field);
            if (p == null) throw new InvalidOperationException("缺少序列化字段: " + field);
            p.objectReferenceValue = value;
        }
    }
}
