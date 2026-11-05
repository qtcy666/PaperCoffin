using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 脑机实验会话记录（融合郑瑞航 SessionRecorder 的思路）
    // - 每秒把压力、心气、积温、房间、输入模式写进 CSV
    // - 关键事件（拾取 / 开门 / 插香 / 对峙 / 死亡 / 结局）单独记一行
    // - 结局页给出本次摘要与 CSV 路径，便于课程报告和实验复现
    // ======================================================================
    public static class MVPSession
    {
        public static bool Active { get; private set; }
        public static string FilePath { get; private set; }
        public static string LastSummary { get; private set; }

        static float startRealtime;
        static float nextSample;
        static int sampleCount;
        static int eventCount;
        static float fearSum;
        static float fearMax;
        static InputMode mode;

        public static string SessionDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "Sessions"); }
        }

        public static void Begin(InputMode inputMode)
        {
            if (Active) End("restart");
            mode = inputMode;
            startRealtime = Time.realtimeSinceStartup;
            nextSample = 0f;
            sampleCount = 0;
            eventCount = 0;
            fearSum = 0f;
            fearMax = 0f;
            LastSummary = null;
            Active = true;

            try
            {
                if (!Directory.Exists(SessionDirectory)) Directory.CreateDirectory(SessionDirectory);
                FilePath = Path.Combine(SessionDirectory,
                    "session_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                File.WriteAllText(FilePath,
                    "elapsed_s,event,detail,room,facing,fear,source,heart,warmth,mode\n");
                WriteRow("session_start", "mode=" + mode, 0f);
                Debug.Log("[SESSION] 开始记录：" + FilePath);
            }
            catch (Exception e)
            {
                Active = false;
                Debug.LogWarning("[SESSION] 无法创建记录文件：" + e.Message);
            }
        }

        public static void Tick(float dt)
        {
            if (!Active || dt <= 0f) return;
            float elapsed = Time.realtimeSinceStartup - startRealtime;
            if (elapsed < nextSample) return;
            nextSample = elapsed + 1f;
            WriteRow("sample", "", elapsed);
        }

        public static void Event(string type, string detail = "")
        {
            if (!Active) return;
            float elapsed = Time.realtimeSinceStartup - startRealtime;
            WriteRow(type, detail, elapsed);
        }

        public static string End(string result)
        {
            if (!Active) return LastSummary;
            float elapsed = Time.realtimeSinceStartup - startRealtime;
            WriteRow("session_end", result, elapsed);
            Active = false;
            float avg = sampleCount > 0 ? fearSum / sampleCount : 0f;
            int minutes = Mathf.FloorToInt(elapsed / 60f);
            int seconds = Mathf.RoundToInt(elapsed - minutes * 60f);
            LastSummary = string.Format(
                "本次记录 {0:00}:{1:00} · 采样 {2} 次 · 平均压力 {3}% · 峰值 {4}% · 事件 {5} 条\nCSV：{6}",
                minutes, seconds, sampleCount, Mathf.RoundToInt(avg * 100f),
                Mathf.RoundToInt(fearMax * 100f), eventCount, FilePath);
            Debug.Log("[SESSION] " + LastSummary);
            return LastSummary;
        }

        public static void Abort()
        {
            if (Active) End("quit");
        }

        static void WriteRow(string type, string detail, float elapsed)
        {
            if (!Active || string.IsNullOrEmpty(FilePath)) return;
            try
            {
                var st = MVPGame.I != null ? MVPGame.I.state : null;
                float fear = MVPStress.Value01;
                string source = MVPStress.SourceLabel;
                string room = st != null ? st.currentRoom.ToString() : "";
                string facing = st != null ? st.facing.ToString() : "";
                int heart = st != null ? st.heart : 0;
                float warmth = st != null ? st.warmth : 0f;

                if (type == "sample")
                {
                    sampleCount++;
                    fearSum += fear;
                    if (fear > fearMax) fearMax = fear;
                }
                else if (type != "session_start" && type != "session_end")
                {
                    eventCount++;
                }

                string line = string.Format(CultureInfo.InvariantCulture,
                    "{0:F2},{1},{2},{3},{4},{5:F3},{6},{7},{8:F1},{9}\n",
                    elapsed, Csv(type), Csv(detail), Csv(room), Csv(facing),
                    fear, Csv(source), heart, warmth, mode.ToString());
                File.AppendAllText(FilePath, line);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SESSION] 写入失败：" + e.Message);
                Active = false;
            }
        }

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
