using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.MVP
{
    // ========== 地图：9 房间 / 10 门 / 热点注册 ==========
    public static class MapData
    {
        public static Dictionary<RoomId, RoomDef> Rooms = new Dictionary<RoomId, RoomDef>();

        public static void Build()
        {
            Rooms.Clear();

            // ---- 起始卧室（绝对安全 / 单视向）----
            var bedroom = new RoomDef(RoomId.StartingBedroom, "起始卧室", "scene_starting_bedroom_n", false, true, true, true);
            bedroom.hotspots.Add(new Hotspot("bd_paperpile", "残缺的钥匙", HotspotAction.Pickup, new Vector2(0.91f, 0.49f), Direction.North)
            { giveItem = ItemId.BrokenKey, message = "你从纸人堆里翻出一把残缺的钥匙。", isEnabled = g => !g.HasFlag("bd_paperpile_taken") });
            bedroom.hotspots.Add(new Hotspot("bd_skeleton", "骷髅尸体", HotspotAction.Pickup, new Vector2(0.64f, 0.27f), Direction.North)
            { giveItem = ItemId.SpiritEye, message = "骷髅的眼窝里，还嵌着一颗干枯的灵眼。" });
            bedroom.hotspots.Add(new Hotspot("bd_drawer", "柜子抽屉", HotspotAction.Note, new Vector2(0.09f, 0.31f), Direction.North)
            { message = "抽屉里有一张纸条，写着天平的口诀：『以物易物，各得其所。灵物置左，凡物置右。』" });
            bedroom.hotspots.Add(new Hotspot("bd_diary", "床头日记", HotspotAction.Note, new Vector2(0.455f, 0.55f), Direction.North)
            { message = "日记本封皮磨得发亮。你合上了它。" });
            bedroom.hotspots.Add(new Hotspot("bd_eye", "墙上的眼睛", HotspotAction.Note, new Vector2(0.44f, 0.72f), Direction.North)
            { message = "墙上画着一只闭着的眼睛，睫毛根根分明。" });
            bedroom.hotspots.Add(new Hotspot("bd_skull", "骷髅头", HotspotAction.Pickup, new Vector2(0.64f, 0.27f), Direction.North)
            { giveItem = ItemId.Skull, isEnabled = g => g.Has(ItemId.SpiritEye) && !g.HasFlag("bd_skull_taken"),
                message = "你把骷髅头从骨架上取了下来。齿缝里塞着红纸的碎屑。" });
            bedroom.hotspots.Add(new Hotspot("bd_box", "木盒", HotspotAction.Chest, new Vector2(0.585f, 0.54f), Direction.North)
            { requiredItem = ItemId.FullKey, lockedMessage = "盒子锁着。它需要一个完整的钥匙……", onUse = OpenBedroomBox });
            bedroom.hotspots.Add(new Hotspot("bd_scale", "天平", HotspotAction.ScaleSwap, new Vector2(0.545f, 0.57f), Direction.North)
            { label = "天平（置换）" });
            bedroom.hotspots.Add(new Hotspot("bd_door01", "门 D01", HotspotAction.Door, new Vector2(0.31f, 0.50f), Direction.North)
            { targetRoom = RoomId.MainHall, doorId = "D01", requiredItem = ItemId.BedroomKey, lockedMessage = "门锁着。需要卧室开门钥匙。", label = "通往主厅" });
            Rooms[RoomId.StartingBedroom] = bedroom;

            // ---- 主厅（常燃香 / 双视向）----
            var hall = new RoomDef(RoomId.MainHall, "主厅", "scene_main_hall_n", true, true, false, true);
            hall.hotspots.Add(new Hotspot("mh_corpse", "吊着的尸体", HotspotAction.Note, new Vector2(0.50f, 0.55f), Direction.North)
            { message = "一具尸体吊在梁上，随风轻轻晃。脚边有香炉，香火未断。" });
            hall.hotspots.Add(new Hotspot("mh_incense", "香炉（常燃香）", HotspotAction.Incense, new Vector2(0.50f, 0.13f), Direction.North)
            { label = "插香（存档+聚气）", giveItem = ItemId.Incense, message = "香炉旁的竹签筒里还有一支余香。（拾取：香）" });
            // 纸条原坐标 (0.37, 0.06) 会被常驻物品栏压住；上移到栏顶以上，保留原水平位置。
            hall.hotspots.Add(new Hotspot("mh_note", "纸条", HotspotAction.Note, new Vector2(0.37f, 0.145f), Direction.North)
            { message = "正面：『它来了。』（烛火闪烁）……翻到背面：『香火不能断，灵不会去燃着香火的地方。』" });
            hall.hotspots.Add(new Hotspot("mh_gate14", "大门 D14", HotspotAction.GateSeal, new Vector2(0.115f, 0.42f), Direction.North)
            { label = "大门", message = "大门被红纸封条封死。『封印未破，出不去。』" });
            hall.hotspots.Add(new Hotspot("mh_door17", "门 D17", HotspotAction.Door, new Vector2(0.865f, 0.43f), Direction.North)
            { targetRoom = RoomId.SouthCorridor, doorId = "D17", label = "通往南走廊" });
            // 南视向（木盒/香炉在南向画面；中央红布双开门通南走廊）
            hall.hotspots.Add(new Hotspot("mh_box", "角落的盒子", HotspotAction.Chest, new Vector2(0.625f, 0.20f), Direction.South)
            { requiredItem = ItemId.None, lockedMessage = "盒子锁着。钥匙好像不在这个房间……", onUse = OpenHallBox });
            hall.hotspots.Add(new Hotspot("mh_s_door17", "门 D17", HotspotAction.Door, new Vector2(0.59f, 0.52f), Direction.South)
            { targetRoom = RoomId.SouthCorridor, doorId = "D17", label = "通往南走廊" });
            hall.hotspots.Add(new Hotspot("mh_s_door01", "门 D01", HotspotAction.Door, new Vector2(0.15f, 0.50f), Direction.South)
            { targetRoom = RoomId.StartingBedroom, doorId = "D01", label = "回起始卧室" });
            Rooms[RoomId.MainHall] = hall;

            // ---- 南走廊（双视向：北看天井 / 南看主厅；接入郑瑞航版南走廊实景）----
            var sc = new RoomDef(RoomId.SouthCorridor, "南走廊", "scene_south_corridor_n", true, false, false, false);
            sc.hotspots.Add(new Hotspot("sc_door02", "门 D02", HotspotAction.Door, new Vector2(0.5125f, 0.475f), Direction.North)
            {
                targetRoom = RoomId.Skywell, doorId = "D02", label = "通往天井",
                size = new Vector2(0.125f, 0.510f)
            });
            sc.hotspots.Add(new Hotspot("sc_rain", "门外的雨", HotspotAction.Note, new Vector2(0.500f, 0.760f), Direction.North)
            { message = "雨声从门外的天井传来，走廊里只有你的脚步。", size = new Vector2(0.300f, 0.120f) });
            sc.hotspots.Add(new Hotspot("sc_door17", "门 D17", HotspotAction.Door, new Vector2(0.5115f, 0.4825f), Direction.South)
            {
                targetRoom = RoomId.MainHall, doorId = "D17", label = "回主厅",
                size = new Vector2(0.133f, 0.455f)
            });
            sc.hotspots.Add(new Hotspot("sc_candle", "门缝里的烛光", HotspotAction.Note, new Vector2(0.200f, 0.300f), Direction.South)
            { message = "门缝里透出一点红烛的光，主厅的香火还没有断。", size = new Vector2(0.160f, 0.140f) });
            Rooms[RoomId.SouthCorridor] = sc;

            // ---- 天井（可插香 / 双视向）----
            var sky = new RoomDef(RoomId.Skywell, "天井", "scene_skywell_n", true, true, false, false);
            sky.hotspots.Add(new Hotspot("sw_incense", "香炉", HotspotAction.Incense, new Vector2(0.42f, 0.29f), Direction.North)
            { label = "插香（存档+聚气）", giveItem = ItemId.Incense, message = "天井香炉的灰里插着一支没烧过的香。（拾取：香）" });
            sky.hotspots.Add(new Hotspot("sw_well", "枯井", HotspotAction.Note, new Vector2(0.645f, 0.40f), Direction.South)
            { message = "枯井深不见底，井壁干裂。井绳还在，桶挂在半空，晃晃悠悠。" });
            sky.hotspots.Add(new Hotspot("sw_door02", "门 D02", HotspotAction.Door, new Vector2(0.06f, 0.42f), Direction.North)
            { targetRoom = RoomId.SouthCorridor, doorId = "D02", label = "回南走廊" });
            sky.hotspots.Add(new Hotspot("sw_door03", "门 D03", HotspotAction.Door, new Vector2(0.51f, 0.48f), Direction.North)
            { targetRoom = RoomId.CentralCorridor, doorId = "D03", entryFacing = Direction.North, label = "通往中央走廊" });
            sky.hotspots.Add(new Hotspot("sw_door04", "门 D04", HotspotAction.Door, new Vector2(0.675f, 0.46f), Direction.North)
            { targetRoom = RoomId.AncestralHall, doorId = "D04", label = "通往祠堂" });
            sky.hotspots.Add(new Hotspot("sw_door05", "门 D05", HotspotAction.Door, new Vector2(0.335f, 0.46f), Direction.North)
            { targetRoom = RoomId.Study, doorId = "D05", isEnabled = g => g.phonePicked, lockedMessage = "书房的门还锁着。", label = "通往书房" });
            Rooms[RoomId.Skywell] = sky;

            // ---- 中央走廊（电话所在 / 四视向：北东南西）----
            // 坐标来自郑瑞航分支 RoomViewArt.asset 的四页 UV；每页只显示当前视向能看到的门。
            var cc = new RoomDef(RoomId.CentralCorridor, "中央走廊", "scene_corridor_main_n", false, false, false, false);
            cc.hasEastView = true;
            cc.hasWestView = true;

            void CcDoor(string key, string label, Direction view, Vector2 pos, RoomId target, string doorId,
                ItemId required = ItemId.None, string locked = "", System.Func<GameState, bool> enabled = null)
            {
                cc.hotspots.Add(new Hotspot(key, label, HotspotAction.Door, pos, view)
                {
                    targetRoom = target,
                    doorId = doorId,
                    requiredItem = required,
                    lockedMessage = locked,
                    isEnabled = enabled,
                    label = label
                });
            }

            // 北视向：D15 / D06 / D16 / 电话
            CcDoor("cc_door15", "门 D15", Direction.North, new Vector2(0.165f, 0.48f), RoomId.AncestralHall, "D15");
            CcDoor("cc_door06", "门 D06", Direction.North, new Vector2(0.505f, 0.495f), RoomId.CentralHall, "D06",
                ItemId.CentralHallKey, "铁门锁着。需要中堂钥匙。");
            CcDoor("cc_door16", "门 D16", Direction.North, new Vector2(0.795f, 0.47f), RoomId.Study, "D16",
                ItemId.None, "书房的门还锁着。", g => g.phonePicked);
            cc.hotspots.Add(new Hotspot("cc_phone", "电话", HotspotAction.Phone, new Vector2(0.905f, 0.58f), Direction.North)
            { label = "电话（响铃中）" });

            // 东视向：D06 / D16 / D03 / 电话
            CcDoor("cc_door06", "门 D06", Direction.East, new Vector2(0.11f, 0.475f), RoomId.CentralHall, "D06",
                ItemId.CentralHallKey, "铁门锁着。需要中堂钥匙。");
            CcDoor("cc_door16", "门 D16", Direction.East, new Vector2(0.51f, 0.46f), RoomId.Study, "D16",
                ItemId.None, "书房的门还锁着。", g => g.phonePicked);
            CcDoor("cc_door03", "门 D03", Direction.East, new Vector2(0.89f, 0.49f), RoomId.Skywell, "D03");
            cc.hotspots.Add(new Hotspot("cc_phone", "电话", HotspotAction.Phone, new Vector2(0.74f, 0.565f), Direction.East)
            { label = "电话（响铃中）" });

            // 南视向：D16 / D03 / D15 / 电话
            CcDoor("cc_door16", "门 D16", Direction.South, new Vector2(0.23f, 0.53f), RoomId.Study, "D16",
                ItemId.None, "书房的门还锁着。", g => g.phonePicked);
            CcDoor("cc_door03", "门 D03", Direction.South, new Vector2(0.49f, 0.44f), RoomId.Skywell, "D03");
            CcDoor("cc_door15", "门 D15", Direction.South, new Vector2(0.775f, 0.465f), RoomId.AncestralHall, "D15");
            cc.hotspots.Add(new Hotspot("cc_phone", "电话", HotspotAction.Phone, new Vector2(0.105f, 0.57f), Direction.South)
            { label = "电话（响铃中）" });

            // 西视向：D03 / D15 / D06 / 电话
            CcDoor("cc_door03", "门 D03", Direction.West, new Vector2(0.175f, 0.525f), RoomId.Skywell, "D03");
            CcDoor("cc_door15", "门 D15", Direction.West, new Vector2(0.5125f, 0.50f), RoomId.AncestralHall, "D15");
            CcDoor("cc_door06", "门 D06", Direction.West, new Vector2(0.7825f, 0.545f), RoomId.CentralHall, "D06",
                ItemId.CentralHallKey, "铁门锁着。需要中堂钥匙。");
            cc.hotspots.Add(new Hotspot("cc_phone", "电话", HotspotAction.Phone, new Vector2(0.885f, 0.565f), Direction.West)
            { label = "电话（响铃中）" });

            // 各视向的点击区域来自分支 UV；同一扇门在不同页面尺寸不同，不能用统一 HitSizes。
            foreach (var h in cc.hotspots)
            {
                h.size = (h.view, h.key) switch
                {
                    (Direction.North, "cc_door15") => new Vector2(0.21f, 0.76f),
                    (Direction.North, "cc_door06") => new Vector2(0.17f, 0.47f),
                    (Direction.North, "cc_door16") => new Vector2(0.11f, 0.74f),
                    (Direction.North, "cc_phone") => new Vector2(0.09f, 0.18f),
                    (Direction.East, "cc_door06") => new Vector2(0.18f, 0.89f),
                    (Direction.East, "cc_door16") => new Vector2(0.16f, 0.48f),
                    (Direction.East, "cc_door03") => new Vector2(0.12f, 0.82f),
                    (Direction.East, "cc_phone") => new Vector2(0.08f, 0.17f),
                    (Direction.South, "cc_door16") => new Vector2(0.14f, 0.82f),
                    (Direction.South, "cc_door03") => new Vector2(0.12f, 0.58f),
                    (Direction.South, "cc_door15") => new Vector2(0.15f, 0.77f),
                    (Direction.South, "cc_phone") => new Vector2(0.09f, 0.20f),
                    (Direction.West, "cc_door03") => new Vector2(0.13f, 0.91f),
                    (Direction.West, "cc_door15") => new Vector2(0.145f, 0.44f),
                    (Direction.West, "cc_door06") => new Vector2(0.125f, 0.81f),
                    (Direction.West, "cc_phone") => new Vector2(0.07f, 0.17f),
                    _ => new Vector2(0.10f, 0.55f)
                };
            }

            Rooms[RoomId.CentralCorridor] = cc;

            // ---- 祠堂（残书 / 机关盒 / 2支香 / 双视向）----
            var ah = new RoomDef(RoomId.AncestralHall, "祠堂", "scene_ancestral_hall_n", true, true, false, false);
            ah.hotspots.Add(new Hotspot("ah_book", "残缺的书", HotspotAction.Pickup, new Vector2(0.41f, 0.28f), Direction.North)
            { giveItem = ItemId.BrokenBook, message = "祠堂里的书，讲瞳眼机关——但内容残缺，看不全。" });
            ah.hotspots.Add(new Hotspot("ah_eyebox", "瞳眼机关盒", HotspotAction.EyePuzzle, new Vector2(0.615f, 0.29f), Direction.North)
            { label = "机关盒", isEnabled = g => g.Has(ItemId.FullBook), lockedMessage = "盒盖上嵌着四个瞳眼，纹路可以互换。但怎么排列，书上没说全……（需要完整的书）" });
            ah.hotspots.Add(new Hotspot("ah_incense", "香炉", HotspotAction.Incense, new Vector2(0.505f, 0.29f), Direction.North)
            { label = "插香（存档+聚气）", giveItemName = "1支香", giveItem = ItemId.Incense, message = "拾取：一炷香。（香炉旁翻出来的）" });
            ah.hotspots.Add(new Hotspot("ah_hallkey", "主厅箱子钥匙", HotspotAction.Pickup, new Vector2(0.50f, 0.40f), Direction.North)
            { message = "神龛下压着一把钥匙，像是开主厅角落那个盒子的。", onUse = g => g.SetFlag("hall_box_key") });
            ah.hotspots.Add(new Hotspot("ah_door15", "门 D15", HotspotAction.Door, new Vector2(0.895f, 0.33f), Direction.North)
            { targetRoom = RoomId.CentralCorridor, doorId = "D15", entryFacing = Direction.East, label = "回中央走廊" });
            ah.hotspots.Add(new Hotspot("ah_door04", "门 D04", HotspotAction.Door, new Vector2(0.50f, 0.47f), Direction.South)
            { targetRoom = RoomId.Skywell, doorId = "D04", entryFacing = Direction.South, label = "回天井" });
            ah.hotspots.Add(new Hotspot("ah_s_doorway_l", "侧门", HotspotAction.UnopenableDoor, new Vector2(0.12f, 0.55f), Direction.South)
            { lockedMessage = "门后堆着淋透的纸扎，塞得密不透风。" });
            ah.hotspots.Add(new Hotspot("ah_s_doorway_r", "侧门", HotspotAction.UnopenableDoor, new Vector2(0.85f, 0.53f), Direction.South)
            { lockedMessage = "门缝里渗出香灰味，纹丝不动。" });
            ah.hotspots.Add(new Hotspot("ah_s_blood", "地上血渍", HotspotAction.Note, new Vector2(0.50f, 0.16f), Direction.South)
            { message = "地上的血迹一路拖向门洞——像是有什么被拖去了雨里的天井。" });
            Rooms[RoomId.AncestralHall] = ah;

            // ---- 书房（灵眼 / 双视向）----
            var st = new RoomDef(RoomId.Study, "书房", "scene_study_n", true, true, false, false);
            st.hotspots.Add(new Hotspot("st_eye", "灵眼", HotspotAction.Pickup, new Vector2(0.45f, 0.52f), Direction.North)
            { giveItem = ItemId.SpiritEye, message = "书架深处嵌着一颗灵眼——和骷髅眼窝里那颗一样。" });
            st.hotspots.Add(new Hotspot("st_book", "书案", HotspotAction.Note, new Vector2(0.47f, 0.33f), Direction.North)
            { message = "满案的书：《物灵考》、血书……墙上嵌着一只竖瞳的眼。它在看你。" });
            st.hotspots.Add(new Hotspot("st_door16", "门 D16", HotspotAction.Door, new Vector2(0.085f, 0.43f), Direction.North)
            { targetRoom = RoomId.CentralCorridor, doorId = "D16", entryFacing = Direction.West, label = "回中央走廊" });
            st.hotspots.Add(new Hotspot("st_door05", "门 D05", HotspotAction.Door, new Vector2(0.50f, 0.45f), Direction.South)
            { targetRoom = RoomId.Skywell, doorId = "D05", entryFacing = Direction.South, label = "回天井" });
            st.hotspots.Add(new Hotspot("st_s_ghost", "书案上的纸人", HotspotAction.Note, new Vector2(0.72f, 0.62f), Direction.South)
            { message = "书案上伏着一只没画完的纸人——脸是空白的，旁边压着一本翻开的花名册。" });
            Rooms[RoomId.Study] = st;

            // ---- 中堂（仪式 / 双视向）----
            var ch = new RoomDef(RoomId.CentralHall, "中堂", "scene_central_hall_n", true, true, false, false);
            ch.hotspots.Add(new Hotspot("ch_incense", "香炉（只能插 1 支）", HotspotAction.Incense, new Vector2(0.50f, 0.43f), Direction.North)
            { label = "插香（只能 1 支）" });
            ch.hotspots.Add(new Hotspot("ch_brush", "毛笔", HotspotAction.Pickup, new Vector2(0.555f, 0.37f), Direction.North)
            { giveItem = ItemId.Brush, message = "案头一支毛笔，笔尖还带着没干透的墨。" });
            ch.hotspots.Add(new Hotspot("ch_ritual", "仪式台", HotspotAction.Ritual, new Vector2(0.50f, 0.13f), Direction.North)
            { label = "仪式" });
            ch.hotspots.Add(new Hotspot("ch_door06", "门 D06", HotspotAction.Door, new Vector2(0.94f, 0.42f), Direction.North)
            { targetRoom = RoomId.CentralCorridor, doorId = "D06", entryFacing = Direction.South, label = "回中央走廊" });
            ch.hotspots.Add(new Hotspot("ch_s_gate", "封锁的大门", HotspotAction.UnopenableDoor, new Vector2(0.50f, 0.47f), Direction.South)
            { lockedMessage = "大门被铁链封死，铜锁锈成了一团——出去的路早就锁上了。" });
            ch.hotspots.Add(new Hotspot("ch_s_candle", "长明红烛", HotspotAction.Note, new Vector2(0.26f, 0.20f), Direction.South)
            { message = "烛泪积了厚厚一层——很久以前有人点上了它，就再也没回来吹灭。" });
            Rooms[RoomId.CentralHall] = ch;

            // ---- 大门（绝对安全 / 黑屏文字）----
            var gate = new RoomDef(RoomId.Gate, "大门", "", false, false, true, true);
            gate.hotspots.Add(new Hotspot("gt_seal", "红纸封印", HotspotAction.GateSeal, new Vector2(0.50f, 0.50f), Direction.North)
            { message = "大门被红纸封条封死。『封印未破，出不去。』" });
            gate.hotspots.Add(new Hotspot("gt_door14", "回主厅", HotspotAction.Door, new Vector2(0.90f, 0.55f), Direction.North)
            { targetRoom = RoomId.MainHall, doorId = "D14", label = "回主厅" });
            Rooms[RoomId.Gate] = gate;
            ApplyHitSizes();
        }

        // 交互热区：覆盖整件物品，而不是一个点。值为归一化 (宽, 高)，中心沿用 Hotspot.pos。
        // 小物品（钥匙/纸条）保持紧凑；门、尸体、香炉、仪式圈等按整体轮廓放大。
        static readonly Dictionary<string, Vector2> HitSizes = new Dictionary<string, Vector2>
        {
            { "bd_paperpile", new Vector2(0.16f, 0.18f) },
            { "bd_skeleton", new Vector2(0.38f, 0.30f) },
            { "bd_drawer", new Vector2(0.15f, 0.16f) },
            { "bd_diary", new Vector2(0.07f, 0.07f) },
            { "bd_eye", new Vector2(0.10f, 0.08f) },
            { "bd_skull", new Vector2(0.10f, 0.10f) },
            { "bd_box", new Vector2(0.12f, 0.11f) },
            { "bd_scale", new Vector2(0.07f, 0.08f) },
            { "bd_door01", new Vector2(0.21f, 0.50f) },
            { "mh_corpse", new Vector2(0.36f, 0.42f) },
            { "mh_incense", new Vector2(0.13f, 0.14f) },
            { "mh_note", new Vector2(0.07f, 0.06f) },
            { "mh_gate14", new Vector2(0.18f, 0.68f) },
            { "mh_door17", new Vector2(0.12f, 0.54f) },
            { "mh_box", new Vector2(0.11f, 0.12f) },
            { "mh_s_door17", new Vector2(0.30f, 0.60f) },
            { "mh_s_door01", new Vector2(0.17f, 0.64f) },
            { "sc_door17", new Vector2(0.11f, 0.60f) },
            { "sc_door02", new Vector2(0.11f, 0.60f) },
            { "sw_incense", new Vector2(0.10f, 0.10f) },
            { "sw_well", new Vector2(0.29f, 0.28f) },
            { "sw_door02", new Vector2(0.10f, 0.45f) },
            { "sw_door03", new Vector2(0.08f, 0.25f) },
            { "sw_door04", new Vector2(0.07f, 0.22f) },
            { "sw_door05", new Vector2(0.07f, 0.22f) },
            { "ah_book", new Vector2(0.12f, 0.09f) },
            { "ah_eyebox", new Vector2(0.13f, 0.12f) },
            { "ah_incense", new Vector2(0.11f, 0.11f) },
            { "ah_hallkey", new Vector2(0.07f, 0.06f) },
            { "ah_door15", new Vector2(0.10f, 0.55f) },
            { "ah_door04", new Vector2(0.12f, 0.55f) },
            { "ah_s_doorway_l", new Vector2(0.10f, 0.55f) },
            { "ah_s_doorway_r", new Vector2(0.10f, 0.55f) },
            { "ah_s_blood", new Vector2(0.30f, 0.18f) },
            { "st_eye", new Vector2(0.07f, 0.07f) },
            { "st_book", new Vector2(0.14f, 0.10f) },
            { "st_door16", new Vector2(0.10f, 0.55f) },
            { "st_door05", new Vector2(0.10f, 0.55f) },
            { "st_s_ghost", new Vector2(0.18f, 0.30f) },
            { "ch_incense", new Vector2(0.13f, 0.12f) },
            { "ch_brush", new Vector2(0.09f, 0.06f) },
            { "ch_ritual", new Vector2(0.36f, 0.30f) },
            { "ch_door06", new Vector2(0.10f, 0.60f) },
            { "ch_s_gate", new Vector2(0.32f, 0.58f) },
            { "ch_s_candle", new Vector2(0.06f, 0.10f) },
            { "gt_seal", new Vector2(0.20f, 0.30f) },
            { "gt_door14", new Vector2(0.10f, 0.50f) },
        };

        static void ApplyHitSizes()
        {
            foreach (var room in Rooms.Values)
                foreach (var hp in room.hotspots)
                    if (HitSizes.TryGetValue(hp.key, out var size))
                        hp.size = size;
        }

        // 起始卧室木盒：完整钥匙 → 卧室钥匙 + 香
        static void OpenBedroomBox(GameState g)
        {
            if (g.Has(ItemId.FullKey) && !g.HasFlag("bd_box_opened"))
            {
                g.Remove(ItemId.FullKey); g.SetFlag("bd_box_opened");
                g.Add(ItemId.BedroomKey); g.Add(ItemId.Incense);
                Toast.Show("盒子里躺着：卧室开门钥匙、一支香。");
            }
            else Toast.Show("盒子锁着。它需要一个完整的钥匙……");
        }

        // 主厅盒子：祠堂钥匙 → 蜡烛
        static void OpenHallBox(GameState g)
        {
            if (g.HasFlag("hall_box_key") && !g.HasFlag("mh_box_opened"))
            {
                g.SetFlag("mh_box_opened"); g.Add(ItemId.Candle);
                Toast.Show("盒子里躺着一支蜡烛——点燃它，能驱散纸灵一次。");
            }
            else Toast.Show("盒子锁着。钥匙好像不在这个房间……");
        }
    }
}
