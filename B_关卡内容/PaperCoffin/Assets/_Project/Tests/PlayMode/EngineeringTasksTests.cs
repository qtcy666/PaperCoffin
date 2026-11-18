using System.Collections.Generic;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 本批「无风险工程项」的回归测试：
    /// ① 热点创建顺序（小热区优先命中）；
    /// ② CSV 会话记录的格式化（转义 / 列数 / 小数点）；
    /// ③ 记录器在测试与编辑器里必须自我关闭（不写用户目录）；
    /// ④ 通关链校验器：当前数据无 ERROR，且能真的抓到「供给不足 / 区域不可达」。
    /// </summary>
    public class EngineeringTasksTests
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";

        // ───────────────────── ① 热点创建顺序 ─────────────────────

        [Test]
        public void SortForCreation_BiggerFirst_SmallerLast()
        {
            var big = Spot("door_big", 0f, 0f, 0.40f, 0.70f);
            var small = Spot("pickup_key", 0.30f, 0.40f, 0.06f, 0.08f);
            var medium = Spot("chest_mid", 0.60f, 0.30f, 0.20f, 0.25f);

            var spots = new List<RoomViewArt.Hotspot> { small, big, medium };
            ScreenRoomPresenter.SortForCreation(spots);

            Assert.AreSame(big, spots[0], "面积最大的门洞必须最先创建（位于最下层）");
            Assert.AreSame(medium, spots[1]);
            Assert.AreSame(small, spots[2], "面积最小的钥匙必须最后创建（位于最上层，优先命中）");
        }

        [Test]
        public void SortForCreation_EqualArea_IsDeterministic()
        {
            var a = Spot("a_spot", 0.10f, 0.10f, 0.10f, 0.10f);
            var b = Spot("b_spot", 0.50f, 0.50f, 0.10f, 0.10f);

            var first = new List<RoomViewArt.Hotspot> { b, a };
            var second = new List<RoomViewArt.Hotspot> { a, b };
            ScreenRoomPresenter.SortForCreation(first);
            ScreenRoomPresenter.SortForCreation(second);

            Assert.AreEqual(first[0].id, second[0].id, "同面积时排序结果必须与输入顺序无关");
            Assert.AreEqual("a_spot", first[0].id, "同面积按 id 字典序，保证多次重建顺序一致");
        }

        [Test]
        public void SortForCreation_NullSafe()
        {
            ScreenRoomPresenter.SortForCreation(null);

            var spots = new List<RoomViewArt.Hotspot> { Spot("only", 0f, 0f, 0.1f, 0.1f), null };
            ScreenRoomPresenter.SortForCreation(spots);
            Assert.IsNotNull(spots[0], "空引用排到最后，有效热点仍在前");
        }

        // ───────────────────── ② CSV 格式化 ─────────────────────

        [Test]
        public void SessionCsv_HeaderAndRowHaveSameColumnCount()
        {
            var header = SessionCsv.Header.Split(',');
            Assert.AreEqual(SessionCsv.ColumnCount, header.Length, "表头列数必须与声明的列数一致");

            var row = SessionCsv.FormatRow(12.34f, "pickup", "eye_spirit", "study", 42.5f, 2, 61.2f, "standalone");
            Assert.AreEqual(SessionCsv.ColumnCount, row.Split(',').Length, "普通数据行的列数必须与表头一致");
        }

        [Test]
        public void SessionCsv_EscapesCommasQuotesAndNewlines()
        {
            Assert.AreEqual("a,b", SessionCsv.Escape("a,b").Trim('"'), "含逗号的字段会被加引号");
            Assert.AreEqual("\"a,b\"", SessionCsv.Escape("a,b"));
            Assert.AreEqual("\"say \"\"hi\"\"\"", SessionCsv.Escape("say \"hi\""));
            Assert.AreEqual("\"line1\nline2\"", SessionCsv.Escape("line1\nline2"));
            Assert.AreEqual(string.Empty, SessionCsv.Escape(null));
        }

        [Test]
        public void SessionCsv_UsesInvariantDecimalPoint()
        {
            var row = SessionCsv.FormatRow(3.5f, "sample", string.Empty, "skywell", 42.5f, 2, 61.2f, "standalone");
            StringAssert.Contains("42.5", row, "压力列必须用小数点，不能跟随系统区域变成逗号");
            StringAssert.Contains("61.2", row);
            StringAssert.StartsWith("3.50,", row, "时间列保留两位小数");
        }

        [Test]
        public void SessionCsv_BuildFileName_MatchesPattern()
        {
            var name = SessionCsv.BuildFileName(new System.DateTime(2026, 11, 6, 15, 4, 5));
            Assert.AreEqual("session_20261106_150405.csv", name);
        }

        // ───────────────────── ③ 记录器自我保护 ─────────────────────

        [Test]
        public void SessionLogWriter_DoesNotWriteDuringTestsOrEditor()
        {
            var go = new GameObject("SessionLogWriterTest");
            try
            {
                // 未注入压力源时组件会打一条 Error 并停用；这是刻意的配置检查，
                // 用 LogAssert 显式接纳，避免被 Unity Test Runner 当成"未处理日志"判失败。
                UnityEngine.TestTools.LogAssert.Expect(
                    LogType.Error,
                    new System.Text.RegularExpressions.Regex("SessionLogWriter 未注入 StressDirector"));

                var writer = go.AddComponent<SessionLogWriter>();

                // 测试在 -batchmode 下运行；编辑器里 allowInEditor 默认 false。
                // 两条路径都必须自我关闭：不建目录、不写 CSV、不污染用户目录。
                Assert.IsFalse(writer.enabled, "记录器在测试/编辑器默认配置下必须停用");
                Assert.IsFalse(writer.IsActive, "未启用时不应处于记录状态");
                Assert.IsNull(writer.FilePath, "未启用时不应创建文件路径");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ───────────────────── ④ 通关链校验 ─────────────────────

        [Test]
        public void ChainAudit_CurrentDataHasNoErrors()
        {
            var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "找不到 MansionLayout：" + LayoutPath);

            var pages = LoadAllPageAssets();
            var report = PlaythroughChainAudit.Run(layout, pages, new List<string>(PaperCoffin.Game.Interaction.RitualInteractable.RequiredItemIds));

            if (!report.Ok)
            {
                Assert.Fail("当前数据存在断链：\n" + report.ToText());
            }

            Assert.Greater(report.Findings.Count, 0, "校验器至少应产出一条 summary");
        }

        [Test]
        public void ChainAudit_DetectsSupplyShortage()
        {
            var eye = NewItem("eye_spirit");
            var broken = NewItem("key_broken");
            var complete = NewItem("key_complete");

            var roomA = NewRoom("room_a");
            var roomB = NewRoom("room_b");
            var door = NewDoor("D01", roomA, roomB, LockKind.None);

            var recipeA = NewRecipe("r1", "eye_spirit", "key_broken", "key_complete");
            var recipeB = NewRecipe("r2", "eye_spirit", "key_broken", "key_complete");

            var layout = ScriptableObject.CreateInstance<MansionLayout>();
            layout.rooms = new[] { roomA, roomB };
            layout.doors = new[] { door };
            layout.items = new[] { eye, broken, complete };
            layout.scaleRecipes = new[] { recipeA, recipeB };
            layout.startRoomId = "room_a";
            layout.startDoorId = "D01";

            // 只有一处灵眼拾取点，但两条配方各要一颗 → 第二次置换必然卡死。
            var art = ScriptableObject.CreateInstance<RoomViewArt>();
            art.SetPages(new[]
            {
                new RoomViewArt.Page
                {
                    roomId = "room_a",
                    facing = RoomViewArt.Facing.North,
                    spots = new[] { Spot("pickup_eye_spirit", 0.1f, 0.1f, 0.1f, 0.1f) }
                },
                new RoomViewArt.Page
                {
                    roomId = "room_b",
                    facing = RoomViewArt.Facing.North,
                    spots = new RoomViewArt.Hotspot[0]
                }
            });

            try
            {
                var report = PlaythroughChainAudit.Run(layout, new[] { art }, null);
                Assert.Greater(report.ErrorCount, 0, "供给不足必须报 ERROR");
                StringAssert.Contains("supply-short", report.ToText());
                StringAssert.Contains("eye_spirit", report.ToText());
            }
            finally
            {
                Cleanup(layout, art, roomA, roomB, door, eye, broken, complete, recipeA, recipeB);
            }
        }

        [Test]
        public void ChainAudit_DetectsUnreachableOpenRoom()
        {
            var roomA = NewRoom("room_a");
            var roomB = NewRoom("room_b");
            var island = NewRoom("island_room");
            var door = NewDoor("D01", roomA, roomB, LockKind.None);

            var layout = ScriptableObject.CreateInstance<MansionLayout>();
            layout.rooms = new[] { roomA, roomB, island };
            layout.doors = new[] { door };
            layout.items = new PaperCoffin.Game.World.ItemDefinition[0];
            layout.scaleRecipes = new PaperCoffin.Game.World.ScaleRecipeDefinition[0];
            layout.startRoomId = "room_a";

            var art = ScriptableObject.CreateInstance<RoomViewArt>();
            art.SetPages(new[]
            {
                new RoomViewArt.Page { roomId = "room_a", facing = 0 },
                new RoomViewArt.Page { roomId = "room_b", facing = 0 },
                new RoomViewArt.Page { roomId = "island_room", facing = 0 }
            });

            try
            {
                var report = PlaythroughChainAudit.Run(layout, new[] { art }, null);
                StringAssert.Contains("room-unreachable", report.ToText());
                StringAssert.Contains("island_room", report.ToText());
            }
            finally
            {
                Cleanup(layout, art, roomA, roomB, island, door);
            }
        }

        // ───────────────────── 工具 ─────────────────────

        private static RoomViewArt.Hotspot Spot(string id, float x, float y, float w, float h)
        {
            return new RoomViewArt.Hotspot
            {
                id = id,
                kind = id.StartsWith("pickup") ? "pickup" : "door",
                uv = new Rect(x, y, w, h)
            };
        }

        private static List<RoomViewArt> LoadAllPageAssets()
        {
            var result = new List<RoomViewArt>();
            var guids = UnityEditor.AssetDatabase.FindAssets("t:RoomViewArt");
            for (var i = 0; i < guids.Length; i++)
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<RoomViewArt>(path);
                if (asset != null)
                {
                    result.Add(asset);
                }
            }

            return result;
        }

        private static RoomDefinition NewRoom(string id)
        {
            var room = ScriptableObject.CreateInstance<RoomDefinition>();
            room.roomId = id;
            room.displayName = id;
            return room;
        }

        private static DoorDefinition NewDoor(string id, RoomDefinition a, RoomDefinition b, LockKind lockKind)
        {
            var door = ScriptableObject.CreateInstance<DoorDefinition>();
            door.doorId = id;
            door.roomA = a;
            door.roomB = b;
            door.lockKind = lockKind;
            return door;
        }

        private static ItemDefinition NewItem(string id)
        {
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.itemId = id;
            item.displayName = id;
            return item;
        }

        private static ScaleRecipeDefinition NewRecipe(string id, string a, string b, string output)
        {
            var recipe = ScriptableObject.CreateInstance<ScaleRecipeDefinition>();
            recipe.recipeId = id;
            recipe.inputA = a;
            recipe.inputB = b;
            recipe.output = output;
            return recipe;
        }

        private static void Cleanup(params Object[] objects)
        {
            for (var i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null)
                {
                    Object.DestroyImmediate(objects[i]);
                }
            }
        }
    }
}
