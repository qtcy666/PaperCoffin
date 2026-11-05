using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 凝视对峙（P6）规则断言：教学单区、普通三区、走神 / 超时、跳脸豁免、蜡烛。
    /// </summary>
    public sealed class StandoffTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private StandoffController standoff;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("StandoffTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            standoff = host.AddComponent<StandoffController>();
            standoff.Bind(gsm);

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
        public void Tutorial_SingleZone_WinAfterThreeSeconds()
        {
            standoff.BeginStandoff("central_corridor", true);
            Assert.AreEqual(1, standoff.ZoneCount, "教学对峙只有 1 个分区");

            standoff.Tick(2.9f, 0);
            Assert.IsTrue(standoff.Active, "未满 3 秒不应获胜");

            standoff.Tick(0.2f, 0);
            Assert.IsFalse(standoff.Active);
            Assert.AreEqual(StandoffOutcome.Win, standoff.Outcome, "教学单区累计 3 秒应获胜");
        }

        [Test]
        public void Normal_ThreeZones_RequireAllComplete()
        {
            standoff.BeginStandoff("ancestral_hall", false);
            Assert.AreEqual(3, standoff.ZoneCount);

            standoff.Tick(3.1f, 0);
            standoff.Tick(3.1f, 1);
            Assert.IsTrue(standoff.Active, "只点亮两区不应获胜");

            standoff.Tick(3.1f, 2);
            Assert.AreEqual(StandoffOutcome.Win, standoff.Outcome, "三区全点亮才获胜");
        }

        [Test]
        public void Distraction_OverTwoPointFiveSeconds_Loses()
        {
            standoff.BeginStandoff("ancestral_hall", false);
            standoff.Tick(2.4f, -1);
            Assert.IsTrue(standoff.Active, "走神 2.4 秒还未判负");

            standoff.Tick(0.2f, -1);
            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome, "连续走神 2.5 秒应判负");
        }

        [Test]
        public void Timeout_ThirtySeconds_Loses()
        {
            standoff.BeginStandoff("ancestral_hall", false);
            standoff.Tick(15f, 0);
            Assert.IsTrue(standoff.Active, "15 秒时尚未超时");

            standoff.Tick(15.1f, 0);
            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome, "30 秒未完成应判负");
        }

        [Test]
        public void Jumpscare_GracePreventsDistraction()
        {
            standoff.BeginStandoff("ancestral_hall", false);
            standoff.Tick(1.2f, -1);
            Assert.AreEqual(1.2f, standoff.Distraction, 0.001f);

            standoff.TriggerJumpscare();
            Assert.IsTrue(standoff.GraceActive);
            Assert.AreEqual(0f, standoff.Distraction, 0.001f, "跳脸时走神清零");

            standoff.Tick(1.4f, -1);
            Assert.IsTrue(standoff.Active, "豁免窗口内不判走神");

            standoff.Tick(0.2f, -1);
            Assert.IsFalse(standoff.GraceActive, "1.5 秒豁免结束");
            Assert.IsTrue(standoff.Active);

            standoff.Tick(2.6f, -1);
            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome, "豁免结束后走神照算");
        }

        [Test]
        public void Candle_WinsImmediately_NormalOnly()
        {
            standoff.BeginStandoff("ancestral_hall", false);
            Assert.IsFalse(standoff.UseCandle(), "没有蜡烛时不能用");

            gsm.AddItem("candle", 1);
            Assert.IsTrue(standoff.UseCandle(), "普通对峙可用蜡烛驱散");
            Assert.AreEqual(StandoffOutcome.Win, standoff.Outcome);
            Assert.IsTrue(standoff.CandleUsed);

            standoff.BeginStandoff("central_corridor", true);
            Assert.IsFalse(standoff.UseCandle(), "教学对峙不能用蜡烛");
        }
    }
}
