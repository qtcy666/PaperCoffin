using System;
using System.Collections.Generic;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// MMVP 数据层断言：不加载场景，只读布局资产与 GameState 纯数据 API。
    /// 覆盖通用背包计数 / 流程标志 / 心气初值 / Reset、14 件物品清单、6 套读物内容守卫、
    /// 房间安全区与常燃香配置。数据生成源为 Editor.MansionDataSeeder，改动后须重跑 Seeder。
    /// </summary>
    public sealed class GameplayDataTests
    {
        private static MansionLayout LoadLayout()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout, "缺少 Assets/_Project/Data/MansionLayout.asset，请先运行 MansionDataSeeder。");
            return layout;
        }

        private static int T(List<string> issues, bool ok, string id, string message)
        {
            if (!ok)
            {
                issues.Add(id + " " + message);
            }

            return 1;
        }

        private static ReadableDefinition FindReadable(MansionLayout layout, string readableId)
        {
            foreach (var r in layout.readables)
            {
                if (r != null && r.readableId == readableId)
                {
                    return r;
                }
            }

            return null;
        }

        [Test]
        public void Inventory_CountConsumeFlagsAndReset()
        {
            var count = 0;
            var issues = new List<string>();

            var state = new GameState();

            // 背包计数与消耗
            state.AddItem("incense", 2);
            count += T(issues, state.ItemCount("incense") == 2, "I01", "香×2 入包后计数应为 2");
            count += T(issues, state.HasItem("incense"), "I02", "持有香时 HasItem 应为 true");
            count += T(issues, state.TryConsumeItem("incense", 1), "I03", "消耗 1 支香应成功");
            count += T(issues, state.ItemCount("incense") == 1, "I04", "消耗后应剩 1 支");
            count += T(issues, !state.TryConsumeItem("incense", 2), "I05", "存量不足时消耗应失败且不扣减");
            count += T(issues, state.ItemCount("incense") == 1, "I06", "失败消耗后数量不变");
            count += T(issues, state.TryConsumeItem("incense", 1) && !state.HasItem("incense"),
                "I07", "消耗到 0 后 HasItem 应为 false");

            // 流程标志
            state.SetFlag("phone_answered");
            count += T(issues, state.HasFlag("phone_answered"), "F01", "已设置标志应可查询");
            count += T(issues, !state.HasFlag("ghost_released"), "F02", "未设置标志应为 false");

            // 心气初值（MMVP 数值表：2 格 / 积温 50）
            count += T(issues, state.composure == 2, "C01", "初始心气应为 2 格");
            count += T(issues, Mathf.Approximately(state.warmth, 50f), "C02", "初始积温应为 50");
            count += T(issues, Mathf.Approximately(state.warmthBaseline, 50f), "C03", "初始基态积温应为 50");

            // Reset 全量复位
            state.currentRoomId = "main_hall";
            state.keys.Add("key_bedroom");
            state.AddItem("candle", 1);
            state.composure = 3;
            state.warmth = 88f;
            state.warmthBaseline = 25f;
            state.incenseCount["main_hall"] = 2;
            state.incenseRemain["main_hall"] = 30f;
            state.lastIncenseRoomId = "main_hall";
            state.Reset();
            count += T(issues, state.ItemCount("candle") == 0 && state.items.Count == 0, "R01", "Reset 应清空背包");
            count += T(issues, state.keys.Count == 0 && state.flags.Count == 0, "R02", "Reset 应清空钥匙与标志");
            count += T(issues, state.composure == 2 && Mathf.Approximately(state.warmth, 50f)
                && Mathf.Approximately(state.warmthBaseline, 50f), "R03", "Reset 应恢复心气与积温初值");
            count += T(issues, state.incenseCount.Count == 0 && state.incenseRemain.Count == 0
                && state.lastIncenseRoomId == null, "R04", "Reset 应清空香火与存档点");

            Assert.AreEqual(16, count, "背包/标志断言数变化时请同步更新此处。");
            Assert.IsEmpty(issues, string.Join("\n", issues));
        }

        [Test]
        public void Layout_FullItemCatalog()
        {
            var layout = LoadLayout();
            var count = 0;
            var issues = new List<string>();

            count += T(issues, layout.items.Length == 16, "N01", "MMVP 物品应为 16 件（含骷髅头 + C-8 祖籍书 + C-7 大门钥匙）");

            var required = new[]
            {
                "key_bedroom", "key_hall", "key_chest", "key_complete", "key_broken",
                "eye_spirit", "incense", "book_broken", "book_complete", "candle",
                "red_paper", "bone_ash", "skull", "brush",
                "book_ancestral", "key_gate"
            };
            foreach (var itemId in required)
            {
                var item = layout.FindItem(itemId);
                count += T(issues, item != null, "N02", "缺物品 " + itemId);
            }

            count += T(issues, layout.FindItem("key_bedroom") != null && layout.FindItem("key_bedroom").isKey,
                "N03", "门禁钥匙应保留 isKey 标记");
            count += T(issues, layout.FindItem("incense") != null && !layout.FindItem("incense").isKey,
                "N04", "香应为可叠加的非钥匙物品");
            count += T(issues, layout.FindItem("incense") != null
                && layout.FindItem("incense").displayName == "一炷香"
                && !layout.FindItem("incense").description.Contains("支"),
                "N05", "B-6：香改名「一炷香」，描述不得透露总数");

            Assert.AreEqual(20, count, "物品断言数变化时请同步更新此处。");
            Assert.IsEmpty(issues, string.Join("\n", issues));
        }

        [Test]
        public void Layout_ReadableContentsAndSafetyRules()
        {
            var layout = LoadLayout();
            var count = 0;
            var issues = new List<string>();

            count += T(issues, layout.readables.Length == 7, "D01", "读物应为 7 套（含 C-8 祖籍书）");

            var note = FindReadable(layout, "note_main_hall");
            count += T(issues, note != null && note.pages.Length == 2
                && note.pages[0].Contains("香火不能断")
                && note.pages[1].Contains("支一香可定灵") && note.pages[1].Contains("三香：香火护及四邻"),
                "D02", "B-9：主厅纸条应为「香火不能断」正面 + 背页完整香规口诀");

            var ancestral = FindReadable(layout, "book_ancestral");
            count += T(issues, ancestral != null
                && ancestral.pages[0].Contains("沈敬堂") && ancestral.pages[0].Contains("沈知微")
                && string.IsNullOrEmpty(ancestral.hostRoomId),
                "D08", "C-8：祖籍书应为三代祖籍图、物品携带读物，且不得点破主角身份");

            var booklet = FindReadable(layout, "booklet_scale");
            count += T(issues, booklet != null && booklet.pages[0].Contains("魂魄亦然"),
                "D03", "天平口诀应为新版「魂魄亦然」");

            var broken = FindReadable(layout, "book_broken_ancestral");
            count += T(issues, broken != null && !string.Join("\n", broken.pages).Contains("东南竖"),
                "D04", "残书绝不能泄露机关解法");

            var complete = FindReadable(layout, "book_complete");
            count += T(issues, complete != null && complete.pages.Length == 6
                && complete.pages[5].Contains("东南竖") && complete.pages[5].Contains("西北闭"),
                "D05", "完整的书应为日记 5 页 + 末页解法");
            count += T(issues, complete != null && string.IsNullOrEmpty(complete.hostRoomId),
                "D06", "完整的书是物品携带读物，不应摆进任何房间");

            var wuling = FindReadable(layout, "book_wuling");
            count += T(issues, wuling != null && wuling.pages.Length == 4
                && wuling.pages[3].Contains("它没有点睛"), "D07", "物灵考应为 3 页正文 + 血书末页");

            // 房间安全区与常燃香
            var starting = layout.FindRoom("starting_bedroom");
            var gate = layout.FindRoom("gate");
            var hall = layout.FindRoom("main_hall");
            var central = layout.FindRoom("central_hall");
            count += T(issues, starting != null && starting.ghostNeverEnter, "S01", "起始卧室应为绝对安全区");
            count += T(issues, gate != null && gate.ghostNeverEnter, "S02", "大门应为绝对安全区");
            count += T(issues, hall != null && hall.everBurningIncense == 1, "S03", "主厅应有 1 根常燃香");
            count += T(issues, central != null && !central.ghostNeverEnter && central.everBurningIncense == 0,
                "S04", "中堂不是安全区、也无常燃香（限插 1 支由 maxIncense 决定）");

            // 机关解法只能来自完整的书
            count += T(issues, layout.puzzles[0].hintReadableIds.Length == 1
                && layout.puzzles[0].hintReadableIds[0] == "book_complete",
                "S05", "机关盒 hintReadableIds 应只指向 book_complete");

            Assert.AreEqual(13, count, "读物/安全区断言数变化时请同步更新此处。");
            Assert.IsEmpty(issues, string.Join("\n", issues));
        }
    }
}
