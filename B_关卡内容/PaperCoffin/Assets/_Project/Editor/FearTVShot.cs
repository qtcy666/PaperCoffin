using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 离屏验证 / 截图：用真实纸灵 3D 模型搭建一个近似对峙的画面，
    /// 强制 _FearTVAmount=0 / 1，用相机 Render() 到 RT 后读回 PNG。
    /// 因为走 URP renderer，挂在 PC_Renderer 上的 FearTVNoiseFeature 会被执行，
    /// 两张对比图能证明抖动后处理真的作用在对峙画面上。
    ///
    /// 用法：-batchmode -force-d3d11 -executeMethod PaperCoffin.Editor.FearTVShot.Run
    /// </summary>
    public static class FearTVShot
    {
        private const int W = 1024;
        private const int H = 576;
        private const string OutDir = "D:/Unity_Hub/.workbuddy/tmp/feartv";

        [MenuItem("Paper Coffin/恐惧/截图验证黑白抖动后处理")]
        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sb = new StringBuilder();

            // 真实纸灵模型（张嘴形态）。
            var prefab = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-open");
            var pivot = new GameObject("Pivot").transform;
            // 与真实对峙一致：模型是躺姿资源，用 +90° 绕 X 轴立起来。
            pivot.localRotation = Quaternion.Euler(90f, 0f, 0f);
            if (prefab != null)
            {
                var inst = Object.Instantiate(prefab, pivot);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                BindRealTextures(inst.transform, sb);
                sb.AppendLine("spirit prefab loaded");
            }
            else
            {
                sb.AppendLine("MISSING spirit prefab");
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.localScale = new Vector3(1.6f, 2.2f, 0.4f);
                var lit = Shader.Find("Universal Render Pipeline/Lit");
                var m = new Material(lit);
                m.SetColor("_BaseColor", new Color(0.85f, 0.82f, 0.8f));
                cube.GetComponent<Renderer>().sharedMaterial = m;
            }

            // 对峙式灯光：强面光把白面具打亮（贴近真实对峙的贴脸打光）。
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Spot;
            key.intensity = 14f;
            key.range = 12f;
            key.spotAngle = 70f;
            key.color = new Color(1f, 0.97f, 0.94f);
            key.transform.position = new Vector3(0f, 1.8f, 3.0f);
            key.transform.LookAt(new Vector3(0f, 1.05f, 0f));

            var rim = new GameObject("Rim").AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.intensity = 1.2f;
            rim.color = new Color(0.86f, 0.9f, 1f);
            rim.transform.rotation = Quaternion.Euler(12f, -20f, 0f);

            var fill = new GameObject("Maw").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.intensity = 3.2f;
            fill.range = 4f;
            fill.color = new Color(0.9f, 0.24f, 0.20f);
            fill.transform.position = new Vector3(0f, 1.0f, -1.2f);

            // 相机贴近，从 +Z 侧看正脸，做突脸构图。
            var camGo = new GameObject("MainCam");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.015f, 0.012f, 0.014f);
            cam.transform.position = new Vector3(0f, 1.1f, 3.2f);
            cam.transform.LookAt(new Vector3(0f, 1.05f, 0f));
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.02f;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            Shader.SetGlobalFloat("_FearTVAmount", 0f);
            Shot(cam, OutDir + "/final_off.png", "关闭");
            Shader.SetGlobalFloat("_FearTVAmount", 1f);
            Shader.SetGlobalVector("_FearTVResolution", new Vector4(W, H, 0f, 0f));
            Shader.SetGlobalFloat("_FearTVTime", 3.5f);
            Shot(cam, OutDir + "/final_on.png", "满强度");

            Shader.SetGlobalFloat("_FearTVAmount", 0f);
            File.WriteAllText(OutDir + "/dump.txt", sb.ToString());
            Debug.Log("[FearTVShot] 完成 -> " + OutDir);
        }

        private static void BindRealTextures(Transform root, StringBuilder sb)
        {
            var head = Resources.Load<Texture2D>("Art/Spirit3D/textures/head-bake7");
            var body = Resources.Load<Texture2D>("Art/Spirit3D/textures/body-bake7");
            var cavity = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-cavity-baked");
            var gum = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-gum-baked");
            var tongue = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-tongue-baked");
            var teeth = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-teeth-baked");
            sb.AppendLine($"tex head={head != null} body={body != null} cavity={cavity != null} teeth={teeth != null}");

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var old = mats[i];
                    var name = old != null ? old.name : "";
                    Texture2D tex = null;
                    var color = Color.white;
                    if (name.Contains("Teeth")) { tex = teeth; color = new Color(0.95f, 0.93f, 0.86f); }
                    else if (name.Contains("Gum")) { tex = gum; color = new Color(0.62f, 0.22f, 0.24f); }
                    else if (name.Contains("Tongue")) { tex = tongue; color = new Color(0.72f, 0.30f, 0.32f); }
                    else if (name.Contains("Cavity")) { tex = cavity; color = new Color(0.42f, 0.12f, 0.12f); }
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
            }
        }

        private static void Shot(Camera cam, string path, string label)
        {
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());

            var px = tex.GetPixels();
            int black = 0, white = 0;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].r < 0.1f) black++;
                else if (px[i].r > 0.9f) white++;
            }
            Debug.Log($"[FearTVShot] {label}: black%={100f*black/px.Length:F1} white%={100f*white/px.Length:F1} file={path}");
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
