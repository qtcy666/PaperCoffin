using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Dialogue.EditorTools
{
    /// <summary>
    /// 把「剧情表 CSV」一键转成对话数据资产。
    /// 内容负责人只需要填表，不需要碰代码和场景。
    ///
    /// 用法：Assets/Dialogue/*.csv → 菜单「纸灵/对话系统/从 CSV 生成对话数据」
    /// 产物：Assets/Resources/Dialogue/&lt;场景ID&gt;.asset（打包后可被运行时加载）
    /// </summary>
    public static class DialogueCsvImporter
    {
        private const string CsvFolder = "Assets/Dialogue";
        private const string OutputFolder = "Assets/Resources/Dialogue";
        private const string VoiceFolder = "Assets/Audio/Voice";

        [MenuItem("纸灵/对话系统/从 CSV 生成对话数据")]
        public static void ImportAll()
        {
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/Resources", "Dialogue");

            string[] guids = AssetDatabase.FindAssets("t:TextAsset", new[] { CsvFolder });
            int fileCount = 0, lineCount = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".csv")) continue;

                string text = File.ReadAllText(path, Encoding.UTF8);
                List<Row> rows = ParseCsv(text);
                if (rows.Count == 0)
                {
                    Debug.LogWarning("[剧情表] 空表或格式不对：" + path);
                    continue;
                }

                // 按场景ID分组，保持出现顺序
                var order = new List<string>();
                var groups = new Dictionary<string, List<Row>>();
                foreach (var row in rows)
                {
                    if (string.IsNullOrEmpty(row.SceneId)) continue;
                    if (!groups.ContainsKey(row.SceneId))
                    {
                        groups[row.SceneId] = new List<Row>();
                        order.Add(row.SceneId);
                    }
                    groups[row.SceneId].Add(row);
                }

                foreach (string sceneId in order)
                {
                    lineCount += SaveAsset(sceneId, groups[sceneId]);
                }
                fileCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[剧情表] 完成：{fileCount} 个表，{lineCount} 句台词 → {OutputFolder}");
        }

        private static int SaveAsset(string sceneId, List<Row> rows)
        {
            string assetPath = $"{OutputFolder}/{sceneId}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<DialogueAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<DialogueAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            asset.dialogueId = sceneId;
            asset.lines.Clear();

            foreach (var row in rows)
            {
                asset.lines.Add(new DialogueLine
                {
                    speaker = row.Speaker,
                    text = row.Text,
                    mood = ParseMood(row.Mood),
                    charDelay = row.CharDelay > 0f ? row.CharDelay : 0.06f,
                    punctuationPause = row.Pause,
                    shake = row.Shake,
                    autoHold = row.Hold,
                    voiceClip = FindVoice(row.Voice),
                    eventKey = row.Event
                });
            }

            EditorUtility.SetDirty(asset);
            return rows.Count;
        }

        private static AudioClip FindVoice(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string clean = Path.GetFileNameWithoutExtension(fileName.Trim());
            foreach (string ext in new[] { ".mp3", ".wav", ".ogg", ".m4a" })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{VoiceFolder}/{clean}{ext}");
                if (clip != null) return clip;
            }
            return null;
        }

        private static DialogueMood ParseMood(string raw)
        {
            switch ((raw ?? "").Trim())
            {
                case "旁白": return DialogueMood.Narration;
                case "主角": case "我": return DialogueMood.Protagonist;
                case "低语": return DialogueMood.Whisper;
                case "恐惧": return DialogueMood.Fear;
                case "纸灵": return DialogueMood.Paper;
                case "终局": case "死亡": return DialogueMood.Death;
                default:
                    if (System.Enum.TryParse(raw, true, out DialogueMood parsed)) return parsed;
                    return DialogueMood.Narration;
            }
        }

        // ================= CSV 解析 =================

        private class Row
        {
            public string SceneId, Speaker, Mood, Text, Voice, Event;
            public float CharDelay, Pause, Shake, Hold;
        }

        private static List<Row> ParseCsv(string content)
        {
            var result = new List<Row>();
            var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length < 2) return result;

            var header = SplitLine(lines[0]);
            int Find(params string[] names)
            {
                for (int i = 0; i < header.Count; i++)
                    foreach (var n in names)
                        if (header[i].Trim().TrimStart('\uFEFF') == n) return i;
                return -1;
            }

            int cScene = Find("场景", "场景ID", "scene", "sceneId");
            int cSpeaker = Find("说话人", "角色", "speaker");
            int cMood = Find("情绪", "mood");
            int cText = Find("台词", "文字", "text");
            int cDelay = Find("语速", "字速", "charDelay");
            int cPause = Find("停顿", "pause");
            int cShake = Find("抖动", "shake");
            int cHold = Find("停留", "autoHold");
            int cVoice = Find("配音", "voice", "voiceClip");
            int cEvent = Find("事件", "event", "eventKey");

            if (cText < 0)
            {
                Debug.LogError("[剧情表] 缺少「台词」列，请检查表头。");
                return result;
            }

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cells = SplitLine(lines[i]);
                string Get(int idx) => idx >= 0 && idx < cells.Count ? cells[idx].Trim() : "";

                var row = new Row
                {
                    SceneId = Get(cScene),
                    Speaker = Get(cSpeaker),
                    Mood = Get(cMood),
                    Text = Get(cText),
                    Voice = Get(cVoice),
                    Event = Get(cEvent)
                };
                float.TryParse(Get(cDelay), out row.CharDelay);
                float.TryParse(Get(cPause), out row.Pause);
                float.TryParse(Get(cShake), out row.Shake);
                float.TryParse(Get(cHold), out row.Hold);

                if (string.IsNullOrEmpty(row.Text)) continue;
                result.Add(row);
            }
            return result;
        }

        /// <summary>支持英文逗号分隔、双引号包裹（引号内可含逗号/换行）。</summary>
        private static List<string> SplitLine(string line)
        {
            var cells = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else sb.Append(c);
                }
                else if (c == '"') inQuotes = true;
                else if (c == ',') { cells.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            cells.Add(sb.ToString());
            return cells;
        }
    }
}
