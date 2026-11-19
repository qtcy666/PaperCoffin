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

        /// <summary>同步测试里手工触发 Start（订阅 RoomChanged），复刻运行时 GameStateManager.Awake(Clear) 之后订阅的顺序。</summary>
        private static void InvokeStart(IncenseManager target)
        {
            var method = typeof(IncenseManager).GetMethod("Start",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            method?.Invoke(target, null);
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
        public void EvaluatePlacement_ThreeStickNeighbor_AllowedButNotExtinguished()
        {
            gsm.AddItem("incense", 6);
            Place("ancestral_hall"); // 1 支

            var preview = incense.EvaluatePlacement("skywell");
            Assert.IsTrue(preview.allowed, "邻房 1 支时应允许插香");
            Assert.AreEqual("ancestral_hall", preview.extinguishRoomId, "预览应标出将被先插熄灭的房间");

            // 把祠堂堆到 3 支（满 ward）：B-2（按剧本）改为「三香不灭，仍可插香」。
            Place("ancestral_hall");
            Place("ancestral_hall");
            Assert.AreEqual(3, incense.BurningCount("ancestral_hall"), "祠堂堆满 3 支");
            var allowed = incense.EvaluatePlacement("skywell");
            Assert.IsTrue(allowed.allowed, "B-2：邻房满 3 支时本房仍可插香");
            Assert.IsNull(allowed.extinguishRoomId, "B-2：满三支的邻房香火不灭");

            Assert.IsTrue(Place("skywell"), "三香邻房在场时插香应成功");
            Assert.AreEqual(3, incense.BurningCount("ancestral_hall"), "三香房不应被熄灭");
            Assert.AreEqual(1, incense.BurningCount("skywell"), "本房点上了 1 支");
        }

        [Test]
        public void TwoIncenseBless_TriggeredByLeavingTwoStickRoom()
        {
            // B-3（按剧本）：「二香：灵不常近于身，出室一时辰内，遇灵之机大减。」
            // 同步测试里 Start 不会自动跑，手动触发以建立 RoomChanged 订阅（复刻运行时 Clear→订阅顺序）。
            InvokeStart(incense);

            gsm.AddItem("incense", 3);
            Assert.IsFalse(incense.TwoIncenseBlessed, "初始无祝福");

            Place("ancestral_hall");
            GameEvents.RaiseRoomChanged("ancestral_hall", "skywell", null);
            Assert.IsFalse(incense.TwoIncenseBlessed, "离开 1 支房不触发祝福");

            Place("ancestral_hall");
            Assert.AreEqual(2, incense.BurningCount("ancestral_hall"));
            GameEvents.RaiseRoomChanged("ancestral_hall", "skywell", null);
            Assert.IsTrue(incense.TwoIncenseBlessed, "离开 ≥2 支燃香房应触发二香祝福");
            Assert.AreEqual(60f, incense.BlessRemain, 0.001f, "祝福时长 60 秒");

            incense.Tick(10f);
            Assert.AreEqual(50f, incense.BlessRemain, 0.001f, "祝福随时间递减");
            Assert.IsTrue(incense.TwoIncenseBlessed, "递减中仍在祝福期");

            // 从无香房离开不刷新祝福。
            GameEvents.RaiseRoomChanged("skywell", "central_hall", null);
            Assert.AreEqual(50f, incense.BlessRemain, 0.001f, "离开无香房不刷新祝福");

            incense.Tick(60f);
            Assert.IsFalse(incense.TwoIncenseBlessed, "祝福到期后失效");
            Assert.AreEqual(0f, incense.BlessRemain, 0.001f);
        }

        [Test]
        public void Place_Message_UsesScriptWording()
        {
            // B-8（按剧本）：成功话术「香已插入，时光于此刻定格……」。
            gsm.AddItem("incense", 2);
            string message;
            Assert.IsTrue(incense.TryPlaceIncense("ancestral_hall", out message));
            StringAssert.Contains("香已插入，时光于此刻定格", message);
            StringAssert.Contains("若身死，你将回到此香燃起之时、此室之中", message);

            // 先插熄灭场景：保留熄灭前缀 + B-8 定格句。
            string extinguishMessage;
            Assert.IsTrue(incense.TryPlaceIncense("skywell", out extinguishMessage));
            StringAssert.Contains("熄灭了隔壁", extinguishMessage);
            StringAssert.Contains("香已插入，时光于此刻定格", extinguishMessage);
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
