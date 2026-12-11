using System;
using System.Reflection;
using UnityEngine;
using PaperCoffin.EEG;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 对峙视角的「陀螺仪输入中枢」。
    ///
    /// 设计目标（本次需求）：
    ///   有陀螺仪 → 陀螺仪能转视角，鼠标同时也照样能转；
    ///   没有陀螺仪 / 掉线 / 玩家主动关掉 → 自动退回纯鼠标，视角不跳、其它交互零影响。
    ///
    /// 来源按优先级自动探测，玩法层只认 <see cref="SampleOffset"/> 的输出：
    ///   ① 外部 Push：头环 SDK、Python 桥、测试脚本直接调 <see cref="Push"/> /
    ///      <see cref="PushAngularVelocity"/>（适合只输出角速度 gx/gy/gz 的头环）
    ///   ② EEG 桥：<see cref="StressSample"/> 里的可选 gyro* 字段（WebSocket / TCP 桥）
    ///   ③ 本机传感器：新输入系统 AttitudeSensor，或旧输入系统 Input.gyro（手机 / 平板）
    ///
    /// 为什么输出「偏移」而不是「绝对角度」：
    ///   导演把本帧偏移与上一帧偏移的差值累加到 yaw/pitch 上，因此鼠标转过的角度
    ///   永远不会被陀螺仪的绝对姿态覆盖 —— 两者是叠加关系，不是互斥关系。
    ///   设备拔掉时偏移冻结（不衰减回零），视角停在原地，玩家可无缝继续用鼠标。
    /// </summary>
    public static class GyroLookInput
    {
        // ── 热调参镜像（由 Ghost3DConfrontationDirector.ApplyTuning 写入） ──────
        public static int Enabled = 1;              // 总开关：0=永不启用，1=自动探测
        public static float Sensitivity = 1f;       // 头转 1° → 视角转多少度
        public static float DeadzoneDeg = 1.5f;     // 死区：滤掉呼吸 / 手部微抖
        public static float SmoothSeconds = 0.08f;  // 一阶低通时间常数（秒）
        public static float MaxYawDeg = 75f;        // 左右偏转上限（度）
        public static float MaxPitchDeg = 60f;      // 上下偏转上限（度）
        public static float StaleSeconds = 1.5f;    // 超过此秒数没有新帧 → 视为掉线
        public static float InvertYaw = 1f;         // ±1：头环左右方向反了就改 -1
        public static float InvertPitch = 1f;       // ±1：头环上下方向反了就改 -1
        public static int AutoRecenter = 1;         // 1=进入对峙以当前姿态为正视；0=以 0° 为正视

        private const string SrcNone = "none";
        private const string SrcEeg = "eeg-bridge";
        private const string SrcDevice = "device-sensor";

        // ── 状态 ──────────────────────────────────────────────────────────
        private static bool s_userOn = true;        // G 键运行时开关
        private static float s_yaw, s_pitch, s_roll;            // 最新绝对姿态（度）
        private static float s_centerYaw, s_centerPitch;        // 回中基准
        private static float s_smoothYaw, s_smoothPitch;        // 平滑后的偏移（度）
        private static string s_source = SrcNone;
        private static float s_lastUpdate = -999f;              // Time.unscaledTime
        private static float s_lastExternal = -999f;
        private static float s_integrateAt = -1f;

        private static StressDirector s_stressDirector;
        private static float s_nextDirectorProbe;

        /// <summary>每次回中自增；导演据此把「偏移增量」归零，避免视角瞬跳。</summary>
        public static int RecenterVersion { get; private set; }

        /// <summary>当前是否真的有可用的新鲜姿态数据。</summary>
        public static bool Available
        {
            get
            {
                if (Enabled == 0 || !s_userOn || s_source == SrcNone) return false;
                return Time.unscaledTime - s_lastUpdate <= Mathf.Max(0.05f, StaleSeconds);
            }
        }

        public static bool UserEnabled => s_userOn;
        public static string SourceLabel => s_source;
        public static float YawDeg => s_yaw;
        public static float PitchDeg => s_pitch;

        // ── 对外接入点 ────────────────────────────────────────────────────

        /// <summary>
        /// 喂一帧「绝对姿态」（单位：度）。yaw 右转为正，pitch 抬头为正，roll 可填 0。
        /// 头环 SDK / Python 桥 / 测试脚本只要在主线程调用这一行即可接入，无需改动玩法代码。
        /// </summary>
        public static void Push(float yawDeg, float pitchDeg, float rollDeg, string source = "external")
        {
            s_yaw = Norm(yawDeg);
            s_pitch = Mathf.Clamp(pitchDeg, -89f, 89f);
            s_roll = Norm(rollDeg);
            Submit(string.IsNullOrEmpty(source) ? "external" : source, true);
        }

        /// <summary>
        /// 喂一帧「角速度」（单位：度/秒），内部按真实时间积分成姿态。
        /// 适合只输出陀螺仪原始 gx/gy/gz 而没有融合姿态的头环；与 Push 二选一，不要混用。
        /// </summary>
        public static void PushAngularVelocity(float yawDegPerSec, float pitchDegPerSec,
                                               string source = "external")
        {
            var now = Time.unscaledTime;
            if (s_integrateAt > 0f)
            {
                var dt = Mathf.Clamp(now - s_integrateAt, 0f, 0.25f);
                s_yaw += yawDegPerSec * dt;
                s_pitch += pitchDegPerSec * dt;
            }
            s_integrateAt = now;
            s_yaw = Norm(s_yaw);
            s_pitch = Mathf.Clamp(s_pitch, -89f, 89f);
            s_roll = 0f;
            Submit(string.IsNullOrEmpty(source) ? "external" : source, true);
        }

        /// <summary>把当前头部姿态设为「正视」基准。</summary>
        public static void Recenter()
        {
            s_centerYaw = s_yaw;
            s_centerPitch = s_pitch;
            s_smoothYaw = 0f;
            s_smoothPitch = 0f;
            RecenterVersion++;
        }

        /// <summary>G 键：运行时开关陀螺仪，不改变「鼠标始终可用」这一事实。</summary>
        public static void Toggle()
        {
            s_userOn = !s_userOn;
            Debug.Log("[对峙视角] 陀螺仪已" + (s_userOn ? "开启" : "关闭") + "（鼠标始终可用）");
        }

        /// <summary>进入一轮对峙时调用：重新探测来源，并把当前姿态作为正视基准。</summary>
        public static void Reset()
        {
            s_smoothYaw = 0f;
            s_smoothPitch = 0f;
            s_centerYaw = 0f;
            s_centerPitch = 0f;
            s_source = SrcNone;
            s_lastUpdate = -999f;
            s_lastExternal = -999f;
            s_integrateAt = -1f;
            s_stressDirector = null;
            s_nextDirectorProbe = 0f;
            Tick();
            if (AutoRecenter != 0) Recenter();
            else { s_centerYaw = 0f; s_centerPitch = 0f; RecenterVersion++; }
        }

        /// <summary>退出对峙时调用：释放本机传感器，清掉新鲜度，不影响下一轮 Reset。</summary>
        public static void Suspend()
        {
            DisableDeviceSensor();
            s_source = SrcNone;
            s_lastUpdate = -999f;
            s_lastExternal = -999f;
        }

        /// <summary>每帧调用一次（由导演在允许转视角的阶段调用）。</summary>
        public static void Tick()
        {
            // 外部 Push 优先级最高：短时间内不要被其它来源覆盖。
            if (Time.unscaledTime - s_lastExternal <= Mathf.Min(0.5f, Mathf.Max(0.05f, StaleSeconds)))
                return;

            float y, p, r;
            if (TryReadEegBridge(out y, out p, out r))
            {
                s_yaw = Norm(y);
                s_pitch = Mathf.Clamp(p, -89f, 89f);
                s_roll = Norm(r);
                Submit(SrcEeg, false);
                return;
            }

            if (TryReadDeviceSensor(out y, out p, out r))
            {
                s_yaw = Norm(y);
                s_pitch = Mathf.Clamp(p, -89f, 89f);
                s_roll = Norm(r);
                Submit(SrcDevice, false);
            }
            // 三者都没有：不刷新 s_lastUpdate，让它自然过期 → Available=false → 纯鼠标。
        }

        /// <summary>
        /// 返回相对基准的平滑偏移（度）。x=左右（右为正），y=上下（抬头为正）。
        /// 不可用时返回上一帧的值（冻结），保证导演算出的增量为 0，视角不会自己转回去。
        /// </summary>
        public static Vector2 SampleOffset(float dt)
        {
            if (!Available) return new Vector2(s_smoothYaw, s_smoothPitch);

            var rawYaw = Deadzoned((s_yaw - s_centerYaw) * Sensitivity * InvertYaw, DeadzoneDeg);
            var rawPitch = Deadzoned((s_pitch - s_centerPitch) * Sensitivity * InvertPitch, DeadzoneDeg);
            rawYaw = Mathf.Clamp(rawYaw, -MaxYawDeg, MaxYawDeg);
            rawPitch = Mathf.Clamp(rawPitch, -MaxPitchDeg, MaxPitchDeg);

            var k = 1f - Mathf.Exp(-Mathf.Max(dt, 0.0001f) / Mathf.Max(0.001f, SmoothSeconds));
            s_smoothYaw += (rawYaw - s_smoothYaw) * k;
            s_smoothPitch += (rawPitch - s_smoothPitch) * k;
            return new Vector2(s_smoothYaw, s_smoothPitch);
        }

        /// <summary>F3 诊断 / 日志用。</summary>
        public static string Describe()
        {
            if (Enabled == 0 || !s_userOn) return "陀螺仪 已关闭 → 纯鼠标";
            if (!Available) return "陀螺仪 未检测到/已掉线 → 纯鼠标";
            return "陀螺仪 " + s_source + "  yaw=" + s_yaw.ToString("F1") +
                   "° pitch=" + s_pitch.ToString("F1") + "°";
        }

        // ── 内部 ──────────────────────────────────────────────────────────

        private static void Submit(string source, bool external)
        {
            s_source = source;
            s_lastUpdate = Time.unscaledTime;
            if (external) s_lastExternal = s_lastUpdate;
        }

        private static float Norm(float deg)
        {
            return Mathf.Repeat(deg + 180f, 360f) - 180f;
        }

        private static float Deadzoned(float v, float dz)
        {
            if (dz <= 0f) return v;
            var a = Mathf.Abs(v);
            return a <= dz ? 0f : Mathf.Sign(v) * (a - dz);
        }

        /// <summary>从 EEG 桥的最新一帧读可选姿态字段；旧桥不带该字段时 gyroValid=false。</summary>
        private static bool TryReadEegBridge(out float y, out float p, out float r)
        {
            y = p = r = 0f;
            if (Time.unscaledTime >= s_nextDirectorProbe)
            {
                s_nextDirectorProbe = Time.unscaledTime + 0.5f;
                if (s_stressDirector == null)
                {
                    try { s_stressDirector = UnityEngine.Object.FindAnyObjectByType<StressDirector>(); }
                    catch { s_stressDirector = null; }
                }
            }

            var src = s_stressDirector != null ? s_stressDirector.Source : null;
            if (src == null || !src.IsConnected) return false;

            var sample = src.Latest;
            if (!sample.gyroValid) return false;
            y = sample.gyroYaw;
            p = sample.gyroPitch;
            r = sample.gyroRoll;
            return true;
        }

        // ── 本机姿态传感器（反射，避免硬依赖 InputSystem 程序集） ─────────────
        private static bool s_deviceProbed;
        private static PropertyInfo s_sensorCurrent;
        private static PropertyInfo s_attitudeProp;
        private static MethodInfo s_attitudeRead;
        private static MethodInfo s_enableDevice;
        private static MethodInfo s_disableDevice;
        private static object s_deviceRef;
        private static bool s_deviceEnabled;

        private static void ProbeDeviceSensor()
        {
            if (s_deviceProbed) return;
            s_deviceProbed = true;
            try
            {
                var sensorType = Type.GetType("UnityEngine.InputSystem.AttitudeSensor, Unity.InputSystem");
                if (sensorType != null)
                {
                    s_sensorCurrent = sensorType.GetProperty("current",
                        BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                    s_attitudeProp = sensorType.GetProperty("attitude",
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                    if (s_attitudeProp != null) s_attitudeRead = FindReadValue(s_attitudeProp.PropertyType);
                }

                var inputSystemType = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
                if (inputSystemType != null)
                {
                    foreach (var m in inputSystemType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.IsGenericMethod || m.GetParameters().Length != 1) continue;
                        if (m.Name == "EnableDevice") s_enableDevice = m;
                        else if (m.Name == "DisableDevice") s_disableDevice = m;
                    }
                }
            }
            catch { /* 没有 InputSystem 包时静默降级 */ }
        }

        private static MethodInfo FindReadValue(Type type)
        {
            var t = type;
            while (t != null)
            {
                var m = t.GetMethod("ReadValue", Type.EmptyTypes);
                if (m != null) return m;
                t = t.BaseType;
            }
            return null;
        }

        private static bool TryReadDeviceSensor(out float y, out float p, out float r)
        {
            y = p = r = 0f;
            ProbeDeviceSensor();

            object sensor = null;
            if (s_sensorCurrent != null)
            {
                try { sensor = s_sensorCurrent.GetValue(null, null); }
                catch { sensor = null; }
            }

            if (sensor != null && s_attitudeProp != null && s_attitudeRead != null)
            {
                try
                {
                    if (!s_deviceEnabled || !ReferenceEquals(s_deviceRef, sensor))
                    {
                        s_deviceRef = sensor;
                        s_enableDevice?.Invoke(null, new[] { sensor });
                        s_deviceEnabled = true;
                    }
                    var ctrl = s_attitudeProp.GetValue(sensor, null);
                    var v = s_attitudeRead.Invoke(ctrl, null);
                    if (v is Quaternion q && q != Quaternion.identity)
                    {
                        var e = q.eulerAngles;
                        y = Norm(e.y);
                        p = -Norm(e.x);   // 抬头为正，与鼠标 delta.y 同向
                        r = Norm(e.z);
                        if (Mathf.Abs(y) + Mathf.Abs(p) > 0.01f) return true;
                    }
                }
                catch { /* 传感器不可用 */ }
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            try
            {
                if (!Input.gyro.enabled) Input.gyro.enabled = true;
                var q2 = Input.gyro.attitude;
                if (q2 != Quaternion.identity)
                {
                    var e2 = q2.eulerAngles;
                    y = Norm(e2.y);
                    p = -Norm(e2.x);
                    r = Norm(e2.z);
                    if (Mathf.Abs(y) + Mathf.Abs(p) > 0.01f) return true;
                }
            }
            catch { /* 桌面端通常没有陀螺仪 */ }
#endif
            return false;
        }

        private static void DisableDeviceSensor()
        {
            if (s_deviceEnabled && s_deviceRef != null)
            {
                try { s_disableDevice?.Invoke(null, new[] { s_deviceRef }); }
                catch { }
            }
            s_deviceEnabled = false;
#if ENABLE_LEGACY_INPUT_MANAGER
            try { if (Input.gyro.enabled) Input.gyro.enabled = false; }
            catch { }
#endif
        }
    }
}
