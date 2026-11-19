using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 逐网格审计渲染：把每个 SkinnedMesh 单独渲一张，确认哪块是头、哪块是身体、UV 用的是哪张贴图。
    /// 用法：-batchmode -executeMethod PaperCoffin.Editor.SpiritMeshShot.Run
    /// </summary>
    public static class SpiritMeshShot
    {
        private const string OutDir = "D:/Unity_Hub/.workbuddy/tmp/meshshot";
        private const int W = 700;
        private const int H = 700;

        [MenuItem("PaperCoffin/Diagnostics/Render Each Spirit Mesh")]
        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder();

            var cam = new GameObject("C").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.08f, 0.09f);
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 50f;

            var key = new GameObject("K").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.6f;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.transform.rotation = Quaternion.Euler(24f, 160f, 0f);

            var forms = new[] { "paper-spirit-maw-closed", "paper-spirit-maw-open" };
            foreach (var form in forms)
            {
                var prefab = Resources.Load<GameObject>("Art/Spirit3D/" + form);
                if (prefab == null) { sb.AppendLine("MISSING " + form); continue; }
                sb.AppendLine("==== " + form + " ====");

                var root = new GameObject("Root").transform;
                var pivot = new GameObject("Pivot").transform;
                pivot.SetParent(root, false);
                pivot.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var inst = Object.Instantiate(prefab);
                inst.transform.SetParent(pivot, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                BindRealTextures(inst.transform, sb);

                var rends = inst.GetComponentsInChildren<Renderer>(true);
                var names = new System.Collections.Generic.List<string>();
                foreach (var r in rends) if (!names.Contains(r.name)) names.Add(r.name);
                names.Add("__ALL__");

                foreach (var nm in names)
                {
                    foreach (var r in rends)
                        r.enabled = nm == "__ALL__" || r.name == nm;

                    // 以实际可见网格为取景依据
                    var b = new Bounds();
                    var has = false;
                    foreach (var r in rends)
                    {
                        if (!r.enabled) continue;
                        if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                    }
                    if (!has) continue;

                    var radius = Mathf.Max(b.extents.magnitude, 0.02f);
                    var dist = radius / Mathf.Tan(22.5f * Mathf.Deg2Rad) * 1.05f;
                    var c = b.center;
                    foreach (var yawDeg in new[] { 180f, 150f, 90f })
                    {
                        var dir = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
                        cam.transform.position = c + dir * dist + new Vector3(0f, radius * 0.15f, 0f);
                        cam.transform.rotation = Quaternion.LookRotation((c - cam.transform.position).normalized, Vector3.up);
                        Shot(cam, OutDir + "/" + form + "__" + nm + "__yaw" + (int)yawDeg + ".png");
                    }
                    sb.AppendLine($"  {nm}: center={b.center.ToString("F3")} size={b.size.ToString("F3")}");
                }
                Object.DestroyImmediate(root.gameObject);
            }

            File.WriteAllText(OutDir + "/dump.txt", sb.ToString());
            Debug.Log("[SpiritMeshShot] 完成 " + OutDir);
        }

        /// <summary>把工程里的真实贴图绑到同名材质上，用于判断 UV 是否对得上（尤其 body-bake7）。</summary>
        private static void BindRealTextures(Transform root, StringBuilder sb)
        {
            var head = Resources.Load<Texture2D>("Art/Spirit3D/textures/head-bake7");
            var body = Resources.Load<Texture2D>("Art/Spirit3D/textures/body-bake7");
            var cavity = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-cavity-baked");
            var gum = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-gum-baked");
            var tongue = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-tongue-baked");
            var teeth = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-teeth-baked");
            sb.AppendLine($"  tex head={head != null} body={body != null} cavity={cavity != null} gum={gum != null} tongue={tongue != null} teeth={teeth != null}");

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var old = mats[i];
                    var matName = old != null ? old.name : "";
                    Texture2D tex = null;
                    var color = Color.white;
                    if (matName.StartsWith("Maw")) { }
                    if (matName.Contains("Teeth")) { tex = teeth; color = new Color(0.95f, 0.93f, 0.86f); }
                    else if (matName.Contains("Gum")) { tex = gum; color = new Color(0.62f, 0.22f, 0.24f); }
                    else if (matName.Contains("Tongue")) { tex = tongue; color = new Color(0.72f, 0.30f, 0.32f); }
                    else if (matName.Contains("Cavity")) { tex = cavity; color = new Color(0.42f, 0.12f, 0.12f); }
                    else if (r.name == "HeadShell") { tex = body; color = Color.white; }
                    else { tex = head; color = Color.white; }

                    var m = new Material(lit);
                    if (tex != null)
                    {
                        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                    }
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.18f);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                if (r is SkinnedMeshRenderer smr) smr.sharedMaterials = mats;
            }
        }

        private static void Shot(Camera cam, string path)
        {
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
