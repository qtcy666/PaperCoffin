using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 纸灵（P5）规则断言：阶段范围、香火防御、遭遇、退去、失败结算（蜡烛豁免）。
    /// </summary>
    public sealed class GhostTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private IncenseManager incense;
        private StandoffController standoff;
        private ComposureManager composure;
        private GhostDirector ghost;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("GhostTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            incense = host.AddComponent<IncenseManager>();
            incense.Bind(gsm);
            standoff = host.AddComponent<StandoffController>();
            standoff.Bind(gsm);
            composure = host.AddComponent<ComposureManager>();
            composure.Bind(gsm);
            ghost = host.AddComponent<GhostDirector>();
            ghost.Bind(gsm, incense, standoff, composure);

            host.SetActive(true);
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

        [Test]
        public void FirstStage_OnlySealedOffRooms()
        {
            Assert.IsTrue(ghost.CanEnter("master_bedroom"), "未开放区可游荡");
            Assert.IsTrue(ghost.CanEnter("backyard"), "未开放区可游荡");
            Assert.IsFalse(ghost.CanEnter("ancestral_hall"), "第一阶段不进开放区");
            Assert.IsFalse(ghost.CanEnter("main_hall"), "常燃主厅永不进");
            Assert.IsFalse(ghost.CanEnter("starting_bedroom"), "绝对安全区永不进");
        }

        [Test]
        public void Released_OpensOpenRooms_ExceptProtected()
        {
            gsm.SetFlag("ghost_released");
            Assert.IsTrue(ghost.CanEnter("ancestral_hall"), "解锁后可进开放区");

            gsm.AddItem("incense", 1);
            string message;
            incense.TryPlaceIncense("ancestral_hall", out message);
            Assert.IsFalse(ghost.CanEnter("ancestral_hall"), "有燃烧香的房间不进");

            Assert.IsFalse(ghost.CanEnter("starting_bedroom"), "安全区仍不可进");
        }

        [Test]
        public void MoveTo_PlayerRoom_TriggersNormalStandoff()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";

            ghost.MoveTo("ancestral_hall");
            Assert.IsTrue(standoff.Active, "纸灵进入玩家房间应触发对峙");
            Assert.IsFalse(standoff.Tutorial, "自由遭遇为普通三区对峙");
        }

        [Test]
        public void MoveTo_ProtectedRoom_DoesNotTrigger()
        {
            gsm.State.currentRoomId = "main_hall";
            ghost.MoveTo("main_hall");
            Assert.IsFalse(standoff.Active, "常燃主厅不会触发对峙");
        }

        [Test]
        public void Repel_MovesGhostAway()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "main_hall";
            ghost.MoveTo("study");

            var before = ghost.GhostRoomId;
            ghost.Repel(false);
            Assert.AreNotEqual(before, ghost.GhostRoomId, "退去应至少退避一个区域");
        }

        [Test]
        public void LoseWithoutCandle_CostsOneComposure()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";
            ghost.MoveTo("ancestral_hall");

            standoff.Tick(2.6f, -1); // 走神判负
            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome);
            Assert.AreEqual(1, gsm.State.composure, "无蜡烛被攻击扣 1 格");
        }

        [Test]
        public void LoseWithCandle_NoDamageAndDropsRedPaper()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";
            gsm.AddItem("candle", 1);
            ghost.MoveTo("ancestral_hall");

            standoff.Tick(2.6f, -1);
            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome);
            Assert.AreEqual(2, gsm.State.composure, "持蜡烛遭受攻击不扣格");
            Assert.AreEqual(1, gsm.ItemCount("red_paper"), "蜡烛驱散掉落红纸");
        }

        [Test]
        public void WanderInterval_WithinSixToEightSeconds()
        {
            // 玩法 1：游荡间隔从 12s 缩到 6~8s。NextWanderInterval 为私有，反射调用验证区间。
            var method = typeof(GhostDirector).GetMethod(
                "NextWanderInterval", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(method, "应能反射调用 NextWanderInterval");
            for (var i = 0; i < 200; i++)
            {
                var v = (float)method.Invoke(ghost, null);
                Assert.GreaterOrEqual(v, 6f - 1e-3f, "游荡间隔下限应 ≥ 6s");
                Assert.Less(v, 8f + 1e-3f, "游荡间隔上限应 < 8s");
            }
        }
    }
}
