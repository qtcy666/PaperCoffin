using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 香火系统（P3）规则断言：限支 / 相邻互斥 / 常燃豁免 / 防御档位 / 逐根燃尽 / 存档点。
    /// 纯 [Test] 同步驱动，不经帧循环。
    /// </summary>
    public sealed class IncenseTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private IncenseManager incense;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout, "缺少 MansionLayout.asset");

            host = new GameObject("IncenseTestHost");
            host.SetActive(false); // 先禁用：避免 AddComponent 时 Awake 在 layout 未注入前报错
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            incense = host.AddComponent<IncenseManager>();
            incense.Bind(gsm);

            host.SetActive(true); // 此时 Awake 才执行，layout 已就位
            gsm.SetPhase(Phase.Playing);
        }

        [TearDown]
        public void TearDown()
        {
            if (host != null)
            {
                Object.DestroyImmediate(host);
            }
        }

        private bool Place(string roomId)
        {
            string message;
            return incense.TryPlaceIncense(roomId, out message);
        }

        [Test]
        public void Place_Basic_ConsumesOneAndSetsSavePoint()
        {
            gsm.AddItem("incense", 2);
            Assert.IsTrue(Place("ancestral_hall"), "有香且香炉未满应插香成功");
            Assert.AreEqual(1, gsm.ItemCount("incense"), "插香消耗 1 支");
            Assert.AreEqual(1, incense.BurningCount("ancestral_hall"));
            Assert.AreEqual("ancestral_hall", gsm.State.lastIncenseRoomId, "插香 = 最近存档点");
            Assert.AreEqual(120f, gsm.State.incenseRemain["ancestral_hall"], 0.001f, "1 支 = 120 秒");
        }

        [Test]
        public void Place_MaxLimit_PerRoom_WithExtinguishFirst()
        {
            gsm.AddItem("incense", 5);

            // 中堂限 1 支：先点，确认第 2 支被拒（此时无任何邻房插香）。
            Assert.IsTrue(Place("central_hall"));
            Assert.IsFalse(Place("central_hall"), "中堂限 1 支，第 2 支应拒绝");

            // 祠堂限 3 支：点香会先熄灭中堂那支（先插熄灭），再在祠堂累计到 3。
            Assert.IsTrue(Place("ancestral_hall"), "祠堂点香应先熄灭中堂那支后再点");
            Assert.AreEqual(0, incense.BurningCount("central_hall"), "中堂的香被先插熄灭");
            Assert.IsTrue(Place("ancestral_hall"));
            Assert.IsTrue(Place("ancestral_hall"));
            Assert.IsFalse(Place("ancestral_hall"), "祠堂限 3 支，第 4 支应拒绝");
            Assert.AreEqual(3, incense.BurningCount("ancestral_hall"));
        }

        [Test]
        public void Place_AdjacentExtinguishFirst_AndEverBurningExempt()
        {
            gsm.AddItem("incense", 5);
            Assert.IsTrue(Place("ancestral_hall"), "祠堂先点 1 支");

            // 香火为「单一可移动安全区」：在相邻房间（天井，能插香）点香会先熄灭祠堂那支，再在天井点。
            Assert.IsTrue(Place("skywell"), "相邻房间点香应成功（先插熄灭隔壁）");
            Assert.AreEqual(0, incense.BurningCount("ancestral_hall"), "祠堂的香被先插熄灭");
            Assert.AreEqual(1, incense.BurningCount("skywell"), "天井点上了 1 支");

            // 主厅常燃香不参与互斥：仍可直接插香，且不熄灭任何邻居。
            Assert.IsTrue(Place("main_hall"), "主厅常燃香不参与互斥，仍可插香");
            Assert.AreEqual(1, incense.BurningCount("skywell"), "主厅插香不波及天井");
        }

        [Test]
        public void EvaluatePlacement_ReportsExtinguishRoom_AndThreeStickReject()
        {
            gsm.AddItem("incense", 5);
            Place("ancestral_hall"); // 1 支

            var preview = incense.EvaluatePlacement("skywell");
            Assert.IsTrue(preview.allowed, "邻房 1 支时应允许插香");
            Assert.AreEqual("ancestral_hall", preview.extinguishRoomId, "预览应标出将被先插熄灭的房间");

            // 把祠堂堆到 3 支（满 ward）：天井再点香应被拒（三支豁免，不能熄灭满 ward）。
            Place("ancestral_hall");
            Place("ancestral_hall");
            Assert.AreEqual(3, incense.BurningCount("ancestral_hall"), "祠堂堆满 3 支");
            var blocked = incense.EvaluatePlacement("skywell");
            Assert.IsFalse(blocked.allowed, "邻房满 3 支时本房不可插（三支豁免）");
            Assert.IsNull(blocked.extinguishRoomId, "被拒时不该标 extinguishRoomId");
        }

        [Test]
        public void IncenseAdjacentRooms_CrossesCorridor()
        {
            // 被中央走廊隔开的祠堂与中堂，应彼此视为香火邻域（修复「互不互斥」bug）。
            var adj = incense.IncenseAdjacentRooms("central_hall");
            Assert.IsTrue(adj.Contains("ancestral_hall"), "中堂应经走廊把祠堂视为相邻");
            Assert.IsTrue(adj.Contains("study"), "中堂应经走廊把书房视为相邻");
            Assert.IsFalse(adj.Contains("central_corridor"), "走廊本身不能插香，不计入邻域");
        }

        [Test]
        public void Place_WithoutIncense_Fails()
        {
            Assert.IsFalse(Place("ancestral_hall"), "没有香时应失败");
            Assert.AreEqual(0, incense.BurningCount("ancestral_hall"));
        }

        [Test]
        public void Place_CorridorWithoutBurner_Fails()
        {
            gsm.AddItem("incense", 1);
            Assert.IsFalse(Place("central_corridor"), "走廊无香炉（maxIncense=0）");
        }

        [Test]
        public void Protection_Tiers_AndAbsoluteSafeZone()
        {
            Assert.IsTrue(incense.HasGhostProtection("starting_bedroom"), "起始卧室无香也绝对安全");
            Assert.IsTrue(incense.HasGhostProtection("main_hall"), "主厅常燃 = 纸灵永不进");
            Assert.IsFalse(incense.HasGhostProtection("ancestral_hall"), "祠堂未插香时不安全");

            gsm.AddItem("incense", 3);
            Place("ancestral_hall");
            Assert.IsTrue(incense.HasGhostProtection("ancestral_hall"), "≥1 支：纸灵不敢进");
            Assert.IsFalse(incense.HasFastRetreat("ancestral_hall"));

            Place("ancestral_hall");
            Assert.IsTrue(incense.HasFastRetreat("ancestral_hall"), "≥2 支：退得更快");
            Assert.IsFalse(incense.HasWardOff("ancestral_hall"));

            Place("ancestral_hall");
            Assert.IsTrue(incense.HasWardOff("ancestral_hall"), "≥3 支：纸灵不会来");
        }

        [Test]
        public void Burnout_SingleStick_ExpiresAfter120Seconds()
        {
            gsm.AddItem("incense", 1);
            Place("ancestral_hall");

            incense.Tick(60f);
            Assert.AreEqual(1, incense.BurningCount("ancestral_hall"), "60 秒时仍在燃烧");

            incense.Tick(60f);
            Assert.AreEqual(0, incense.BurningCount("ancestral_hall"), "120 秒应燃尽");
            Assert.IsFalse(incense.HasGhostProtection("ancestral_hall"), "燃尽后失去防御");
        }

        [Test]
        public void Burnout_TwoSticks_BurnDownOneByOne()
        {
            gsm.AddItem("incense", 2);
            Place("ancestral_hall");
            Place("ancestral_hall");
            Assert.AreEqual(180f, gsm.State.incenseRemain["ancestral_hall"], 0.001f, "2 支 = 180 秒");

            incense.Tick(180f);
            Assert.AreEqual(1, incense.BurningCount("ancestral_hall"), "燃尽一根后剩 1 支");
            Assert.AreEqual(120f, gsm.State.incenseRemain["ancestral_hall"], 0.001f, "下一根按 1 支 = 120 秒续燃");

            incense.Tick(120f);
            Assert.AreEqual(0, incense.BurningCount("ancestral_hall"), "全部燃尽");
        }
    }
}
