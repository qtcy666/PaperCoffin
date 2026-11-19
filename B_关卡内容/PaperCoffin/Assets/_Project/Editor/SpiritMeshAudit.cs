using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 纸灵模型审计：把 FBX 里所有 Renderer / 材质 / 贴图 / 骨骼一次性导出成文本。
    /// 用来判断「身体网格到底有没有导出」「口腔牙齿贴图绑到了哪」。
    /// 用法：-batchmode -executeMethod PaperCoffin.Editor.SpiritMeshAudit.Run
    /// </summary>
    public static class SpiritMeshAudit
    {
        private const string OutPath = "D:/Unity_Hub/.workbuddy/tmp/spirit_mesh_audit.txt";
        private static readonly string[] Forms =
        {
            "paper-spirit",
            "paper-spirit-maw-closed",
            "paper-spirit-maw-open"
        };

        [MenuItem("PaperCoffin/Diagnostics/Audit Spirit Meshes")]
        public static void Run()
        {
            var sb = new StringBuilder(4096);
            foreach (var form in Forms)
            {
                var prefab = Resources.Load<GameObject>("Art/Spirit3D/" + form);
                sb.AppendLine("================ " + form + " ================");
                if (prefab == null) { sb.AppendLine("  MISSING"); continue; }

                var inst = Object.Instantiate(prefab);
                sb.AppendLine("  [Renderer 清单]");
                var rends = inst.GetComponentsInChildren<Renderer>(true);
                for (var i = 0; i < rends.Length; i++)
                {
                    var r = rends[i];
                    var path = PathOf(r.transform, inst.transform);
                    var verts = 0; var tris = 0;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                    { verts = smr.sharedMesh.vertexCount; tris = smr.sharedMesh.triangles.Length / 3; }
                    else
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) { verts = mf.sharedMesh.vertexCount; tris = mf.sharedMesh.triangles.Length / 3; }
                    }
                    var mats = r.sharedMaterials;
                    var matNames = "";
                    for (var m = 0; m < mats.Length; m++)
                        matNames += (m > 0 ? "," : "") + (mats[m] != null ? mats[m].name : "null");
                    var b = r.bounds;
                    sb.AppendLine($"  - {r.name}  type={r.GetType().Name}  path={path}");
                    sb.AppendLine($"      verts={verts} tris={tris}  mats=[{matNames}]");
                    sb.AppendLine($"      worldBounds c={b.center.ToString("F2")} s={b.size.ToString("F2")}  enabled={r.enabled} active={r.gameObject.activeInHierarchy}");
                }

                sb.AppendLine("  [材质 → 贴图]");
                var seen = new System.Collections.Generic.HashSet<string>();
                for (var i = 0; i < rends.Length; i++)
                {
                    foreach (var mat in rends[i].sharedMaterials)
                    {
                        if (mat == null || !seen.Add(mat.name)) continue;
                        sb.AppendLine("  * " + mat.name + "  shader=" + (mat.shader != null ? mat.shader.name : "null"));
                        foreach (var name in new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_BumpMap", "_EmissionMap" })
                        {
                            if (!mat.HasProperty(name)) continue;
                            var tex = mat.GetTexture(name);
                            sb.AppendLine("      " + name + " = " + (tex != null ? tex.name + " (" + tex.width + "x" + tex.height + ")" : "<null>"));
                        }
                        if (mat.HasProperty("_BaseColor"))
                            sb.AppendLine("      _BaseColor = " + mat.GetColor("_BaseColor"));
                    }
                }

                sb.AppendLine("  [骨骼]");
                var trs = inst.GetComponentsInChildren<Transform>(true);
                var boneSb = new StringBuilder();
                for (var i = 0; i < trs.Length; i++) boneSb.Append(trs[i].name).Append(' ');
                sb.AppendLine("      " + boneSb);

                Object.DestroyImmediate(inst);
            }

            // 贴图资源本身
            sb.AppendLine("================ 贴图资源 ================");
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Art/Spirit3D" });
            foreach (var g in guids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                sb.AppendLine("  " + p + "  " + (t != null ? t.width + "x" + t.height : "?"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
            File.WriteAllText(OutPath, sb.ToString());
            Debug.Log("[SpiritMeshAudit] 写出 " + OutPath);
        }

        private static string PathOf(Transform t, Transform root)
        {
            var s = t.name;
            var p = t.parent;
            while (p != null && p != root) { s = p.name + "/" + s; p = p.parent; }
            return s;
        }
    }
}
