using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 运行时取景预览：按 Ghost3DConfrontationDirector 的参数，
    /// 渲出「遭遇 / 三段瞬移 / 贴脸 / 最远处」各机位，用于人眼确认人形、口腔贴图、布光与距离雾。
    /// 用法：-batchmode -executeMethod PaperCoffin.Editor.SpiritPreviewRenderer.RenderAll -quit
    /// </summary>
    public static class SpiritPreviewRenderer
    {
        private const string OutDir = "D:/Unity_Hub/.workbuddy/tmp/preview";
        private const int W = 900;
        private const int H = 900;

        // 与运行时一致
        private const float SpiritHeight = 2.05f;
        private const float CameraEyeY = 1.55f;
        private const float Fov = 72f;
        private const float FogStart = 6.8f;
        private const float FogEnd = 14.2f;

        private static Light _rim;
        private static Light _face;
        private static Light _maw;

        [MenuItem("PaperCoffin/Diagnostics/Render Spirit Preview")]
        public static void RenderAll()
        {
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("PrevCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.007f, 0.006f, 0.008f);
            cam.fieldOfView = Fov;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 150f;
            cam.transform.position = new Vector3(0f, CameraEyeY, 0f);
            cam.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            BuildVoid();
            BuildLights();

            var shots = new[]
            {
                new CamShot("01_encounter", "paper-spirit-maw-closed", 0f, 3.2f, 1.025f, false),
                new CamShot("02_step1", "paper-spirit-maw-closed", 9f, 7.6f, 1.025f, false),
                new CamShot("03_step2", "paper-spirit-maw-closed", -8f, 3.5f, 1.025f, false),
                new CamShot("04_face_closed", "paper-spirit-maw-closed", 0f, 0.56f, 0.70f, true),
                new CamShot("05_face_open", "paper-spirit-maw-open", 0f, 0.56f, 0.70f, true),
                new CamShot("06_face_open_wide", "paper-spirit-maw-open", 5f, 0.85f, 0.70f, true),
                new CamShot("05b_face_open_jaw45", "paper-spirit-maw-open", 0f, 0.56f, 0.70f, true, 45f),
                new CamShot("05c_face_open_jaw60", "paper-spirit-maw-open", 0f, 0.56f, 0.70f, true, 60f),
                new CamShot("07_step2_open", "paper-spirit-maw-open", -6f, 3.5f, 1.025f, false),
                new CamShot("08_full_body", "paper-spirit-maw-closed", 0f, 4.2f, 1.025f, false),
                // ★ 最远处（纸灵初始站位）：验证距离雾是否只剩一层隐约轮廓
                new CamShot("09_far_start", "paper-spirit-maw-closed", 0f, 13f, 1.025f, false),
                // ★ 材质槽位图：每个槽一个纯色，用来确认「口腔内壁到底是哪块几何」
                new CamShot("10_slotmap", "paper-spirit-maw-open", 0f, 0.56f, 0.70f, true),
            };

            foreach (var s in shots)
            {
                var prefab = Resources.Load<GameObject>("Art/Spirit3D/" + s.Form);
                if (prefab == null) { sb.AppendLine("MISSING " + s.Form); continue; }

                var root = new GameObject("RT_Root").transform;
                var pivot = new GameObject("RT_Pivot").transform;
                pivot.SetParent(root, false);
                pivot.localRotation = Quaternion.Euler(90f, 0f, 0f);

                var inst = (GameObject)Object.Instantiate(prefab);
                inst.transform.SetParent(pivot, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                if (s.Name == "10_slotmap") SlotMap(inst.transform);
                else ApplyMaterials(inst.transform, sb);
                var rends = inst.GetComponentsInChildren<Renderer>(true);
                var b = VisibleBounds(rends);
                var scale = SpiritHeight / Mathf.Max(b.size.y, 0.001f);
                pivot.localPosition = -b.center;
                root.localScale = Vector3.one * scale;

                var dir = Quaternion.Euler(0f, 180f + s.Yaw, 0f) * Vector3.forward;
                var pos = cam.transform.position + dir * s.Dist;
                pos.y = s.Y;
                root.position = pos;
                root.rotation = Quaternion.LookRotation(
                    new Vector3(cam.transform.position.x - pos.x, 0f, cam.transform.position.z - pos.z).normalized,
                    Vector3.up);

                if (s.Lean)
                    root.rotation = root.rotation * Quaternion.Euler(-8f, 0f, 0f);

                if (s.Jaw > 0f) OpenJaw(inst.transform, s.Jaw);

                // SkinnedMeshRenderer 的蒙皮矩阵在实例化当帧还没更新，直接渲染会被拉伸成
                // 「碎纸铺满整个画面」的假象。先同步一次并空渲一帧，再出正式图。
                Physics.SyncTransforms();
                Canvas.ForceUpdateCanvases();

                var headPos = HeadCenter(inst.transform, root.position);
                var isOpen = s.Form.Contains("maw-open");
                AimLights(cam, headPos, isOpen);
                SetupThroat(cam, headPos, isOpen);
                Shot(cam, OutDir + "/_warmup.png");
                Shot(cam, OutDir + "/" + s.Name + ".png");
                sb.AppendLine($"{s.Name}: dist={s.Dist} y={s.Y} yaw={s.Yaw} " +
                              $"modelH={b.size.y:F3} scale={scale:F3} head=" + headPos.ToString("F2") +
                              " screen=" + cam.WorldToScreenPoint(headPos).ToString("F0"));

                Object.DestroyImmediate(root.gameObject);
            }

            File.WriteAllText(OutDir + "/dump.txt", sb.ToString());
            Debug.Log("[SpiritPreviewRenderer] 完成 → " + OutDir);
        }

        /// <summary>
        /// 姿态层对比图：同一机位分别渲「绑定 T-pose / 垂手僵立 / 贴脸前伸」，
        /// 用于人眼确认程序化姿态求解后的手臂方向确实朝下、前伸确实朝正脸。
        /// 用法：-batchmode -executeMethod PaperCoffin.Editor.SpiritPreviewRenderer.RenderPoseComparison -quit
        /// </summary>
        [MenuItem("PaperCoffin/Diagnostics/Render Spirit Pose Comparison")]
        public static void RenderPoseComparison()
        {
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("PoseCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.007f, 0.006f, 0.008f);
            cam.fieldOfView = Fov;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 150f;
            cam.transform.position = new Vector3(0f, CameraEyeY, 0f);
            cam.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            BuildVoid();
            BuildLights();

            var prefab = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-closed");
            if (prefab == null) { Debug.LogError("[姿态预览] 找不到纸灵 FBX"); return; }

            var names = new[] { "pose_00_bind", "pose_01_drop", "pose_02_reach" };
            for (var mode = 0; mode < 3; mode++)
            {
                var root = new GameObject("Pose_Root").transform;
                var pivot = new GameObject("Pose_Pivot").transform;
                pivot.SetParent(root, false);
                pivot.localRotation = Quaternion.Euler(90f, 0f, 0f);

                var inst = (GameObject)Object.Instantiate(prefab);
                inst.transform.SetParent(pivot, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                ApplyMaterials(inst.transform, sb);
                var rends = inst.GetComponentsInChildren<Renderer>(true);
                var b = VisibleBounds(rends);
                var scale = SpiritHeight / Mathf.Max(b.size.y, 0.001f);
                pivot.localPosition = -b.center;
                root.localScale = Vector3.one * scale;

                // 与 08_full_body 完全相同的固定机位，三张图可直接对比。
                var dir = Quaternion.Euler(0f, 180f, 0f) * Vector3.forward;
                var pos = cam.transform.position + dir * 4.2f;
                pos.y = 1.025f;
                root.position = pos;
                root.rotation = Quaternion.LookRotation(
                    new Vector3(cam.transform.position.x - pos.x, 0f,
                                cam.transform.position.z - pos.z).normalized, Vector3.up);

                // root 的世界变换定好之后再求解（求解用的是世界方向）。
                if (mode > 0) ApplyPoseArms(inst.transform, mode);

                Physics.SyncTransforms();
                Canvas.ForceUpdateCanvases();
                var headPos = HeadCenter(inst.transform, root.position);
                AimLights(cam, headPos, false);
                SetupThroat(cam, headPos, false);
                Shot(cam, OutDir + "/_pose_warmup.png");
                Shot(cam, OutDir + "/" + names[mode] + ".png");
                Debug.Log("[姿态预览] 已出图 " + names[mode] + "  mode=" + mode);
                Object.DestroyImmediate(root.gameObject);
            }
            File.WriteAllText(OutDir + "/pose_dump.txt", sb.ToString());
        }

        /// <summary>
        /// 与 Ghost3DConfrontationDirector.RebuildPoseBases 同一套求解：
        /// 骨架几何定方向 + FromToRotation 反算上臂局部 delta。
        /// mode：1=垂手（10° 僵硬微张），2=贴脸前伸。
        /// </summary>
        private static void ApplyPoseArms(Transform modelRoot, int mode)
        {
            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            var hip = FindBone(all, "hips");
            var head = FindBone(all, "head");
            var sl = FindBone(all, "shoulder.L");
            var sr = FindBone(all, "shoulder.R");
            if (hip == null || head == null || sl == null || sr == null)
            {
                Debug.LogError("[姿态预览] 缺少 hips/head/shoulder 基准骨骼");
                return;
            }

            var up = (head.position - hip.position).normalized;
            var right = (sr.position - sl.position).normalized;
            var down = -up;
            var fwd = Vector3.Cross(right, up).normalized;   // +Z = 正脸（FacingCamera 约定）
            var s = Mathf.Sin(10f * Mathf.Deg2Rad);
            var c = Mathf.Cos(10f * Mathf.Deg2Rad);

            for (var i = 0; i < 2; i++)
            {
                var side = i == 0 ? "L" : "R";
                var sign = i == 0 ? -1f : 1f;
                var upper = FindBone(all, "upper_arm." + side);
                var lower = FindBone(all, "lower_arm." + side);
                if (upper == null || lower == null || upper.parent == null) continue;

                var target = mode == 1
                    ? (down * c + right * (s * sign)).normalized
                    : (fwd * 0.88f + down * 0.28f + right * (0.22f * sign)).normalized;

                var rest = upper.localRotation;
                var P = upper.parent.rotation;
                upper.localRotation = rest;
                var d = (Quaternion.Inverse(P * rest) * (lower.position - upper.position)).normalized;
                upper.localRotation = rest;

                var want = Quaternion.Inverse(rest) * (Quaternion.Inverse(P) * target);
                upper.localRotation = rest * Quaternion.FromToRotation(d, want);
            }
        }

        private static Transform FindBone(Transform[] all, string name)
        {
            for (var i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) return all[i];
            return null;
        }

        private struct CamShot
        {
            public readonly string Name;
            public readonly string Form;
            public readonly float Yaw;
            public readonly float Dist;
            public readonly float Y;
            public readonly bool Lean;
            public readonly float Jaw;

            public CamShot(string n, string f, float yaw, float dist, float y, bool lean, float jaw = 0f)
            {
                Name = n; Form = f; Yaw = yaw; Dist = dist; Y = y; Lean = lean; Jaw = jaw;
            }
        }

        /// <summary>调试：直接按「槽位索引」刷色 —— 0青 1红 2绿 3蓝 4品红，排除一切名字匹配的歧义。</summary>
        private static void SlotMap(Transform root)
        {
            var cols = new[]
            {
                new Color(0f, 1f, 1f), new Color(1f, 0f, 0f), new Color(0f, 1f, 0f),
                new Color(0f, 0.4f, 1f), new Color(1f, 0f, 0.9f),
            };
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var m = new Material(unlit);
                    m.SetColor("_BaseColor", cols[Mathf.Min(i, cols.Length - 1)]);
                    mats[i] = m;
                }
                if (r is SkinnedMeshRenderer smr) smr.sharedMaterials = mats;
                else r.sharedMaterials = mats;
            }
        }

        /// <summary>把 jaw 骨绕自身 X 轴转开，复刻游戏里「张嘴」的那一下。</summary>
        private static void OpenJaw(Transform root, float deg)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "jaw") continue;
                t.localRotation = t.localRotation * Quaternion.AngleAxis(deg, Vector3.right);
                return;
            }
        }

        /// <summary>头部网格的包围盒中心 —— 运行时 HeadPosition 的等价物。</summary>
        private static Vector3 HeadCenter(Transform inst, Vector3 fallback)
        {
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var n = r.name;
                if (n == "HeadShell.001" || n == "PaperSpiritHeadOpen") return r.bounds.center;
            }
            return fallback;
        }

        /// <summary>与运行时同一套跟随逻辑：轮廓光在头后、面部光在头前、口腔灯在唇齿之间。</summary>
        private static void AimLights(Camera cam, Vector3 headPos, bool mawOpen)
        {
            var toCam = (cam.transform.position - headPos).normalized;
            var back = -toCam;

            if (_face != null)
                _face.transform.position = headPos + toCam * 1.35f + Vector3.up * 0.25f;
            if (_rim != null)
                _rim.transform.position = headPos + back * 1.6f + Vector3.up * 0.55f;
            if (_maw != null)
            {
                _maw.transform.position = headPos + toCam * 0.90f + Vector3.down * 0.02f;
                _maw.enabled = mawOpen;
                _maw.intensity = 2.4f;
            }
        }

        /// <summary>与运行时同参的「喉咙」遮挡体，用来确认尺寸与位置。</summary>
        private static void SetupThroat(Camera cam, Vector3 headPos, bool open)
        {
            var prev = GameObject.Find("PrevThroat");
            if (prev != null) Object.DestroyImmediate(prev);
            if (!open) return;

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "PrevThroat";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var toCam = (cam.transform.position - headPos).normalized;
            go.transform.position = headPos + toCam * 0.030f + Vector3.down * 0.072f;
            go.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);
            go.transform.localScale = new Vector3(0.155f, 0.120f, 0.082f);
            go.GetComponent<MeshRenderer>().sharedMaterial =
                Make(lit, null, new Color(0.030f, 0.005f, 0.005f), 0.55f, true, 0.5f,
                     new Color(0.16f, 0.02f, 0.015f));
        }

        private static void BuildLights()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.012f, 0.012f, 0.016f);

            // 距离雾：与运行时同参数
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.007f, 0.006f, 0.008f);
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(0.78f, 0.84f, 1f);
            key.intensity = 1.15f;
            key.shadows = LightShadows.Soft;
            key.transform.position = new Vector3(2.5f, 6.5f, 4.5f);
            key.transform.rotation = Quaternion.Euler(38f, 200f, 0f);

            _rim = new GameObject("Rim").AddComponent<Light>();
            _rim.type = LightType.Point;
            _rim.color = new Color(0.55f, 0.68f, 1f);
            _rim.intensity = 11f;
            _rim.range = 9f;

            _face = new GameObject("Face").AddComponent<Light>();
            _face.type = LightType.Point;
            _face.color = new Color(1f, 0.72f, 0.52f);
            _face.intensity = 7.5f;
            _face.range = 5.5f;

            _maw = new GameObject("Maw").AddComponent<Light>();
            _maw.type = LightType.Point;
            _maw.color = new Color(1f, 0.23f, 0.11f);
            _maw.intensity = 2.4f;
            _maw.range = 2.2f;
        }

        private static void BuildVoid()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position = new Vector3(0f, 0f, -8f);
            floor.transform.localScale = new Vector3(6f, 1f, 6f);
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.GetComponent<MeshRenderer>().sharedMaterial = Make(lit, null, new Color(0.042f, 0.040f, 0.042f));

            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.transform.position = new Vector3(0f, 7f, -26f);
            wall.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            wall.transform.localScale = new Vector3(70f, 26f, 1f);
            Object.DestroyImmediate(wall.GetComponent<Collider>());
            wall.GetComponent<MeshRenderer>().sharedMaterial = Make(lit, null, new Color(0.055f, 0.052f, 0.058f));
        }

        /// <summary>与运行时 ApplyMaterials 完全一致的材质解析。</summary>
        private static void ApplyMaterials(Transform root, StringBuilder sb)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var headTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/head-bake7");
            var bodyTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/body-bake7");
            var cavityTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-cavity-baked");
            var gumTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-gum-baked");
            var tongueTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-tongue-baked");
            var teethTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-teeth-baked");

            sb.AppendLine($"  tex head={headTex != null} body={bodyTex != null} cavity={cavityTex != null} " +
                          $"gum={gumTex != null} tongue={tongueTex != null} teeth={teethTex != null}");

            var headMat = Make(lit, headTex, new Color(1f, 0.98f, 0.94f), 0.16f, false, 0.05f);
            var bodyMat = Make(lit, bodyTex, Color.white, 0.12f, false, 0.05f);
            var cavityMat = Make(lit, cavityTex, new Color(1f, 0.93f, 0.88f), 0.20f, true, 0.16f, new Color(0.30f, 0.045f, 0.035f));
            var gumMat = Make(lit, gumTex, new Color(1f, 0.90f, 0.86f), 0.16f, true, 0.14f, new Color(0.28f, 0.04f, 0.04f));
            var tongueMat = Make(lit, tongueTex, new Color(1f, 0.92f, 0.90f), 0.26f, true, 0.15f, new Color(0.34f, 0.055f, 0.055f));
            var teethMat = Make(lit, teethTex, Color.white, 0.52f, false, 0.12f, new Color(0.26f, 0.20f, 0.15f));

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var isBody = r.name == "HeadShell";
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var src = mats[i] != null ? mats[i].name : "";
                    Material m;
                    if (src.Contains("Teeth")) m = teethMat;
                    else if (src.Contains("Gum")) m = gumMat;
                    else if (src.Contains("Tongue")) m = tongueMat;
                    else if (src.Contains("Cavity")) m = cavityMat;
                    else m = isBody ? bodyMat : headMat;
                    mats[i] = m;
                }
                if (r is SkinnedMeshRenderer smr) smr.sharedMaterials = mats;
                else r.sharedMaterials = mats;
            }
        }

        private static Material Make(Shader shader, Texture2D tex, Color tint, float smoothness = 0.15f,
            bool dbl = false, float emission = 0f, Color? emissionColor = null)
        {
            var mat = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (dbl && mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            if (emission > 0f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", (emissionColor ?? tint) * emission);
            }
            return mat;
        }

        private static Bounds VisibleBounds(Renderer[] rends)
        {
            var b = new Bounds();
            var has = false;
            foreach (var r in rends)
            {
                if (r == null || !r.enabled) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            return b;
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
            Grade(tex);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        /// <summary>
        /// 复刻 Volume 里的调色（曝光 −0.28 / ACES / 对比 +20 / 饱和 −34 / 暗角 0.46），
        /// 否则预览比实机亮一大截，参数会调错方向。
        /// </summary>
        private static void Grade(Texture2D tex)
        {
            var px = tex.GetPixels();
            const float exposure = 0.823f;   // 2^-0.28
            const float contrast = 1.20f;
            const float sat = 0.66f;
            var cx = W * 0.5f;
            var cy = H * 0.5f;
            var maxR = Mathf.Sqrt(cx * cx + cy * cy);
            for (var i = 0; i < px.Length; i++)
            {
                var x = i % W;
                var y = i / W;
                var c = px[i];
                var r = Aces(c.r * exposure);
                var g = Aces(c.g * exposure);
                var b = Aces(c.b * exposure);

                // 对比（围绕 0.5）
                r = Mathf.Clamp01((r - 0.5f) * contrast + 0.5f);
                g = Mathf.Clamp01((g - 0.5f) * contrast + 0.5f);
                b = Mathf.Clamp01((b - 0.5f) * contrast + 0.5f);

                // 饱和
                var lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                r = Mathf.Lerp(lum, r, sat);
                g = Mathf.Lerp(lum, g, sat);
                b = Mathf.Lerp(lum, b, sat);

                // 暗角
                var dx = (x - cx) / maxR;
                var dy = (y - cy) / maxR;
                var d = Mathf.Sqrt(dx * dx + dy * dy) * 1.41f;
                var vig = 1f - 0.46f * Mathf.SmoothStep(0.45f, 1.15f, d);

                px[i] = new Color(r * vig, g * vig, b * vig, 1f);
            }
            tex.SetPixels(px);
            tex.Apply();
        }

        private static float Aces(float v)
        {
            const float a = 2.51f, b = 0.03f, c = 2.43f, d = 0.59f, e = 0.14f;
            return Mathf.Clamp01((v * (a * v + b)) / (v * (c * v + d) + e));
        }
    }
}
