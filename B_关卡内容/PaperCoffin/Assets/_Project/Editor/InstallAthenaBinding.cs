using System;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把课程组发布的 com.papercoffin.fear-system 接进<strong>玩家实际游玩的场景</strong>。
    ///
    /// 复用包内已验收的 AthenaReceiver，不复制、不改写接收器；
    /// 只在 Mansion.unity 里建一个唯一的 "Athena EEG" 对象，挂接收器 + 绑定脚本，
    /// 并把目标游戏既有的 StressDirector / AmbientController / Vignette 层注入。
    ///
    /// 菜单：Paper Coffin → EEG → 安装 Athena 绑定 (Mansion)
    /// 批处理：<c>-executeMethod PaperCoffin.Editor.InstallAthenaBinding.RunAll</c>
    ///
    /// 可重复运行：对象存在则复用，字段每次重新注入；同时报告场景内
    /// AthenaReceiver 总数，确保没有第二个接收器重复收消息。
    /// </summary>
    public static class InstallAthenaBinding
    {
        private const string ScenePath = "Assets/_Project/Scenes/Mansion.unity";
        private const string ObjectName = "Athena EEG";
        private const string Endpoint = "ws://127.0.0.1:18767";

        [MenuItem("Paper Coffin/EEG/安装 Athena 绑定 (Mansion)")]
        public static void RunAll()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("打不开场景: " + ScenePath);

            var director = UnityEngine.Object.FindFirstObjectByType<StressDirector>();
            var ambient = UnityEngine.Object.FindFirstObjectByType<AmbientController>();
            if (director == null || ambient == null)
                throw new InvalidOperationException("Mansion 场景缺少 StressDirector / AmbientController");

            // AmbientController 的 vignetteLayer 是私有 SerializeField：
            // 用 SerializedObject 读出「同一张已有的 Image」，绑定只读它的实际 alpha，
            // 不去抢它的驱动权（画面仍由 AmbientController.Update 每帧写）。
            var ambientSo = new SerializedObject(ambient);
            var vignette = Ref(ambientSo, "vignetteLayer") as Image;
            if (vignette == null)
                throw new InvalidOperationException("AmbientController.vignetteLayer 未接线");

            GameObject go = GameObject.Find(ObjectName);
            if (go == null) go = new GameObject(ObjectName);

            var receiver = go.GetComponent<AthenaReceiver>();
            if (receiver == null) receiver = go.AddComponent<AthenaReceiver>();
            receiver.endpoint = Endpoint;
            receiver.allowDevelopmentReplay = true;   // Demo / 回放只在编辑器或 Development Build 接收

            var binding = go.GetComponent<AthenaFearBinding>();
            if (binding == null) binding = go.AddComponent<AthenaFearBinding>();

            var bindingSo = new SerializedObject(binding);
            Assign(bindingSo, "receiver", receiver);
            Assign(bindingSo, "stressDirector", director);
            Assign(bindingSo, "ambientController", ambient);
            Assign(bindingSo, "vignetteLayer", vignette);
            bindingSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(receiver);
            EditorUtility.SetDirty(binding);
            EditorSceneManager.MarkSceneDirty(scene);
            var saved = EditorSceneManager.SaveScene(scene);
            if (!saved) throw new InvalidOperationException("场景保存失败: " + ScenePath);

            // 唯一接收器检查：避免与旧链路或重复安装产生第二个订阅源。
            var receivers = UnityEngine.Object.FindObjectsByType<AthenaReceiver>();
            var oldSources = UnityEngine.Object.FindObjectsByType<WebSocketStressSource>(FindObjectsInactive.Include);
            var activeOld = 0;
            foreach (var s in oldSources)
                if (s.gameObject.activeInHierarchy && s.enabled) activeOld++;

            Debug.Log(string.Format(
                "ATHENA_INSTALL=OK scene={0} object={1} receivers={2} endpoint={3} replay={4} "
                + "stressDirector={5} ambientController={6} vignette={7} activeOldWebSocketSources={8}",
                ScenePath, ObjectName, receivers.Length, receiver.endpoint,
                receiver.allowDevelopmentReplay, director.name, ambient.name, vignette.name, activeOld));

            if (receivers.Length != 1)
                Debug.LogWarning("ATHENA_INSTALL: 场景内 AthenaReceiver 数量不是 1，请检查是否重复接收消息。");
        }

        private static UnityEngine.Object Ref(SerializedObject so, string field)
        {
            var p = so.FindProperty(field);
            return p == null ? null : p.objectReferenceValue;
        }

        private static void Assign(SerializedObject so, string field, UnityEngine.Object value)
        {
            var p = so.FindProperty(field);
            if (p == null) throw new InvalidOperationException("绑定脚本缺少字段: " + field);
            p.objectReferenceValue = value;
        }
    }
}
