using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PaperCoffin.Tests
{
    /// <summary>
    /// Phase 7｜T7.1 数据正确性验收（12 条）。
    ///
    /// 这一组**不加载场景**：只读 <c>Data/</c> 下的 ScriptableObject，验证
    /// 「设计意图是否被数据如实表达」。跑得极快，改数据后第一时间就能发现问题。
    /// 场景相关的 5 条（出生点 / 门禁 / 奖励解锁）在 <see cref="MansionSceneTests"/>。
    ///
    /// 编号与实施计划 T7.1 的表格一一对应（断言 03/04/05/06/16 不在此文件）。
    /// </summary>
    public class MansionLayoutTests
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";
        private const string FontPath = "Assets/_Project/Art/Fonts/PaperCoffinSC SDF.asset";

        private MansionLayout _layout;

        [OneTimeSetUp]
        public void Load()
        {
            _layout = LoadLayout();
        }

        // ── 数据装载 ──────────────────────────────────────────────────────────

        private static MansionLayout LoadLayout()
        {
#if UNITY_EDITOR
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "找不到 " + LayoutPath + " —— 先跑 PaperCoffin/生成宅院数据");
            return layout;
#else
            Assert.Fail("数据验收依赖 AssetDatabase，请在编辑器内运行 PlayMode 测试");
            return null;
#endif
        }

        private static TMP_FontAsset LoadFont()
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
#else
            return null;
