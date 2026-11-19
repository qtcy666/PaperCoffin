using System;
using System.Collections.Generic;
using System.Text;

namespace PaperCoffin.Game.World
{
    /// <summary>校验发现的问题级别。ERROR 表示"这条链一定走不通"，WARNING 表示"可能是坑，需人看一眼"。</summary>
    public enum AuditSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>一条校验发现。</summary>
    public struct AuditFinding
    {
        public AuditSeverity severity;
        public string code;
        public string message;

        public override string ToString()
        {
            return severity + " [" + code + "] " + message;
        }
    }

    /// <summary>
    /// 通关链校验报告。只收集、不修改任何数据——校验器绝不能"顺手修好"。
    /// </summary>
    public sealed class AuditReport
    {
        private readonly List<AuditFinding> findings = new List<AuditFinding>();

        public IReadOnlyList<AuditFinding> Findings
        {
            get { return findings; }
        }

        public int ErrorCount { get; private set; }

        public int WarningCount { get; private set; }

        /// <summary>没有 ERROR 即视为通过；WARNING / INFO 不阻塞。</summary>
        public bool Ok
        {
            get { return ErrorCount == 0; }
        }

        public void Add(AuditSeverity severity, string code, string message)
        {
            findings.Add(new AuditFinding { severity = severity, code = code, message = message });

            if (severity == AuditSeverity.Error)
            {
                ErrorCount++;
            }
            else if (severity == AuditSeverity.Warning)
            {
                WarningCount++;
            }
        }

        public void Error(string code, string message)
        {
            Add(AuditSeverity.Error, code, message);
        }

        public void Warning(string code, string message)
        {
            Add(AuditSeverity.Warning, code, message);
        }

        public void Info(string code, string message)
        {
            Add(AuditSeverity.Info, code, message);
        }

        /// <summary>多行报告：先 ERROR，再 WARNING，最后 INFO，结尾一行结论。</summary>
        public string ToText()
        {
            var builder = new StringBuilder(512);
            AppendBySeverity(builder, AuditSeverity.Error);
            AppendBySeverity(builder, AuditSeverity.Warning);
            AppendBySeverity(builder, AuditSeverity.Info);
            builder.Append("CHAIN_AUDIT=").Append(Ok ? "OK" : "FAIL")
                .Append(" (errors=").Append(ErrorCount)
                .Append(", warnings=").Append(WarningCount)
                .Append(", total=").Append(findings.Count).Append(')');
            return builder.ToString();
        }

        private void AppendBySeverity(StringBuilder builder, AuditSeverity severity)
        {
            for (var i = 0; i < findings.Count; i++)
            {
                if (findings[i].severity != severity)
                {
                    continue;
                }

                builder.Append(findings[i]).Append('\n');
            }
        }
    }

    /// <summary>
    /// 通关链静态校验（纯逻辑，不依赖 UnityEditor，可在 PlayMode 测试里跑）。
    ///
    /// 校验的是"数据能否走通"，不是"代码能否编译"：
    /// ① 区域 / 门 / 物品 / 配方 的引用完整性（重复 id、悬空引用、缺钥匙 id）；
    /// ② 从起始区域出发的可达性（钥匙门当作可过，封死门与对玩家封锁门不可过）；
    /// ③ 画面页完整性（未知房间、同房间同视向重复页、缺页、空图、零面积热区）；
    /// ④ **道具供需**：配方要消耗的材料，其拾取/产出总量必须 ≥ 消耗总量。
    ///    这一条专治"灵眼被第一次置换吃掉后，第二次置换无材料"的死锁——
    ///    它在编辑器里不会报错，只有玩到一半才会卡住。
    ///
    /// 严重级别刻意保守：只有"一定断链"才报 ERROR；演出区、非拾取来源等
    /// 人一眼能判断的情况报 WARNING / INFO，避免校验器变成狼来了。
    /// </summary>
    public static class PlaythroughChainAudit
    {
        private const float UvTolerance = 0.02f;
        private const float MinSpotArea = 0.0004f; // 约 27×27 px @1920×1080

        private static readonly HashSet<string> KnownSpotKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            "door", "pickup", "readable", "burner", "scale", "chest", "puzzlebox", "puzzle", "phone", "ritual",
            "walleye", "gate"
        };

