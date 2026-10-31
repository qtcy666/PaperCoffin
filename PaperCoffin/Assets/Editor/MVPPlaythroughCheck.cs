using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.EditorTools
{
    // 自动通关链校验（无 UI、headless 可跑）：
    // 1) 房间/门可达性  2) 物品来源齐备  3) 谜题/仪式链关键逻辑存在
    // 4) 剧情表 id 与配音/美术资源完整  5) 通关链数学（两次置换需两颗灵眼等）
    public static class MVPPlaythroughCheck
    {
        [MenuItem("PaperCoffin/通关链校验")]
        public static void RunFromMenu() => Run();

        public static void Run()
        {
            var fail = new List<string>();
            var ok = new List<string>();
            var root = Application.dataPath; // .../PaperCoffin/Assets

            // ---- 1. 地图构建 ----
            try
            {
                MVP.MapData.Build();
                if (MVP.MapData.Rooms.Count < 8) fail.Add($"房间数不足: {MVP.MapData.Rooms.Count}");
                else ok.Add($"地图构建 OK（{MVP.MapData.Rooms.Count} 个房间）");
            }
            catch (Exception e) { fail.Add("MapData.Build 异常: " + e.Message); }

            // ---- 2. 美术背景存在性 ----
            var artDir = Path.Combine(root, "Resources/Art/Scenes");
            foreach (var kv in MVP.MapData.Rooms)
            {
                string bg = kv.Value.bgName;
                bool found = File.Exists(Path.Combine(artDir, bg + ".png"))
                          || File.Exists(Path.Combine(artDir, bg + "_n.png"))
                          || File.Exists(Path.Combine(artDir, bg + "_s.png"));
                if (!found && !string.IsNullOrEmpty(bg)) fail.Add($"房间 {kv.Key} 背景缺失: {bg}");
            }
            ok.Add("背景图检查完成");

            // ---- 3. 门可达性 BFS（条件门按可通过处理，物品链单独验证）----
            var reached = new HashSet<MVP.RoomId> { MVP.RoomId.StartingBedroom };
            var queue = new Queue<MVP.RoomId>();
            queue.Enqueue(MVP.RoomId.StartingBedroom);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (!MVP.MapData.Rooms.TryGetValue(cur, out var def)) continue;
                foreach (var hp in def.hotspots)
                {
                    if (hp.action != MVP.HotspotAction.Door) continue;
                    if (!MVP.MapData.Rooms.ContainsKey(hp.targetRoom)) continue; // 非法目标在别处报
                    if (reached.Add(hp.targetRoom)) queue.Enqueue(hp.targetRoom);
                }
            }
            foreach (var rid in MVP.MapData.Rooms.Keys)
            {
                if (rid == MVP.RoomId.Gate) continue; // 大门是封印演出，不需要可达
                if (!reached.Contains(rid)) fail.Add($"房间不可达: {rid}");
            }
            if (fail.Count == 0) ok.Add("全房间可达 OK");

            // ---- 4. 物品来源 ----
            var sources = new Dictionary<MVP.ItemId, int>();
            int chests = 0, incenseSpots = 0, phoneGates = 0;
            foreach (var kv in MVP.MapData.Rooms)
                foreach (var hp in kv.Value.hotspots)
                {
                    if (hp.giveItem != MVP.ItemId.None)
                        sources.TryGetValue(hp.giveItem, out int n);
                    if (hp.giveItem != MVP.ItemId.None)
                        sources[hp.giveItem] = sources.TryGetValue(hp.giveItem, out int m) ? m + 1 : 1;
                    if (hp.action == MVP.HotspotAction.Chest) chests++;
                    if (hp.action == MVP.HotspotAction.Incense) incenseSpots++;
                    if (hp.action == MVP.HotspotAction.Door && hp.key != null && (hp.key.Contains("door16") || hp.key.Contains("door05")))
                        phoneGates++;
                }
            void Need(MVP.ItemId id, int min, string why)
            {
                sources.TryGetValue(id, out int n);
                if (n < min) fail.Add($"物品来源不足: {id} ×{n}（需≥{min}，{why}）");
                else ok.Add($"物品来源 OK: {id} ×{n}");
            }
            Need(MVP.ItemId.BrokenKey, 1, "置换链起点");
            Need(MVP.ItemId.SpiritEye, 2, "两次置换各需一颗（骷髅+书房）");
            Need(MVP.ItemId.Skull, 1, "骨粉链");
            Need(MVP.ItemId.BrokenBook, 1, "第二置换链");
            Need(MVP.ItemId.Brush, 1, "仪式材料");
            Need(MVP.ItemId.Incense, 3, "存档/聚气点");
            if (chests < 2) fail.Add($"箱子热点不足: {chests}（卧室盒+主厅盒）");
            if (incenseSpots < 3) fail.Add($"香炉不足: {incenseSpots}（主厅/天井/祠堂/中堂）");

            // ---- 5. 关键逻辑存在（源码级）----
            string code(string rel) => File.ReadAllText(Path.Combine(root, "Scripts/MVP", rel));
            string game = code("MVPGame.cs"), puzzles = code("MVPPuzzles.cs"), confront = code("MVPConfront.cs"), data = code("MVPData.cs");
            void Has(string src, string token, string what)
            { if (!src.Contains(token)) fail.Add($"逻辑缺失: {what}（找不到 {token}）"); else ok.Add("逻辑 OK: " + what); }
            Has(puzzles, "FullKey", "置换1 产出完整钥匙");
            Has(puzzles, "FullBook", "置换2 产出完整的书");
            Has(game, "CentralHallKey", "机关盒→中堂钥匙");
            Has(game, "BoneAsh", "骨粉发放");
            Has(confront, "RedPaper", "对峙掉红纸");
            Has(confront, "Candle", "蜡烛护体");
            Has(game, "s8_3", "仪式剧情1");
            Has(game, "s8_4", "仪式剧情2→结局");
            Has(data, "phonePicked", "电话解锁书房");
            Has(data, " hall_box_key", "神龛钥匙 flag");

            // ---- 6. 剧情表 id 引用完整性 ----
            var dlgDir = Path.Combine(root, "Resources/Dialogue");
            var tables = new HashSet<string>();
            foreach (var f in Directory.GetFiles(dlgDir, "*.asset"))
                tables.Add(Path.GetFileNameWithoutExtension(f));
            var ids = new HashSet<string>();
            foreach (var f in new[] { "MVPGame.cs", "MVPStory.cs", "MVPConfront.cs", "MVPData.cs", "MVPUI.cs", "MVPPuzzles.cs" })
                foreach (Match m in Regex.Matches(code("MVPData.cs") + code("MVPGame.cs") + code("MVPConfront.cs") + code("MVPStory.cs") + code("MVPUI.cs") + code("MVPPuzzles.cs"), @"Story\.(Play|Say)\(\s*\w+\s*,\s*""([A-Za-z0-9_]+)"""))
                    ids.Add(m.Groups[2].Value);
            foreach (var id in ids)
                if (!tables.Contains(id)) fail.Add($"剧情表缺失: {id}（代码有引用）");
            ok.Add($"剧情表引用 OK（{ids.Count} 个 id）");

            // ---- 7. 配音资源完整性 ----
            var voiceDir = Path.Combine(root, "Resources/Audio/Voice");
            var voiceFiles = new HashSet<string>();
            if (Directory.Exists(voiceDir))
                foreach (var f in Directory.GetFiles(voiceDir))
                    voiceFiles.Add(Path.GetFileNameWithoutExtension(f));
            int missingVoice = 0;
            foreach (var f in Directory.GetFiles(dlgDir, "*.asset"))
            {
                string txt = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(txt, @"voice:\s*(\S+)"))
                {
                    string v = m.Groups[1].Value;
                    if (v == "{x:0}" || v.StartsWith("0")) continue;
                    if (!voiceFiles.Contains(v)) { missingVoice++; fail.Add($"配音缺失: {v}（{Path.GetFileName(f)}）"); }
                }
            }
            if (missingVoice == 0) ok.Add("配音资源完整");

            // ---- 报告 ----
            var report = "===== 通关链校验 =====\n" + string.Join("\n", ok) + "\n";
            if (fail.Count > 0)
            {
                report += "----- 问题 " + fail.Count + " 条 -----\n" + string.Join("\n", fail);
                Debug.LogError(report);
                EditorApplication.Exit(1);
            }
            else
            {
                report += ">>> PLAYTHROUGH_CHECK_OK";
                Debug.Log(report);
                EditorApplication.Exit(0);
            }
        }
    }
}
