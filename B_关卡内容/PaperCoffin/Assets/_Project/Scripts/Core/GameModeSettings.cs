using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 操作模式（剧本 v3.1 三模式，仲裁 G-1）的跨场景静态存储。
    ///
    /// - <c>Mouse</c>：纯鼠标——鼠标凝视 + 键盘转头，无需任何设备。
    /// - <c>Assist</c>：两者辅助——脑机压力联动氛围，鼠标点击交互。
    /// - <c>Bci</c>：纯脑机——自动扫描交互项，确认键确认（本版以空格过渡眨眼，见 G-6/E-4）。
    ///
    /// 校准（Calibration.unity）在启动时统一进行：脑环可用的玩家届时完成 30 秒仪式，
    /// 无设备玩家可走「凡人之路」。模式选择只决定「是否启用扫描」与 UI 说明口径，
    /// 不改变心气 / 插香等核心规则。
    /// </summary>
    public static class GameModeSettings
    {
        public enum Mode
        {
            Mouse = 0,
            Assist = 1,
            Bci = 2,
        }

        private const string PrefKey = "game_mode";

        private static Mode current = MouseDefault();

        /// <summary>当前模式。默认纯鼠标（最保守，无设备也能玩）。</summary>
        public static Mode Current
        {
            get { return current; }
        }

        /// <summary>纯脑机扫描是否启用（确认键 = 空格 / 回车过渡眨眼）。</summary>
        public static bool ScanEnabled
        {
            get { return current == Mode.Bci; }
        }

        /// <summary>纯鼠标 / 两者辅助都允许（且只允许）鼠标交互；纯脑机关闭世界点击。</summary>
        public static bool PointerInteractionEnabled
        {
            get { return current != Mode.Bci; }
        }

        /// <summary>选择模式并持久化。</summary>
        public static void Select(Mode mode)
        {
            current = mode;
            PlayerPrefs.SetInt(PrefKey, (int)mode);
            PlayerPrefs.Save();
        }

        /// <summary>恢复上一次的选择（启动时调用一次即可；不恢复则保持默认纯鼠标）。</summary>
        public static void Load()
        {
            current = MouseDefault();
        }

        /// <summary>模式中文名（日志与测试断言用）。</summary>
        public static string DisplayName(Mode mode)
        {
            switch (mode)
            {
                case Mode.Assist: return "两者辅助";
                case Mode.Bci: return "纯脑机";
                default: return "纯鼠标";
            }
        }

        private static Mode MouseDefault()
        {
            var stored = PlayerPrefs.GetInt(PrefKey, -1);
            return stored >= 0 && stored <= 2 ? (Mode)stored : Mode.Mouse;
        }
    }
}
