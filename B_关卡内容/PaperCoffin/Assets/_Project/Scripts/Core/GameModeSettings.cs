using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 操作模式（两模式）的跨场景静态存储。
    ///
    /// - <c>Mouse</c>：纯鼠标——鼠标凝视 + 键盘转头，无需任何设备。
    /// - <c>Assist</c>：二者混合——脑机压力联动氛围，鼠标点击交互。
    ///
    /// 原第三模式「纯脑机 / 纯脑电」（自动扫描 + 空格确认）已废弃删除。
    /// 旧存档里可能还存着值 2，<see cref="MouseDefault"/> 会把它归一到纯鼠标，
    /// 避免旧档一进游戏就落到不存在的模式。
    /// 校准（Calibration.unity）在启动时统一进行，模式选择只决定「是否优先用真实信号」
    /// 与 UI 说明口径，不改变心气 / 插香等核心规则。
    /// </summary>
    public static class GameModeSettings
    {
        public enum Mode
        {
            Mouse = 0,
            Assist = 1,
        }

        private const string PrefKey = "game_mode";

        private static Mode current = MouseDefault();

        /// <summary>当前模式。默认纯鼠标（最保守，无设备也能玩）。</summary>
        public static Mode Current
        {
            get { return current; }
        }

        /// <summary>
        /// 已废弃的纯脑机扫描入口：模式移除后恒为 false。
        /// 保留属性是为了让既有扫描相关代码自然停在关闭态，不用到处删分支。
        /// </summary>
        public static bool ScanEnabled => false;

        /// <summary>
        /// 该模式是否要求「压力值优先由真实脑机信号驱动」。
        /// 只有二者混合模式为 true；纯鼠标为 false（凡人之路）。
        /// 只表达意图，实际能否接上由 StressSourceArbiter 依据实时信号质量仲裁。
        /// </summary>
        public static bool PrefersLiveSignal => current == Mode.Assist;

        /// <summary>两种模式都允许鼠标交互（原纯脑机关闭世界点击的分支已删除）。</summary>
        public static bool PointerInteractionEnabled => true;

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
                default: return "纯鼠标";
            }
        }

        private static Mode MouseDefault()
        {
            var stored = PlayerPrefs.GetInt(PrefKey, -1);
            // 只认 0/1；旧版 2 = 已删除的纯脑机，归一为纯鼠标。
            return stored == (int)Mode.Assist ? Mode.Assist : Mode.Mouse;
        }
    }
}
