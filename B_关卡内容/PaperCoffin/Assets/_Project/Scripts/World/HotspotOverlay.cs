using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 热点叠图配置（美术可改，程序不用重编译）。
    ///
    /// 背景：<see cref="RoomViewArt"/> 里的热点 UV 目前写死在 <c>RoomViewArtFactory</c> 的 C# 代码里。
    /// 美术每改一次出图，位置就得让程序改一行代码、重跑一遍流水线，协作成本高。
    /// 这里引入一层「叠图配置」：运行期读 StreamingAssets 下的 JSON，
    /// 按 <c>roomId + facing + spotId</c> 覆盖 / 关闭热点，JSON 里没有的条目继续用代码默认值。
    ///
    /// 坐标约定与 <see cref="RoomViewArt"/> 完全一致：
    /// 原点在画面**左下角**，x / y / w / h 都是 0~1 的画面比例。
    ///
    /// 文件：<c>Assets/StreamingAssets/Props/hotspot_overlay.json</c>
    /// 改完存盘即生效（编辑器里重进播放模式），不需要重编译、不需要重建场景。
    /// 编辑器菜单「Paper Coffin/MMVP/热点配置」提供导出模板与校验。
    /// </summary>
    public static class HotspotOverlay
    {
        /// <summary>相对 StreamingAssets 的路径。</summary>
        public const string RelativePath = "Props/hotspot_overlay.json";

        [Serializable]
        public sealed class Entry
        {
            public string roomId;
            public int facing;
            public string id;
            public string kind;
            public float x;
            public float y;
            public float w;
            public float h;

            /// <summary>false = 这个热点不生成（美术认为画面上没有可点处，或要临时关掉）。</summary>
            public bool enabled = true;
        }

        [Serializable]
        public sealed class OverlayFile
        {
            public int version = 1;
            public string notes;
            public Entry[] spots = Array.Empty<Entry>();
        }

        private static readonly Dictionary<string, Entry> Map =
            new Dictionary<string, Entry>(StringComparer.Ordinal);

        private static bool loaded;
        private static string lastError;

        /// <summary>配置文件绝对路径（不存在时仍然返回预期路径，便于日志指出该建在哪）。</summary>
        public static string FilePath
        {
            get { return Path.Combine(Application.streamingAssetsPath, RelativePath); }
        }

        /// <summary>已加载的覆盖条目数。</summary>
        public static int Count
        {
            get
            {
                EnsureLoaded();
                return Map.Count;
            }
        }

        /// <summary>最近一次加载失败的原因（成功为空）。</summary>
        public static string LastError
        {
            get { return lastError; }
        }

        private static string Key(string roomId, int facing, string spotId)
        {
            return roomId + "|" + facing + "|" + spotId;
        }

        /// <summary>只加载一次；文件不存在是正常情况（没有覆盖就用代码默认值）。</summary>
        public static void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;

            try
            {
                var path = FilePath;
                if (File.Exists(path))
                {
                    Reload(File.ReadAllText(path));
                    Debug.Log("[HotspotOverlay] 已加载热点覆盖 " + Map.Count + " 条：" + path);
                }
            }
            catch (Exception e)
            {
                lastError = e.Message;
                Debug.LogWarning("[HotspotOverlay] 读取失败，改用代码默认热点：" + e.Message);
            }
        }

        /// <summary>用一段 JSON 重建覆盖表（测试直接喂字符串，避免依赖磁盘）。</summary>
        public static void Reload(string json)
        {
            Map.Clear();
            lastError = null;

            if (string.IsNullOrEmpty(json))
            {
                return;
            }

            OverlayFile file;
            try
            {
                file = JsonUtility.FromJson<OverlayFile>(json);
            }
            catch (Exception e)
            {
                lastError = e.Message;
                Debug.LogWarning("[HotspotOverlay] JSON 解析失败：" + e.Message);
                return;
            }

            if (file == null || file.spots == null)
            {
                return;
            }

            for (var i = 0; i < file.spots.Length; i++)
            {
                var entry = file.spots[i];
                if (entry == null || string.IsNullOrEmpty(entry.roomId) || string.IsNullOrEmpty(entry.id))
                {
                    continue;
                }

                Map[Key(entry.roomId, entry.facing, entry.id)] = entry;
            }
        }

        /// <summary>强制从磁盘重新读取（编辑器导出后可立刻刷新）。</summary>
        public static void ReloadFromDisk()
        {
            loaded = true;
            Map.Clear();
            lastError = null;

            try
            {
                var path = FilePath;
                if (File.Exists(path))
                {
                    Reload(File.ReadAllText(path));
                }
            }
            catch (Exception e)
            {
                lastError = e.Message;
            }
        }

        /// <summary>清空覆盖表（测试用）。</summary>
        public static void Clear()
        {
            Map.Clear();
            loaded = true;
            lastError = null;
        }

        /// <summary>取某页某热点的有效框。未覆盖返回 false。</summary>
        public static bool TryGet(string roomId, int facing, string spotId, out Rect uv, out bool enabled)
        {
            uv = default(Rect);
            enabled = true;

            if (string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(spotId))
            {
                return false;
            }

            EnsureLoaded();

            Entry entry;
            if (!Map.TryGetValue(Key(roomId, facing, spotId), out entry))
            {
                return false;
            }

            uv = new Rect(entry.x, entry.y, entry.w, entry.h);
            enabled = entry.enabled;
            return true;
        }

        /// <summary>
        /// 把一页的原始热点套上覆盖表，写进 <paramref name="into"/>。
        /// 关闭的热点直接剔除；未覆盖的保留原对象（零分配路径）。
        /// </summary>
        public static void Apply(RoomViewArt.Page page, List<RoomViewArt.Hotspot> into)
        {
            if (into == null)
            {
                return;
            }

            into.Clear();

            if (page == null || page.spots == null)
            {
                return;
            }

            EnsureLoaded();

            for (var i = 0; i < page.spots.Length; i++)
            {
                var spot = page.spots[i];
                if (spot == null || string.IsNullOrEmpty(spot.id))
                {
                    continue;
                }

                if (Map.Count == 0)
                {
                    into.Add(spot);
                    continue;
                }

                Rect uv;
                bool enabled;
                if (!TryGet(page.roomId, page.facing, spot.id, out uv, out enabled))
                {
                    into.Add(spot);
                    continue;
                }

                if (!enabled)
                {
                    continue;
                }

                // 覆盖坐标：复制一份，避免把运行时改动写回 ScriptableObject 资源。
                into.Add(new RoomViewArt.Hotspot
                {
                    id = spot.id,
                    kind = string.IsNullOrEmpty(spot.kind) ? string.Empty : spot.kind,
                    uv = uv
                });
            }
        }
    }
}
