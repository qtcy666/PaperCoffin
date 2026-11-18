using System;
using System.Globalization;
using System.Text;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 会话 CSV 的纯格式化层：只有字符串拼接与转义，不碰文件、不碰 Unity 对象。
    ///
    /// 拆出来的理由：CSV 一旦写错（漏转义、小数点跟随系统区域变成逗号），
    /// 报告打开就是错行，而这种错误在运行时看不出来。把格式逻辑变成纯函数，
    /// 就能用 PlayMode 测试直接断言，不用真的写盘。
    ///
    /// 列口径（8 列，顺序固定，改动必须同时改 <see cref="Header"/> 与 <see cref="ColumnCount"/>）：
    /// elapsed_s, event, detail, room, stress, composure, warmth, mode
    /// </summary>
    public static class SessionCsv
    {
        /// <summary>表头行（不含换行符）。</summary>
        public const string Header = "elapsed_s,event,detail,room,stress,composure,warmth,mode";

        /// <summary>数据列数。表头与数据行的列数必须一致，否则 Excel / pandas 会错列。</summary>
        public const int ColumnCount = 8;

        /// <summary>目录名（位于 <c>Application.persistentDataPath</c> 下）。</summary>
        public const string DirectoryName = "Sessions";

        /// <summary>
        /// 转义一个字段：含逗号、引号或换行时加双引号，内部双引号翻倍（RFC 4180）。
        /// 空值输出空串，不输出 "null"——报告里 "null" 会被当成真实内容。
        /// </summary>
        public static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var needsQuote = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
            if (!needsQuote)
            {
                return value;
            }

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>
        /// 拼一行数据。所有数值一律 <see cref="CultureInfo.InvariantCulture"/>：
        /// 中文/德语等区域的小数点是逗号，直接 ToString 会把 CSV 撕成两列。
        /// </summary>
        public static string FormatRow(
            float elapsedSeconds,
            string eventName,
            string detail,
            string room,
            float stress,
            int composure,
            float warmth,
            string mode)
        {
            var builder = new StringBuilder(96);
            builder.Append(Math.Max(0f, elapsedSeconds).ToString("F2", CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(Escape(eventName));
            builder.Append(',');
            builder.Append(Escape(detail));
            builder.Append(',');
            builder.Append(Escape(room));
            builder.Append(',');
            builder.Append(stress.ToString("F1", CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(composure.ToString(CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(warmth.ToString("F1", CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(Escape(mode));
            return builder.ToString();
        }

        /// <summary>本次会话的文件名：<c>session_yyyyMMdd_HHmmss.csv</c>（本地时间）。</summary>
        public static string BuildFileName(DateTime localNow)
        {
            return "session_" + localNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv";
        }

        /// <summary>结局页 / 日志用的摘要行。没有采样时按 0 显示，不编造。</summary>
        public static string BuildSummary(
            float elapsedSeconds,
            int sampleCount,
            float averageStress,
            float peakStress,
            int eventCount,
            string filePath)
        {
            var total = Math.Max(0f, elapsedSeconds);
            var minutes = (int)(total / 60f);
            var seconds = (int)Math.Round(total - minutes * 60f);

            return string.Format(
                CultureInfo.InvariantCulture,
                "本次记录 {0:00}:{1:00} · 采样 {2} 次 · 平均压力 {3}% · 峰值 {4}% · 事件 {5} 条 · {6}",
                minutes,
                seconds,
                sampleCount,
                (int)Math.Round(Math.Max(0f, averageStress)),
                (int)Math.Round(Math.Max(0f, peakStress)),
                eventCount,
                filePath ?? string.Empty);
        }
    }
}
