using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 一个区域在场景中的根。挂在 <c>Room_&lt;roomId&gt;</c> 根物体上。
    ///
    /// 出生点子物体命名约定 <c>EntryPoint_{doorId}</c>：从某扇门进来时落在哪个点。
    /// 出生点由生成器按「门锚点向房间中心内缩」预先算好坐标，运行时只查表，不做几何计算。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomView : MonoBehaviour
    {
        private const string EntryPointPrefix = "EntryPoint_";

        [Tooltip("区域 id，必须与 RoomDefinition.roomId 一致")]
        [SerializeField]
        private string roomId;

        [Tooltip("出生点。留空则运行时自动扫描子物体中名字以 EntryPoint_ 开头的对象")]
        [SerializeField]
        private Transform[] entryPoints = new Transform[0];

        private Dictionary<string, Transform> entryPointByDoorId;

        /// <summary>区域 id。</summary>
        public string RoomId
        {
            get { return roomId; }
        }

        private void Awake()
        {
            BuildEntryPointIndex();
        }

        /// <summary>构建 <c>doorId → 出生点</c> 索引。</summary>
        public void BuildEntryPointIndex()
        {
            entryPointByDoorId = new Dictionary<string, Transform>(System.StringComparer.Ordinal);

            var source = entryPoints;
            if (source == null || source.Length == 0)
            {
                // 自动扫描：生成器可以直接把出生点作为子物体创建，不必回填数组。
                var scanned = new List<Transform>();
                for (var i = 0; i < transform.childCount; i++)
                {
                    var child = transform.GetChild(i);
                    if (child.name.StartsWith(EntryPointPrefix, System.StringComparison.Ordinal))
                    {
                        scanned.Add(child);
                    }
                }

                source = scanned.ToArray();
            }

            for (var i = 0; i < source.Length; i++)
            {
                var point = source[i];
                if (point == null)
                {
                    continue;
                }

                var doorId = point.name.StartsWith(EntryPointPrefix, System.StringComparison.Ordinal)
                    ? point.name.Substring(EntryPointPrefix.Length)
                    : point.name;

                if (!entryPointByDoorId.ContainsKey(doorId))
                {
                    entryPointByDoorId.Add(doorId, point);
                }
            }
        }

        /// <summary>
        /// 取从某扇门进来时的出生点。找不到返回 null（调用方自行回落到区域中心）。
        /// </summary>
        public Transform GetEntryPoint(string doorId)
        {
            if (entryPointByDoorId == null)
            {
                BuildEntryPointIndex();
            }

            if (string.IsNullOrEmpty(doorId))
            {
                return null;
            }

            Transform point;
            return entryPointByDoorId.TryGetValue(doorId, out point) ? point : null;
        }

        /// <summary>区域中心的世界坐标（按子物体包围盒估算，供相机与回落出生点使用）。</summary>
        public Vector3 GetCenter()
        {
            return transform.position;
        }

        /// <summary>整块区域的显隐。切场景式移动靠这个，不做真实位移。</summary>
        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }
    }
}
