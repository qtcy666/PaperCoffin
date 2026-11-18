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
    /// 生成「房间画面 + 屏幕热点」数据（RoomViewArt.asset）。
    ///
    /// 两类来源：
    /// 1. 已有终稿插画的 8 个房间（起始卧室 / 主厅 / 天井 / 中堂 / 书房 / 祠堂 / 中央走廊 / 南走廊）：
    ///    直接引用 SceneArtLibrary 的图，热点 UV 按插画内容手工标定。门位优先用 SceneHotspots
    ///    的美术标注（前 4 个房间）；书房 / 祠堂没有标注版，按终稿画面里的黑洞实测；
    ///    中央走廊 / 南走廊按 2026-11-03 新定稿（outputs/imagegen/corridors/final，1920×1080）
    ///    逐张重新实测，详见 outputs/门位热点UV对照表.md 第 9 节。
    /// 2. 其余房间：程序化生成统一风格的占位插画（墙 / 地板 / 门洞 / 家具剪影 / 暗角），
    ///    门洞与道具热点的 UV 由绘制位置直接得出，保证「所见即所点」。
    ///
    /// 中央走廊使用四向 AI 图，南走廊使用北/南两页 AI 图；其余 3 条未单独出图的走廊
    /// 仍用占位图，避免一张通用图硬套不同门位。
    /// </summary>
    public static class RoomViewArtFactory
    {
        public const string AssetPath = "Assets/_Project/Data/RoomViewArt.asset";
        private const string PlaceholderDir = "Assets/_Project/Art/PlaceholderArt/RoomViews";
        private const int Width = 1280;
        private const int Height = 720;

        /// <summary>手工标定的热点（仅终稿插画房间）。key = roomId|facing。</summary>
        private static readonly Dictionary<string, SpotSpec[]> ManualSpots =
            new Dictionary<string, SpotSpec[]>(StringComparer.Ordinal)
            {
                ["starting_bedroom|0"] = new[]
                {
                    Door("D01", 0.1969f, 0.3509f, 0.2141f, 0.4574f),
                    // 柜子下的抽屉 = 书；梳妆台左侧 = 天平，右侧 = 盒子。
                    Spot("booklet_scale", "readable", 0.000f, 0.225f, 0.190f, 0.165f),
                    Spot("scale", "scale", 0.500f, 0.548f, 0.065f, 0.115f),
                    Spot("chest_bedroom", "chest", 0.542f, 0.548f, 0.050f, 0.060f),
                    Spot("pickup_eye_spirit", "pickup", 0.595f, 0.075f, 0.150f, 0.155f),
                    Spot("pickup_key_broken", "pickup", 0.835f, 0.230f, 0.150f, 0.400f)
                },
                ["main_hall|0"] = new[]
                {
                    Door("D14", 0.0234f, 0.1657f, 0.1672f, 0.6630f),
                    Door("D17", 0.8333f, 0.2287f, 0.1115f, 0.4935f),
                    // 香炉在画面正下方（烛台与纸钱之间），原先标高了约 0.1。
                    Spot("incense_burner_main_hall", "burner", 0.425f, 0.020f, 0.150f, 0.145f),
                    Spot("note_main_hall", "readable", 0.560f, 0.095f, 0.120f, 0.085f)
                },
                ["main_hall|2"] = new[]
                {
                    Door("D01", 0.0365f, 0.2120f, 0.1776f, 0.6491f),
                    Door("D14", 0.4141f, 0.1935f, 0.3104f, 0.6537f),
                    Spot("incense_burner_main_hall", "burner", 0.450f, 0.135f, 0.125f, 0.170f),
                    Spot("chest_main_hall", "chest", 0.570f, 0.165f, 0.110f, 0.115f)
                },
                ["skywell|0"] = new[]
                {
                    Door("D04", 0.2948f, 0.3556f, 0.0672f, 0.2185f),
                    Door("D03", 0.4646f, 0.3546f, 0.0766f, 0.2528f),
                    Door("D05", 0.6427f, 0.3546f, 0.0651f, 0.2185f),
                    // 终稿天井没有画道具，热点落到中央石台/右侧竹堆这类可指认的实体上。
                    Spot("incense_burner_skywell", "burner", 0.455f, 0.150f, 0.090f, 0.100f),
                    Spot("pickup_incense", "pickup", 0.555f, 0.160f, 0.060f, 0.070f)
                },
                ["skywell|2"] = new[]
                {
                    Door("D02", 0.3479f, 0.3537f, 0.0849f, 0.2333f),
                    Spot("incense_burner_skywell", "burner", 0.455f, 0.135f, 0.090f, 0.100f),
                    Spot("pickup_incense", "pickup", 0.640f, 0.285f, 0.085f, 0.185f)
                },
                ["central_hall|0"] = new[]
                {
                    Spot("incense_burner_central_hall", "burner", 0.455f, 0.385f, 0.075f, 0.100f),
                    Spot("pickup_incense", "pickup", 0.395f, 0.370f, 0.080f, 0.060f),
                    Spot("pickup_brush", "pickup", 0.520f, 0.370f, 0.075f, 0.060f),
                    Spot("ritual_site", "ritual", 0.415f, 0.015f, 0.170f, 0.115f)
                },
                ["central_hall|2"] = new[]
                {
                    Door("D06", 0.3646f, 0.1796f, 0.2896f, 0.7139f)
                },
                ["study|0"] = new[]
                {
                    // 书房终稿没有美术标注，门位按画面里的黑洞实测（左右两扇）。
                    Door("D16", 0.040f, 0.180f, 0.140f, 0.560f),
                    Door("D09", 0.845f, 0.160f, 0.140f, 0.625f),
                    Spot("book_wuling", "readable", 0.465f, 0.275f, 0.120f, 0.100f),
                    Spot("incense_burner_study", "burner", 0.255f, 0.320f, 0.070f, 0.090f),
                    // 插画未单独画出灵眼实体，热点放在画面下部可见区，靠四芒星提示定位。
                    Spot("pickup_eye_spirit", "pickup", 0.465f, 0.075f, 0.120f, 0.130f)
                },
                ["study|2"] = new[]
                {
                    Door("D05", 0.405f, 0.245f, 0.195f, 0.495f),
                    Door("D16", 0.100f, 0.160f, 0.105f, 0.415f),
                    Door("D09", 0.800f, 0.160f, 0.115f, 0.415f),
                    // 热点只按当前页生成：南页漏配会让玩家从 D09 进门或翻页后点不到灵眼。
                    Spot("pickup_eye_spirit", "pickup", 0.465f, 0.075f, 0.120f, 0.130f)
                },
                ["ancestral_hall|0"] = new[]
                {
                    // 祠堂终稿同样没有美术标注，门位与供桌道具按画面实测。
                    Door("D07", 0.045f, 0.195f, 0.115f, 0.320f),
                    Door("D15", 0.850f, 0.190f, 0.110f, 0.315f),
                    // C-8：顶部中央的无睛眼眶壁龛（画面实测：x33%~67%，距顶 5%~22%）。
                    Spot("eye_blank", "walleye", 0.340f, 0.760f, 0.320f, 0.170f),
                    // 两本残书合并为同一本：只保留可拾取的一本，阅读入口移到背包。
                    Spot("pickup_book_broken", "pickup", 0.345f, 0.248f, 0.100f, 0.075f),
                    Spot("incense_burner_ancestral_hall", "burner", 0.495f, 0.248f, 0.070f, 0.085f),
                    Spot("pickup_incense", "pickup", 0.512f, 0.335f, 0.040f, 0.105f),
                    Spot("organbox_ancestral_hall", "puzzle", 0.570f, 0.248f, 0.080f, 0.080f),
                    Spot("pickup_key_chest", "pickup", 0.665f, 0.270f, 0.055f, 0.065f)
                },
                ["ancestral_hall|2"] = new[]
                {
                    Door("D04", 0.405f, 0.230f, 0.180f, 0.590f),
                    Door("D07", 0.100f, 0.160f, 0.105f, 0.415f),
                    Door("D15", 0.785f, 0.160f, 0.110f, 0.420f)
                },
                // ─────────────────────────────────────────────────────────────
                // 中央走廊 / 南走廊：2026-11-03 新定稿 AI 插画（outputs/imagegen/corridors/final）
                //
                // 校准依据：6 张 1920×1080 定稿 PNG 的实际画面，逐张做网格标注 + 左右裁剪放大
                // + 竖直梯度门框检测 + 描边叠加复核；坐标不沿用旧稿（旧稿是 3:2 过程图 /
                // 单图镜像的通用居中门）。下面注释里的像素框是「画面左上原点」的取值，
                // UV 则是 Unity 屏幕空间热点的「左下原点」，换算为 v = 1 - y1。
                //
                // 层级：spots 数组顺序 = ScreenRoomPresenter 创建顺序，后者在 UI 里层级更高、
                // 优先接收点击。因此每页把面积大的门放前面（底层），把电话这类小热点放最后
                // （顶层），避免电话被邻近门框的大矩形吞掉点击。
                // ─────────────────────────────────────────────────────────────

                // 面朝北（central_n.png）：远端中堂 D06，左侧祠堂 D15，右侧书房 D16，电话在右墙。
                // px: D15(115,151)-(518,972) D06(806,292)-(1133,799) D16(1421,173)-(1632,972) phone(1651,356)-(1824,551)
                ["central_corridor|0"] = new[]
                {
                    Door("D15", 0.060f, 0.100f, 0.210f, 0.760f),
                    Door("D06", 0.420f, 0.260f, 0.170f, 0.470f),
                    Door("D16", 0.740f, 0.100f, 0.110f, 0.740f),
                    Spot("phone", "phone", 0.860f, 0.490f, 0.090f, 0.180f)
                },
                // 面朝东（central_e.png）：远端书房 D16，左侧中堂 D06，右侧天井 D03，电话在右墙。
                // px: D06(38,86)-(384,1048) D16(826,324)-(1133,842) D03(1594,108)-(1824,994) phone(1344,378)-(1498,562)
                ["central_corridor|1"] = new[]
                {
                    Door("D06", 0.020f, 0.030f, 0.180f, 0.890f),
                    Door("D16", 0.430f, 0.220f, 0.160f, 0.480f),
                    Door("D03", 0.830f, 0.080f, 0.120f, 0.820f),
                    Spot("phone", "phone", 0.700f, 0.480f, 0.080f, 0.170f)
                },
                // 面朝南（central_s.png）：远端天井 D03，左侧书房 D16，右侧祠堂 D15，电话在左墙。
                // px: D16(307,65)-(576,950) D03(826,292)-(1056,918) D15(1344,162)-(1632,994) phone(115,356)-(288,572)
                ["central_corridor|2"] = new[]
                {
                    Door("D16", 0.160f, 0.120f, 0.140f, 0.820f),
                    Door("D03", 0.430f, 0.150f, 0.120f, 0.580f),
                    Door("D15", 0.700f, 0.080f, 0.150f, 0.770f),
                    Spot("phone", "phone", 0.060f, 0.470f, 0.090f, 0.200f)
                },
                // 面朝西（central_w.png）：远端祠堂 D15，左侧天井 D03，右侧中堂 D06，电话在右墙。
                // px: D03(211,22)-(461,1004) D15(845,302)-(1123,778) D06(1382,54)-(1622,929) phone(1632,378)-(1766,562)
                ["central_corridor|3"] = new[]
                {
                    Door("D03", 0.110f, 0.070f, 0.130f, 0.910f),
                    Door("D15", 0.440f, 0.280f, 0.145f, 0.440f),
                    Door("D06", 0.720f, 0.140f, 0.125f, 0.810f),
                    Spot("phone", "phone", 0.850f, 0.480f, 0.070f, 0.170f)
                },
                // 南走廊：窄过道，两侧无门，只有两端各一扇门（south_n.png / south_s.png）。
                // px: D02(864,292)-(1104,842) D17(854,313)-(1110,805)
                ["south_corridor|0"] = new[]
                {
                    Door("D02", 0.450f, 0.220f, 0.125f, 0.510f)
                },
                ["south_corridor|2"] = new[]
                {
                    Door("D17", 0.445f, 0.255f, 0.133f, 0.455f)
                }
            };

        private struct SpotSpec
        {
            public string Id;
            public string Kind;
            public Rect Uv;
        }

        private static SpotSpec Door(string id, float x, float y, float w, float h)
        {
            return new SpotSpec { Id = id, Kind = "door", Uv = new Rect(x, y, w, h) };
        }

        private static SpotSpec Spot(string id, string kind, float x, float y, float w, float h)
        {
            return new SpotSpec { Id = id, Kind = kind, Uv = new Rect(x, y, w, h) };
        }

        /// <summary>生成并落盘 RoomViewArt.asset。</summary>
        public static RoomViewArt Run(MansionLayout layout, SceneArtLibrary artLibrary, StringBuilder log)
        {
            if (layout == null)
            {
                return null;
            }

            Directory.CreateDirectory(PlaceholderDir);

            var pages = new List<RoomViewArt.Page>();
            var manualRooms = new HashSet<string>(StringComparer.Ordinal);
            var placeholderCount = 0;
            var missingSpots = new List<string>();

            // ① 终稿插画房间：手工热点。
            for (var r = 0; r < layout.rooms.Length; r++)
            {
                var room = layout.rooms[r];
                if (room == null || string.IsNullOrEmpty(room.roomId))
                {
                    continue;
                }

                var entry = artLibrary != null ? artLibrary.Find(room.roomId) : null;
                if (entry == null)
                {
                    continue;
                }

                var used = false;
                used |= AddManualPage(pages, layout, room, entry.north, 0, missingSpots);
                used |= AddManualPage(pages, layout, room, entry.east, 1, missingSpots);
                used |= AddManualPage(pages, layout, room, entry.south, 2, missingSpots);
                used |= AddManualPage(pages, layout, room, entry.west, 3, missingSpots);
                if (used)
                {
                    manualRooms.Add(room.roomId);
                }
            }

            // ② 其余房间（含其余 4 条走廊）：程序化占位插画。
            for (var r = 0; r < layout.rooms.Length; r++)
            {
                var room = layout.rooms[r];
                if (room == null || string.IsNullOrEmpty(room.roomId) || manualRooms.Contains(room.roomId))
                {
                    continue;
                }

                var generated = BuildPlaceholderPages(layout, room, missingSpots);
                pages.AddRange(generated);
                placeholderCount += generated.Count;
            }

            var asset = LoadOrCreate<RoomViewArt>(AssetPath);
            asset.SetPages(pages.ToArray());
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            log.AppendLine("roomViews=" + pages.Count);
            log.AppendLine("roomViewArtRooms=" + (pages.Count > 0 ? "ok" : "empty"));
            log.AppendLine("roomViewPlaceholders=" + placeholderCount);
            if (missingSpots.Count > 0)
            {
                log.AppendLine("roomViewMissingSpots=" + missingSpots.Count + " ["
                    + string.Join(", ", missingSpots.ToArray()) + "]");
            }

            return asset;
        }

        private static bool AddManualPage(List<RoomViewArt.Page> pages, MansionLayout layout,
            RoomDefinition room, Sprite sprite, int facing, List<string> missingSpots)
        {
            if (sprite == null)
            {
                return false;
            }

            var key = room.roomId + "|" + facing;
            SpotSpec[] specs;
            if (!ManualSpots.TryGetValue(key, out specs))
            {
                return false;
            }

            var valid = RoomInteractableIds(layout, room);
            var spots = new List<RoomViewArt.Hotspot>();
            for (var i = 0; i < specs.Length; i++)
            {
                var spec = specs[i];
                if (!valid.Contains(spec.Id))
                {
                    missingSpots.Add(key + ":" + spec.Id + "(无对应物体)");
                    continue;
                }

                // 不再校验「门在这面墙」：终稿插画的 north/south 是**构图方向**，
                // 不是世界方位。起始卧室的 D01 实际开在西墙，却画在 north 图里。
                // 热点 UV 已按画面标定，只要 id 存在、点在画面里的门上就是对的。

                spots.Add(new RoomViewArt.Hotspot
                {
                    id = spec.Id,
                    kind = spec.Kind,
                    uv = spec.Uv
                });
            }

            pages.Add(new RoomViewArt.Page
            {
                roomId = room.roomId,
                facing = facing,
                sprite = sprite,
                spots = spots.ToArray()
            });
            return true;
        }

        // ───────────────────────── 占位插画 ─────────────────────────

        private static List<RoomViewArt.Page> BuildPlaceholderPages(MansionLayout layout, RoomDefinition room,
            List<string> missingSpots)
        {
            var result = new List<RoomViewArt.Page>();
            var walls = new List<int>();
            var doorIds = new List<string>();

            for (var d = 0; d < layout.doors.Length; d++)
            {
                var door = layout.doors[d];
                if (door == null)
                {
                    continue;
                }

                var anchor = AnchorFor(door, room);
                if (!anchor.HasValue)
                {
                    continue;
                }

                var wall = RoomViewArt.Facing.FromAnchor(anchor.Value);
                if (!walls.Contains(wall))
                {
                    walls.Add(wall);
                }
            }

            // 没有门的房间（理论上不存在）也给一页，避免黑屏。
            if (walls.Count == 0)
            {
                walls.Add(RoomViewArt.Facing.North);
            }

            walls.Sort();

            var interactables = RoomInteractableIds(layout, room);
            var doorSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in interactables)
            {
                if (id.StartsWith("D", StringComparison.Ordinal) && layout.FindDoor(id) != null)
                {
                    doorSet.Add(id);
                }
            }

            var propIds = new List<string>();
            foreach (var id in interactables)
            {
                if (!doorSet.Contains(id))
                {
                    propIds.Add(id);
                }
            }

            propIds.Sort(StringComparer.Ordinal);

            for (var i = 0; i < walls.Count; i++)
            {
                var facing = walls[i];
                var wallDoors = new List<KeyValuePair<string, Rect>>();

                for (var d = 0; d < layout.doors.Length; d++)
                {
                    var door = layout.doors[d];
                    if (door == null)
                    {
                        continue;
                    }

                    var anchor = AnchorFor(door, room);
                    if (!anchor.HasValue || RoomViewArt.Facing.FromAnchor(anchor.Value) != facing)
                    {
                        continue;
                    }

                    var x = Mathf.Clamp(anchor.Value.x, 0.16f, 0.84f) - 0.06f;
                    if (facing == RoomViewArt.Facing.East || facing == RoomViewArt.Facing.West)
                    {
                        x = 0.44f;
                    }

                    var rect = new Rect(x, 0.115f, 0.12f, 0.625f);
                    wallDoors.Add(new KeyValuePair<string, Rect>(door.doorId, rect));
                }

                var propSlots = AssignPropSlots(propIds, wallDoors.Count > 0);
                var spritePath = Path.Combine(PlaceholderDir, room.roomId + "_" + facing + ".png")
                    .Replace('\\', '/');
                var sprite = PaintPlaceholder(room, facing, wallDoors, propIds, propSlots, spritePath);

                var spots = new List<RoomViewArt.Hotspot>();
                for (var d = 0; d < wallDoors.Count; d++)
                {
                    spots.Add(new RoomViewArt.Hotspot
                    {
                        id = wallDoors[d].Key,
                        kind = "door",
                        uv = wallDoors[d].Value
                    });
                }

                for (var p = 0; p < propIds.Count; p++)
                {
                    spots.Add(new RoomViewArt.Hotspot
                    {
                        id = propIds[p],
                        kind = KindOf(layout, propIds[p]),
                        uv = propSlots[p]
                    });
                }

                result.Add(new RoomViewArt.Page
                {
                    roomId = room.roomId,
                    facing = facing,
                    sprite = sprite,
                    spots = spots.ToArray()
                });
            }

            return result;
        }

        private static Rect[] AssignPropSlots(List<string> propIds, bool hasDoor)
        {
            // 固定槽位：优先两侧，其次地面，保证不与中央门洞重叠。
            var slots = new[]
            {
                new Rect(0.075f, 0.140f, 0.100f, 0.140f),
                new Rect(0.825f, 0.140f, 0.100f, 0.140f),
                new Rect(0.150f, 0.055f, 0.090f, 0.110f),
                new Rect(0.760f, 0.055f, 0.090f, 0.110f),
                new Rect(0.300f, 0.040f, 0.085f, 0.095f),
                new Rect(0.615f, 0.040f, 0.085f, 0.095f)
            };

            var result = new Rect[propIds.Count];
            for (var i = 0; i < propIds.Count; i++)
            {
                result[i] = slots[Mathf.Min(i, slots.Length - 1)];
                if (!hasDoor && i == 0)
                {
                    result[i] = new Rect(0.445f, 0.140f, 0.110f, 0.150f);
                }
            }

            return result;
        }

        private static Sprite PaintPlaceholder(RoomDefinition room, int facing,
            List<KeyValuePair<string, Rect>> doors, List<string> propIds, Rect[] propSlots, string path)
        {
            var px = new Color32[Width * Height];
            var rng = new System.Random(StableHash(room.roomId) * 31 + facing);

            var baseTint = RoomTint(room);
            FillGradient(px, 0, Height, Shade(baseTint, 0.55f), baseTint);

            // 天花板：压暗 + 两道横梁。
            FillRect(px, 0, (int)(Height * 0.93f), Width, Height, new Color32(10, 9, 8, 255));
            FillRect(px, 0, (int)(Height * 0.90f), Width, (int)(Height * 0.93f), new Color32(18, 15, 12, 255));
            FillRect(px, 0, (int)(Height * 0.86f), Width, (int)(Height * 0.885f), new Color32(15, 12, 10, 255));

            // 踢脚线 + 地板。
            var floorTop = (int)(Height * 0.215f);
            FillRect(px, 0, 0, Width, floorTop, Shade(baseTint, 0.42f));
            for (var y = 0; y < floorTop; y += 26)
            {
                var shade = Shade(baseTint, 0.34f + 0.05f * (y / 26 % 2));
                FillRect(px, 0, y, Width, Mathf.Min(y + 2, floorTop), shade);
            }

            // 地板竖向接缝（近处疏、远处密），给一点纵深。
            for (var i = 0; i < 7; i++)
            {
                var x = (int)(Width * (0.06f + i * 0.145f));
                FillRect(px, x, 0, x + 2, floorTop, Shade(baseTint, 0.30f));
            }

            // 左右墙角压暗。
            for (var x = 0; x < (int)(Width * 0.08f); x++)
            {
                var a = (1f - x / (Width * 0.08f)) * 0.45f;
                FillColumn(px, x, 0, Height, new Color32(0, 0, 0, (byte)(a * 255)));
                FillColumn(px, Width - 1 - x, 0, Height, new Color32(0, 0, 0, (byte)(a * 255)));
            }

            // 墙面污渍（细碎、低对比，避免大圆泡）。
            for (var i = 0; i < 150; i++)
            {
                var cx = rng.Next(0, Width);
                var cy = rng.Next(floorTop, (int)(Height * 0.92f));
                var radius = rng.Next(8, 58);
                BlendCircle(px, cx, cy, radius, new Color32(0, 0, 0, (byte)rng.Next(5, 16)));
            }

            // 家具剪影。
            PaintFurniture(px, room, facing, rng, floorTop);

            // 门洞。
            for (var i = 0; i < doors.Count; i++)
            {
                PaintDoor(px, doors[i].Value, rng);
            }

            // 道具剪影 + 微光：让玩家知道哪里可以点。
            for (var i = 0; i < propIds.Count; i++)
            {
                PaintProp(px, propSlots[i], rng);
            }

            // 暗角 + 尘埃。
            Vignette(px, rng);
            for (var i = 0; i < 220; i++)
            {
                var cx = rng.Next(0, Width);
                var cy = rng.Next(0, Height);
                BlendCircle(px, cx, cy, rng.Next(1, 3), new Color32(220, 210, 190, (byte)rng.Next(6, 18)));
            }

            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.SetPixels32(px);
            tex.Apply();

            var full = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllBytes(full, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 2048;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void PaintDoor(Color32[] px, Rect uv, System.Random rng)
        {
            var x0 = (int)(uv.x * Width);
            var x1 = (int)((uv.x + uv.width) * Width);
            var y0 = (int)(uv.y * Height);
            var y1 = (int)((uv.y + uv.height) * Height);

            // 过梁
            FillRect(px, x0 - 14, y1, x1 + 14, y1 + 12, new Color32(44, 36, 28, 255));
            // 门框
            FillRect(px, x0 - 8, y0, x1 + 8, y1 + 4, new Color32(52, 43, 34, 255));
            // 门板
            FillRect(px, x0, y0, x1, y1, new Color32(26, 21, 17, 255));
            // 竖纹
            for (var x = x0 + 6; x < x1; x += 14)
            {
                FillRect(px, x, y0 + 4, x + 2, y1 - 4, new Color32(18, 14, 11, 255));
            }

            // 中缝
            var mid = (x0 + x1) / 2;
            FillRect(px, mid - 1, y0, mid + 1, y1, new Color32(10, 8, 6, 255));
            // 门锁 + 横链
            var lockY = y0 + (y1 - y0) / 2;
            BlendCircle(px, mid, lockY, 16, new Color32(58, 50, 38, 255));
            FillRect(px, x0 + 10, lockY - 3, x1 - 10, lockY + 3, new Color32(46, 40, 32, 255));
            // 门槛
            FillRect(px, x0 - 12, y0 - 8, x1 + 12, y0, new Color32(62, 52, 40, 255));
            // 门缝暖光（地面）
            for (var i = 0; i < 40; i++)
            {
                BlendCircle(px, mid + rng.Next(-90, 90), y0 - rng.Next(0, 30), rng.Next(8, 30),
                    new Color32(160, 126, 80, 10));
            }
        }

        private static void PaintProp(Color32[] px, Rect uv, System.Random rng)
        {
            var cx = (int)((uv.x + uv.width * 0.5f) * Width);
            var cy = (int)((uv.y + uv.height * 0.5f) * Height);
            var w = (int)(uv.width * Width * 0.38f);
            var h = (int)(uv.height * Height * 0.40f);

            // 极弱暖光，只提示「这里有个东西」，不喧宾夺主。
            BlendCircle(px, cx, cy - h / 3, Mathf.Max(w, h), new Color32(186, 150, 90, 10));
            BlendCircle(px, cx, cy, Mathf.Max(6, w / 3), new Color32(214, 178, 112, 16));

            // 落地小物件：上窄下宽的剪影 + 顶部高光 + 地面投影。
            FillRect(px, cx - w / 2, cy - h / 2 - 4, cx + w / 2, cy - h / 2, new Color32(12, 10, 8, 160));
            for (var y = -h / 2; y < h / 2; y++)
            {
                var t = (y + h / 2f) / Mathf.Max(1f, h);
                var half = Mathf.Lerp(w * 0.44f, w * 0.30f, t);
                FillRect(px, cx - (int)half, cy + y, cx + (int)half, cy + y + 1,
                    new Color32(34, 28, 22, 235));
            }

            FillRect(px, cx - (int)(w * 0.30f), cy + h / 2 - 3, cx + (int)(w * 0.30f), cy + h / 2,
                new Color32(96, 80, 58, 255));
        }

        private static void PaintFurniture(Color32[] px, RoomDefinition room, int facing, System.Random rng,
            int floorTop)
        {
            var kind = room.kind;
            var id = room.roomId ?? string.Empty;

            if (kind == RoomKind.Corridor)
            {
                // 两侧立柱 + 远处的门梁。
                for (var side = 0; side < 2; side++)
                {
                    var x = side == 0 ? (int)(Width * 0.06f) : (int)(Width * 0.86f);
                    FillRect(px, x, floorTop, x + (int)(Width * 0.08f), (int)(Height * 0.94f),
                        new Color32(28, 24, 20, 255));
                    FillRect(px, x, floorTop, x + (int)(Width * 0.085f), (int)(Height * 0.945f),
                        new Color32(44, 37, 30, 255));
                    FillRect(px, x, floorTop, x + (int)(Width * 0.08f), (int)(Height * 0.94f),
                        new Color32(34, 28, 22, 255));
                }

                FillRect(px, 0, (int)(Height * 0.86f), Width, (int)(Height * 0.90f),
                    new Color32(30, 25, 20, 255));
                return;
            }

            if (id.IndexOf("bedroom", StringComparison.Ordinal) >= 0)
            {
                // 床（左下）
                FillRect(px, (int)(Width * 0.03f), floorTop, (int)(Width * 0.34f),
                    (int)(Height * 0.34f), new Color32(38, 30, 24, 255));
                FillRect(px, (int)(Width * 0.04f), (int)(Height * 0.30f), (int)(Width * 0.24f),
                    (int)(Height * 0.345f), new Color32(60, 48, 38, 255));
                // 柜（右）
                FillRect(px, (int)(Width * 0.84f), floorTop, (int)(Width * 0.97f),
                    (int)(Height * 0.66f), new Color32(32, 26, 21, 255));
                return;
            }

            if (id.IndexOf("study", StringComparison.Ordinal) >= 0)
            {
                // 书架
                FillRect(px, (int)(Width * 0.04f), floorTop, (int)(Width * 0.26f),
                    (int)(Height * 0.80f), new Color32(30, 24, 19, 255));
                for (var y = floorTop + 30; y < (int)(Height * 0.78f); y += 62)
                {
                    FillRect(px, (int)(Width * 0.05f), y, (int)(Width * 0.25f), y + 6,
                        new Color32(52, 43, 34, 255));
                }

                // 书桌
                FillRect(px, (int)(Width * 0.60f), floorTop, (int)(Width * 0.86f),
                    (int)(Height * 0.38f), new Color32(34, 27, 21, 255));
                return;
            }

            if (id.IndexOf("ancestral", StringComparison.Ordinal) >= 0 ||
                id.IndexOf("central_hall", StringComparison.Ordinal) >= 0)
            {
                // 供桌 + 牌位
                FillRect(px, (int)(Width * 0.30f), floorTop, (int)(Width * 0.70f),
                    (int)(Height * 0.40f), new Color32(32, 25, 20, 255));
                for (var i = 0; i < 5; i++)
                {
                    var x = (int)(Width * (0.36f + i * 0.055f));
                    FillRect(px, x, (int)(Height * 0.40f), x + (int)(Width * 0.032f),
                        (int)(Height * 0.52f), new Color32(48, 40, 31, 255));
                }

                return;
            }

            if (id.IndexOf("kitchen", StringComparison.Ordinal) >= 0)
            {
                FillRect(px, (int)(Width * 0.10f), floorTop, (int)(Width * 0.42f),
                    (int)(Height * 0.32f), new Color32(36, 31, 26, 255));
                BlendCircle(px, (int)(Width * 0.26f), (int)(Height * 0.30f), 46,
                    new Color32(120, 70, 40, 26));
                return;
            }

            if (id.IndexOf("backyard", StringComparison.Ordinal) >= 0)
            {
                // 院墙 + 枯树
                FillRect(px, 0, (int)(Height * 0.42f), Width, (int)(Height * 0.46f),
                    new Color32(46, 42, 36, 255));
                var tx = (int)(Width * 0.68f);
                FillRect(px, tx, floorTop, tx + 14, (int)(Height * 0.66f),
                    new Color32(28, 24, 20, 255));
                for (var i = 0; i < 8; i++)
                {
                    var bx = tx + rng.Next(-70, 90);
                    var by = (int)(Height * (0.50f + rng.Next(0, 14) * 0.01f));
                    FillRect(px, Mathf.Min(tx, bx), by, Mathf.Max(tx, bx), by + 6,
                        new Color32(28, 24, 20, 255));
                }

                return;
            }

            if (id.IndexOf("gate", StringComparison.Ordinal) >= 0)
            {
                // 双扇大门
                FillRect(px, (int)(Width * 0.34f), floorTop, (int)(Width * 0.66f),
                    (int)(Height * 0.78f), new Color32(24, 19, 15, 255));
                FillRect(px, (int)(Width * 0.49f), floorTop, (int)(Width * 0.51f),
                    (int)(Height * 0.78f), new Color32(12, 10, 8, 255));
                return;
            }

            // 默认：桌 + 两把椅子。
            FillRect(px, (int)(Width * 0.36f), floorTop, (int)(Width * 0.64f),
                (int)(Height * 0.36f), new Color32(34, 27, 21, 255));
        }

        // ───────────────────────── 绘制工具 ─────────────────────────

        private static Color32 RoomTint(RoomDefinition room)
        {
            var id = room.roomId ?? string.Empty;
            if (id.IndexOf("study", StringComparison.Ordinal) >= 0)
            {
                return new Color32(44, 42, 38, 255);
            }

            if (id.IndexOf("ancestral", StringComparison.Ordinal) >= 0 ||
                id.IndexOf("central_hall", StringComparison.Ordinal) >= 0)
            {
                return new Color32(56, 34, 28, 255);
            }

            if (id.IndexOf("kitchen", StringComparison.Ordinal) >= 0)
            {
                return new Color32(46, 40, 33, 255);
            }

            if (room.kind == RoomKind.Corridor)
            {
                return new Color32(36, 33, 30, 255);
            }

            return new Color32(40, 35, 30, 255);
        }

        private static Color32 Shade(Color32 color, float factor)
        {
            return new Color32(
                (byte)Mathf.Clamp(color.r * factor, 0f, 255f),
                (byte)Mathf.Clamp(color.g * factor, 0f, 255f),
                (byte)Mathf.Clamp(color.b * factor, 0f, 255f),
                255);
        }

        private static void FillGradient(Color32[] px, int y0, int y1, Color32 bottom, Color32 top)
        {
            for (var y = y0; y < y1; y++)
            {
                var t = Mathf.InverseLerp(y0, y1 - 1, y);
                var c = Color32.Lerp(bottom, top, t);
                var row = y * Width;
                for (var x = 0; x < Width; x++)
                {
                    px[row + x] = c;
                }
            }
        }

        private static void FillRect(Color32[] px, int x0, int y0, int x1, int y1, Color32 color)
        {
            x0 = Mathf.Clamp(x0, 0, Width);
            x1 = Mathf.Clamp(x1, 0, Width);
            y0 = Mathf.Clamp(y0, 0, Height);
            y1 = Mathf.Clamp(y1, 0, Height);

            for (var y = y0; y < y1; y++)
            {
                var row = y * Width;
                for (var x = x0; x < x1; x++)
                {
                    px[row + x] = color;
                }
            }
        }

        private static void FillColumn(Color32[] px, int x, int y0, int y1, Color32 color)
        {
            if (x < 0 || x >= Width)
            {
                return;
            }

            y0 = Mathf.Clamp(y0, 0, Height);
            y1 = Mathf.Clamp(y1, 0, Height);
            var a = color.a / 255f;

            for (var y = y0; y < y1; y++)
            {
                var dst = px[y * Width + x];
                px[y * Width + x] = new Color32(
                    (byte)(dst.r * (1f - a) + color.r * a),
                    (byte)(dst.g * (1f - a) + color.g * a),
                    (byte)(dst.b * (1f - a) + color.b * a),
                    255);
            }
        }

        private static void BlendCircle(Color32[] px, int cx, int cy, int radius, Color32 color)
        {
            var r2 = radius * radius;
            var x0 = Mathf.Max(0, cx - radius);
            var x1 = Mathf.Min(Width - 1, cx + radius);
            var y0 = Mathf.Max(0, cy - radius);
            var y1 = Mathf.Min(Height - 1, cy + radius);

            for (var y = y0; y <= y1; y++)
            {
                var dy = y - cy;
                var row = y * Width;
                for (var x = x0; x <= x1; x++)
                {
                    var dx = x - cx;
                    if (dx * dx + dy * dy > r2)
                    {
                        continue;
                    }

                    var dst = px[row + x];
                    var a = color.a / 255f;
                    px[row + x] = new Color32(
                        (byte)(dst.r * (1f - a) + color.r * a),
                        (byte)(dst.g * (1f - a) + color.g * a),
                        (byte)(dst.b * (1f - a) + color.b * a),
                        255);
                }
            }
        }

        private static void Vignette(Color32[] px, System.Random rng)
        {
            var cx = Width * 0.5f;
            var cy = Height * 0.52f;
            var max = Mathf.Sqrt(cx * cx + cy * cy);

            for (var y = 0; y < Height; y++)
            {
                var row = y * Width;
                for (var x = 0; x < Width; x++)
                {
                    var dx = x - cx;
                    var dy = y - cy;
                    var d = Mathf.Sqrt(dx * dx + dy * dy) / max;
                    var a = Mathf.Clamp01((d - 0.55f) * 1.35f) * 0.55f;
                    if (a <= 0f)
                    {
                        continue;
                    }

                    var dst = px[row + x];
                    px[row + x] = new Color32(
                        (byte)(dst.r * (1f - a)),
                        (byte)(dst.g * (1f - a)),
                        (byte)(dst.b * (1f - a)),
                        255);
                }
            }
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < text.Length; i++)
                {
                    hash = hash * 31 + text[i];
                }

                return Mathf.Abs(hash);
            }
        }

        // ───────────────────────── 数据推导 ─────────────────────────

        private static Vector2? AnchorFor(DoorDefinition door, RoomDefinition room)
        {
            if (door.roomA != null && string.Equals(door.roomA.roomId, room.roomId, StringComparison.Ordinal))
            {
                return door.anchorA;
            }

            if (door.roomB != null && string.Equals(door.roomB.roomId, room.roomId, StringComparison.Ordinal))
            {
                return door.anchorB;
            }

            return null;
        }

        private static int WallFacingOfDoor(MansionLayout layout, RoomDefinition room, string doorId)
        {
            var door = layout.FindDoor(doorId);
            if (door == null)
            {
                return -1;
            }

            var anchor = AnchorFor(door, room);
            return anchor.HasValue ? RoomViewArt.Facing.FromAnchor(anchor.Value) : -1;
        }

        /// <summary>该房间里所有可交互对象的 InteractionId（门 + 道具 + 读物 + 谜题…）。</summary>
        private static HashSet<string> RoomInteractableIds(MansionLayout layout, RoomDefinition room)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (room == null)
            {
                return set;
            }

            var props = room.propIds ?? Array.Empty<string>();
            for (var i = 0; i < props.Length; i++)
            {
                var prop = props[i];
                if (string.IsNullOrEmpty(prop))
                {
                    continue;
                }

                if (prop.StartsWith("pickup_", StringComparison.Ordinal))
                {
                    string itemId;
                    int count;
                    if (TryParsePickup(prop, out itemId, out count))
                    {
                        set.Add("pickup_" + itemId);
                    }

                    continue;
                }

                if (prop.StartsWith("chest_", StringComparison.Ordinal))
                {
                    set.Add(prop);
                    continue;
                }

                if (prop.StartsWith("readable_", StringComparison.Ordinal))
                {
                    var readable = FindReadable(layout, room.roomId);
                    if (readable != null)
                    {
                        set.Add(readable.readableId);
                    }

                    continue;
                }

                if (string.Equals(prop, "organbox", StringComparison.Ordinal))
                {
                    var puzzle = FindPuzzle(layout, room.roomId);
                    if (puzzle != null)
                    {
                        set.Add(puzzle.puzzleId);
                    }

                    continue;
                }

                if (string.Equals(prop, "incense_burner", StringComparison.Ordinal))
                {
                    set.Add("incense_burner_" + room.roomId);
                    continue;
                }

                if (string.Equals(prop, "scale", StringComparison.Ordinal))
                {
                    set.Add("scale");
                    continue;
                }

                if (string.Equals(prop, "phone", StringComparison.Ordinal))
                {
                    set.Add("phone");
                    continue;
                }

                if (string.Equals(prop, "ritual_site", StringComparison.Ordinal))
                {
                    set.Add("ritual_site");
                    continue;
                }

                // C-8：祠堂墙上的无睛眼眶（WallEyeInteractable 的 InteractionId = eye_blank）。
                if (string.Equals(prop, "eye_blank", StringComparison.Ordinal))
                {
                    set.Add("eye_blank");
                    continue;
                }

                // C-7：大门红纸封印（GateSealInteractable 的 InteractionId = red_paper_seal）。
                if (string.Equals(prop, "red_paper_seal", StringComparison.Ordinal))
                {
                    set.Add("red_paper_seal");
                }
            }

            for (var d = 0; d < layout.doors.Length; d++)
            {
                var door = layout.doors[d];
                if (door == null)
                {
                    continue;
                }

                if ((door.roomA != null && door.roomA.roomId == room.roomId) ||
                    (door.roomB != null && door.roomB.roomId == room.roomId))
                {
                    set.Add(door.doorId);
                }
            }

            return set;
        }

        private static string KindOf(MansionLayout layout, string id)
        {
            if (layout.FindDoor(id) != null)
            {
                return "door";
            }

            if (id.StartsWith("pickup_", StringComparison.Ordinal))
            {
                return "pickup";
            }

            if (id.StartsWith("incense_burner_", StringComparison.Ordinal))
            {
                return "burner";
            }

            if (id.StartsWith("chest_", StringComparison.Ordinal))
            {
                return "chest";
            }

            if (id == "scale")
            {
                return "scale";
            }

            if (id == "phone")
            {
                return "phone";
            }

            if (id == "ritual_site")
            {
                return "ritual";
            }

            // C-8：祠堂无睛眼眶（墙眼交互）；C-7：大门红纸封印（结局链，GateSealInteractable）。
            if (id == "eye_blank")
            {
                return "walleye";
            }

            if (id == "red_paper_seal")
            {
                return "gate";
            }

            if (layout.FindReadable(id) != null)
            {
                return "readable";
            }

            return "puzzle";
        }

        private static bool TryParsePickup(string propId, out string itemId, out int count)
        {
            itemId = null;
            count = 1;

            var body = propId.Substring("pickup_".Length);
            var tail = 0;
            while (tail < body.Length && char.IsDigit(body[body.Length - 1 - tail]))
            {
                tail++;
            }

            if (tail > 0)
            {
                int parsed;
                if (!int.TryParse(body.Substring(body.Length - tail), out parsed) || parsed <= 0)
                {
                    return false;
                }

                count = parsed;
                itemId = body.Substring(0, body.Length - tail);
            }
            else
            {
                itemId = body;
            }

            return !string.IsNullOrEmpty(itemId);
        }

        private static ReadableDefinition FindReadable(MansionLayout layout, string roomId)
        {
            for (var i = 0; i < layout.readables.Length; i++)
            {
                var readable = layout.readables[i];
                if (readable != null && string.Equals(readable.hostRoomId, roomId, StringComparison.Ordinal))
                {
                    return readable;
                }
            }

            return null;
        }

        private static PuzzleDefinition FindPuzzle(MansionLayout layout, string roomId)
        {
            for (var i = 0; i < layout.puzzles.Length; i++)
            {
                var puzzle = layout.puzzles[i];
                if (puzzle != null && string.Equals(puzzle.hostRoomId, roomId, StringComparison.Ordinal))
                {
                    return puzzle;
                }
            }

            return null;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
