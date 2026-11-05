using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 美术终稿插画上的门位热点（UV）。
    ///
    /// 数据来源：<c>纸灵场景图/*_hotspots.png</c> 的亮绿框，
    /// 由 <c>G − max(R,B) &gt; 45</c> 掩码 + 连通域提取，
    /// 详见 <c>outputs/门位热点UV对照表.md</c>。
    ///
    /// 坐标系：原点在**左下**，参照物是插画平面在 2.5 米处的**可见视野**，
    /// 不含 overscan 余量（overscan 只是把平面放大出可转头的余量，不改变 UV 语义）。
    ///
    /// 为什么硬编码而不做成 ScriptableObject：
    /// 只有 10 条，而且它们必须和某一张具体的 PNG 严格对应。
    /// 做成资产一旦丢失或引错，会静默退化成"门贴在墙上"，很难发现；
    /// 硬编码则跟着代码一起走版本。
    /// </summary>
    public static class SceneHotspots
    {
        public struct Entry
        {
            public string RoomId;
            public bool FacingNorth;
            public string DoorId;
            /// <summary>x = uMin，y = vMin，width / height 是可见视野里的比例。</summary>
            public Rect Uv;
            public string Target;
        }

        public static readonly Entry[] All =
        {
            // 起始卧室 · 北（唯一视向）
            new Entry
            {
                RoomId = "starting_bedroom", FacingNorth = true, DoorId = "D01",
                Uv = new Rect(0.1969f, 0.3509f, 0.2141f, 0.4574f), Target = "主厅"
            },

            // 主厅 · 北：D14 大门（封锁）在左，D17 走廊通道在右
            new Entry
            {
                RoomId = "main_hall", FacingNorth = true, DoorId = "D14",
                Uv = new Rect(0.0234f, 0.1657f, 0.1672f, 0.6630f), Target = "大门（封锁）"
            },
            new Entry
            {
                RoomId = "main_hall", FacingNorth = true, DoorId = "D17",
                Uv = new Rect(0.8333f, 0.2287f, 0.1115f, 0.4935f), Target = "走廊通道"
            },

            // 主厅 · 南：D01 起始卧室在左，D14 大门（红纸十字封）在右
            new Entry
            {
                RoomId = "main_hall", FacingNorth = false, DoorId = "D01",
                Uv = new Rect(0.0365f, 0.2120f, 0.1776f, 0.6491f), Target = "起始卧室"
            },
            new Entry
            {
                RoomId = "main_hall", FacingNorth = false, DoorId = "D14",
                Uv = new Rect(0.4141f, 0.1935f, 0.3104f, 0.6537f), Target = "大门（红纸十字封）"
            },

            // 中堂 · 南：D06 中央走廊（北向那张美术没标，见文档缺口）
            new Entry
            {
                RoomId = "central_hall", FacingNorth = false, DoorId = "D06",
                Uv = new Rect(0.3646f, 0.1796f, 0.2896f, 0.7139f), Target = "中央走廊"
            },

            // 天井 · 北：并排三门，中间那扇（D03）略大
            new Entry
            {
                RoomId = "skywell", FacingNorth = true, DoorId = "D04",
                Uv = new Rect(0.2948f, 0.3556f, 0.0672f, 0.2185f), Target = "祠堂"
            },
            new Entry
            {
                RoomId = "skywell", FacingNorth = true, DoorId = "D03",
                Uv = new Rect(0.4646f, 0.3546f, 0.0766f, 0.2528f), Target = "中央走廊"
            },
            new Entry
            {
                RoomId = "skywell", FacingNorth = true, DoorId = "D05",
                Uv = new Rect(0.6427f, 0.3546f, 0.0651f, 0.2185f), Target = "书房"
            },

            // 天井 · 南：D02 南走廊
            new Entry
            {
                RoomId = "skywell", FacingNorth = false, DoorId = "D02",
                Uv = new Rect(0.3479f, 0.3537f, 0.0849f, 0.2333f), Target = "南走廊"
            },

            // 书房 · 北（终稿无美术标注版，门位按画面黑洞实测）
            new Entry
            {
                RoomId = "study", FacingNorth = true, DoorId = "D16",
                Uv = new Rect(0.040f, 0.180f, 0.140f, 0.560f), Target = "中央走廊"
            },
            new Entry
            {
                RoomId = "study", FacingNorth = true, DoorId = "D09",
                Uv = new Rect(0.845f, 0.160f, 0.140f, 0.625f), Target = "东廊·下"
            },

            // 书房 · 南：D05 天井在中央，D16 / D09 在两侧
            new Entry
            {
                RoomId = "study", FacingNorth = false, DoorId = "D05",
                Uv = new Rect(0.405f, 0.245f, 0.195f, 0.495f), Target = "天井"
            },
            new Entry
            {
                RoomId = "study", FacingNorth = false, DoorId = "D16",
                Uv = new Rect(0.100f, 0.160f, 0.105f, 0.415f), Target = "中央走廊"
            },
            new Entry
            {
                RoomId = "study", FacingNorth = false, DoorId = "D09",
                Uv = new Rect(0.800f, 0.160f, 0.115f, 0.415f), Target = "东廊·下"
            },

            // 祠堂 · 北（终稿无美术标注版，门位按画面黑洞实测）
            new Entry
            {
                RoomId = "ancestral_hall", FacingNorth = true, DoorId = "D07",
                Uv = new Rect(0.045f, 0.195f, 0.115f, 0.320f), Target = "西廊·下"
            },
            new Entry
            {
                RoomId = "ancestral_hall", FacingNorth = true, DoorId = "D15",
                Uv = new Rect(0.850f, 0.190f, 0.110f, 0.315f), Target = "中央走廊"
            },

            // 祠堂 · 南：D04 天井在中央，D07 / D15 在两侧
            new Entry
            {
                RoomId = "ancestral_hall", FacingNorth = false, DoorId = "D04",
                Uv = new Rect(0.405f, 0.230f, 0.180f, 0.590f), Target = "天井"
            },
            new Entry
            {
                RoomId = "ancestral_hall", FacingNorth = false, DoorId = "D07",
                Uv = new Rect(0.100f, 0.160f, 0.105f, 0.415f), Target = "西廊·下"
            },
            new Entry
            {
                RoomId = "ancestral_hall", FacingNorth = false, DoorId = "D15",
                Uv = new Rect(0.785f, 0.160f, 0.110f, 0.420f), Target = "中央走廊"
            },
        };

        /// <summary>这个房间 / 视向有没有配好美术热点。没有就说明该退回贴墙逻辑。</summary>
        public static bool HasLayout(string roomId, bool facingNorth)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return false;
            }

            for (var i = 0; i < All.Length; i++)
            {
                if (All[i].FacingNorth == facingNorth &&
                    string.Equals(All[i].RoomId, roomId, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>取某扇门在这个房间 / 视向下的 UV 框。</summary>
        public static bool TryGet(string roomId, bool facingNorth, string doorId, out Entry entry)
        {
            entry = default(Entry);

            if (string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(doorId))
            {
                return false;
            }

            for (var i = 0; i < All.Length; i++)
            {
                if (All[i].FacingNorth == facingNorth &&
                    string.Equals(All[i].RoomId, roomId, System.StringComparison.Ordinal) &&
                    string.Equals(All[i].DoorId, doorId, System.StringComparison.Ordinal))
                {
                    entry = All[i];
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------
        // 玩家自校准覆盖层
        // ------------------------------------------------------------------
        // 游戏里按 F1 进入定位模式，把热点框拖到画面上的门洞后按 S 保存，
        // 结果写进 hotspot_calibration.json；下次启动自动加载，优先于上面
        // 写死的数据。这样美术没标、或者我标错的位置，玩家自己就能修正。

        [System.Serializable]
        public class OverrideItem
        {
            public string roomId;
            public bool facing;
            public string doorId;
            public float x;
            public float y;
            public float w;
            public float h;
        }

        [System.Serializable]
        public class OverrideFile
        {
            public OverrideItem[] items = new OverrideItem[0];
        }

        private static readonly System.Collections.Generic.Dictionary<string, OverrideItem> Overrides =
            new System.Collections.Generic.Dictionary<string, OverrideItem>();

        private static bool autoLoadTried;

        /// <summary>自动加载的权威位置（Unity 的持久化数据目录）。</summary>
        public static string OverrideFilePath
        {
            get { return System.IO.Path.Combine(Application.persistentDataPath, "hotspot_calibration.json"); }
        }

        /// <summary>镜像保存到项目旁，方便取出来核对 / 存档（不参与自动加载）。</summary>
        public static string OverrideMirrorPath
        {
            get { return System.IO.Path.Combine(Application.dataPath, "..", "CalibrationOutput", "hotspot_calibration.json"); }
        }

        private static string Key(string roomId, bool facingNorth, string doorId)
        {
            return roomId + "|" + facingNorth + "|" + doorId;
        }

        /// <summary>启动时尝试自动加载玩家的校准文件（只尝试一次）。</summary>
        public static void TryAutoLoad()
        {
            if (autoLoadTried)
            {
                return;
            }

            autoLoadTried = true;

            try
            {
                var path = OverrideFilePath;
                if (System.IO.File.Exists(path))
                {
                    LoadOverrides(System.IO.File.ReadAllText(path));
                    Debug.Log("[热点校准] 已加载玩家校准 " + Overrides.Count + " 条：" + path);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[热点校准] 自动加载失败：" + e.Message);
            }
        }

        public static void LoadOverrides(string jsonText)
        {
            Overrides.Clear();

            if (string.IsNullOrEmpty(jsonText))
            {
                return;
            }

            var file = JsonUtility.FromJson<OverrideFile>(jsonText);
            if (file == null || file.items == null)
            {
                return;
            }

            for (var i = 0; i < file.items.Length; i++)
            {
                var it = file.items[i];
                if (it == null || string.IsNullOrEmpty(it.roomId) || string.IsNullOrEmpty(it.doorId))
                {
                    continue;
                }

                Overrides[Key(it.roomId, it.facing, it.doorId)] = it;
            }
        }

        public static string SerializeOverrides()
        {
            var file = new OverrideFile { items = new OverrideItem[Overrides.Count] };
            var n = 0;
            foreach (var kv in Overrides)
            {
                var it = kv.Value;
                file.items[n++] = new OverrideItem
                {
                    roomId = it.roomId, facing = it.facing, doorId = it.doorId,
                    x = it.x, y = it.y, w = it.w, h = it.h,
                };
            }

            return JsonUtility.ToJson(file, true);
        }

        /// <summary>把校准结果落盘：持久化目录（自动加载）+ 项目旁镜像（便于核对）。</summary>
        public static bool SaveOverridesFile()
        {
            var text = SerializeOverrides();

            try
            {
                var dir = System.IO.Path.GetDirectoryName(OverrideFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }

                System.IO.File.WriteAllText(OverrideFilePath, text);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[热点校准] 保存持久化文件失败：" + e.Message);
                return false;
            }

            try
            {
                var dir = System.IO.Path.GetDirectoryName(OverrideMirrorPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }

                System.IO.File.WriteAllText(OverrideMirrorPath, text);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[热点校准] 保存镜像文件失败：" + e.Message);
            }

            return true;
        }

        public static void SetOverride(string roomId, bool facingNorth, string doorId, Rect uv)
        {
            Overrides[Key(roomId, facingNorth, doorId)] = new OverrideItem
            {
                roomId = roomId, facing = facingNorth, doorId = doorId,
                x = uv.x, y = uv.y, w = uv.width, h = uv.height,
            };
        }

        public static void ClearOverride(string roomId, bool facingNorth, string doorId)
        {
            Overrides.Remove(Key(roomId, facingNorth, doorId));
        }

        public static bool TryGetOverride(string roomId, bool facingNorth, string doorId, out Rect uv)
        {
            uv = default(Rect);
            OverrideItem it;
            if (Overrides.TryGetValue(Key(roomId, facingNorth, doorId), out it))
            {
                uv = new Rect(it.x, it.y, it.w, it.h);
                return true;
            }

            return false;
        }

        /// <summary>该房间 / 视向是否至少有一条玩家校准（决定要不要按校准布局移动门）。</summary>
        public static bool HasOverrideLayout(string roomId, bool facingNorth)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return false;
            }

            foreach (var kv in Overrides)
            {
                var it = kv.Value;
                if (it.facing == facingNorth &&
                    string.Equals(it.roomId, roomId, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>取门位：玩家校准优先，其次内置数据。</summary>
        public static bool TryGetEffective(string roomId, bool facingNorth, string doorId, out Entry entry)
        {
            Rect uv;
            if (TryGetOverride(roomId, facingNorth, doorId, out uv))
            {
                Entry baseEntry;
                var found = TryGet(roomId, facingNorth, doorId, out baseEntry);
                entry = new Entry
                {
                    RoomId = roomId,
                    FacingNorth = facingNorth,
                    DoorId = doorId,
                    Uv = uv,
                    Target = found ? baseEntry.Target : doorId,
                };
                return true;
            }

            return TryGet(roomId, facingNorth, doorId, out entry);
        }
    }
}
