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
    /// 教学对峙 → 骷髅出现 → 点击骷髅触发跳脸并在遮挡期间换成骨粉 →
    /// 玩家再点击骨粉才收集入包 → 纸灵解锁全图。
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
            Assert.IsFalse(skull.activeSelf,
                "旧 3D 占位色块不再出场；正式骷髅贴图由 SkullAshSequence 在 HUD 层显示");

            // 时间流逝不再让骷髅头自动变粉、也不自动入包。
            phone.Tick(1.2f);
            Assert.AreEqual(PhoneStage.SkullRevealed, phone.Stage, "骷髅头不能随时间自动变成骨粉");
            Assert.AreEqual(0, gsm.ItemCount("bone_ash"), "玩家没点之前骨粉不能进背包");
            Assert.IsFalse(gsm.HasFlag("ghost_released"), "未收集骨粉前不解锁全图");

            // 点击骷髅头：先跳脸，遮屏期间完成骷髅→骨粉替换，但仍未入包。
            Assert.IsTrue(phone.ClickSkull(), "点击骷髅头应生效");
            Assert.IsTrue(phone.JumpscareActive, "点击骷髅头先触发跳脸遮屏");
            Assert.AreEqual(PhoneStage.BoneAshReady, phone.Stage, "遮屏期间状态已切到骨粉待收集");
            Assert.IsTrue(gsm.HasFlag("bone_ash_ready"));
            Assert.AreEqual(0, gsm.ItemCount("bone_ash"), "骨粉出现后必须等玩家点击收集");
            Assert.IsFalse(gsm.HasFlag("ghost_released"));
            Assert.IsFalse(phone.CollectBoneAsh(), "跳脸遮挡期间不能提前收集");

            phone.Tick(0.7f);
            Assert.IsFalse(phone.JumpscareActive, "跳脸遮屏应按时结束");
            Assert.AreEqual(0, gsm.ItemCount("bone_ash"), "遮屏结束后骨粉依然静静躺在地上");

            // 玩家点击骨粉：这一刻才收集入包并解锁全图。
            Assert.IsTrue(phone.CollectBoneAsh(), "点击骨粉应能收集");
            Assert.AreEqual(PhoneStage.Done, phone.Stage);
            Assert.AreEqual(1, gsm.ItemCount("bone_ash"));
            Assert.IsTrue(gsm.HasFlag("ghost_released"), "纸灵解锁全图");
            Assert.IsFalse(skull.activeSelf, "骷髅视觉消失");
            Assert.IsFalse(phone.CollectBoneAsh(), "骨粉只能收集一次");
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
