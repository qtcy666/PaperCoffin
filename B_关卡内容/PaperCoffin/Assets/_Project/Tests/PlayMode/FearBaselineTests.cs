using NUnit.Framework;
using PaperCoffin.Game.Core;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 两段校准得到的个体阈值，必须把「呼吸波动」划进静息带，
    /// 只放行持续超过阈值的真紧张；未校准时行为与旧版一致。
    /// </summary>
    public sealed class FearBaselineTests
    {
        [TearDown]
        public void TearDown()
        {
            FearBaselineProfile.Clear();
        }

        [Test]
        public void 未校准时沿用服务阈值且立即响应()
        {
            FearBaselineProfile.Clear();
            Assert.IsFalse(FearBaselineProfile.HasProfile);
            Assert.AreEqual(0.45f, FearBaselineProfile.DetectionOnset, 0.0001f);
            Assert.AreEqual(0f, FearBaselineProfile.HoldSeconds, 0.0001f);

            var gate = new FearTensionGate();
            Assert.IsTrue(gate.Evaluate(0.70f, 0.016f), "旧口径下超阈即时判紧张");
            Assert.IsFalse(gate.Evaluate(0.20f, 0.016f), "旧口径下低于阈值即时撤销");
        }

        [Test]
        public void 校准后阈值高于深呼吸波动带()
        {
            // 静息 0.30±0.05，深呼吸时呼气能把概率推到 0.58。
            FearBaselineProfile.SetProfile(0.30f, 0.05f, 0.58f, 0.62f, 12f, 18f, 700, 1000);
            Assert.IsTrue(FearBaselineProfile.HasProfile);
            // measured = max(0.45, 0.42, 0.60) = 0.60，仍在呼吸峰值之上；
            // 但实际采用时回让 0.05 → onset=0.55，低精度头环更容易触发紧张。
            Assert.Greater(FearBaselineProfile.MeasuredOnset, 0.58f, "测量阈值应在呼吸峰值之上");
            Assert.AreEqual(0.55f, FearBaselineProfile.Onset, 0.0001f, "实际阈值 = 测量值 − 0.05 回让");
            Assert.Less(FearBaselineProfile.Onset, FearBaselineProfile.MeasuredOnset, "实际阈值应低于测量值");
            Assert.GreaterOrEqual(FearBaselineProfile.Onset, 0.45f, "回让不应低于服务阈值");
            Assert.LessOrEqual(FearBaselineProfile.Onset, FearBaselineProfile.MaxOnset);
            Assert.Greater(FearBaselineProfile.High, FearBaselineProfile.Onset);
            Assert.AreEqual(1.0f, FearBaselineProfile.HoldSeconds, 0.0001f, "门槛放宽到 1s");

            var gate = new FearTensionGate();
            // 短暂冲高仍须低于实际采用的 onset（回让后）才不误判；
            // 这里用人为构造的阈值下方波动验证门控的滞回，而非断言呼吸峰值必定低于阈值
            // ——用户要求回让后阈值可能落在呼吸带内，这是可接受的灵敏度权衡。
            for (var i = 0; i < 120; i++)
            {
                var spike = i % 90 < 24;
                var p = spike ? FearBaselineProfile.Onset - 0.01f : 0.30f;
                Assert.IsFalse(gate.Evaluate(p, 0.05f), "阈值下方的短暂波动不应判为紧张");
            }

            // 真紧张：持续超阈 1 秒后放行（原 2.5s 在高丢点下达不到）。
            for (var i = 0; i < 20; i++) gate.Evaluate(FearBaselineProfile.Onset + 0.10f, 0.05f);
            Assert.IsTrue(gate.IsTense, "持续超阈 1 秒应判为真紧张");

            // 低于阈值 1 秒后撤销。
            for (var i = 0; i < 25; i++) gate.Evaluate(0.30f, 0.05f);
            Assert.IsFalse(gate.IsTense);
        }

        [Test]
        public void 短时数据中断不清零已累计的紧张()
        {
            FearBaselineProfile.SetProfile(0.30f, 0.05f, 0.58f, 0.62f, 12f, 18f, 700, 1000);
            var high = FearBaselineProfile.Onset + 0.10f;
            var gate = new FearTensionGate();

            // 超阈累计 0.6s（未到 1s 门槛）。
            for (var i = 0; i < 12; i++) gate.Evaluate(high, 0.05f);
            Assert.IsFalse(gate.IsTense);
            Assert.Greater(gate.AboveSeconds, 0.55f);

            // 数据中断 0.5s（宽限 1.5s 内）：冻结计时，不清零、不误撤销。
            for (var i = 0; i < 10; i++) gate.Evaluate(null, 0.05f);
            Assert.IsFalse(gate.IsTense, "中断期不应新判紧张");
            Assert.Greater(gate.AboveSeconds, 0.55f, "短时丢点不应把已累计的 0.6s 清零");

            // 信号恢复再超阈 0.45s，累计跨过 1s → 判紧张。
            for (var i = 0; i < 9; i++) gate.Evaluate(high, 0.05f);
            Assert.IsTrue(gate.IsTense, "中断前后合计超阈 1s 应放行");

            // 长时中断（超过宽限）最终撤销。
            for (var i = 0; i < 60; i++) gate.Evaluate(null, 0.05f);
            Assert.IsFalse(gate.IsTense, "数据长时间丢失应撤销紧张判定");
        }

        [Test]
        public void 阈值有上限不会永远识别不到紧张()
        {
            FearBaselineProfile.SetProfile(0.95f, 0.5f, 0.99f, 1f, 12f, 18f, 700, 1000);
            Assert.LessOrEqual(FearBaselineProfile.Onset, 0.80f);
            Assert.Greater(FearBaselineProfile.High, FearBaselineProfile.Onset + 0.05f);
        }
    }
}
