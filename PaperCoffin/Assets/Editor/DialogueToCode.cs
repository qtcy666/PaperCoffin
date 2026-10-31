using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.EditorTools
{
    /// <summary>
    /// 把 Assets/Dialogue/*.csv 转成 C# 数据类 MVPStoryData.cs，
    /// 运行时用代码构造 DialogueAsset（不依赖 .asset 的脚本引用，配音走 Resources/Audio/Voice）。
    /// </summary>
    public static class DialogueToCode
    {
        const string CsvFolder = "Assets/Dialogue";
        const string OutFile = "Assets/Scripts/MVP/MVPStoryData.cs";

        static readonly Dictionary<string, int> MoodMap = new Dictionary<string, int>
        {
            { "旁白", 0 }, { "主角", 1 }, { "低语", 2 }, { "恐惧", 3 }, { "纸灵", 4 }, { "终局", 5 }
        };

        public static void Generate()
        {
            var sb = new StringBuilder();
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine();
            sb.AppendLine("namespace PaperCoffin.MVP");
            sb.AppendLine("{");
            sb.AppendLine("    /// <summary>由 DialogueToCode 从 Assets/Dialogue/*.csv 自动生成，勿手改。</summary>");
            sb.AppendLine("    public static class MVPStoryData");
            sb.AppendLine("    {");
            sb.AppendLine("        public class L { public string speaker; public int mood; public string text; public string voice; }");
            sb.AppendLine("        public static readonly Dictionary<string, List<L>> Data = new Dictionary<string, List<L>>");
            sb.AppendLine("        {");

            int total = 0;
            foreach (var csv in Directory.GetFiles(CsvFolder, "*.csv"))
            {
                string id = Path.GetFileNameWithoutExtension(csv);
                var rows = ParseCsv(File.ReadAllText(csv));
                sb.AppendLine($"            {{ \"{id}\", new List<L> {{");
                foreach (var r in rows)
                {
                    if (r.Count < 9) continue;
                    string scene = r[0], speaker = r[1], mood = r[2], text = r[3], voice = r[8];
                    if (scene != id) continue;
                    sb.Append("                new L { speaker = ").Append(CStr(speaker))
                      .Append(", mood = ").Append(MoodMap.TryGetValue(mood.Trim(), out var m) ? m : 0)
                      .Append(", text = ").Append(CStr(text))
                      .Append(", voice = ").Append(CStr(voice))
                      .AppendLine(" },");
                    total++;
                }
                sb.AppendLine("            } },");
            }

            sb.AppendLine("        };");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            File.WriteAllText(OutFile, sb.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"[DialogueToCode] 生成完成：{total} 句 → {OutFile}");
        }

        static string CStr(string s)
        {
            s = s ?? "";
            s = s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
            return "\"" + s + "\"";
        }

        /// <summary>简单 CSV 解析（支持双引号包裹）。</summary>
        static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cur = new StringBuilder();
            bool inQ = false;
            foreach (char c in text)
            {
                if (c == '"') inQ = !inQ;
                else if (c == ',' && !inQ) { row.Add(cur.ToString()); cur.Clear(); }
                else if (c == '\n' && !inQ)
                {
                    row.Add(cur.ToString()); cur.Clear();
                    rows.Add(row); row = new List<string>();
                }
                else cur.Append(c);
            }
            if (cur.Length > 0) { row.Add(cur.ToString()); rows.Add(row); }
            return rows;
        }
    }
}
