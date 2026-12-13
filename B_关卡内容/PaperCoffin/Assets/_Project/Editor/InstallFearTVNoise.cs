using PaperCoffin.Game.Rendering;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把 FearTVNoiseFeature 挂到 PC / Mobile 两个 URP Renderer 上。
    /// 用 SerializedObject 让 Unity 自己管理 m_RendererFeatures / featureMap 序列化。
    /// 可重复运行：已存在则跳过。
    /// </summary>
    public static class InstallFearTVNoise
    {
        private static readonly string[] RendererPaths =
        {
            "Assets/Settings/PC_Renderer.asset",
            "Assets/Settings/Mobile_Renderer.asset"
        };

        [MenuItem("Paper Coffin/恐惧/安装黑白电视抖动 RendererFeature")]
        public static void Run()
        {
            var shader = Shader.Find("Hidden/PaperCoffin/FearTVNoise");
            if (shader == null)
            {
                Debug.LogError("[InstallFearTVNoise] 找不到 shader Hidden/PaperCoffin/FearTVNoise，安装中止。");
                return;
            }

            foreach (var path in RendererPaths)
            {
                InstallInto(path, shader);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[InstallFearTVNoise] 完成：PC_Renderer / Mobile_Renderer 已挂载 FearTVNoiseFeature。");
        }

        private static void InstallInto(string path, Shader shader)
        {
            var rendererData = AssetDatabase.LoadMainAssetAtPath(path);
            if (rendererData == null)
            {
                Debug.LogWarning("[InstallFearTVNoise] 找不到 " + path + "，跳过。");
                return;
            }

            var so = new SerializedObject(rendererData);
            var features = so.FindProperty("m_RendererFeatures");
            if (features == null)
            {
                Debug.LogWarning("[InstallFearTVNoise] " + path + " 没有 m_RendererFeatures 字段，跳过。");
                return;
            }

            // 幂等：已挂过就不重复添加，但确保 shader 引用有效。
            for (int i = 0; i < features.arraySize; i++)
            {
                var existing = features.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableObject;
                if (existing != null && existing.GetType() == typeof(FearTVNoiseFeature))
                {
                    var fso = new SerializedObject(existing);
                    var sp = fso.FindProperty("shader");
                    if (sp != null && sp.objectReferenceValue == null)
                    {
                        sp.objectReferenceValue = shader;
                        fso.ApplyModifiedPropertiesWithoutUndo();
                    }
                    Debug.Log("[InstallFearTVNoise] " + path + " 已存在 feature，跳过。");
                    return;
                }
            }

            var feature = ScriptableObject.CreateInstance<FearTVNoiseFeature>();
            feature.name = "FearTVNoise";
            var fso2 = new SerializedObject(feature);
            var shaderProp = fso2.FindProperty("shader");
            if (shaderProp != null) shaderProp.objectReferenceValue = shader;
            fso2.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.AddObjectToAsset(feature, rendererData);
            features.InsertArrayElementAtIndex(features.arraySize);
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(rendererData);
            Debug.Log("[InstallFearTVNoise] 已挂载到 " + path);
        }
    }
}
