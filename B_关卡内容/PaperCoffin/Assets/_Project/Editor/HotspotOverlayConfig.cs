using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 热点叠图配置的编辑器侧工具：导出模板 / 用代码默认值覆盖 / 校验。
    ///
    /// 菜单：Paper Coffin/MMVP/热点配置
    /// 产物：Assets/StreamingAssets/Props/hotspot_overlay.json（随包发布，运行期由
    /// <see cref="HotspotOverlay"/> 读取）
    ///
    /// 协作流程：
    ///   1. 程序改完 RoomViewArtFactory → 执行「导出模板（保留已改坐标）」补齐新增热点，
    ///      已存在的条目**不会被覆盖**，美术手调过的位置不会丢；
    ///   2. 美术只改 JSON 的 x/y/w/h / enabled 并提交；
    ///   3. 执行「校验配置」确认没有写错的 id、越界坐标。
    /// </summary>
    public static class HotspotOverlayConfig
    {
        private const string StreamingAssetsDir = "Assets/StreamingAssets";
        private const string PropsDir = StreamingAssetsDir + "/Props";

        /// <summary>与 <see cref="HotspotOverlay.RelativePath"/> 对应的工程内路径。</summary>
        public static string AssetPath
        {
            get { return PropsDir + "/hotspot_overlay.json"; }
        }

        private const string Header =
            "热点叠图配置（美术可直接改，无需程序重编译）\n" +
            "坐标原点 = 画面左下角；x/y = 左上角，w/h = 宽高，全部是 0~1 的画面比例（16:9）。\n" +
            "enabled = false 表示该热点不生成（画面上这一处不该能点）。\n" +
            "roomId/facing/id 不要改；改完存盘，进游戏（或播放模式）即生效。\n" +
            "新增热点请让程序改 RoomViewArtFactory 后执行「导出模板（保留已改坐标）」。";

        [MenuItem("Paper Coffin/MMVP/热点配置/导出模板（保留已改坐标）", priority = 60)]
        public static void ExportKeepExisting()
        {
            Export(false);
        }

        [MenuItem("Paper Coffin/MMVP/热点配置/用代码默认覆盖全部坐标", priority = 61)]
        public static void ExportOverwrite()
        {
            if (!EditorUtility.DisplayDialog("覆盖热点配置",
                    "将用 RoomViewArtFactory 里的代码默认坐标覆盖 JSON 中同 id 的条目。\n美术手调过的位置会丢失，确定继续？",
                    "覆盖", "取消"))
            {
                return;
            }

            Export(true);
        }

        [MenuItem("Paper Coffin/MMVP/热点配置/校验配置", priority = 62)]
        public static void ValidateMenu()
        {
            var report = Validate();
            if (report.ok)
            {
                EditorUtility.DisplayDialog("热点配置校验", report.summary, "好");
            }
            else
            {
                EditorUtility.DisplayDialog("热点配置校验（有问题）", report.summary, "好");
            }
        }

        public struct ValidationResult
        {
            public bool ok;
            public string summary;
        }

        /// <summary>被流水线调用的纯校验入口（不弹窗）。</summary>
        public static ValidationResult Validate()
        {
            var art = AssetDatabase.LoadAssetAtPath<RoomViewArt>(RoomViewArtFactory.AssetPath);
            if (art == null)
            {
                return new ValidationResult { ok = false, summary = "找不到 RoomViewArt：" + RoomViewArtFactory.AssetPath };
            }

            var existing = new HashSet<string>(StringComparer.Ordinal);
            var pages = art.Pages;
            for (var i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                if (page == null || page.spots == null)
                {
                    continue;
                }

                for (var s = 0; s < page.spots.Length; s++)
                {
                    var spot = page.spots[s];
                    if (spot != null && !string.IsNullOrEmpty(spot.id))
                    {
                        existing.Add(page.roomId + "|" + page.facing + "|" + spot.id);
                    }
                }
            }

            var path = HotspotOverlay.FilePath;
            if (!File.Exists(path))
            {
                return new ValidationResult
                {
                    ok = true,
                    summary = "没有热点覆盖文件，全部使用代码默认值。\n预期路径：" + path
                };
            }

            HotspotOverlay.ReloadFromDisk();

            var file = JsonUtility.FromJson<HotspotOverlay.OverlayFile>(File.ReadAllText(path));
            if (file == null || file.spots == null)
            {
                return new ValidationResult { ok = false, summary = "JSON 解析失败：" + path };
            }

            var unknown = new List<string>();
            var invalid = new List<string>();
            var disabled = 0;

            for (var i = 0; i < file.spots.Length; i++)
            {
                var entry = file.spots[i];
                if (entry == null || string.IsNullOrEmpty(entry.id))
                {
                    continue;
                }

                var key = entry.roomId + "|" + entry.facing + "|" + entry.id;
                if (!existing.Contains(key))
                {
                    unknown.Add(key);
                }

                if (entry.w <= 0f || entry.h <= 0f ||
                    entry.x < 0f || entry.y < 0f ||
                    entry.x + entry.w > 1.0001f || entry.y + entry.h > 1.0001f)
                {
                    invalid.Add(key + " (" + entry.x + "," + entry.y + "," + entry.w + "," + entry.h + ")");
                }

                if (!entry.enabled)
                {
                    disabled++;
                }
            }

            var sb = new StringBuilder();
            sb.Append("覆盖条目 ").Append(HotspotOverlay.Count)
                .Append(" / 场景热点 ").Append(existing.Count)
                .Append(" / 关闭 ").Append(disabled).Append('\n');

            if (unknown.Count > 0)
            {
                sb.Append("\n未知 id（RoomViewArt 里没有，运行期不会生效）：\n");
                for (var i = 0; i < unknown.Count && i < 12; i++)
                {
                    sb.Append("  · ").Append(unknown[i]).Append('\n');
                }
            }

            if (invalid.Count > 0)
            {
                sb.Append("\n坐标越界/宽高非法：\n");
                for (var i = 0; i < invalid.Count && i < 12; i++)
                {
                    sb.Append("  · ").Append(invalid[i]).Append('\n');
                }
            }

            var ok = unknown.Count == 0 && invalid.Count == 0;
            if (ok)
            {
                sb.Append("校验通过。");
            }

            return new ValidationResult { ok = ok, summary = sb.ToString() };
        }

        private static void Export(bool overwrite)
        {
            var art = AssetDatabase.LoadAssetAtPath<RoomViewArt>(RoomViewArtFactory.AssetPath);
            if (art == null)
            {
                Debug.LogError("HOTSPOT_OVERLAY_FAIL 找不到 RoomViewArt：" + RoomViewArtFactory.AssetPath);
                return;
            }

            EnsureFolder();
            var path = AssetPath;

            var kept = new Dictionary<string, HotspotOverlay.Entry>(StringComparer.Ordinal);
            if (!overwrite && File.Exists(path))
            {
                try
                {
                    var old = JsonUtility.FromJson<HotspotOverlay.OverlayFile>(File.ReadAllText(path));
                    if (old != null && old.spots != null)
                    {
                        for (var i = 0; i < old.spots.Length; i++)
                        {
                            var entry = old.spots[i];
                            if (entry != null && !string.IsNullOrEmpty(entry.id))
                            {
                                kept[entry.roomId + "|" + entry.facing + "|" + entry.id] = entry;
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[HotspotOverlay] 旧配置读不出来，按空表处理：" + e.Message);
                }
            }

            var list = new List<HotspotOverlay.Entry>();
            var added = 0;
            var reused = 0;
            var pages = art.Pages;

            for (var i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                if (page == null || page.spots == null)
                {
                    continue;
                }

                for (var s = 0; s < page.spots.Length; s++)
                {
                    var spot = page.spots[s];
                    if (spot == null || string.IsNullOrEmpty(spot.id))
                    {
                        continue;
                    }

                    var key = page.roomId + "|" + page.facing + "|" + spot.id;
                    HotspotOverlay.Entry entry;
                    if (!overwrite && kept.TryGetValue(key, out entry))
                    {
                        // 保留美术已调整的坐标；kind 以代码为准同步一次。
                        entry.kind = spot.kind;
                        list.Add(entry);
                        reused++;
                        continue;
                    }

                    list.Add(new HotspotOverlay.Entry
                    {
                        roomId = page.roomId,
                        facing = page.facing,
                        id = spot.id,
                        kind = spot.kind,
                        x = spot.uv.x,
                        y = spot.uv.y,
                        w = spot.uv.width,
                        h = spot.uv.height,
                        enabled = true
                    });
                    added++;
                }
            }

            var file = new HotspotOverlay.OverlayFile
            {
                version = 1,
                notes = Header,
                spots = list.ToArray()
            };

            File.WriteAllText(path, JsonUtility.ToJson(file, true));
            AssetDatabase.ImportAsset(path);
            HotspotOverlay.ReloadFromDisk();

            Debug.Log("HOTSPOT_OVERLAY_EXPORT_OK spots=" + list.Count + " added=" + added +
                      " reused=" + reused + " path=" + path);
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(StreamingAssetsDir))
            {
                AssetDatabase.CreateFolder("Assets", "StreamingAssets");
            }

            if (!AssetDatabase.IsValidFolder(PropsDir))
            {
                AssetDatabase.CreateFolder(StreamingAssetsDir, "Props");
            }
        }
    }
}
