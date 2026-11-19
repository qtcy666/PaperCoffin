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

        // ── ①遭遇 / ②渐黑 / ③转场（秒） ──────────────────────────────
        public float encounterSeconds = 2.6f;        // 遭遇时静止凝视时长
        public float encounterDarkSeconds = 1.35f;   // 视野渐黑时长
        public float transferBlackHold = 0.28f;      // 全黑保持（无缝切换瞬间）
        public float transferFadeIn = 0.80f;         // 淡入对峙空间

        // ── ④瞬移（秒 / 米） ─────────────────────────────────────────
        public float holdMin = 0.75f;                // 两次瞬移之间的最短停留
        public float holdMax = 1.25f;                // 最长停留（每次随机）
        public float blinkFlashSeconds = 0.10f;      // 瞬移黑闪时长
        public float spiritHeight = 2.05f;           // 纸灵高度（米）
        public float cameraEyeY = 1.55f;             // 视点高度（米）
        public float farZ = -13f;                    // 起点距离（米，负数=相机前方）
        public float step2Dist = 7.6f;               // 第二段距离（米）
        public float step3Dist = 3.5f;               // 第三段距离（米）
        public float nearDist = 0.56f;               // ⑤贴脸距离（米，越小越贴近）
        public float behindDist = 0.85f;             // 背后出现距离（米）
        public float peekDist = 0.95f;               // 左右探头距离（米）

        // ── 黑雾可视范围 ──────────────────────────────────────────────
        public float fogStart = 6.8f;                // 雾起始距离（米）
        public float fogEnd = 14.2f;                 // 雾全黑距离（米）
        public float fogR = 0.007f;                  // 雾颜色 R（0~1）
        public float fogG = 0.006f;
        public float fogB = 0.008f;

        // ── 判定 ──────────────────────────────────────────────────────
        public float behindCheck = 1.5f;             // 背后多久没被回头看到就探头（秒）
        public float focusAngle = 20f;               // 视为「看向纸灵」的视角半角（度）
        public float gazeRequired = 1.45f;           // 一次击退需要的累计注视（秒）
        public float distractionLimit = 12f;         // 一直不看纸灵多久判负（秒）
        public float candleFocusAngle = 13f;
        public float candleGazeRequired = 1.6f;
        public float peekSeconds = 0.32f;            // 探头动画时长（秒）
        public int chargeCountToWin = 3;             // 几次击退结束对峙

        // ── 恢复 / 输入 ───────────────────────────────────────────────
        public float repelStruggle = 0.75f;          // ⑥挣扎时长（秒）
        public float repelAwayHold = 1.0f;           // ⑥传送到视野外后的静止（秒）
        public float finalRepelSeconds = 1.9f;
        public float restoreDarkSeconds = 0.55f;
        public float restoreLightSeconds = 0.80f;
        public float lookSensitivity = 2.0f;         // 鼠标灵敏度（越大转得越快）

        // ── 灯光强度 ──────────────────────────────────────────────────
        public float keyIntensity = 1.15f;           // 冷白主光
        public float rimIntensity = 11f;             // 背后冷蓝轮廓光
        public float faceIntensity = 7.5f;           // 暖色面部补光
        public float mawIntensity = 1.2f;            // 血盆大口的暖暗红光
        public float mawRange = 2.2f;                // 口腔灯射程（米）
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
            d.behindDist = Mathf.Clamp(d.behindDist, 0.25f, 6f);
            d.peekDist = Mathf.Clamp(d.peekDist, 0.25f, 6f);
            d.fogStart = Mathf.Clamp(d.fogStart, 0.5f, 120f);
            d.fogEnd = Mathf.Clamp(d.fogEnd, d.fogStart + 0.1f, 200f);
            d.fogR = Mathf.Clamp01(d.fogR);
            d.fogG = Mathf.Clamp01(d.fogG);
            d.fogB = Mathf.Clamp01(d.fogB);
            d.behindCheck = Mathf.Clamp(d.behindCheck, 0.2f, 20f);
            d.focusAngle = Mathf.Clamp(d.focusAngle, 3f, 89f);
            d.gazeRequired = Mathf.Clamp(d.gazeRequired, 0.2f, 30f);
            d.distractionLimit = Mathf.Clamp(d.distractionLimit, 1f, 120f);
            d.candleFocusAngle = Mathf.Clamp(d.candleFocusAngle, 3f, 89f);
            d.candleGazeRequired = Mathf.Clamp(d.candleGazeRequired, 0.2f, 30f);
            d.peekSeconds = Mathf.Clamp(d.peekSeconds, 0.05f, 3f);
            d.chargeCountToWin = Mathf.Clamp(d.chargeCountToWin, 1, 10);
            d.repelStruggle = Mathf.Clamp(d.repelStruggle, 0.05f, 10f);
            d.repelAwayHold = Mathf.Clamp(d.repelAwayHold, 0f, 10f);
            d.finalRepelSeconds = Mathf.Clamp(d.finalRepelSeconds, 0.2f, 20f);
            d.restoreDarkSeconds = Mathf.Clamp(d.restoreDarkSeconds, 0f, 10f);
            d.restoreLightSeconds = Mathf.Clamp(d.restoreLightSeconds, 0f, 10f);
            d.lookSensitivity = Mathf.Clamp(d.lookSensitivity, 0.1f, 20f);
            d.keyIntensity = Mathf.Clamp(d.keyIntensity, 0f, 20f);
            d.rimIntensity = Mathf.Clamp(d.rimIntensity, 0f, 40f);
            d.faceIntensity = Mathf.Clamp(d.faceIntensity, 0f, 40f);
            d.mawIntensity = Mathf.Clamp(d.mawIntensity, 0f, 20f);
            d.mawRange = Mathf.Clamp(d.mawRange, 0.1f, 20f);
        }
    }
}
