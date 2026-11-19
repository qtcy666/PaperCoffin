using PaperCoffin.Game.Core;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 第一人称转头。挂在玩家标记（PlayerMarker）上，相机是它的子物体，
    /// 所以只绕 Y 轴转就能得到「站在原地左右看」的效果。
    ///
    /// 按键：A/D 或 ←/→。不做俯仰、不做鼠标视角（鼠标归点选交互用）。
    ///
    /// 朝向受「基准 + 限位」约束（见 <see cref="SetView"/>）：进门时基准朝向由
    /// <see cref="RoomPresenter"/> 按「入口所在墙的对立面 + 斜角」定下，
    /// 玩家只能在这个基准左右各转一小段，不会转到背后去。
    /// 转到背后这件事由 2D 插画承担（门画在画面下边缘），不靠真实转身。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerLook : MonoBehaviour
    {
        [Header("注入")]
        [Tooltip("状态管理器。校准期（界面 A）不接受转头输入；留空则一直可转")]
        [SerializeField]
        private GameStateManager stateManager;

        [Header("参数")]
        [Tooltip("转头角速度（度/秒）")]
        [SerializeField]
        private float turnSpeed = 110f;

        private float yaw;
        private float baseYaw;
        private float yawLimit = -1f;

        /// <summary>当前朝向（度，0 = 世界 +Z，逆时针为正）。</summary>
        public float Yaw
        {
            get { return yaw; }
        }

        /// <summary>限位中心（度）。进门时由表现层按入口墙定下。</summary>
        public float BaseYaw
        {
            get { return baseYaw; }
        }

        /// <summary>当前左右限位（度）；小于等于 0 表示不限位。</summary>
        public float YawLimit
        {
            get { return yawLimit; }
        }

        /// <summary>是否处于限位状态。</summary>
        public bool HasYawLimit
        {
            get { return yawLimit > 0f; }
        }

        /// <summary>直接设定朝向并立刻作用到 transform（不改限位）。</summary>
        public void SetYaw(float degrees)
        {
            yaw = Mathf.Repeat(degrees, 360f);
            transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>
        /// 设定「基准朝向 + 左右限位」，并把朝向立刻摆到基准上。
        /// 进门时用它：基准 = 入口所在墙的对立面（再加斜角），限位 = 房间 / 走廊的转头幅度。
        /// </summary>
        public void SetView(float baseDegrees, float limitDegrees)
        {
            baseYaw = Mathf.Repeat(baseDegrees, 360f);
            yawLimit = limitDegrees;
            SetYaw(baseYaw);
        }

        /// <summary>清掉限位，恢复自由转头。</summary>
        public void ClearViewLimit()
        {
            yawLimit = -1f;
        }

        /// <summary>水平朝向某个世界坐标（忽略高度差）。目标与本体重合时保持原朝向。</summary>
        public void FaceTowards(Vector3 worldTarget)
        {
            var direction = worldTarget - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            SetYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
        }

        private void Update()
        {
            if (stateManager != null && stateManager.CurrentPhase != Phase.Playing)
            {
                return;
            }

            var turn = Input.GetAxisRaw("Horizontal");
            if (Mathf.Abs(turn) < 0.01f)
            {
                return;
            }

            var next = yaw + turn * turnSpeed * Time.deltaTime;
            if (yawLimit > 0f)
            {
                // 以基准朝向为中心限位；DeltaAngle 负责 0/360 环绕。
                var offset = Mathf.Clamp(Mathf.DeltaAngle(baseYaw, next), -yawLimit, yawLimit);
                next = baseYaw + offset;
            }

            SetYaw(next);
        }
    }
}