#endif
        }

        private static RoomDefinition RequireRoom(MansionLayout layout, string roomId)
        {
            var room = layout.FindRoom(roomId);
            Assert.IsNotNull(room, "布局里找不到区域 " + roomId);
            return room;
        }

        private static DoorDefinition RequireDoor(MansionLayout layout, string doorId)
        {
            var door = layout.FindDoor(doorId);
            Assert.IsNotNull(door, "布局里找不到门 " + doorId);
            return door;
        }

        /// <summary>从某区域出发、无视钥匙（只挡封死门）能走到的全部区域。</summary>
        private static HashSet<string> Reachable(MansionLayout layout, string from)
        {
            var visited = new HashSet<string> { from };
            var queue = new Queue<string>();
            queue.Enqueue(from);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                foreach (var door in layout.doors)
                {
                    if (door == null || door.lockKind == LockKind.Sealed)
                    {
                        continue;
                    }

                    string next = null;
                    if (door.roomA != null && door.roomA.roomId == current)
                    {
                        next = door.roomB != null ? door.roomB.roomId : null;
                    }
                    else if (door.roomB != null && door.roomB.roomId == current)
                    {
                        next = door.roomA != null ? door.roomA.roomId : null;
                    }

                    if (!string.IsNullOrEmpty(next) && visited.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            return visited;
        }

        private static Dictionary<string, List<string>> BuildAdjacency(MansionLayout layout)
        {
            var map = new Dictionary<string, List<string>>();

            foreach (var door in layout.doors)
            {
                if (door == null || door.roomA == null || door.roomB == null)
                {
                    continue;
                }

                AddEdge(map, door.roomA.roomId, door.roomB.roomId);
                AddEdge(map, door.roomB.roomId, door.roomA.roomId);
            }

            return map;
        }

        private static void AddEdge(Dictionary<string, List<string>> map, string from, string to)
        {
            List<string> list;
            if (!map.TryGetValue(from, out list))
            {
                list = new List<string>();
                map[from] = list;
            }

            list.Add(to);
        }

        private static bool HasEdge(Dictionary<string, List<string>> map, string from, string to)
        {
            List<string> list;
            return map.TryGetValue(from, out list) && list.Contains(to);
        }

        private static bool RoomsWithProp(MansionLayout layout, string propId, out List<string> roomIds)
        {
            roomIds = new List<string>();

            foreach (var room in layout.rooms)
            {
                if (room == null || room.propIds == null)
                {
                    continue;
                }

                foreach (var prop in room.propIds)
                {
                    if (prop == propId)
                    {
                        roomIds.Add(room.roomId);
                        break;
                    }
                }
            }

            return roomIds.Count > 0;
        }

        /// <summary>
        /// 从 <c>eye_vertical</c> 这类 propId 反解眼形。**故意不复用 <c>PlaceholderSpec</c>**：
        /// 那是 Editor 程序集里的实现，测试若跟着它一起错就永远发现不了（这里按命名约定独立解析）。
        /// </summary>
        private static EyeKind? ParseEyeProp(string propId)
        {
            const string Prefix = "eye_";

            if (string.IsNullOrEmpty(propId) || !propId.StartsWith(Prefix, System.StringComparison.Ordinal))
            {
                return null;
            }

            EyeKind kind;
            if (System.Enum.TryParse(propId.Substring(Prefix.Length), true, out kind))
            {
                return kind;
            }

            Assert.Fail("无法识别的眼睛 propId：" + propId);
            return null;
        }

        /// <summary>某区域墙上眼睛的种类（按 <c>eye_*</c> propId 反解）。找不到返回 null。</summary>
        private static EyeKind? EyeKindOf(MansionLayout layout, string roomId)
        {
            var room = layout.FindRoom(roomId);
            if (room == null || room.propIds == null)
            {
                return null;
            }

            foreach (var prop in room.propIds)
            {
                var kind = ParseEyeProp(prop);
                if (kind.HasValue)
                {
                    return kind;
                }
            }

            return null;
        }

        // ── 断言 01：图连通性 ─────────────────────────────────────────────────

        [Test]
        public void 断言01_给全钥匙后从主厅可达其余13个区域_大门有意不可达()
        {
            var visited = Reachable(_layout, "main_hall");

            // 15 个区域中，除 gate 之外全部可达（含 main_hall 自身）→ 集合大小 14。
            Assert.AreEqual(14, visited.Count,
                "从 main_hall 出发应可达 14 个区域（自身 + 13），实际：" + visited.Count);
            Assert.IsFalse(visited.Contains("gate"),
                "gate 只由 D14 连接，而 D14 封死 → 必须不可达");
            Assert.IsTrue(visited.Contains("ancestral_hall"), "祠堂必须可达（机关盒在那边）");
            Assert.IsTrue(visited.Contains("starting_bedroom"), "起始卧室必须可达");
        }

        // ── 断言 02：双向性 ───────────────────────────────────────────────────

        [Test]
        public void 断言02_除D14外其余门双向可行()
        {
            var passable = new List<DoorDefinition>();
            foreach (var door in _layout.doors)
            {
                if (door != null && door.lockKind != LockKind.Sealed)
                {
                    passable.Add(door);
                }
            }

            // 门数会随布局调整变化，这里只钉住「封死的门不参与通行」这一条，
            // 具体条数直接由数据推导，避免硬编码。
            Assert.AreEqual(_layout.doors.Length - 1, passable.Count,
                "除封死的 D14 外，其余门都应该是可通行的");

            var adjacency = BuildAdjacency(_layout);

            foreach (var door in passable)
            {
                Assert.IsNotNull(door.roomA, door.doorId + " 的 roomA 为空");
                Assert.IsNotNull(door.roomB, door.doorId + " 的 roomB 为空");
                Assert.AreNotEqual(door.roomA.roomId, door.roomB.roomId, door.doorId + " 的两端是同一区域");

                Assert.IsTrue(HasEdge(adjacency, door.roomA.roomId, door.roomB.roomId),
                    door.doorId + " 缺 " + door.roomA.roomId + " → " + door.roomB.roomId);
                Assert.IsTrue(HasEdge(adjacency, door.roomB.roomId, door.roomA.roomId),
                    door.doorId + " 缺 " + door.roomB.roomId + " → " + door.roomA.roomId);
            }
        }

        // ── 断言 07：大门唯一入口 ─────────────────────────────────────────────

        [Test]
        public void 断言07_与大门相连的门有且仅有D14()
        {
            var touchingGate = new List<DoorDefinition>();

            foreach (var door in _layout.doors)
            {
                if (door == null)
                {
                    continue;
                }

                var a = door.roomA != null ? door.roomA.roomId : null;
                var b = door.roomB != null ? door.roomB.roomId : null;
                if (a == "gate" || b == "gate")
                {
                    touchingGate.Add(door);
                }
            }

            Assert.AreEqual(1, touchingGate.Count, "大门只能有一个门，实际有 " + touchingGate.Count);
            Assert.AreEqual("D14", touchingGate[0].doorId, "大门的门必须是 D14");
            Assert.AreEqual(LockKind.Sealed, touchingGate[0].lockKind, "D14 必须是封死");
        }

        // ── 断言 08：走廊规则 ─────────────────────────────────────────────────

        [Test]
        public void 断言08_五条走廊无香且无环境反应()
        {
            var corridors = new List<RoomDefinition>();
            foreach (var room in _layout.rooms)
            {
                if (room != null && room.kind == RoomKind.Corridor)
                {
                    corridors.Add(room);
                }
            }

            Assert.AreEqual(5, corridors.Count,
                "应有 5 条走廊（中央走廊 / 北走廊 / 西廊·下 / 东廊·下 / 南走廊）");

            foreach (var corridor in corridors)
            {
                Assert.AreEqual(0, corridor.maxIncense, corridor.roomId + " 是走廊，maxIncense 必须为 0");
                Assert.AreEqual(AlertMode.None, corridor.alertMode, corridor.roomId + " 是走廊，alertMode 必须为 None");
            }

            // 反向：除「起始卧室（最新设定：安全区、无插香点）」外，所有非走廊区域都不许 maxIncense == 0。
            foreach (var room in _layout.rooms)
            {
                if (room == null || room.kind == RoomKind.Corridor)
                {
                    continue;
                }

                if (room.roomId == "starting_bedroom")
                {
                    Assert.AreEqual(0, room.maxIncense, "起始卧室是最新设定的绝对安全区，不应有插香点");
                    continue;
                }

                Assert.Greater(room.maxIncense, 0, room.roomId + " 是房间，至少可插 1 炷香");
            }
        }

        // ── 断言 09：眼睛归属 ─────────────────────────────────────────────────

        [Test]
        public void 断言09_四处眼睛归属正确且互不重复()
        {
            Assert.AreEqual(EyeKind.Vertical, EyeKindOf(_layout, "study"), "书房应为竖瞳");
            Assert.AreEqual(EyeKind.Blank, EyeKindOf(_layout, "ancestral_hall"), "祠堂应为无瞳");
            Assert.AreEqual(EyeKind.Round, EyeKindOf(_layout, "kitchen"), "厨房应为圆瞳");
            Assert.AreEqual(EyeKind.Closed, EyeKindOf(_layout, "master_bedroom"), "主卧室应为闭瞳");

            // 四处眼睛各自唯一，不能有第五处、也不能一个房间挂两只。
            var found = 0;
            foreach (var room in _layout.rooms)
            {
                if (room == null || room.propIds == null)
                {
                    continue;
                }

                var eyesHere = 0;
                foreach (var prop in room.propIds)
                {
                    if (ParseEyeProp(prop).HasValue)
                    {
                        eyesHere++;
                    }
                }

                Assert.LessOrEqual(eyesHere, 1, room.roomId + " 挂了不止一只眼睛");
                found += eyesHere;
            }

            Assert.AreEqual(4, found, "全宅应恰好 4 只眼睛");
        }

        // ── 断言 10：枯井唯一 ─────────────────────────────────────────────────

        [Test]
        public void 断言10_枯井只在后院_中堂与天井都没有()
        {
            List<string> rooms;
            Assert.IsTrue(RoomsWithProp(_layout, "dry_well", out rooms), "全宅都找不到 dry_well");
            CollectionAssert.AreEqual(new[] { "backyard" }, rooms, "枯井有且只能在后院");

            var centralHall = RequireRoom(_layout, "central_hall");
            CollectionAssert.DoesNotContain(centralHall.propIds, "dry_well", "中堂不该有枯井");

            var skywell = RequireRoom(_layout, "skywell");
            CollectionAssert.DoesNotContain(skywell.propIds, "dry_well", "天井不该有枯井");
        }

        // ── 断言 11：中文渲染 ─────────────────────────────────────────────────

        [Test]
        public void 断言11_中文字体资产存在且含关键字形()
        {
            var font = LoadFont();
            Assert.IsNotNull(font, "找不到 " + FontPath);

            // Dynamic 字体图集初始为空 → 必须带 (c, searchFallbacks:false, tryAddCharacter:true)
            Assert.IsTrue(font.HasCharacter('压', false, true), "字体缺字形「压」（压力值）");
            Assert.IsTrue(font.HasCharacter('灵', false, true), "字体缺字形「灵」");
            Assert.IsTrue(font.HasCharacter('祠', false, true), "字体缺字形「祠」（祠堂）");
            Assert.IsTrue(font.HasCharacter('钥', false, true), "字体缺字形「钥」（钥匙）");
        }

        // ── 断言 12：机关盒解自洽 ─────────────────────────────────────────────

        [Test]
        public void 断言12_机关盒的解是闭圆无竖()
        {
            var puzzle = RequirePuzzle();
            Assert.AreEqual(PuzzleDefinition.SlotCount, puzzle.solution.Length, "solution 长度必须是 4");
            Assert.AreEqual(EyeKind.Closed, puzzle.solution[0], "左上 = 闭瞳");
            Assert.AreEqual(EyeKind.Round, puzzle.solution[1], "右上 = 圆瞳");
            Assert.AreEqual(EyeKind.Blank, puzzle.solution[2], "左下 = 无瞳");
            Assert.AreEqual(EyeKind.Vertical, puzzle.solution[3], "右下 = 竖瞳");
        }

        // ── 断言 13：初始布局 ≠ 解 ────────────────────────────────────────────

        [Test]
        public void 断言13_初始布局与解不同()
        {
            var puzzle = RequirePuzzle();
            Assert.AreEqual(PuzzleDefinition.SlotCount, puzzle.initialLayout.Length, "initialLayout 长度必须是 4");
            Assert.IsFalse(PuzzleBoxPanel.MatchesSolution(puzzle.initialLayout, puzzle.solution),
                "初始布局等于解 → 一打开就自动通关，谜题形同虚设");
        }

        // ── 断言 14：谜题与眼归属一致 ─────────────────────────────────────────

        [Test]
        public void 断言14_解的方位与四处眼睛归属一致()
        {
            var puzzle = RequirePuzzle();

            // 槽位顺序恒为 [左上, 右上, 左下, 右下]；四个角各对应一只眼睛的房间。
            var slotRooms = new[] { "master_bedroom", "kitchen", "ancestral_hall", "study" };

            for (var slot = 0; slot < slotRooms.Length; slot++)
            {
                var expected = EyeKindOf(_layout, slotRooms[slot]);
                Assert.IsNotNull(expected, slotRooms[slot] + " 没有眼睛 propId");
                Assert.AreEqual(expected, puzzle.solution[slot],
                    "槽位 " + slot + "（" + slotRooms[slot] + "）的眼形与解不一致");
            }
        }

        // ── 断言 15：key_hall 唯一出处是机关盒 ────────────────────────────────

        [Test]
        public void 断言15_中堂钥匙唯一出处是机关盒()
        {
            var puzzle = RequirePuzzle();
            Assert.AreEqual("key_hall", puzzle.rewardItemId, "机关盒的奖励必须是 key_hall");
            Assert.AreEqual("ancestral_hall", puzzle.hostRoomId, "机关盒必须摆在祠堂");

            var item = _layout.FindItem("key_hall");
            Assert.IsNotNull(item, "物品表里没有 key_hall");
            Assert.IsTrue(item.isKey, "key_hall 必须是钥匙类");

            // MMVP：门禁钥匙没有任何直接拾取点——key_bedroom 来自卧室盒子、key_hall 来自机关盒。
            var forbidden = new List<string>();
            foreach (var room in _layout.rooms)
            {
                if (room == null || room.propIds == null)
                {
                    continue;
                }

                foreach (var prop in room.propIds)
                {
                    if (prop == "key_bedroom_pickup" || prop == "pickup_key_bedroom" || prop == "pickup_key_hall")
                    {
                        forbidden.Add(room.roomId + ":" + prop);
                    }
                }
            }

            Assert.IsEmpty(forbidden, "门禁钥匙不应有直接拾取点：" + string.Join(", ", forbidden.ToArray()));

            // 起始卧室必须保留完整置换链：残钥匙 + 灵眼 + 天平 + 盒子。
            var bedroom = _layout.FindRoom("starting_bedroom");
            var props = new List<string>(bedroom.propIds);
            foreach (var required in new[] { "pickup_key_broken", "pickup_eye_spirit", "scale", "chest_bedroom" })
            {
                Assert.IsTrue(props.Contains(required), "起始卧室缺少置换链道具 " + required);
            }
        }

        // ── 断言 17：交换可逆且不误判 ─────────────────────────────────────────

        [Test]
        public void 断言17_交换两次回到原布局且单次交换不会误判成功()
        {
            var puzzle = RequirePuzzle();
            var original = (EyeKind[])puzzle.initialLayout.Clone();

            // ① 任意一对槽位换两次 = 没动。
            for (var a = 0; a < PuzzleDefinition.SlotCount; a++)
            {
                for (var b = a + 1; b < PuzzleDefinition.SlotCount; b++)
                {
                    var work = (EyeKind[])original.Clone();
                    PuzzleBoxPanel.SwapSlots(work, a, b);
                    PuzzleBoxPanel.SwapSlots(work, a, b);
                    CollectionAssert.AreEqual(original, work, "槽位 " + a + "↔" + b + " 换两次没回到原样");
                }
            }

            // ② 未解状态下任何单次交换都不该被判成「已解开」。
            for (var a = 0; a < PuzzleDefinition.SlotCount; a++)
            {
                for (var b = a + 1; b < PuzzleDefinition.SlotCount; b++)
                {
                    var work = (EyeKind[])original.Clone();
                    PuzzleBoxPanel.SwapSlots(work, a, b);
                    Assert.IsFalse(PuzzleBoxPanel.MatchesSolution(work, puzzle.solution),
                        "槽位 " + a + "↔" + b + " 单次交换就被判成解开（误判）");
                }
            }

            // ③ 交换确实生效：初值不是解，但换完能命中解（可解性）。
            var solvable = (EyeKind[])original.Clone();
            var guard = 0;
            while (!PuzzleBoxPanel.MatchesSolution(solvable, puzzle.solution) && guard < 32)
            {
                // 逐步把每个槽位纠到解上：找到当前槽位应有的眼形在哪，换过来。
                for (var slot = 0; slot < PuzzleDefinition.SlotCount; slot++)
                {
                    if (solvable[slot] == puzzle.solution[slot])
                    {
                        continue;
                    }

                    for (var other = slot + 1; other < PuzzleDefinition.SlotCount; other++)
                    {
                        if (solvable[other] == puzzle.solution[slot])
                        {
                            PuzzleBoxPanel.SwapSlots(solvable, slot, other);
                            break;
                        }
                    }

                    break;
                }

                guard++;
            }

            CollectionAssert.AreEqual(puzzle.solution, solvable, "初始布局在 32 步内应可摆成解");
            Assert.LessOrEqual(guard, 3, "四颗瞳眼最多交换 3 次即可复原，实际用了 " + guard + " 次");
        }

        // ── 公共 ──────────────────────────────────────────────────────────────

        private PuzzleDefinition RequirePuzzle()
        {
            Assert.AreEqual(1, _layout.puzzles.Length, "骨架期只应有 1 个谜题");
            var puzzle = _layout.puzzles[0];
            Assert.IsNotNull(puzzle, "puzzles[0] 为空");
            Assert.AreEqual("organbox_ancestral_hall", puzzle.puzzleId, "谜题 id 与生成器约定不一致");
            return puzzle;
        }
    }
}
