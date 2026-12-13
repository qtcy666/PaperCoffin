using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 心气系统（P2）数值断言。纯 [Test] 同步驱动 <see cref="ComposureManager.Tick(float)"/>，
    /// 不经过 Unity 帧循环，因此 Update 不会干扰手动 Tick。
    /// </summary>
    public sealed class ComposureTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private ComposureManager composure;
        private bool died;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout, "缺少 MansionLayout.asset");

            host = new GameObject("ComposureTestHost");
            host.SetActive(false); // 先禁用：避免 AddComponent 时 Awake 在 layout 未注入前报错
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            composure = host.AddComponent<ComposureManager>();
            composure.Bind(gsm);

            host.SetActive(true); // 此时 Awake 才执行，layout 已就位
            gsm.SetPhase(Phase.Playing);
            died = false;
            GameEvents.PlayerDied += HandleDied;
        }

        [TearDown]
        public void TearDown()
        {
            GameEvents.PlayerDied -= HandleDied;
            if (host != null)
            {
                Object.DestroyImmediate(host);
            }
        }

        private void HandleDied() { died = true; }

        [Test]
        public void Regen_EverBurningRoom_RefillsComposure()
        {
            gsm.State.currentRoomId = "main_hall"; // 常燃 1 支 = 永久聚气点；主厅同时是上限房 → 聚气加速 ×1.5

            // B-7（加法合计）：2/3 心气 → 低心气加成 = 1 - 2/3 = 1/3。
            // 速率 = 0.5 × (1.5 + 1/3) ≈ 0.9167/s。
            composure.Tick(1f);
            Assert.AreEqual(50.91667f, gsm.State.warmth, 0.001f, "主厅（上限房 ×1.5）+ 低心气加成 1/3 → 0.5×(1.5+1/3)");

            composure.Tick(100f); // +91.67 → 涨满 100 回 1 格（2→3）
            Assert.AreEqual(3, gsm.State.composure, "积温涨满应回 1 格心气（2→3）");

            composure.Tick(200f); // 已封顶：积温停满，不再加格
            Assert.AreEqual(3, gsm.State.composure, "心气封顶 3 格");
            Assert.AreEqual(GameState.WarmthMax, gsm.State.warmth, 0.001f, "封顶后积温停满");
        }

        [Test]
        public void Regen_PlayerIncenseRoom_Works()
        {
            gsm.State.currentRoomId = "ancestral_hall";
            gsm.State.incenseCount["ancestral_hall"] = 1; // 玩家插的香（P3 正式接管）；祖堂非上限房

            // B-7（加法合计）：mult = 1 + 0.15（一支香）+ 1/3（2/3 心气的低心气加成）= 1.4833。
            composure.Tick(2f);
            Assert.AreEqual(51.48333f, gsm.State.warmth, 0.001f, "插香房间应可聚气：0.5×(1+0.15+1/3)×2s ≈ +1.483");
        }

        [Test]
        public void Regen_LowComposure_GathersFaster()
        {
            // B-7：心气越低聚气越快（加法并入总倍率）——1 格比 2 格回得快。
            gsm.State.currentRoomId = "main_hall"; // 常燃 → 恒定聚气；上限房 ×1.5
            gsm.State.composure = 1;

            composure.Tick(1f); // mult = 1.5 + (1 - 1/3) = 2.1667 → 速率 1.0833/s
            Assert.AreEqual(51.08333f, gsm.State.warmth, 0.001f, "心气 1/3 满格时聚气应快于 2/3 满格（B-7 低心气加成）");
        }

        [Test]
        public void NoRegen_WithoutAnyIncense()
        {
            gsm.State.currentRoomId = "central_hall"; // 无常燃、无插香

            composure.Tick(10f);
            Assert.AreEqual(50f, gsm.State.warmth, 0.001f, "无香火房间积温不变");
            Assert.AreEqual(2, gsm.State.composure, "无香火房间不回格");
        }

        [Test]
        public void StandoffDrain_EmptyCostsOneComposure_ThenDeath()
        {
            GameEvents.RaiseStandoffStarted();
            Assert.IsTrue(composure.InStandoff, "对峙事件应被接收");

            composure.Tick(50f); // −50 → 跌空
            Assert.AreEqual(1, gsm.State.composure, "积温跌空应扣 1 格");
            Assert.AreEqual(50f, gsm.State.warmth, 0.001f, "扣格后积温拉回基态");
            Assert.IsFalse(died, "还剩 1 格不应死亡");

            composure.Tick(50f); // 再跌空 → 归零
            Assert.AreEqual(0, gsm.State.composure, "再次跌空应归零");
            Assert.IsTrue(died, "心气归零应触发 PlayerDied");

            GameEvents.RaiseStandoffEnded();
            Assert.IsFalse(composure.InStandoff, "对峙结束事件应被接收");
        }

        [Test]
        public void GhostAttack_CostsOneComposure_AndDeathAtZero()
        {
            composure.ApplyGhostAttack();
            Assert.AreEqual(1, gsm.State.composure, "被攻击应独立扣 1 格");
            Assert.AreEqual(50f, gsm.State.warmth, 0.001f, "攻击不触碰积温");
            Assert.IsFalse(died);

            composure.ApplyGhostAttack();
            Assert.AreEqual(0, gsm.State.composure);
            Assert.IsTrue(died, "攻击致死应触发 PlayerDied");
        }

        [Test]
        public void HallConfirmed_DropsBaselinePermanently()
        {
            composure.ApplyHallConfirmed();
            Assert.AreEqual(25f, gsm.State.warmthBaseline, 0.001f, "中堂确认后基态应永久下降一阶（50→25）");
        }

        [Test]
        public void Regen_CapsAtComposureCap_NotMax()
        {
            // 死亡惩罚把本局上限压到 2：聚气封顶应停在 composureCap，而非 MaxComposure(3)。
            gsm.State.composureCap = 2;
            gsm.State.currentRoomId = "main_hall"; // 常燃，可聚气

            composure.Tick(500f); // 长时间聚气
            Assert.AreEqual(2, gsm.State.composure, "聚气封顶应停在 composureCap（2）");
            Assert.AreEqual(GameState.WarmthMax, gsm.State.warmth, 0.001f, "封顶后积温停满");
        }

        [Test]
        public void HighFear_DrainsWarmthFast_AndBeatsRegen()
        {
            // 高恐惧（压力≥0.75，能触发吼叫的档）应快速扣温，且优先于聚气房回血。
            gsm.State.currentRoomId = "main_hall"; // 常燃房：本应聚气
            composure.DebugStress01Override = 0.8f;

            composure.Tick(1f); // −2.0/s，而非 +0.9167/s
            Assert.AreEqual(48f, gsm.State.warmth, 0.001f, "高恐惧应压过聚气，按 2.0/s 快速扣温");

            // 压力回落到阈值以下：聚气恢复原逻辑。
            composure.DebugStress01Override = 0.5f;
            composure.Tick(1f);
            Assert.AreEqual(48.91667f, gsm.State.warmth, 0.001f, "压力低于 0.75 应回到聚气逻辑");

            composure.DebugStress01Override = -1f; // 还原，避免影响其它测试
        }

        [Test]
        public void Regress_AboveBaseline_NoIncense_SlowlyReturnsToBaseline()
        {
            // 无香火、无威胁：离开聚气房后，多余的暖意以极慢速度回归基态（中堂后「恢复更慢」可感知）。
            gsm.State.currentRoomId = "central_hall"; // 无香火、非常燃
            gsm.State.warmth = 80f;
            gsm.State.warmthBaseline = 50f;

            composure.Tick(10f); // 10s × 0.06/s = 0.6
            Assert.AreEqual(79.4f, gsm.State.warmth, 0.001f, "应缓慢回落，而非瞬间归零");
            Assert.Greater(gsm.State.warmth, gsm.State.warmthBaseline, "回落未越过基态");

            composure.Tick(1000f); // 足够长时间后应停在基态
            Assert.AreEqual(50f, gsm.State.warmth, 0.001f, "长时间后应停在基态");
        }
    }
}
