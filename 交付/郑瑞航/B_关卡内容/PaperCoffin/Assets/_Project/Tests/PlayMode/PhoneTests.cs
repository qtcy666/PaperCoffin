using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 电话事件（P5）全流程断言：进祠堂 10s 响铃 → 接听 → 纸灵接近 →
    /// 教学对峙 → 骷髅出现 → 跳脸变骨粉 → 纸灵解锁全图。
    /// </summary>
    public sealed class PhoneTests
    {
        private GameObject host;
        private GameObject skull;
        private GameStateManager gsm;
        private IncenseManager incense;
        private StandoffController standoff;
        private ComposureManager composure;
        private GhostDirector ghost;
        private PhoneEventController phone;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("PhoneTestHost");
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
            phone = host.AddComponent<PhoneEventController>();
            skull = new GameObject("SkullVisual");
            phone.Bind(gsm, standoff, ghost, skull);

            host.SetActive(true);
            gsm.SetPhase(Phase.Playing);
        }

        [TearDown]
        public void TearDown()
        {
            if (skull != null)
            {
                Object.DestroyImmediate(skull);
            }

            if (host != null)
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void FullFlow_RingAnswerStandoffSkullAshRelease()
        {
            GameEvents.RaiseRoomChanged(string.Empty, "ancestral_hall", "D04");
            Assert.AreEqual(PhoneStage.WaitingToRing, phone.Stage, "首次进祠堂进入响铃倒计时");

            phone.Tick(10f);
            Assert.AreEqual(PhoneStage.Ringing, phone.Stage, "10 秒后电话响");
            Assert.IsTrue(gsm.HasFlag("phone_ringing"), "响铃标志置位（盒子锁与积温惩罚由此驱动）");

            phone.AnswerPhone();
            Assert.AreEqual(PhoneStage.Approach, phone.Stage);
            Assert.IsFalse(gsm.HasFlag("phone_ringing"), "接听后响铃停止");
            Assert.IsTrue(gsm.HasFlag("phone_answered"));
            Assert.AreEqual("study", ghost.GhostRoomId, "纸灵从书房方向来");

            phone.Tick(2.5f);
            Assert.AreEqual(PhoneStage.Standoff, phone.Stage);
            Assert.IsTrue(standoff.Active, "强制进入对峙");
            Assert.IsTrue(standoff.Tutorial, "电话那次必须是教学对峙");
            Assert.AreEqual("central_corridor", ghost.GhostRoomId, "纸灵走进中央走廊");

            standoff.Tick(3.1f, 0); // 教学单区点亮 → 胜
            Assert.AreEqual(PhoneStage.SkullRevealed, phone.Stage, "对峙结束出现骷髅头");
            Assert.IsTrue(skull.activeSelf, "骷髅视觉应显示");

            phone.Tick(1.2f);
            Assert.AreEqual(PhoneStage.Done, phone.Stage);
            Assert.AreEqual(1, gsm.ItemCount("bone_ash"), "跳脸后骷髅变成骨粉入包");
            Assert.IsTrue(gsm.HasFlag("ghost_released"), "纸灵解锁全图");
            Assert.IsFalse(skull.activeSelf, "骷髅视觉消失");
        }

        [Test]
        public void AnswerTooEarly_DoesNothing()
        {
            phone.AnswerPhone();
            Assert.AreEqual(PhoneStage.Idle, phone.Stage, "未响铃时接听无效");
        }

        [Test]
        public void Ringing_DoesNotTriggerTwice()
        {
            GameEvents.RaiseRoomChanged(string.Empty, "ancestral_hall", "D04");
            phone.Tick(10f);
            phone.AnswerPhone();

            GameEvents.RaiseRoomChanged("central_corridor", "ancestral_hall", "D15");
            Assert.AreNotEqual(PhoneStage.WaitingToRing, phone.Stage, "电话事件只触发一次");
        }
    }
}