        public static AuditReport Run(
            MansionLayout layout,
            IList<RoomViewArt> pageAssets,
            IList<string> ritualItemIds)
        {
            var report = new AuditReport();
            if (layout == null)
            {
                report.Error("layout-null", "MansionLayout 为空，无法校验。");
                return report;
            }

            var rooms = BuildRoomIndex(layout, report);
            var items = BuildItemIndex(layout, report);
            var openRooms = CheckDoors(layout, rooms, items, report);

            CheckReachability(layout, rooms, openRooms, report);

            var pickupSupply = new Dictionary<string, int>(StringComparer.Ordinal);
            CheckPages(pageAssets, rooms, pickupSupply, report);

            CheckRecipes(layout, items, pickupSupply, report, out var consumption);

            CheckSupplyAgainstConsumption(pickupSupply, consumption, report);
            CheckRitual(layout, items, ritualItemIds, pickupSupply, report);

            report.Info("summary",
                "rooms=" + rooms.Count + " pages=" + CountPages(pageAssets) +
                " pickups=" + pickupSupply.Count + " recipes=" + (layout.scaleRecipes != null ? layout.scaleRecipes.Length : 0));

            return report;
        }

        private static Dictionary<string, RoomDefinition> BuildRoomIndex(MansionLayout layout, AuditReport report)
        {
            var rooms = new Dictionary<string, RoomDefinition>(StringComparer.Ordinal);
            var list = layout.rooms;
            if (list == null || list.Length == 0)
            {
                report.Error("rooms-empty", "MansionLayout.rooms 为空。");
                return rooms;
            }

            for (var i = 0; i < list.Length; i++)
            {
                var room = list[i];
                if (room == null)
                {
                    report.Error("room-null", "rooms[" + i + "] 为空引用。");
                    continue;
                }

                if (string.IsNullOrEmpty(room.roomId))
                {
                    report.Error("room-id-empty", "rooms[" + i + "] 的 roomId 为空。");
                    continue;
                }

                if (rooms.ContainsKey(room.roomId))
                {
                    report.Error("room-duplicate", "区域 id 重复：" + room.roomId);
                    continue;
                }

                rooms.Add(room.roomId, room);
            }

            if (string.IsNullOrEmpty(layout.startRoomId) || !rooms.ContainsKey(layout.startRoomId))
            {
                report.Error("start-room", "起始区域无效：" + (layout.startRoomId ?? "<null>"));
            }

            return rooms;
        }

        private static Dictionary<string, ItemDefinition> BuildItemIndex(MansionLayout layout, AuditReport report)
        {
            var items = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
            var list = layout.items;
            if (list == null)
            {
                return items;
            }

            for (var i = 0; i < list.Length; i++)
            {
                var item = list[i];
                if (item == null || string.IsNullOrEmpty(item.itemId))
                {
                    report.Error("item-invalid", "items[" + i + "] 为空或 itemId 为空。");
                    continue;
                }

                if (items.ContainsKey(item.itemId))
                {
                    report.Error("item-duplicate", "物品 id 重复：" + item.itemId);
                    continue;
                }

                items.Add(item.itemId, item);
            }

            return items;
        }

        /// <summary>
        /// 校验门并返回「玩家侧可通行的边」。Sealed（剧情封死）与 sealedForPlayer（本阶段封锁）都不计入。
        /// </summary>
        private static Dictionary<string, List<string>> CheckDoors(
            MansionLayout layout,
            Dictionary<string, RoomDefinition> rooms,
            Dictionary<string, ItemDefinition> items,
            AuditReport report)
        {
            var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var doors = layout.doors;

            if (doors == null || doors.Length == 0)
            {
                report.Error("doors-empty", "MansionLayout.doors 为空，区域之间无法通行。");
                return adjacency;
            }

            for (var i = 0; i < doors.Length; i++)
            {
                var door = doors[i];
                if (door == null)
                {
                    report.Warning("door-null", "doors[" + i + "] 为空引用。");
                    continue;
                }

                var doorId = string.IsNullOrEmpty(door.doorId) ? "doors[" + i + "]" : door.doorId;
                if (!string.IsNullOrEmpty(door.doorId) && !ids.Add(door.doorId))
                {
                    report.Error("door-duplicate", "门 id 重复：" + door.doorId);
                }

                if (door.roomA == null || door.roomB == null)
                {
                    report.Error("door-endpoint", doorId + " 缺少一端区域引用。");
                    continue;
                }

                if (!rooms.ContainsKey(door.roomA.roomId) || !rooms.ContainsKey(door.roomB.roomId))
                {
                    report.Error("door-room-missing",
                        doorId + " 指向未注册区域（" + door.roomA.roomId + " / " + door.roomB.roomId + "）。");
                    continue;
                }

                if (door.lockKind == LockKind.Key)
                {
                    if (string.IsNullOrEmpty(door.requiredItemId))
                    {
                        report.Error("door-key-missing", doorId + " 是钥匙门但没有 requiredItemId。");
                    }
                    else if (!items.ContainsKey(door.requiredItemId))
                    {
                        report.Error("door-key-unknown", doorId + " 需要的钥匙不存在：" + door.requiredItemId);
                    }
                }
                else if (door.lockKind == LockKind.Sealed && !string.IsNullOrEmpty(door.requiredItemId))
                {
                    report.Warning("door-sealed-key", doorId + " 已封死却仍配置了钥匙：" + door.requiredItemId);
                }

                if (door.lockKind == LockKind.Sealed || door.sealedForPlayer)
                {
                    continue;
                }

                AddEdge(adjacency, door.roomA.roomId, door.roomB.roomId);
                AddEdge(adjacency, door.roomB.roomId, door.roomA.roomId);
            }

            return adjacency;
        }

