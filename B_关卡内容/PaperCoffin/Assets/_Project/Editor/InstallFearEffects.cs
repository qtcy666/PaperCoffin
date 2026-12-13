using PaperCoffin.Game.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 静态接线：在 Mansion.unity 里加一层「血色隧道」全屏 Image，注入 AmbientController。
    /// 与 InstallAthenaBinding 同款风格，可重复运行；不创建运行时自举对象。
    /// </summary>
    public static class InstallFearEffects
    {
        private const string ScenePath = "Assets/_Project/Scenes/Mansion.unity";
        private const string TunnelName = "FearTunnel";

        [MenuItem("Paper Coffin/恐惧/安装血色隧道层 (Mansion)")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var ambient = Object.FindFirstObjectByType<AmbientController>();
            if (ambient == null)
            {
                Debug.LogError("[PaperCoffin] 找不到 AmbientController，安装中止。");
                return;
            }

            // 素材必须是 Sprite 导入类型，否则 Resources.Load<Sprite> 返回 null。
            const string spritePath = "Assets/_Project/Resources/PaperDoll_Jumpscare.png";
            var importer = AssetImporter.GetAtPath(spritePath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
                Debug.Log("[PaperCoffin] FEAR_TUNNEL_INSTALL=SpriteImporterFixed path=" + spritePath);
            }

            var so = new SerializedObject(ambient);
            var vignetteProp = so.FindProperty("vignetteLayer");
            var vignette = vignetteProp != null ? vignetteProp.objectReferenceValue as Image : null;
            if (vignette == null)
            {
                Debug.LogError("[PaperCoffin] AmbientController.vignetteLayer 未接线，无法确定 overlay 容器。");
                return;
            }

            var tunnel = FindChildImage(vignette.transform.parent, TunnelName);
            if (tunnel == null)
            {
                var go = new GameObject(TunnelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(vignette.transform.parent, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.SetSiblingIndex(vignette.transform.GetSiblingIndex() + 1); // 压在 Vignette 之上
                tunnel = go.GetComponent<Image>();
                tunnel.color = new Color(1f, 1f, 1f, 0f);
                tunnel.raycastTarget = false;
            }

            so.FindProperty("fearTunnelLayer").objectReferenceValue = tunnel;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[PaperCoffin] FEAR_TUNNEL_INSTALL=OK scene=" + ScenePath +
                      " object=" + tunnel.gameObject.name +
                      " sibling=" + tunnel.transform.GetSiblingIndex() +
                      " ambient=" + ambient.gameObject.name);
        }

        private static Image FindChildImage(Transform parent, string name)
        {
            if (parent == null) return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name) return child.GetComponent<Image>();
            }
            return null;
        }
    }
}
