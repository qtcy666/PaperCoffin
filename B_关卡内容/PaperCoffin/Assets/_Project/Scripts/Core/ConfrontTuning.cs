using System;
using System.IO;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 对峙参数的可编辑镜像：字段名与 Ghost3DConfrontationDirector 的常量一一对应。
    /// 组长不需要 Unity、不需要重新编译，改这份 JSON 的文本即可调整节奏/距离/雾/灯光。
    /// </summary>
    [Serializable]
    public sealed class ConfrontTuningData
    {
        // 这是一个给人类看的说明字段，程序会忽略它；不要删。
        public string _说明 = "改完保存即可，游戏内约 1 秒自动生效，无需重启。数值写错会自动夹回安全范围。";

        // ── ①开场突脸 / ②变黑 / ③转场（秒 / 米） ──────────────────────
        public int openingScareEnabled = 1;          // 1=遭遇即突脸；0=回退旧的「远景凝视 + 背景渐暗」
        public float openingFromDist = 1.6f;         // 开场扑脸的起点距离（米），终点固定 nearDist
        public float openingRushSeconds = 0.12f;     // 从起点扑到脸上的时长（秒，越短越突然）
        public float openingHoldSeconds = 0.55f;     // 贴脸定格时长（秒）
        public float blackoutSeconds = 0.22f;        // 画面变黑时长（秒）
        public float encounterSeconds = 2.6f;        // 回退模式：旧远景静止凝视时长
        public float encounterDarkSeconds = 1.35f;   // 回退模式：旧背景渐暗时长
        public float transferBlackHold = 0.28f;      // 全黑保持（无缝切换瞬间）
        public float transferFadeIn = 0.80f;         // 淡入对峙空间

        // ── ④ 瞬移 / 突脸四阶段（秒 / 米） ────────────────────────────────
        public float holdMin = 0.75f;                // 两次瞬移之间的最短停留
        public float holdMax = 1.25f;                // 最长停留（每次随机）
        public float blinkFlashSeconds = 0.10f;      // 瞬移 / 再出现黑闪时长
        public float spiritHeight = 2.05f;           // 纸灵高度（米）
        public float cameraEyeY = 1.55f;             // 视点高度（米）
        public float farZ = -13f;                    // 起点距离（米，负数=相机前方）
        public float step2Dist = 7.6f;               // ① 移动：第 1 段瞬移落点（米）
        public float step3Dist = 3.5f;               // ① 移动：第 2 段落点 = 「设定最近距离」，到达后隐藏（米）
        public float nearDist = 0.56f;               // ④ 冲刺终点：贴脸距离（米，越小越贴近）

        // 突脸四阶段：移动 → 隐藏 → 再出现 → 冲刺（顺序固定，只有正面形式）
        public float approachHold = 0.35f;           // ① 移动结束、隐藏之前的静止一拍（秒）
        public float vanishSeconds = 0.45f;          // ② 隐藏持续时间（秒）
        public float reappearDist = 2.2f;            // ③ 再出现：目标正面附近的水平距离（米）
        public float reappearYaw = 8f;               // ③ 再出现：正面左右随机偏角上限（度，硬夹 0~45，永不落到背后）
        public float reappearHold = 0.16f;           // ③ 再出现后停顿（秒）
        public float rushSeconds = 0.22f;            // ④ 冲刺：从再出现点冲到脸上的时长（秒，越小越猛）
        public int blinkCountMin = 1;                // 逼近瞬移次数下限（1~3 均匀随机，1=远处一次到位）
        public int blinkCountMax = 3;                // 逼近瞬移次数上限

        // ── 黑雾可视范围 ──────────────────────────────────────────────
        public float fogStart = 6.8f;                // 雾起始距离（米）
        public float fogEnd = 14.2f;                 // 雾全黑距离（米）
        public float fogR = 0.007f;                  // 雾颜色 R（0~1）
        public float fogG = 0.006f;
        public float fogB = 0.008f;

        // ── 判定 ──────────────────────────────────────────────────────
        public float focusAngle = 20f;               // 视为「看向纸灵」的视角半角（度）
        public float gazeRequired = 1.45f;           // 一次击退需要的累计注视（秒）
        public float distractionLimit = 12f;         // 一直不看纸灵多久判负（秒）
        public float candleFocusAngle = 13f;
        public float candleGazeRequired = 1.6f;
        public int chargeCountToWin = 3;             // 几次击退结束对峙

        // ── 恢复 / 输入 ───────────────────────────────────────────────
        public float repelStruggle = 0.75f;          // ⑥挣扎时长（秒）
        public float repelAwayHold = 1.0f;           // ⑥传送到最远处并隐藏后的基准静止（秒）
        public float hiddenFootstepMin = 0.6f;       // ⑥隐身时脚步声最短随机间隔（秒）
        public float hiddenFootstepMax = 1.8f;       // ⑥隐身时脚步声最长随机间隔（秒）
        public float nextAttackMinMultiplier = 2f;   // ⑥下一次攻势间隔下限 = repelAwayHold × 此值
        public float nextAttackMaxMultiplier = 3f;   // ⑥下一次攻势间隔上限 = repelAwayHold × 此值
        public float finalRepelSeconds = 1.9f;
        public float restoreDarkSeconds = 0.55f;
        public float restoreLightSeconds = 0.80f;
        public float lookSensitivity = 2.0f;         // 鼠标灵敏度（越大转得越快）

        // ── 陀螺仪视角（可选输入；无设备 / 掉线时自动退回纯鼠标） ─────────────
        public int gyroEnabled = 1;                  // 总开关：1=自动探测，0=永不启用（纯鼠标）
        public float gyroSensitivity = 1f;           // 头转 1° → 视角转多少度
        public float gyroDeadzoneDeg = 1.5f;         // 死区（度）：滤掉呼吸 / 手抖
        public float gyroSmoothSeconds = 0.08f;      // 一阶低通时间常数（秒）
        public float gyroMaxYawDeg = 75f;            // 左右偏转上限（度）
        public float gyroMaxPitchDeg = 60f;          // 上下偏转上限（度）
        public float gyroStaleSeconds = 1.5f;        // 多久没新姿态帧视为掉线（秒）
        public float gyroInvertYaw = 1f;             // ±1：头环左右反了改成 -1
        public float gyroInvertPitch = 1f;           // ±1：头环上下反了改成 -1
        public int gyroAutoRecenter = 1;             // 1=进入对峙以当前姿态为正视；0=以 0° 为正视

        // ── 灯光强度 ──────────────────────────────────────────────────
        public float keyIntensity = 1.15f;           // 冷白主光
        public float rimIntensity = 11f;             // 背后冷蓝轮廓光
        public float faceIntensity = 7.5f;           // 暖色面部补光
        public float mawIntensity = 1.2f;            // 血盆大口的暖暗红光
        public float mawRange = 2.2f;                // 口腔灯射程（米）

        // ── 纸灵姿态层（程序化姿态，无需 Animator / 动画文件）────────────────
        // 说明：手臂「垂下」的角度不是写死的常量，而是运行时按骨骼几何自动求解；
        // 这里开放的是姿态的「风格」与「幅度」，改完保存即可热生效。
        public int poseEnabled = 1;                  // 总开关：1=启用姿态层，0=回退到旧版站桩
        public float armSpreadDeg = 10f;             // 垂手时向外微张（僵硬微张质感；0=完全贴身）
        public float shoulderTuckDeg = 3f;           // 肩内收
        public float elbowBendDeg = 8f;              // 肘微屈
        public float fingerCurlDeg = 0f;             // 手指轻握（0=僵直；正负可翻转弯曲方向）
        public float poseBlendSeconds = 0.35f;       // 阶段间姿态淡入淡出时长（秒）

        // 各阶段微摆 / 附加动作幅度
        public float encounterAmp = 0.30f;           // 遭遇阶段微摆幅度（刻意保持「一动不动」）
        public float legSwingDeg = 9f;               // 转场飘浮摆腿
        public float landRecoilDeg = 6f;             // 瞬移落地僵直回弹
        public float landRecoilSeconds = 0.18f;      // 回弹衰减时长
        public float armFlailDeg = 22f;              // 击退甩臂
        public float collapseDeg = 18f;              // 溃散时手臂失力垂落

        // 贴脸抬手前伸：与相机距离联动，越近抬得越少（防近裁剪面把半只手削掉）
        public float gazeReachWeight = 1f;           // 抬手最大权重（0~1）
        public float reachNearDist = 0.8f;           // 距离 ≤ 此值 → 抬手降到最小
        public float reachFarDist = 2.2f;            // 距离 ≥ 此值 → 抬手全幅
        public float reachMinWeight = 0.25f;         // 最近距离时保留的抬手权重
        public float reachForwardSign = 1f;          // 前伸方向符号；若手往后伸，改成 -1
    }

    /// <summary>
    /// 从游戏包外读取 /confrontation_tuning.json。
    /// Windows：Builds/confrontation_tuning.json（与 exe 同级）
    /// macOS  ：App 所在文件夹/confrontation_tuning.json（与 .app 同级）
    /// 编辑器 ：项目根目录/confrontation_tuning.json
    /// 都不存在时，会在 <see cref="Application.persistentDataPath"/> 写一份带默认值的模板。
    /// </summary>
    public static class ConfrontTuning
    {
        public const string FileName = "confrontation_tuning.json";

        private static ConfrontTuningData s_data;
        private static string s_path;
        private static DateTime s_stamp;
        private static float s_nextPoll;

        public static ConfrontTuningData Data
        {
            get { Load(); return s_data; }
        }

        public static string LoadedPath
        {
            get { Load(); return s_path; }
        }

        /// <summary>每帧调用，约每 0.75 秒检查一次文件是否被外部修改。</summary>
        public static bool PollHotReload()
        {
            if (Time.unscaledTime < s_nextPoll) return false;
            s_nextPoll = Time.unscaledTime + 0.75f;
            Load();
            if (string.IsNullOrEmpty(s_path) || !File.Exists(s_path)) return false;
            var stamp = File.GetLastWriteTimeUtc(s_path);
            if (stamp == s_stamp) return false;
            s_stamp = stamp;
            Load(); // 二次读取，拿到外部刚保存的内容
            return true;
        }

        private static void Load()
        {
            if (s_data != null) return;

            s_data = new ConfrontTuningData();
            s_path = ResolveExistingPath();
            if (string.IsNullOrEmpty(s_path))
            {
                // 没有外部配置：把默认值写成模板，方便组长直接改。
                s_path = PreferredWritePath();
                WriteTemplate(s_path);
                Debug.Log("[对峙调参] 首次运行，已生成默认配置：" + s_path);
                return;
            }

            try
            {
                var json = File.ReadAllText(s_path);
                var loaded = JsonUtility.FromJson<ConfrontTuningData>(json);
                if (loaded != null)
                {
                    s_data = loaded;
                    s_stamp = File.GetLastWriteTimeUtc(s_path);
                    Debug.Log("[对峙调参] 已加载：" + s_path);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[对峙调参] 读取失败，使用默认值。" + s_path + "\n" + e.Message);
            }
            Clamp(s_data);
        }

        /// <summary>供 director 在热重载后重新夹取并应用。</summary>
        public static void Refresh()
        {
            s_data = null;
            s_path = null;
            s_stamp = default(DateTime);
            Load();
        }

        private static string ResolveExistingPath()
        {
            foreach (var p in CandidatePaths())
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            return null;
        }

        private static string PreferredWritePath()
        {
            // 优先写到 exe/app 同级；不可写时退回 persistentDataPath。
            var candidates = CandidatePaths();
            if (candidates.Count > 0)
            {
                try
                {
                    var dir = Path.GetDirectoryName(candidates[0]);
                    Directory.CreateDirectory(dir);
                    var probe = Path.Combine(dir, ".write_test");
                    File.WriteAllText(probe, "x");
                    File.Delete(probe);
                    return candidates[0];
                }
                catch { /* 落到 persistentDataPath */ }
            }
            return Path.Combine(Application.persistentDataPath, FileName);
        }

        private static System.Collections.Generic.List<string> CandidatePaths()
        {
            var list = new System.Collections.Generic.List<string>();
            var data = Application.dataPath.Replace('\\', '/');
            var root = Directory.GetParent(data)?.FullName; // Win: Builds；Editor: 项目根

#if UNITY_EDITOR
            root = Directory.GetParent(Application.dataPath)?.FullName;
#else
#if UNITY_STANDALONE_OSX
            // dataPath 可能是 App.app/Contents 或 App.app/Contents/Resources/Data（版本差异）。
            // 统一用 ".app/" 切出 bundle，再取它的父目录 = 与 .app 同级的文件夹。
            var appMarker = data.IndexOf(".app/", StringComparison.OrdinalIgnoreCase);
            if (appMarker >= 0)
            {
                var bundle = data.Substring(0, appMarker + 4); // 含 .app
                root = Directory.GetParent(bundle)?.FullName;
            }
            else
            {
                root = Directory.GetParent(data)?.FullName;
            }
#endif
#endif
            if (!string.IsNullOrEmpty(root)) list.Add(Path.Combine(root, FileName));
            list.Add(Path.Combine(Application.persistentDataPath, FileName));
            return list;
        }

        private static void WriteTemplate(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonUtility.ToJson(new ConfrontTuningData(), true),
                    new System.Text.UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[对峙调参] 模板写入失败：" + path + "\n" + e.Message);
            }
        }

        private static void Clamp(ConfrontTuningData d)
        {
            d.holdMin = Mathf.Clamp(d.holdMin, 0.15f, 5f);
            d.holdMax = Mathf.Clamp(d.holdMax, d.holdMin, 6f);
            d.blinkFlashSeconds = Mathf.Clamp(d.blinkFlashSeconds, 0f, 1f);
            d.encounterSeconds = Mathf.Clamp(d.encounterSeconds, 0.2f, 20f);
            d.encounterDarkSeconds = Mathf.Clamp(d.encounterDarkSeconds, 0.05f, 20f);
            d.transferBlackHold = Mathf.Clamp(d.transferBlackHold, 0f, 5f);
            d.transferFadeIn = Mathf.Clamp(d.transferFadeIn, 0f, 5f);
            d.spiritHeight = Mathf.Clamp(d.spiritHeight, 0.5f, 8f);
            d.cameraEyeY = Mathf.Clamp(d.cameraEyeY, 0.2f, 4f);
            d.farZ = Mathf.Clamp(d.farZ, -60f, -3f);
            d.step2Dist = Mathf.Clamp(d.step2Dist, 2f, 40f);
            d.step3Dist = Mathf.Clamp(d.step3Dist, 1f, 30f);
            d.nearDist = Mathf.Clamp(d.nearDist, 0.25f, 6f);
            // 开场突脸：起点必须比贴脸终点更远，否则「扑上来」会变成「往后退」。
            d.openingScareEnabled = Mathf.Clamp(d.openingScareEnabled, 0, 1);
            d.openingFromDist = Mathf.Clamp(d.openingFromDist, d.nearDist + 0.1f, 20f);
            d.openingRushSeconds = Mathf.Clamp(d.openingRushSeconds, 0.03f, 2f);
            d.openingHoldSeconds = Mathf.Clamp(d.openingHoldSeconds, 0.05f, 10f);
            d.blackoutSeconds = Mathf.Clamp(d.blackoutSeconds, 0.03f, 5f);
            // 突脸四阶段：夹取顺序即执行顺序，保证「隐藏前距离 ≥ 再出现距离 > 贴脸距离」。
            d.approachHold = Mathf.Clamp(d.approachHold, 0f, 3f);
            d.vanishSeconds = Mathf.Clamp(d.vanishSeconds, 0.05f, 5f);
            var reappearMax = Mathf.Max(d.step3Dist, d.nearDist + 0.2f);
            d.reappearDist = Mathf.Clamp(d.reappearDist, d.nearDist + 0.1f, reappearMax);
            d.reappearYaw = Mathf.Clamp(d.reappearYaw, 0f, 45f); // 上限 45°：只可能在正面半球
            d.reappearHold = Mathf.Clamp(d.reappearHold, 0f, 2f);
            d.rushSeconds = Mathf.Clamp(d.rushSeconds, 0.05f, 2f);
            d.blinkCountMin = Mathf.Clamp(d.blinkCountMin, 1, 3);
            d.blinkCountMax = Mathf.Clamp(d.blinkCountMax, d.blinkCountMin, 3);
            d.fogStart = Mathf.Clamp(d.fogStart, 0.5f, 120f);
            d.fogEnd = Mathf.Clamp(d.fogEnd, d.fogStart + 0.1f, 200f);
            d.fogR = Mathf.Clamp01(d.fogR);
            d.fogG = Mathf.Clamp01(d.fogG);
            d.fogB = Mathf.Clamp01(d.fogB);
            d.focusAngle = Mathf.Clamp(d.focusAngle, 3f, 89f);
            d.gazeRequired = Mathf.Clamp(d.gazeRequired, 0.2f, 30f);
            d.distractionLimit = Mathf.Clamp(d.distractionLimit, 1f, 120f);
            d.candleFocusAngle = Mathf.Clamp(d.candleFocusAngle, 3f, 89f);
            d.candleGazeRequired = Mathf.Clamp(d.candleGazeRequired, 0.2f, 30f);
            d.chargeCountToWin = Mathf.Clamp(d.chargeCountToWin, 1, 10);
            d.repelStruggle = Mathf.Clamp(d.repelStruggle, 0.05f, 10f);
            d.repelAwayHold = Mathf.Clamp(d.repelAwayHold, 0.2f, 10f);
            d.hiddenFootstepMin = Mathf.Clamp(d.hiddenFootstepMin, 0.1f, 10f);
            d.hiddenFootstepMax = Mathf.Clamp(d.hiddenFootstepMax, d.hiddenFootstepMin, 20f);
            d.nextAttackMinMultiplier = Mathf.Clamp(d.nextAttackMinMultiplier, 1f, 10f);
            d.nextAttackMaxMultiplier = Mathf.Clamp(d.nextAttackMaxMultiplier, d.nextAttackMinMultiplier, 12f);
            d.finalRepelSeconds = Mathf.Clamp(d.finalRepelSeconds, 0.2f, 20f);
            d.restoreDarkSeconds = Mathf.Clamp(d.restoreDarkSeconds, 0f, 10f);
            d.restoreLightSeconds = Mathf.Clamp(d.restoreLightSeconds, 0f, 10f);
            d.lookSensitivity = Mathf.Clamp(d.lookSensitivity, 0.1f, 20f);
            d.gyroEnabled = Mathf.Clamp(d.gyroEnabled, 0, 1);
            d.gyroSensitivity = Mathf.Clamp(d.gyroSensitivity, 0.05f, 8f);
            d.gyroDeadzoneDeg = Mathf.Clamp(d.gyroDeadzoneDeg, 0f, 20f);
            d.gyroSmoothSeconds = Mathf.Clamp(d.gyroSmoothSeconds, 0.001f, 1f);
            d.gyroMaxYawDeg = Mathf.Clamp(d.gyroMaxYawDeg, 5f, 180f);
            d.gyroMaxPitchDeg = Mathf.Clamp(d.gyroMaxPitchDeg, 5f, 85f);
            d.gyroStaleSeconds = Mathf.Clamp(d.gyroStaleSeconds, 0.1f, 10f);
            d.gyroInvertYaw = d.gyroInvertYaw >= 0f ? 1f : -1f;
            d.gyroInvertPitch = d.gyroInvertPitch >= 0f ? 1f : -1f;
            d.gyroAutoRecenter = Mathf.Clamp(d.gyroAutoRecenter, 0, 1);
            d.keyIntensity = Mathf.Clamp(d.keyIntensity, 0f, 20f);
            d.rimIntensity = Mathf.Clamp(d.rimIntensity, 0f, 40f);
            d.faceIntensity = Mathf.Clamp(d.faceIntensity, 0f, 40f);
            d.mawIntensity = Mathf.Clamp(d.mawIntensity, 0f, 20f);
            d.mawRange = Mathf.Clamp(d.mawRange, 0.1f, 20f);

            // ── 姿态层 ────────────────────────────────────────────────
            d.poseEnabled = Mathf.Clamp(d.poseEnabled, 0, 1);
            d.armSpreadDeg = Mathf.Clamp(d.armSpreadDeg, 0f, 35f);
            d.shoulderTuckDeg = Mathf.Clamp(d.shoulderTuckDeg, 0f, 20f);
            d.elbowBendDeg = Mathf.Clamp(d.elbowBendDeg, 0f, 35f);
            d.fingerCurlDeg = Mathf.Clamp(d.fingerCurlDeg, -35f, 35f);
            d.poseBlendSeconds = Mathf.Clamp(d.poseBlendSeconds, 0.02f, 3f);
            d.encounterAmp = Mathf.Clamp(d.encounterAmp, 0f, 1f);
            d.legSwingDeg = Mathf.Clamp(d.legSwingDeg, 0f, 35f);
            d.landRecoilDeg = Mathf.Clamp(d.landRecoilDeg, 0f, 25f);
            d.landRecoilSeconds = Mathf.Clamp(d.landRecoilSeconds, 0.03f, 2f);
            d.armFlailDeg = Mathf.Clamp(d.armFlailDeg, 0f, 60f);
            d.collapseDeg = Mathf.Clamp(d.collapseDeg, 0f, 50f);
            d.gazeReachWeight = Mathf.Clamp01(d.gazeReachWeight);
            d.reachNearDist = Mathf.Clamp(d.reachNearDist, 0.1f, 10f);
            d.reachFarDist = Mathf.Clamp(d.reachFarDist, d.reachNearDist + 0.1f, 20f);
            d.reachMinWeight = Mathf.Clamp01(d.reachMinWeight);
            d.reachForwardSign = d.reachForwardSign >= 0f ? 1f : -1f;
        }
    }
}
