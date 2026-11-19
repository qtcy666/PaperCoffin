using PaperCoffin.Game.Core;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 3D 对峙渲染诊断：在批处理下打印纸灵真实包围盒、材质与相机朝向，
    /// 用来定位「对峙全黑、看不到怪物」这类只在实机出现的问题。
    /// </summary>
    public static class Confront3DDiagnostics
    {
        [MenuItem("PaperCoffin/Diagnostics/Dump 3D Confrontation Model")]
        public static void Dump()
        {
            // 当前双形态：真正两个独立 FBX（闭嘴 / 张嘴），默认检查闭嘴版。
            var prefab = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-closed");
            if (prefab == null) prefab = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit");
            if (prefab == null)
            {
                Debug.LogError("[Confront3D] 找不到双形态 FBX（paper-spirit-maw-closed/open）");
                return;
            }

            var openPrefab = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-open");
            Debug.Log("[Confront3D] 双形态 FBX：闭嘴版=" + (prefab != null) + "，张嘴版=" + (openPrefab != null));

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = "Confront3D_DiagnosticSpirit";
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            Debug.Log("[Confront3D] 模型顶层：" + go.name + "，渲染器 " + renderers.Length +
                      "，jaw=" + (Find(go.transform, "jaw") != null));

            Bounds total = default(Bounds);
            var hasBounds = false;
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                var mats = r.sharedMaterials;
                var matInfo = string.Empty;
                for (var m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null) { matInfo += "[null]"; continue; }
                    var tex = mat.GetTexture("_BaseMap") ?? mat.GetTexture("_MainTex");
                    matInfo += "[" + mat.name + "/" + (mat.shader != null ? mat.shader.name : "no-shader") +
                               "/tex=" + (tex != null ? tex.name : "none") + "]";
                }

                Debug.Log("[Confront3D] " + r.name + " layer=" + r.gameObject.layer +
                          " bounds=" + r.bounds + " mats=" + matInfo);
                if (!hasBounds) { total = r.bounds; hasBounds = true; }
                else total.Encapsulate(r.bounds);
            }

            if (hasBounds)
            {
                Debug.Log("[Confront3D] 总包围盒 center=" + total.center + " size=" + total.size +
                          " minY=" + total.min.y + " maxY=" + total.max.y);
            }

            // 黑屏根因诊断：确认场景主相机、URP 管线、对峙专用层(30)是否齐备。
            var mainCam = Camera.main;
            Debug.Log("[Confront3D] 主相机=" + (mainCam != null ? mainCam.name : "缺失") +
                      "，cullingMask=" + (mainCam != null ? mainCam.cullingMask.ToString() : "-") +
                      "，对峙专用层 layer30 掩码=" + (1 << 30));

            Object.DestroyImmediate(go);
        }

        private static Transform Find(Transform root, string name)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase)) return all[i];
            }
            return null;
        }
    }
}