        private static void AddEdge(Dictionary<string, List<string>> adjacency, string from, string to)
        {
            if (!adjacency.TryGetValue(from, out var list))
            {
                list = new List<string>();
                adjacency[from] = list;
            }

            if (!list.Contains(to))
            {
                list.Add(to);
            }
        }

        private static void CheckReachability(
            MansionLayout layout,
            Dictionary<string, RoomDefinition> rooms,
            Dictionary<string, List<string>> adjacency,
            AuditReport report)
        {
            if (string.IsNullOrEmpty(layout.startRoomId) || !rooms.ContainsKey(layout.startRoomId))
            {
                return;
            }

            var visited = new HashSet<string>(StringComparer.Ordinal) { layout.startRoomId };
            var queue = new Queue<string>();
            queue.Enqueue(layout.startRoomId);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!adjacency.TryGetValue(current, out var next))
                {
                    continue;
                }

                for (var i = 0; i < next.Count; i++)
                {
                    if (visited.Add(next[i]))
                    {
                        queue.Enqueue(next[i]);
                    }
                }
            }

            foreach (var pair in rooms)
            {
                if (visited.Contains(pair.Key))
                {
                    continue;
                }

                var room = pair.Value;
                if (room.sealedOff)
                {
                    report.Warning("room-sealed-off", "未开放区（预期不可达）：" + room.roomId);
                    continue;
                }

                if (OnlySealedDoors(layout, room.roomId))
                {
                    report.Warning("room-behind-sealed-door", "只在封死门之后（演出区）：" + room.roomId);
                    continue;
                }

                report.Error("room-unreachable", "区域不可达（开放区）：" + room.roomId);
            }
        }

        private static bool OnlySealedDoors(MansionLayout layout, string roomId)
        {
            var any = false;
            var doors = layout.doors;
            if (doors == null)
            {
                return false;
            }

            for (var i = 0; i < doors.Length; i++)
            {
                var door = doors[i];
                if (door == null || door.roomA == null || door.roomB == null)
                {
                    continue;
                }

                if (door.roomA.roomId != roomId && door.roomB.roomId != roomId)
                {
                    continue;
                }

                any = true;
                if (door.lockKind != LockKind.Sealed)
                {
                    return false;
                }
            }

            return any;
        }

        private static int CountPages(IList<RoomViewArt> pageAssets)
        {
            var count = 0;
            if (pageAssets == null)
            {
                return 0;
            }

            for (var i = 0; i < pageAssets.Count; i++)
            {
                var asset = pageAssets[i];
                if (asset != null && asset.Pages != null)
                {
                    count += asset.Pages.Length;
                }
            }

            return count;
        }

        private static void CheckPages(
            IList<RoomViewArt> pageAssets,
            Dictionary<string, RoomDefinition> rooms,
            Dictionary<string, int> pickupSupply,
            AuditReport report)
        {
            if (pageAssets == null || pageAssets.Count == 0)
            {
                report.Error("pages-none", "没有任何 RoomViewArt 资产，游戏没有画面。");
                return;
            }

            var seenPageKeys = new HashSet<string>(StringComparer.Ordinal);
            var coveredRooms = new HashSet<string>(StringComparer.Ordinal);

            for (var a = 0; a < pageAssets.Count; a++)
            {
                var asset = pageAssets[a];
                if (asset == null || asset.Pages == null)
                {
                    continue;
                }

                for (var p = 0; p < asset.Pages.Length; p++)
                {
                    var page = asset.Pages[p];
                    if (page == null)
                    {
                        report.Warning("page-null", "RoomViewArt[" + a + "].pages[" + p + "] 为空。");
                        continue;
                    }

                    var pageKey = page.roomId + "|" + page.facing;
                    if (!string.IsNullOrEmpty(page.roomId) && !seenPageKeys.Add(pageKey))
                    {
                        report.Error("page-duplicate", "同房间同视向出现多页：" + pageKey);
                    }

                    if (string.IsNullOrEmpty(page.roomId) || !rooms.ContainsKey(page.roomId))
                    {
                        report.Error("page-room-unknown", "画面页指向未注册区域：" + (page.roomId ?? "<null>"));
                    }
                    else
                    {
                        coveredRooms.Add(page.roomId);
                    }

                    if (page.sprite == null)
                    {
                        report.Warning("page-no-sprite", pageKey + " 没有背景图（运行时会退回占位）。");
                    }

                    CheckSpots(page, pageKey, pickupSupply, report);
                }
            }

            foreach (var pair in rooms)
            {
                if (coveredRooms.Contains(pair.Key))
                {
                    continue;
                }

                var message = "区域没有任何画面页：" + pair.Key;
                if (pair.Value.sealedOff)
                {
                    report.Warning("room-no-page-sealed", message + "（未开放区）");
                }
                else
                {
                    report.Warning("room-no-page", message);
                }
            }
        }

        private static void CheckSpots(
            RoomViewArt.Page page,
            string pageKey,
            Dictionary<string, int> pickupSupply,
            AuditReport report)
        {
            var spots = page.spots;
            if (spots == null || spots.Length == 0)
            {
                report.Info("page-no-spots", pageKey + " 没有任何热点（纯观赏页）。");
                return;
            }

            var idsInPage = new HashSet<string>(StringComparer.Ordinal);

            for (var i = 0; i < spots.Length; i++)
            {
                var spot = spots[i];
                if (spot == null || string.IsNullOrEmpty(spot.id))
                {
                    report.Warning("spot-invalid", pageKey + " 第 " + i + " 个热点为空或 id 为空。");
                    continue;
                }

                if (!idsInPage.Add(spot.id))
                {
                    report.Warning("spot-duplicate", pageKey + " 内热点 id 重复：" + spot.id +
                        "（两枚热区会指向同一交互物，通常应合并）");
                }

                if (!string.IsNullOrEmpty(spot.kind) && !KnownSpotKinds.Contains(spot.kind))
                {
                    report.Warning("spot-kind-unknown", pageKey + "/" + spot.id + " 的 kind 未登记：" + spot.kind);
                }

                var area = spot.uv.width * spot.uv.height;
                if (area < MinSpotArea)
                {
                    report.Warning("spot-too-small", pageKey + "/" + spot.id + " 热区面积过小（" +
                        spot.uv.width.ToString("F3") + "×" + spot.uv.height.ToString("F3") + "），可能点不中。");
                }

                if (spot.uv.x < -UvTolerance || spot.uv.y < -UvTolerance
                    || spot.uv.x + spot.uv.width > 1f + UvTolerance
                    || spot.uv.y + spot.uv.height > 1f + UvTolerance)
                {
                    report.Warning("spot-out-of-bounds", pageKey + "/" + spot.id + " 的热区超出画面 0~1 范围。");
                }

                if (spot.kind == "pickup" && spot.id.StartsWith("pickup_", StringComparison.Ordinal))
                {
                    var itemId = spot.id.Substring("pickup_".Length);
                    if (string.IsNullOrEmpty(itemId))
                    {
                        report.Warning("pickup-id-empty", pageKey + " 的拾取热点没有物品 id。");
                        continue;
                    }

                    // 供给按「房间 + 物品」去重：同一件道具在多个视向页出现，
                    // 是同一个交互物（转身还能看见），不能算成多份供给。
                    var supplyKey = page.roomId + "|" + itemId;
                    if (!pickupSupply.ContainsKey(supplyKey))
                    {
                        pickupSupply[supplyKey] = 1;
                    }
                }
            }
        }

        /// <summary>
        /// 校验配方并把「产出」计入供给、把「消耗」计入需求。
        /// 返回每个物品的消耗次数（供后续供需比较）。
        /// </summary>
        private static void CheckRecipes(
            MansionLayout layout,
            Dictionary<string, ItemDefinition> items,
            Dictionary<string, int> pickupSupply,
            AuditReport report,
            out Dictionary<string, int> consumption)
        {
            consumption = new Dictionary<string, int>(StringComparer.Ordinal);
            var recipes = layout.scaleRecipes;
            if (recipes == null)
            {
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < recipes.Length; i++)
            {
                var recipe = recipes[i];
                if (recipe == null)
                {
                    report.Warning("recipe-null", "scaleRecipes[" + i + "] 为空引用。");
                    continue;
                }

                var label = string.IsNullOrEmpty(recipe.recipeId) ? "scaleRecipes[" + i + "]" : recipe.recipeId;
                if (!string.IsNullOrEmpty(recipe.recipeId) && !ids.Add(recipe.recipeId))
                {
                    report.Error("recipe-duplicate", "配方 id 重复：" + recipe.recipeId);
                }

                var valid = true;
                valid &= RequireKnownItem(items, recipe.inputA, label + ".inputA", report);
                valid &= RequireKnownItem(items, recipe.inputB, label + ".inputB", report);
                valid &= RequireKnownItem(items, recipe.output, label + ".output", report);
                if (!valid)
                {
                    continue;
                }

                CountConsumption(consumption, recipe.inputA);
                CountConsumption(consumption, recipe.inputB);
                CountSupply(pickupSupply, recipe.recipeId, recipe.output);
            }
        }

        private static bool RequireKnownItem(
            Dictionary<string, ItemDefinition> items,
            string itemId,
            string label,
            AuditReport report)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                report.Error("recipe-field-empty", label + " 为空。");
                return false;
            }

            if (!items.ContainsKey(itemId))
            {
                report.Error("recipe-item-unknown", label + " 引用了不存在的物品：" + itemId);
                return false;
            }

            return true;
        }

        private static void CountConsumption(Dictionary<string, int> consumption, string itemId)
        {
            consumption.TryGetValue(itemId, out var count);
            consumption[itemId] = count + 1;
        }

        private static void CountSupply(Dictionary<string, int> pickupSupply, string recipeId, string itemId)
        {
            // 产出键："recipe|<recipeId>|<itemId>"。带上配方 id，避免两条配方产出同一物品时互相覆盖。
            pickupSupply["recipe|" + (recipeId ?? string.Empty) + "|" + itemId] = 1;
        }

        private static void CheckSupplyAgainstConsumption(
            Dictionary<string, int> pickupSupply,
            Dictionary<string, int> consumption,
            AuditReport report)
        {
            foreach (var pair in consumption)
            {
                var itemId = pair.Key;
                var needed = pair.Value;

                var supplied = 0;
                foreach (var key in pickupSupply.Keys)
                {
                    // 拾取键是 "<roomId>|<itemId>"，产出键是 "recipe|<itemId>"；
                    // 用后缀匹配而不是 Split，避免房间 id 里出现 '|' 时解析错。
                    if (key.EndsWith("|" + itemId, StringComparison.Ordinal))
                    {
                        supplied++;
                    }
                }

                if (supplied < needed)
                {
                    report.Error("supply-short",
                        "道具供给不足：" + itemId + " 需 " + needed + " 份，实际 " + supplied +
                        " 份。置换链会在中途卡死（典型：灵眼被第一次置换吃掉后无法再置换）。");
                }
                else if (supplied == needed)
                {
                    report.Info("supply-tight", "道具供给刚好持平：" + itemId + " " + needed + "/" + needed + "，改动时没有余量。");
                }
            }
        }

        private static void CheckRitual(
            MansionLayout layout,
            Dictionary<string, ItemDefinition> items,
            IList<string> ritualItemIds,
            Dictionary<string, int> pickupSupply,
            AuditReport report)
        {
            if (ritualItemIds == null || ritualItemIds.Count == 0)
            {
                report.Warning("ritual-unknown", "未提供仪式材料清单，跳过仪式链校验。");
                return;
            }

            for (var i = 0; i < ritualItemIds.Count; i++)
            {
                var itemId = ritualItemIds[i];
                if (string.IsNullOrEmpty(itemId))
                {
                    report.Error("ritual-item-empty", "仪式材料清单第 " + i + " 项为空。");
                    continue;
                }

                if (!items.ContainsKey(itemId))
                {
                    report.Error("ritual-item-unknown", "仪式材料不存在于物品表：" + itemId);
                    continue;
                }

                var hasPickup = false;
                foreach (var key in pickupSupply.Keys)
                {
                    if (key.EndsWith("|" + itemId, StringComparison.Ordinal))
                    {
                        hasPickup = true;
                        break;
                    }
                }

                if (!hasPickup)
                {
                    report.Info("ritual-source-manual",
                        "仪式材料 " + itemId + " 没有拾取点来源（可能由箱子 / 剧情给予），需人工确认可获得。");
                }
            }
        }
    }
}
