using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 显示设置自举：全屏一律按「显示器原生分辨率」渲染，窗口模式保持 16:9。
    ///
    /// 为什么需要它（本次「全屏模糊」的根因）：
    /// Unity 会把上一次运行的分辨率写进注册表/PlayerPrefs
    /// （<c>Screenmanager Resolution Width/Height</c> 与 <c>Resolution Use Native</c>）。
    /// 本工程的 PlayerSettings 默认窗口是 1024×768、且从来没有任何代码调用
    /// <see cref="Screen.SetResolution"/>，于是玩家一旦进过全屏，
    /// 之后每次全屏都停在那个小分辨率上被拉满屏幕 —— 画面自然糊、字号也像被放大。
    ///
    /// 现在的策略：
    /// ① 启动时若处于全屏，直接用 <see cref="Display.systemWidth"/>（显示器原生像素）重建交换链；
    /// ② 窗口模式用 16:9 的 1600×900（只在首次运行时设定，之后尊重玩家自己拉的窗口）；
    /// ③ 运行期盯着：Alt+Enter 切回全屏但分辨率不对时自动纠正；F11 手动切换全屏；
    /// ④ 关掉一切分辨率缩放（QualitySettings 的 DPI 缩放、URP 的 Render Scale 之外的二次缩放）。
    ///
    /// 编辑器与批处理（自动化测试）下不执行 <see cref="Screen.SetResolution"/>：
    /// 编辑器里它本来就是空操作，批处理下更不能动分辨率。
    /// </summary>
    [AddComponentMenu("PaperCoffin/DisplayBootstrap")]
    public sealed class DisplayBootstrap : MonoBehaviour
    {
        /// <summary>窗口模式的基准尺寸（16:9，1080p 的 5/6，低配机器也跑得动）。</summary>
        public const int WindowedWidth = 1600;
        public const int WindowedHeight = 900;

        private const string FirstRunKey = "papercoffin.display.initialized";
        private const float RecheckInterval = 1.5f;

        private float nextCheckTime;
        private bool lastFullscreen;
        private bool startupChecked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            ApplyQualityPolicy();

            if (!Application.isEditor)
            {
                ApplyStartupResolution();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void SpawnWatcher()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            var go = new GameObject("DisplayBootstrap", typeof(DisplayBootstrap));
            DontDestroyOnLoad(go);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F11))
            {
                ToggleFullscreen();
                return;
            }

            if (Time.unscaledTime < nextCheckTime)
            {
                return;
            }

            nextCheckTime = Time.unscaledTime + RecheckInterval;

            // Alt+Enter 之类的系统切换：回到了全屏但分辨率仍是旧的，自动纠正一次。
            if (Application.isEditor)
            {
                return;
            }

            // 首帧后校正一次：Unity 有可能在运行期初始化钩子之后再用上次保存的分辨率
            // 覆盖掉我们的设置（注册表里的 Screenmanager 值），这一次把它扳回原生。
            // 之后只在「刚切回全屏」时再纠正，避免每 1.5 秒反复重建交换链。
            if (Screen.fullScreen && (!startupChecked || !lastFullscreen) &&
                NeedsNativeReapply(Screen.width, Screen.height,
                    Display.main.systemWidth, Display.main.systemHeight))
            {
                ApplyNativeFullscreen();
            }

            startupChecked = true;
            lastFullscreen = Screen.fullScreen;
        }

        /// <summary>F11：窗口 / 全屏切换。全屏一律用原生分辨率。</summary>
        public static void ToggleFullscreen()
        {
            if (Application.isEditor)
            {
                Debug.Log("[Display] 编辑器里不支持切换全屏，请用 Game 视图的 Maximize on Play。");
                return;
            }

            if (Screen.fullScreen)
            {
                Screen.SetResolution(WindowedWidth, WindowedHeight, FullScreenMode.Windowed);
            }
            else
            {
                ApplyNativeFullscreen();
            }
        }

        /// <summary>以显示器原生分辨率进入无边框全屏。</summary>
        public static void ApplyNativeFullscreen()
        {
            var size = ResolveNativeSize(Display.main.systemWidth, Display.main.systemHeight);
            Screen.SetResolution(size.x, size.y, FullScreenMode.FullScreenWindow);
            Debug.Log("[Display] 全屏 → " + size.x + "x" + size.y + "（原生）");
        }

        /// <summary>
        /// 启动分辨率策略：全屏用原生；窗口模式只在首次运行时给一个 16:9 的默认尺寸。
        /// </summary>
        public static void ApplyStartupResolution()
        {
            if (Screen.fullScreen)
            {
                ApplyNativeFullscreen();
                return;
            }

            if (PlayerPrefs.GetInt(FirstRunKey, 0) == 0)
            {
                var size = ResolveWindowedSize(Display.main.systemWidth, Display.main.systemHeight);
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                PlayerPrefs.SetInt(FirstRunKey, 1);
                PlayerPrefs.Save();
                Debug.Log("[Display] 首次运行，窗口 → " + size.x + "x" + size.y);
            }
        }

        /// <summary>
        /// 画质策略：关掉分辨率缩放（它会让整屏按低于原生的缓冲渲染再放大，直接表现为「糊」）。
        /// </summary>
        public static void ApplyQualityPolicy()
        {
            // URP 的 Render Scale 在 PC_RPAsset 里已是 1；这里再兜一层，
            // 防止切到低画质档（Mobile_RPAsset 的 0.8）时整屏被缩。
            if (!Mathf.Approximately(QualitySettings.resolutionScalingFixedDPIFactor, 1f))
            {
                QualitySettings.resolutionScalingFixedDPIFactor = 1f;
            }

            ScalableBufferManager.ResizeBuffers(1f, 1f);

            if (QualitySettings.vSyncCount == 0)
            {
                QualitySettings.vSyncCount = 1;
            }
        }

        /// <summary>
        /// 原生分辨率：取显示器像素尺寸，向下取偶数（部分驱动对奇数尺寸会退回低分辨率）。
        /// 取不到（0）时回落到 1920×1080。
        /// </summary>
        public static Vector2Int ResolveNativeSize(int systemWidth, int systemHeight)
        {
            var w = systemWidth > 0 ? systemWidth : 1920;
            var h = systemHeight > 0 ? systemHeight : 1080;

            w -= w % 2;
            h -= h % 2;

            // 极低分辨率（远程桌面/虚拟显示器）也要有个能看的兜底。
            w = Mathf.Max(w, 1280);
            h = Mathf.Max(h, 720);
            return new Vector2Int(w, h);
        }

        /// <summary>窗口尺寸：16:9、不超过可用桌面区域，且不小于 1280×720。</summary>
        public static Vector2Int ResolveWindowedSize(int systemWidth, int systemHeight)
        {
            var w = WindowedWidth;
            var h = WindowedHeight;

            if (systemWidth > 0 && systemHeight > 0)
            {
                // 留出任务栏与窗框余量。
                var maxW = Mathf.Max(1280, systemWidth - 80);
                var maxH = Mathf.Max(720, systemHeight - 120);
                if (w > maxW || h > maxH)
                {
                    var scale = Mathf.Min((float)maxW / w, (float)maxH / h);
                    w = Mathf.RoundToInt(w * scale);
                    h = Mathf.RoundToInt(h * scale);
                }
            }

            w -= w % 2;
            h -= h % 2;
            return new Vector2Int(Mathf.Max(w, 1280), Mathf.Max(h, 720));
        }

        /// <summary>
        /// 全屏下当前交换链明显小于显示器原生尺寸 → 需要重建。
        /// 阈值 0.98 用来忽略 DPI 缩放带来的 1~2 像素误差。
        /// </summary>
        public static bool NeedsNativeReapply(int currentWidth, int currentHeight,
            int systemWidth, int systemHeight)
        {
            var native = ResolveNativeSize(systemWidth, systemHeight);
            var thresholdW = native.x * 0.98f;
            var thresholdH = native.y * 0.98f;
            return currentWidth < thresholdW || currentHeight < thresholdH;
        }
    }
}
