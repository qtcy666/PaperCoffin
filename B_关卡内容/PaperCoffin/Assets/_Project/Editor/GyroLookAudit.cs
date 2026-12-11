using UnityEditor;
using UnityEngine;
using PaperCoffin.Game.Core;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 对峙视角「陀螺仪输入」三分支自检。EditMode 下即可运行，不需要真硬件或 PlayMode。
    ///
    /// 验证本次需求的三件事：
    ///   ① 没有姿态数据 → Available=false，输出偏移为 0（纯鼠标，行为零变化）；
    ///   ② 有姿态数据 → 可用，偏移按死区 / 灵敏度 / 上限收敛，
    ///      且导演只叠加「偏移增量」，鼠标已经转过的角度不会被覆盖；
    ///   ③ 手动关闭 / 掉线 → 偏移冻结，不回弹，重新开启可继续。
    ///
    /// 菜单：Paper Coffin → 视角 → 校验陀螺仪降级
    /// 批处理：-executeMethod PaperCoffin.Editor.GyroLookAudit.RunAll
    /// </summary>
    public static class GyroLookAudit
    {
        public static void RunAll() { Run(); }

        [MenuItem("Paper Coffin/视角/校验陀螺仪降级")]
        public static void Run()
        {
            // 先把热调参值固定成已知量，结束后原样恢复，避免自检污染编辑器会话。
            int e0 = GyroLookInput.Enabled;
            float s0 = GyroLookInput.Sensitivity;
            float d0 = GyroLookInput.DeadzoneDeg;
            float sm0 = GyroLookInput.SmoothSeconds;
            float my0 = GyroLookInput.MaxYawDeg;
            float mp0 = GyroLookInput.MaxPitchDeg;
            float st0 = GyroLookInput.StaleSeconds;
            float iy0 = GyroLookInput.InvertYaw;
            float ip0 = GyroLookInput.InvertPitch;
            int ar0 = GyroLookInput.AutoRecenter;

            GyroLookInput.Enabled = 1;
            GyroLookInput.Sensitivity = 1f;
            GyroLookInput.DeadzoneDeg = 1.5f;
            GyroLookInput.SmoothSeconds = 0.02f;
            GyroLookInput.MaxYawDeg = 75f;
            GyroLookInput.MaxPitchDeg = 60f;
            GyroLookInput.StaleSeconds = 1.5f;
            GyroLookInput.InvertYaw = 1f;
            GyroLookInput.InvertPitch = 1f;
            GyroLookInput.AutoRecenter = 1;

            try
            {
                // ① 无设备：没有任何来源提交数据
                GyroLookInput.Reset();
                bool noDevice = !GyroLookInput.Available;
                var offNone = GyroLookInput.SampleOffset(0.016f);

                // ② 有设备：模拟头环 SDK 推一帧绝对姿态 20° / 10°
                GyroLookInput.Push(20f, 10f, 0f, "audit");
                bool withDevice = GyroLookInput.Available;
                var off20 = Settle();
                // 死区 1.5° → 期望 (18.5, 8.5)
                bool deadzoneOk = Vector2.Distance(off20, new Vector2(18.5f, 8.5f)) < 0.1f;

                // ③ 鼠标共存：假设玩家已用鼠标转了 45°，头环再转到 30°
                float yaw = 45f;
                var last = off20;
                GyroLookInput.Push(30f, 10f, 0f, "audit");
                var off30 = Settle();
                yaw += off30.x - last.x;   // 导演只叠加增量
                bool coexistOk = yaw > 45f && yaw < 60f;   // 鼠标那 45° 被完整保留

                // ④ 手动关闭：Available=false，但偏移冻结（不衰减回零）
                GyroLookInput.Toggle();
                bool offState = !GyroLookInput.Available;
                var frozen = GyroLookInput.SampleOffset(0.016f);
                bool frozenOk = Vector2.Distance(frozen, off30) < 0.0001f;

                // ⑤ 重新开启 + 回中：版本号自增，导演据此跳过一帧避免瞬跳
                GyroLookInput.Toggle();
                int v0 = GyroLookInput.RecenterVersion;
                GyroLookInput.Recenter();
                int v1 = GyroLookInput.RecenterVersion;
                bool recenterOk = v1 == v0 + 1 && GyroLookInput.Available;

                // ⑥ 极端姿态被夹到上限内
                GyroLookInput.Push(500f, -500f, 0f, "audit");
                var clamped = Settle();
                bool clampOk = Mathf.Abs(clamped.x) <= 75.01f && Mathf.Abs(clamped.y) <= 60.01f;

                bool pass = noDevice && offNone.magnitude < 0.0001f && withDevice &&
                            deadzoneOk && coexistOk && offState && frozenOk &&
                            recenterOk && clampOk;

                var msg = "[陀螺仪校验] " + (pass ? "GYRO_AUDIT=OK" : "GYRO_AUDIT=FAIL") +
                          "\n  ① 无设备 Available=false: " + noDevice + "  偏移=" + offNone.ToString("F2") +
                          "\n  ② 有设备 Available=true: " + withDevice + "  收敛=" + off20.ToString("F2") +
                          "  期望=(18.5, 8.5)  死区=" + deadzoneOk +
                          "\n  ③ 鼠标 45° + 头环增量 → yaw=" + yaw.ToString("F2") + "  共存=" + coexistOk +
                          "\n  ④ G 关闭冻结: " + offState + " / " + frozen.ToString("F2") + "  冻结=" + frozenOk +
                          "\n  ⑤ 回中版本 " + v0 + "→" + v1 + "  " + recenterOk +
                          "\n  ⑥ 极端姿态夹取 " + clamped.ToString("F2") + "  " + clampOk;
                if (pass) Debug.Log(msg);
                else Debug.LogError(msg);
            }
            finally
            {
                GyroLookInput.Enabled = e0;
                GyroLookInput.Sensitivity = s0;
                GyroLookInput.DeadzoneDeg = d0;
                GyroLookInput.SmoothSeconds = sm0;
                GyroLookInput.MaxYawDeg = my0;
                GyroLookInput.MaxPitchDeg = mp0;
                GyroLookInput.StaleSeconds = st0;
                GyroLookInput.InvertYaw = iy0;
                GyroLookInput.InvertPitch = ip0;
                GyroLookInput.AutoRecenter = ar0;
                GyroLookInput.Reset();
            }
        }

        private static Vector2 Settle()
        {
            var v = Vector2.zero;
            for (int i = 0; i < 300; i++) v = GyroLookInput.SampleOffset(0.016f);
            return v;
        }
    }
}
