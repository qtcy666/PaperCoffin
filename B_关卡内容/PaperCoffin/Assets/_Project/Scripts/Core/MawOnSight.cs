using UnityEngine;

/// <summary>
/// 怪物面向玩家时张开血盆大口。
///
/// 用法：
///   1. 把脚本挂到角色的根物体上
///   2. Player 拖入玩家相机或玩家物体
///   3. 如果张嘴方向反了，把 direction 改成 -1
///
/// 原理：
///   模型带一根名为 jaw 的骨骼。这里不依赖它的局部坐标轴，
///   而是以角色自身的右方向（transform.right）为轴旋转下颌，
///   所以换模型/换导入设置都不会错轴。
/// </summary>
public class MawOnSight : MonoBehaviour
{
    [Header("检测条件")]
    [Tooltip("玩家物体，通常拖 Main Camera 或角色根节点")]
    public Transform player;

    [Tooltip("超过这个距离就不再张嘴（米）")]
    public float maxDistance = 15f;

    [Tooltip("玩家在这个夹角内才算“正面看到”（度）")]
    [Range(0f, 180f)] public float viewAngle = 55f;

    [Header("张嘴动作")]
    [Tooltip("最大张开角度（度）。45 大约是参考图的程度")]
    public float openDegrees = 45f;

    [Tooltip("张开速度（度/秒）")]
    public float openSpeed = 320f;

    [Tooltip("闭合速度（度/秒）")]
    public float closeSpeed = 180f;

    [Tooltip("如果张开方向反了，改成 -1")]
    public float direction = 1f;

    [Header("调试")]
    public bool forceOpen = false;

    private Transform jaw;
    private Quaternion jawRest;
    private float current;

    void Start()
    {
        // 在整棵层级里找名字含 jaw 的骨骼
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name.ToLowerInvariant().Contains("jaw"))
            {
                jaw = t;
                break;
            }
        }

        if (jaw != null)
        {
            jawRest = jaw.rotation;
        }
        else
        {
            Debug.LogError("MawOnSight: 模型里没有找到 jaw 骨骼，检查 FBX 是否完整导入了骨骼。");
        }
    }

    void LateUpdate()
    {
        if (jaw == null) return;

        bool shouldOpen = forceOpen || IsFacingPlayer();
        float target = shouldOpen ? openDegrees : 0f;
        float speed = shouldOpen ? openSpeed : closeSpeed;

        current = Mathf.MoveTowards(current, target, speed * Time.deltaTime);
        jaw.rotation = Quaternion.AngleAxis(current * direction, transform.right) * jawRest;
    }

    bool IsFacingPlayer()
    {
        if (player == null) return false;

        Vector3 to = player.position - transform.position;
        to.y = 0f;

        if (to.sqrMagnitude > maxDistance * maxDistance) return false;
        if (to.sqrMagnitude < 0.0001f) return true;

        return Vector3.Angle(transform.forward, to) <= viewAngle;
    }

    /// <summary>给剧情/音效用：嘴巴是否已经完全张开</summary>
    public bool IsFullyOpen => current >= openDegrees - 0.5f;

    /// <summary>手动触发一次张嘴（比如被攻击时）</summary>
    public void ForceOpen(float seconds)
    {
        CancelInvoke(nameof(ClearForceOpen));
        forceOpen = true;
        Invoke(nameof(ClearForceOpen), seconds);
    }

    void ClearForceOpen() => forceOpen = false;
}
