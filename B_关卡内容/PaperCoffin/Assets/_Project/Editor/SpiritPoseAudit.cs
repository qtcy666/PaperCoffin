using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 纸灵「程序化垂手姿态」求解校验。EditMode 下即可运行，不需要进 PlayMode。
    ///
    /// 姿态层不硬编码 ±70°，而是用骨架几何（髋→头=上、左肩→右肩=右）反算四元数。
    /// 本脚本把这些几何量和求解结果全部打印出来，用于确认：
    ///   1. 扶正后 up 确实接近世界 +Y（人是站着的）；
    ///   2. 绑定姿态的手臂确实外张（这就是玩家看到「张开双手」的原因）；
    ///   3. 求解后的手臂方向与目标方向误差 &lt; 1°；
    ///   4. 叉乘得到的「前」与双眼相对头部的方向一致（否则贴脸抬手会往后伸）。
    /// 菜单：Paper Coffin → 姿态 → 校验垂手求解
    /// </summary>
    public static class SpiritPoseAudit
    {
        private const string ClosedPath = "Assets/Resources/Art/Spirit3D/paper-spirit-maw-closed.fbx";
        private const string OpenPath = "Assets/Resources/Art/Spirit3D/paper-spirit-maw-open.fbx";

        /// <summary>批处理一次性完成「数值校验 + 同机位对比图」。</summary>
        public static void RunAll()
        {
            Run();
            SpiritPreviewRenderer.RenderPoseComparison();
        }

        [MenuItem("Paper Coffin/姿态/校验垂手求解")]
        public static void Run()
        {
            var closed = AssetDatabase.LoadAssetAtPath<GameObject>(ClosedPath);
            var open = AssetDatabase.LoadAssetAtPath<GameObject>(OpenPath);
            if (closed == null)
            {
                Debug.LogError("[姿态校验] 找不到 " + ClosedPath);
                return;
            }

            var root = new GameObject("PoseAuditRoot").transform;
            root.rotation = Quaternion.identity;
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root, false);
            pivot.localRotation = Quaternion.Euler(90f, 0f, 0f);

            try
            {
                AuditOne("闭嘴版", closed, pivot);
                if (open != null) AuditOne("张嘴版", open, pivot);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }

        private static void AuditOne(string label, GameObject prefab, Transform pivot)
        {
            var inst = Object.Instantiate(prefab, pivot);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var map = new Dictionary<string, Transform>();
            var restMap = new Dictionary<string, Quaternion>();
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (string.IsNullOrEmpty(t.name) || map.ContainsKey(t.name)) continue;
                map[t.name] = t;
                restMap[t.name] = t.localRotation;
            }

            Vector3 hip, head, sl, sr;
            if (!TryPos(map, "hips", out hip) || !TryPos(map, "head", out head) ||
                !TryPos(map, "shoulder.L", out sl) || !TryPos(map, "shoulder.R", out sr))
            {
                Debug.LogError("[姿态校验] " + label + " 缺少 hips/head/shoulder 骨骼");
                return;
            }

            var up = (head - hip).normalized;
            var right = (sr - sl).normalized;
            var down = -up;
            // right × up = +Z；FacingCamera 用 LookRotation 让「模型 +Z」正对相机，
            // 所以 +Z 就是正脸 / 前伸方向。写反会让贴脸抬手朝身后伸。
            var fwd = Vector3.Cross(right, up).normalized;
            Debug.Log("[姿态校验] " + label +
                      " up=" + F(up) + " down=" + F(down) + " right=" + F(right) + " fwd=" + F(fwd) +
                      "  fwd.z=" + fwd.z.ToString("F3") + "（应约 +1）");

            var s = Mathf.Sin(10f * Mathf.Deg2Rad);
            var c = Mathf.Cos(10f * Mathf.Deg2Rad);
            AuditArm(label, map, restMap, "L", (down * c - right * s).normalized,
                     (fwd * 0.88f + down * 0.28f - right * 0.22f).normalized, down, fwd);
            AuditArm(label, map, restMap, "R", (down * c + right * s).normalized,
                     (fwd * 0.88f + down * 0.28f + right * 0.22f).normalized, down, fwd);

            Object.DestroyImmediate(inst);
        }

        private static void AuditArm(string label, Dictionary<string, Transform> map,
                                     Dictionary<string, Quaternion> restMap,
                                     string side, Vector3 targetWorld, Vector3 reachWorld,
                                     Vector3 down, Vector3 fwd)
        {
            var upperName = "upper_arm." + side;
            var lowerName = "lower_arm." + side;
            Transform upper, lower;
            Quaternion rest;
            if (!map.TryGetValue(upperName, out upper) || !map.TryGetValue(lowerName, out lower) ||
                !restMap.TryGetValue(upperName, out rest))
            {
                Debug.LogError("[姿态校验] " + label + " 缺少 " + upperName + "/" + lowerName);
                return;
            }

            var P = upper.parent != null ? upper.parent.rotation : Quaternion.identity;
            var restWorld = P * rest;

            var saved = upper.localRotation;
            upper.localRotation = rest;
            var bindWorld = (lower.position - upper.position).normalized;
            var d = (Quaternion.Inverse(restWorld) * (lower.position - upper.position)).normalized;
            upper.localRotation = saved;

            var want = Quaternion.Inverse(rest) * (Quaternion.Inverse(P) * targetWorld);
            var delta = Quaternion.FromToRotation(d, want);

            // 应用求解结果，量出实际肘方向与目标方向的误差。
            upper.localRotation = rest * delta;
            var after = (lower.position - upper.position).normalized;
            var handDown = Vector3.Dot(after, down);
            upper.localRotation = saved;

            // 再用同一套求解算「贴脸前伸」，确认方向确实朝正脸（+Z）而不是往后。
            var wantReach = Quaternion.Inverse(rest) * (Quaternion.Inverse(P) * reachWorld);
            var reachDelta = Quaternion.FromToRotation(d, wantReach);
            upper.localRotation = rest * reachDelta;
            var afterReach = (lower.position - upper.position).normalized;
            upper.localRotation = saved;

            Debug.Log("[姿态校验] " + label + " " + upperName +
                      " 绑定外张角=" + Vector3.Angle(bindWorld, down).ToString("F1") + "°" +
                      "  垂手误差=" + Vector3.Angle(after, targetWorld).ToString("F2") + "°" +
                      "  朝下分量=" + handDown.ToString("F3") +
                      "  前伸误差=" + Vector3.Angle(afterReach, reachWorld).ToString("F2") + "°" +
                      "  前伸朝脸分量=" + Vector3.Dot(afterReach, fwd).ToString("F3") +
                      "  （前伸朝脸分量应 > 0）");
        }

        private static bool TryPos(Dictionary<string, Transform> map, string name, out Vector3 pos)
        {
            Transform t;
            if (map.TryGetValue(name, out t) && t != null) { pos = t.position; return true; }
            pos = Vector3.zero;
            return false;
        }

        private static string F(Vector3 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
        }
    }
}
