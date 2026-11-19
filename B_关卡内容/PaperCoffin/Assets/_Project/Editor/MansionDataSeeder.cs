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
    /// 宅院数据生成器。把宅院布局的唯一真源写进 <c>Assets/_Project/Data/</c>。
    ///
    /// 全部内容由脚本生成，零人工在 Inspector 里点。
    /// 幂等：已存在的 asset 就地覆盖字段（不用「删除后重建」），
    /// 这样 GUID 保持不变，已生成的场景引用不会因为重跑而失效。
    ///
    /// 用法：<c>-executeMethod PaperCoffin.Editor.MansionDataSeeder.Run -quit</c>
    /// </summary>
    public static class MansionDataSeeder
    {
        private const string DataRoot = "Assets/_Project/Data";
        private static readonly string ResultPath =
            Path.Combine(Application.dataPath, "../.reports/mansiondata_result.txt");

        /// <summary>可阅读物的原文真源目录（承放 .txt，便于对照权威文档校对）。</summary>
        private const string ReadableRoot = DataRoot + "/Readables";

        /// <summary>编辑器菜单入口。与批处理 <c>-executeMethod</c> 调用同一个实现（幂等，可重复点）。</summary>
        [MenuItem("PaperCoffin/生成宅院数据")]
        public static void Run()
        {
            var log = new StringBuilder();
            var ok = false;

            try
            {
                ok = Build(log);
            }
            catch (Exception e)
            {
                log.AppendLine("EXCEPTION: " + e.GetType().Name + ": " + e.Message);
                log.AppendLine(e.StackTrace);
            }

            var report = new StringBuilder();
            report.AppendLine("MANSIONDATA_RESULT=" + (ok ? "OK" : "FAIL"));
            report.Append(log);

            try
            {
                var dir = Path.GetDirectoryName(ResultPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(ResultPath, report.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[MansionDataSeeder] 报告写入失败：" + e.Message);
            }

            if (ok)
            {
                Debug.Log(report.ToString());
            }
            else
            {
                Debug.LogError(report.ToString());
            }
        }

        private static bool Build(StringBuilder log)
        {
            EnsureFolder(DataRoot + "/Rooms");
            EnsureFolder(DataRoot + "/Doors");
            EnsureFolder(DataRoot + "/Items");
            EnsureFolder(DataRoot + "/Puzzles");
            EnsureFolder(ReadableRoot);

            var rooms = BuildRooms(log);
            var doors = BuildDoors(log, rooms);
            var items = BuildItems(log);
            var puzzles = BuildPuzzles(log);
            var readables = BuildReadables(log);
            var scaleRecipes = BuildScaleRecipes(log);

            if (rooms == null || doors == null || items == null || puzzles == null || readables == null
                || scaleRecipes == null)
            {
                return false;
            }

            var layout = CreateOrLoad<MansionLayout>(DataRoot + "/MansionLayout.asset");
            layout.rooms = rooms.ToArray();
            layout.doors = doors.ToArray();
            layout.items = items.ToArray();
            layout.puzzles = puzzles.ToArray();
            layout.readables = readables.ToArray();
            layout.scaleRecipes = scaleRecipes.ToArray();
            layout.startRoomId = "starting_bedroom";
            layout.startDoorId = "D01";
            EditorUtility.SetDirty(layout);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return Verify(layout, log);
        }

        // ---------------------------------------------------------------- 区域

        private static List<RoomDefinition> BuildRooms(StringBuilder log)
        {
            var list = new List<RoomDefinition>();
            var failures = 0;

            // id, 显示名, 类型, gridX, gridY, 宽, 高, 最多插香, 环境反应, 道具标记
            // 平面：+x = 东（玩家面朝北时的右手边），+y = 北（后院方向 = 前方）。
            // 方位按走查反馈定：右列 = 书房 / 厨房，左列 = 祠堂 / 主卧室，天井居中。
            // 天井北墙并排三门（祠堂 / 中央走廊 / 书房），南墙那扇通南走廊、再经南走廊回主厅。
            failures += AddRoom(list, "backyard", "后院", RoomKind.Room,
                0f, 70f, 36f, 10f, 3, AlertMode.CandleLow, new[] { "dry_well" });
            failures += AddRoom(list, "master_bedroom", "主卧室", RoomKind.Room,
                -18f, 56f, 12f, 8f, 3, AlertMode.CandleLow, new[] { "eye_closed", "readable_book" });
            failures += AddRoom(list, "kitchen", "厨房", RoomKind.Room,
                18f, 56f, 12f, 8f, 3, AlertMode.CandleLow, new[] { "eye_round" });
            failures += AddRoom(list, "central_hall", "中堂", RoomKind.Room,
                0f, 45f, 12f, 8f, 1, AlertMode.CandleLow, new[] { "incense_burner", "pickup_incense", "pickup_brush", "ritual_site" });
            // 祠堂 / 书房贴在天井北墙左右两端（南墙与天井北墙同一条线），各三门。
            failures += AddRoom(list, "ancestral_hall", "祠堂", RoomKind.Room,
                -14f, 38f, 12f, 8f, 3, AlertMode.CandleLow,
                new[] { "eye_blank", "organbox", "incense_burner", "pickup_incense2", "pickup_key_chest", "pickup_book_broken" });
            failures += AddRoom(list, "study", "书房", RoomKind.Room,
                14f, 38f, 12f, 8f, 3, AlertMode.CandleLow,
                new[] { "eye_vertical", "readable_wuling", "pickup_eye_spirit", "incense_burner" });
            failures += AddRoom(list, "skywell", "天井", RoomKind.Room,
                0f, 28f, 16f, 12f, 3, AlertMode.SkyBlood, new[] { "incense_burner", "pickup_incense" });
            failures += AddRoom(list, "main_hall", "主厅", RoomKind.Room,
                0f, 8f, 14f, 10f, 3, AlertMode.CandleLow,
                new[] { "corpse", "incense_burner", "candle", "readable_note", "chest_main_hall" });
            failures += AddRoom(list, "starting_bedroom", "起始卧室", RoomKind.Room,
                20f, 8f, 12f, 8f, 0, AlertMode.CandleLow,
                new[] { "pickup_key_broken", "pickup_eye_spirit", "scale", "chest_bedroom", "readable_booklet" });
            failures += AddRoom(list, "gate", "大门", RoomKind.Room,
                0f, -4f, 10f, 6f, 3, AlertMode.CandleLow, new[] { "red_paper_seal" });
            failures += AddRoom(list, "central_corridor", "中央走廊", RoomKind.Corridor,
                0f, 37f, 14f, 6f, 0, AlertMode.None, new[] { "phone", "skull_visual" });
            failures += AddRoom(list, "north_corridor", "北走廊", RoomKind.Corridor,
                0f, 56f, 16f, 8f, 0, AlertMode.None, new string[0]);
            // 侧廊加长：从主卧室/厨房下方一路延伸到祠堂/书房下端，
            // 这样「与祠堂/书房相连的那扇门」能落在走廊接近下边缘的位置（按美术草图定稿）。
            failures += AddRoom(list, "west_corridor_lower", "西廊·下", RoomKind.Corridor,
                -24f, 42f, 6f, 20f, 0, AlertMode.None, new string[0]);
            failures += AddRoom(list, "east_corridor_lower", "东廊·下", RoomKind.Corridor,
                24f, 42f, 6f, 20f, 0, AlertMode.None, new string[0]);
            // 南走廊：接在天井与主厅之间（美术草图定稿新增），天井不再直连主厅。
            failures += AddRoom(list, "south_corridor", "南走廊", RoomKind.Corridor,
                0f, 17.5f, 6f, 8f, 0, AlertMode.None, new string[0]);

            // MMVP 3.1 安全区与常燃香规则（配置驱动，运行时只读字段、不写专用分支）：
            // 起始卧室 / 大门 = 规则级绝对安全区（无香火纸灵也永不进入）；主厅 1 根常燃香（永续）。
            foreach (var r in list)
            {
                r.ghostNeverEnter = r.roomId == "starting_bedroom" || r.roomId == "gate";
                r.everBurningIncense = r.roomId == "main_hall" ? 1 : 0;
                // MMVP 未开放区（6 房间）：第一阶段纸灵的世界，玩家经门无法进入。
                r.sealedOff = r.roomId == "master_bedroom" || r.roomId == "kitchen" || r.roomId == "backyard"
                    || r.roomId == "north_corridor" || r.roomId == "west_corridor_lower"
                    || r.roomId == "east_corridor_lower";
                EditorUtility.SetDirty(r);
            }

            log.AppendLine("rooms=" + list.Count);
            if (failures > 0)
            {
                log.AppendLine("ROOM_FAILURES=" + failures);
                return null;
            }

            return list;
        }

        private static int AddRoom(
            List<RoomDefinition> list,
            string roomId,
            string displayName,
            RoomKind kind,
            float gridX,
            float gridY,
            float width,
            float height,
            int maxIncense,
            AlertMode alertMode,
            string[] propIds)
        {
            // 走廊统一规则：无香炉、无环境反应。写错就当场失败，避免悄悄违反 3.5。
            if (kind == RoomKind.Corridor && (maxIncense != 0 || alertMode != AlertMode.None))
            {
                Debug.LogError(
                    "[MansionDataSeeder] 走廊违反统一规则（maxIncense 必须为 0 且 alertMode 必须为 None）：" + roomId);
                return 1;
            }

            var room = CreateOrLoad<RoomDefinition>(DataRoot + "/Rooms/Room_" + roomId + ".asset");
            room.roomId = roomId;
            room.displayName = displayName;
            room.kind = kind;
            room.gridPos = new Vector2(gridX, gridY);
            room.size = new Vector2(width, height);
            room.cameraCenter = room.gridPos;
            room.cameraOrthoSize = height / 2f + 1f;
            room.maxIncense = maxIncense;
            room.alertMode = alertMode;
            room.propIds = propIds;
            // 美术引用留空：Phase 5 生成占位 prefab 后再挂；运行时会退回程序化色块。
            room.backgroundPrefab = null;
            EditorUtility.SetDirty(room);

            list.Add(room);
            return 0;
        }

        // ------------------------------------------------------------------ 门

        private static List<DoorDefinition> BuildDoors(StringBuilder log, List<RoomDefinition> rooms)
        {
            var index = new Dictionary<string, RoomDefinition>(StringComparer.Ordinal);
            foreach (var r in rooms)
            {
                index[r.roomId] = r;
            }

            var list = new List<DoorDefinition>();
            var failures = 0;

            // doorId, A, B, 锁定, 所需钥匙
            // 天井：南墙一门通南走廊（南走廊再通主厅），北墙并排三门（左祠堂 / 中中央走廊 / 右书房）。
            // 祠堂、书房各三门：天井（南）、中央走廊（朝中轴那面）、侧廊（朝外侧那面）。
            // 美术草图定稿的偏心门一并写死：祠堂南墙 0.4、书房南墙居中、侧廊那扇落在走廊接近下边缘。
            failures += AddDoor(list, index, "D01", "starting_bedroom", "main_hall", LockKind.Key, "key_bedroom");
            failures += AddDoor(list, index, "D02", "skywell", "south_corridor", LockKind.None, null,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f));
            failures += AddDoor(list, index, "D03", "skywell", "central_corridor", LockKind.None, null,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 0f));
            failures += AddDoor(list, index, "D04", "skywell", "ancestral_hall", LockKind.None, null,
                new Vector2(0.25f, 1f), new Vector2(0.4f, 0f));
            failures += AddDoor(list, index, "D05", "skywell", "study", LockKind.None, null,
                new Vector2(0.75f, 1f), new Vector2(0.5f, 0f));
            failures += AddDoor(list, index, "D06", "central_corridor", "central_hall", LockKind.Key, "key_hall");
            // 侧廊那扇门落在走廊接近下边缘（0.12），祠堂/书房那端偏南（0.3）。
            failures += AddDoor(list, index, "D07", "ancestral_hall", "west_corridor_lower", LockKind.None, null,
                new Vector2(0f, 0.3f), new Vector2(1f, 0.12f));
            // 主卧室南墙的门偏西（0.3），对着走廊那一端。
            failures += AddDoor(list, index, "D08", "west_corridor_lower", "master_bedroom", LockKind.None, null,
                new Vector2(0.5f, 1f), new Vector2(0.3f, 0f));
            failures += AddDoor(list, index, "D09", "study", "east_corridor_lower", LockKind.None, null,
                new Vector2(1f, 0.3f), new Vector2(0f, 0.12f));
            // 厨房南墙的门偏西（0.4）。
            failures += AddDoor(list, index, "D10", "east_corridor_lower", "kitchen", LockKind.None, null,
                new Vector2(0.5f, 1f), new Vector2(0.4f, 0f));
            // 主卧室东墙的门偏北（0.65），对着北走廊那一端。
            failures += AddDoor(list, index, "D11", "master_bedroom", "north_corridor", LockKind.None, null,
                new Vector2(1f, 0.65f), new Vector2(0f, 0.5f));
            failures += AddDoor(list, index, "D12", "north_corridor", "kitchen", LockKind.None, null);
            failures += AddDoor(list, index, "D13", "north_corridor", "backyard", LockKind.None, null);
            failures += AddDoor(list, index, "D14", "main_hall", "gate", LockKind.Sealed, null);
            failures += AddDoor(list, index, "D15", "central_corridor", "ancestral_hall", LockKind.None, null);
            failures += AddDoor(list, index, "D16", "central_corridor", "study", LockKind.None, null);
            // 南走廊 → 主厅：原本天井直连主厅的那扇门被拆成两扇（美术草图定稿）。
            failures += AddDoor(list, index, "D17", "south_corridor", "main_hall", LockKind.None, null,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f));

            // MMVP 边界（配置推导，不列门号）：任一端是未开放区的门，对玩家不可交互、对纸灵可通行。
            // D06 中堂 = 禁忌之门：开锁前弹确认，确认后基态积温永久下降一阶。
            foreach (var door in list)
            {
                door.sealedForPlayer = (door.roomA != null && door.roomA.sealedOff)
                    || (door.roomB != null && door.roomB.sealedOff);
                door.confirmOpen = door.doorId == "D06";
                door.dropsWarmthBaseline = door.doorId == "D06";
                EditorUtility.SetDirty(door);
            }

            log.AppendLine("doors=" + list.Count);
            if (failures > 0)
            {
                log.AppendLine("DOOR_FAILURES=" + failures);
                return null;
            }

            return list;
        }

        private static int AddDoor(
            List<DoorDefinition> list,
            Dictionary<string, RoomDefinition> index,
            string doorId,
            string roomAId,
            string roomBId,
            LockKind lockKind,
            string requiredItemId,
            Vector2? anchorA = null,
            Vector2? anchorB = null)
        {
            if (!index.ContainsKey(roomAId) || !index.ContainsKey(roomBId))
            {
                Debug.LogError("[MansionDataSeeder] 门引用了不存在的区域：" + doorId);
                return 1;
            }

            var a = index[roomAId];
            var b = index[roomBId];

            var door = CreateOrLoad<DoorDefinition>(DataRoot + "/Doors/Door_" + doorId + ".asset");
            door.doorId = doorId;
            door.roomA = a;
            door.roomB = b;
            // 默认按两端方位自动取墙；同一面墙上要并排多扇门时（天井北墙三门）显式给锚点。
            door.anchorA = anchorA ?? AnchorToward(a, b);
            door.anchorB = anchorB ?? AnchorToward(b, a);
            door.lockKind = lockKind;
            door.requiredItemId = lockKind == LockKind.Key ? requiredItemId : null;
            door.initialOpen = false;
            door.propPrefab = null;
            EditorUtility.SetDirty(door);

            list.Add(door);
            return 0;
        }

        /// <summary>
        /// 算出 from 这一侧「朝向 to」那面墙的中点，归一化到 0-1。
        /// 取两端 gridPos 差值的主轴；斜向关系会被判到主轴那一面墙，
        /// 所以「多扇门并排在同一面墙」必须用显式锚点。
        /// </summary>
        private static Vector2 AnchorToward(RoomDefinition from, RoomDefinition to)
        {
            var delta = to.gridPos - from.gridPos;
            if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.y))
            {
                return delta.x >= 0f ? new Vector2(1f, 0.5f) : new Vector2(0f, 0.5f);
            }

            return delta.y >= 0f ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
        }

        // ---------------------------------------------------------------- 物品

        private static List<ItemDefinition> BuildItems(StringBuilder log)
        {
            var list = new List<ItemDefinition>();

            // MMVP 6.1 物品清单。isKey 仅用于「门禁钥匙唯一性」；容器钥匙与材料一律走通用背包计数。
            list.Add(MakeItem("key_bedroom", "卧室开门钥匙", true,
                "起始卧室盒子的产物。用于打开起始卧室与主厅之间的门 D01。"));
            list.Add(MakeItem("key_hall", "中堂钥匙", true,
                "祠堂机关盒解开后的奖励。用于打开中央走廊与中堂之间的门 D06。"));
            list.Add(MakeItem("key_chest", "主厅箱子钥匙", true,
                "祠堂取得。用于打开主厅角落的盒子，换取蜡烛。"));
            list.Add(MakeItem("key_complete", "完整钥匙", false,
                "天平第一次置换的产物（灵眼 + 残缺的钥匙）。用于打开起始卧室的盒子。"));
            list.Add(MakeItem("key_broken", "残缺的钥匙", false,
                "起始卧室纸人堆里翻出的半截钥匙。可放在天平一端，用灵眼补全。"));
            list.Add(MakeItem("eye_spirit", "灵眼", false,
                "魂魄所凝，有重量，可当天平的砝码。起始卧室骷髅尸体与书房各有一颗，两次置换各耗一颗。"));
            list.Add(MakeItem("incense", "一炷香", false,
                "香火燃处，纸灵不敢近。插进香炉，那里便是你存身续气之地。"));
            list.Add(MakeItem("book_broken", "残缺的书", false,
                "祠堂取得的残书，关于机关但内容不完整。可在背包里翻开阅读，也可在起始卧室天平上置换为完整的书。"));
            list.Add(MakeItem("book_complete", "完整的书", false,
                "天平第二次置换的产物。内含男主人日记，末页写着机关盒解法。持有后按 R 重读。"));
            list.Add(MakeItem("candle", "蜡烛", false,
                "主厅盒中仅有的一支蜡烛。持在身上，纸灵近身时它护你一次——纸灵被驱散并掉落红纸，此后这支蜡烛便再无驱灵之力。"));
            list.Add(MakeItem("book_ancestral", "残缺的祖籍", false,
                "祠堂墙上那只空眼窝里掉出的册页，画着三代祖籍。最末一代，并列着两个名字。"));
            list.Add(MakeItem("key_gate", "大门钥匙", false,
                "合上仪式之后，不知何时躺在了你手边的铁钥匙。足可拆掉大门上的红纸封印。"));
            list.Add(MakeItem("red_paper", "红纸", false,
                "用蜡烛驱散纸灵后掉落。仪式材料之一。"));
            list.Add(MakeItem("skull", "骷髅头", false,
                "电话事件后出现在电话下方。点击它触发跳脸，遮屏期间化为骨粉。"));
            list.Add(MakeItem("bone_ash", "骨粉", false,
                "骷髅头在跳脸遮屏期间化成的粉末。需玩家亲手点击收集，仪式材料之一。"));
            list.Add(MakeItem("brush", "毛笔", false,
                "中堂取得。仪式材料之一，用于点睛。"));

            log.AppendLine("items=" + list.Count);
            return list;
        }

        private static List<ScaleRecipeDefinition> BuildScaleRecipes(StringBuilder log)
        {
            var list = new List<ScaleRecipeDefinition>();

            // MMVP 4.4 / 5.3：两次置换共用一台天平、同一规则，各耗一颗灵眼。
            list.Add(MakeScaleRecipe("scale_key", "eye_spirit", "key_broken", "key_complete"));
            list.Add(MakeScaleRecipe("scale_book", "eye_spirit", "book_broken", "book_complete"));

            log.AppendLine("scaleRecipes=" + list.Count);
            return list;
        }

        private static ScaleRecipeDefinition MakeScaleRecipe(string recipeId, string inputA, string inputB,
            string output)
        {
            var recipe = CreateOrLoad<ScaleRecipeDefinition>(DataRoot + "/Items/ScaleRecipe_" + recipeId + ".asset");
            recipe.recipeId = recipeId;
            recipe.inputA = inputA;
            recipe.inputB = inputB;
            recipe.output = output;
            recipe.jumpscare = true;
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        private static ItemDefinition MakeItem(string itemId, string displayName, bool isKey, string description)
        {
            var item = CreateOrLoad<ItemDefinition>(DataRoot + "/Items/Item_" + itemId + ".asset");
            item.itemId = itemId;
            item.displayName = displayName;
            item.isKey = isKey;
            item.placeholderColor = new Color(0.87f, 0.82f, 0.36f, 1f);
            item.description = description;
            EditorUtility.SetDirty(item);
            return item;
        }

        // ---------------------------------------------------------------- 谜题

        private static List<PuzzleDefinition> BuildPuzzles(StringBuilder log)
        {
            var list = new List<PuzzleDefinition>();

            var puzzle = CreateOrLoad<PuzzleDefinition>(DataRoot + "/Puzzles/Puzzle_organbox_ancestral_hall.asset");
            puzzle.puzzleId = "organbox_ancestral_hall";
            puzzle.hostRoomId = "ancestral_hall";
            puzzle.rewardItemId = "key_hall";
            // MMVP：机关解法只能来自「完整的书」末页（天平二次置换产物）。
            puzzle.hintReadableIds = new[] { "book_complete" };

            // 顺序恒为 [左上, 右上, 左下, 右下]。
            // 以井为北 → 后院=北；左上=西北=主卧室(闭)、右上=东北=厨房(圆)、
            // 左下=西=祠堂(无)、右下=东=书房(竖)。
            // 注：天井改成枢纽后祠堂/书房与天井同排，左右两个位置对应正西/正东，谜面文字不变。
            puzzle.solution = new[]
            {
                EyeKind.Closed, EyeKind.Round, EyeKind.Blank, EyeKind.Vertical
            };

            // 初始摆放必须 != solution，且四种瞳眼各一枚。
            puzzle.initialLayout = new[]
            {
                EyeKind.Round, EyeKind.Vertical, EyeKind.Closed, EyeKind.Blank
            };

            EditorUtility.SetDirty(puzzle);
            list.Add(puzzle);

            log.AppendLine("puzzles=" + list.Count);
            return list;
        }

        // ------------------------------------------------------------ 可阅读物

        private static List<ReadableDefinition> BuildReadables(StringBuilder log)
        {
            var list = new List<ReadableDefinition>();

            // 主卧室书（完整版提示链资产；MMVP 里主卧室在未开放区，资产保留不删）。
            var book = AddReadable("book_dressing_room", "master_bedroom",
                new[] { "book_dressing_room_p0.txt", "book_dressing_room_p1.txt" });
            if (book == null)
            {
                return null;
            }

            // 提示链完整性守卫：页码内容必须真的是那两页提示，否则机关盒就无从推解。
            if (!book.pages[0].Contains("以井为北") || !book.pages[1].Contains("竖睛损气"))
            {
                Debug.LogError(
                    "[MansionDataSeeder] 主卧室书两页原文与预期不符，"
                    + "拒绝把错误文本烘进 asset。请核对 " + ReadableRoot + " 下的 .txt。");
                return null;
            }

            list.Add(book);

            // 主厅纸条：正面「香火不能断」+ 背页完整香规口诀（B-9 按剧本）。
            var note = AddReadable("note_main_hall", "main_hall",
                new[] { "note_main_hall_p0.txt", "note_main_hall_p1.txt" });
            if (note == null)
            {
                return null;
            }

            // 口诀页守卫：一香 / 二香 / 三香三条都必须在，防止原文被误改后仍静默烘入。
            if (!note.pages[1].Contains("一香") || !note.pages[1].Contains("二香")
                || !note.pages[1].Contains("三香"))
            {
                Debug.LogError(
                    "[MansionDataSeeder] 主厅纸条背页香规口诀与预期不符（缺一香/二香/三香条目），"
                    + "拒绝把错误文本烘进 asset。请核对 " + ReadableRoot + " 下的 note_main_hall_p1.txt。");
                return null;
            }

            list.Add(note);

            // 天平口诀册子（起始卧室抽屉，不可拾取，翻开直接读）。
            var booklet = AddReadable("booklet_scale", "starting_bedroom", new[] { "booklet_scale_p0.txt" });
            if (booklet == null)
            {
                return null;
            }

            if (!booklet.pages[0].Contains("魂魄亦然"))
            {
                Debug.LogError("[MansionDataSeeder] 天平口诀不是新版「魂魄亦然」原文，请核对 booklet_scale_p0.txt。");
                return null;
            }

            list.Add(booklet);

            // 祠堂残缺的书：已与 pickup_book_broken 合并成同一本道具，hostRoomId 清空，
            // 不再作为房间读物摆放；收集进背包后由背包「阅读」按钮打开。
            // 内容铁律不变：只给眼型诀、绝不给方位映射——解法只能来自完整的书末页。
            var broken = AddReadable("book_broken_ancestral", string.Empty,
                new[] { "book_broken_ancestral_p0.txt" });
            if (broken == null)
            {
                return null;
            }

            if (broken.pages[0].Contains("东南竖"))
            {
                Debug.LogError("[MansionDataSeeder] 残书泄露了机关解法，违反「解法只在完整的书」铁律。");
                return null;
            }

            list.Add(broken);

            // C-8（按剧本）：残缺的祖籍——祠堂墙眼（eye_blank）点击后自动拾取并翻开的剧情读物。
            // 物品携带（hostRoomId 为空）：不在房间里摆放，由 AncestralBookSequence / 背包「阅读」打开。
            // 内容铁律：三代祖籍图，末代并列两个名字，但绝不点破哪个是主角（留给剧情台词）。
            var ancestral = AddReadable("book_ancestral", string.Empty,
                new[] { "book_ancestral_p0.txt" });
            if (ancestral == null)
            {
                return null;
            }

            if (!ancestral.pages[0].Contains("沈敬堂") || !ancestral.pages[0].Contains("沈弘业")
                || !ancestral.pages[0].Contains("沈知微"))
            {
                Debug.LogError(
                    "[MansionDataSeeder] 祖籍书原文与预期不符（三代祖籍名不齐），"
                    + "拒绝把错误文本烘进 asset。请核对 " + ReadableRoot + " 下的 book_ancestral_p0.txt。");
                return null;
            }

            list.Add(ancestral);

            // 完整的书：男主人日记 5 页 + 末页机关解法。物品携带（hostRoomId 为空），不作为房间读物摆放。
            var complete = AddReadable("book_complete", string.Empty,
                new[]
                {
                    "book_complete_p0.txt", "book_complete_p1.txt", "book_complete_p2.txt",
                    "book_complete_p3.txt", "book_complete_p4.txt", "book_complete_p5.txt"
                });
            if (complete == null)
            {
                return null;
            }

            if (!complete.pages[complete.pages.Length - 1].Contains("东南竖"))
            {
                Debug.LogError("[MansionDataSeeder] 完整的书末页缺少机关解法「东南竖」。");
                return null;
            }

            list.Add(complete);

            // 《物灵考》：书房世界观总纲，3 页正文 + 血书末页。
            var wuling = AddReadable("book_wuling", "study",
                new[]
                {
                    "book_wuling_p0.txt", "book_wuling_p1.txt", "book_wuling_p2.txt", "book_wuling_p3.txt"
                });
            if (wuling == null)
            {
                return null;
            }

            if (!wuling.pages[wuling.pages.Length - 1].Contains("它没有点睛"))
            {
                Debug.LogError("[MansionDataSeeder] 物灵考末页血书缺失。");
                return null;
            }

            list.Add(wuling);

            log.AppendLine("readables=" + list.Count);
            return list;
        }

        /// <summary>按 .txt 原文真源生成一个读物资产。任一页读取失败即返回 null。</summary>
        private static ReadableDefinition AddReadable(string readableId, string hostRoomId, string[] pageFiles)
        {
            var pages = new string[pageFiles.Length];
            for (var i = 0; i < pageFiles.Length; i++)
            {
                pages[i] = ReadPageSource(pageFiles[i]);
                if (pages[i] == null)
                {
                    return null;
                }
            }

            var readable = CreateOrLoad<ReadableDefinition>(DataRoot + "/Readables/" + readableId + ".asset");
            readable.readableId = readableId;
            readable.hostRoomId = hostRoomId;
            readable.pages = pages;
            EditorUtility.SetDirty(readable);
            return readable;
        }

        /// <summary>
        /// 从磁盘读一页原文。用唯一真源（.txt）而不是在 C# 里重复一份文本，
        /// 避免两处文本漂移；读不到就失败，不静默烘入空字符串。
        /// </summary>
        private static string ReadPageSource(string fileName)
        {
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var relative = ReadableRoot + "/" + fileName;
            var abs = Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(abs))
            {
                Debug.LogError("[MansionDataSeeder] 缺少原文文件：" + abs);
                return null;
            }

            var text = File.ReadAllText(abs, new UTF8Encoding(false)).TrimEnd('\r', '\n');
            if (string.IsNullOrEmpty(text))
            {
                Debug.LogError("[MansionDataSeeder] 原文文件为空：" + abs);
                return null;
            }

            return text;
        }

        // -------------------------------------------------------------- 工具

        private static T CreateOrLoad<T>(string assetPath) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder) || folder == "Assets")
            {
                return;
            }

            var parent = Path.GetDirectoryName(folder);
            var leaf = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
            {
                return;
            }

            parent = parent.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>Phase 2 出口条件：asset 数量全对，且 MansionLayout 引用无 null。</summary>
        private static bool Verify(MansionLayout layout, StringBuilder log)
        {
            var nullRefs = 0;
            var problems = new StringBuilder();

            nullRefs += CountNulls(layout.rooms, "rooms", problems);
            nullRefs += CountNulls(layout.doors, "doors", problems);
            nullRefs += CountNulls(layout.items, "items", problems);
            nullRefs += CountNulls(layout.puzzles, "puzzles", problems);
            nullRefs += CountNulls(layout.readables, "readables", problems);

            foreach (var d in layout.doors)
            {
                if (d.roomA == null || d.roomB == null)
                {
                    nullRefs++;
                    problems.AppendLine("door " + d.doorId + " 的 roomA/roomB 为空");
                }
            }

            foreach (var p in layout.puzzles)
            {
                if (p.solution == null || p.solution.Length != PuzzleDefinition.SlotCount)
                {
                    problems.AppendLine("puzzle " + p.puzzleId + " 的 solution 长度不为 " + PuzzleDefinition.SlotCount);
                    nullRefs++;
                }

                if (p.initialLayout == null || p.initialLayout.Length != PuzzleDefinition.SlotCount)
                {
                    problems.AppendLine(
                        "puzzle " + p.puzzleId + " 的 initialLayout 长度不为 " + PuzzleDefinition.SlotCount);
                    nullRefs++;
                }
            }

            log.AppendLine("layout_rooms=" + layout.rooms.Length);
            log.AppendLine("layout_doors=" + layout.doors.Length);
            log.AppendLine("layout_items=" + layout.items.Length);
            log.AppendLine("layout_puzzles=" + layout.puzzles.Length);
            log.AppendLine("layout_readables=" + layout.readables.Length);
            log.AppendLine("layout_null_refs=" + nullRefs);
            log.AppendLine("start=" + layout.startRoomId + "/" + layout.startDoorId);

            // C-8 / C-7：新增 book_ancestral、key_gate 两个物品（14→16）；
            // book_ancestral 同时是物品携带读物（6→7）。
            var countsOk = layout.rooms.Length == 15
                           && layout.doors.Length == 17
                           && layout.items.Length == 16
                           && layout.puzzles.Length == 1
                           && layout.readables.Length == 7
                           && layout.scaleRecipes.Length == 2;
            log.AppendLine("counts_ok=" + countsOk);

            if (problems.Length > 0)
            {
                log.AppendLine("PROBLEMS:");
                log.Append(problems);
            }

            return countsOk && nullRefs == 0;
        }

        private static int CountNulls<T>(T[] array, string label, StringBuilder problems) where T : UnityEngine.Object
        {
            var count = 0;
            for (var i = 0; i < array.Length; i++)
            {
                if (array[i] == null)
                {
                    count++;
                    problems.AppendLine(label + "[" + i + "] 为空");
                }
            }

            return count;
        }
    }
}
