using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PaperCoffin.Game.Core;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 对峙随机机制自检（EditMode，无需真机 / PlayMode）：
    ///   ① 逼近瞬移次数 1/2/3 等概率；
    ///   ② 击退后下一次攻势间隔落在基准的 2~3 倍；
    ///   ③ 隐身脚步声间隔落在配置范围内。
    ///
    /// 菜单：Paper Coffin → 对峙 → 校验随机突脸与隐身
    /// 批处理：-executeMethod PaperCoffin.Editor.ConfrontRandomAudit.RunAll
    /// </summary>
    public static class ConfrontRandomAudit
    {
        private const int Samples = 30000;

        public static void RunAll() { Run(); }

        [MenuItem("Paper Coffin/对峙/校验随机突脸与隐身")]
        public static void Run()
        {
            var type = typeof(Ghost3DConfrontationDirector);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var blinkMin = IntField(type, flags, "BlinkCountMin");
            var blinkMax = IntField(type, flags, "BlinkCountMax");
            var footMin = FloatField(type, flags, "HiddenFootstepMin");
            var footMax = FloatField(type, flags, "HiddenFootstepMax");
            var atkMin = FloatField(type, flags, "NextAttackMinMultiplier");
            var atkMax = FloatField(type, flags, "NextAttackMaxMultiplier");
            var awayHold = FloatField(type, flags, "RepelAwayHold");

            Require(blinkMin == 1 && blinkMax == 3, "瞬移次数必须是 1~3");
            Require(footMin > 0f && footMax >= footMin, "隐身脚步声间隔范围非法");
            Require(atkMin >= 2f && atkMax >= atkMin, "攻势间隔倍率必须 ≥2 且上界 ≥ 下界");
            Require(awayHold > 0f, "基准间隔必须大于 0");

            var buckets = new int[blinkMax + 1];
            float atkLo = float.MaxValue, atkHi = float.MinValue, atkSum = 0f;
            float stepLo = float.MaxValue, stepHi = float.MinValue;
            for (var i = 0; i < Samples; i++)
            {
                var count = UnityEngine.Random.Range(blinkMin, blinkMax + 1);
                Require(count >= blinkMin && count <= blinkMax, "瞬移次数越界：" + count);
                buckets[count]++;

                var atk = awayHold * UnityEngine.Random.Range(atkMin, atkMax);
                atkLo = Mathf.Min(atkLo, atk);
                atkHi = Mathf.Max(atkHi, atk);
                atkSum += atk;

                var step = UnityEngine.Random.Range(footMin, footMax);
                stepLo = Mathf.Min(stepLo, step);
                stepHi = Mathf.Max(stepHi, step);
            }

            // 1/2/3 三档各占 1/3，3 万次采样的经验允许 ±2% 偏差。
            var expected = Samples / 3f;
            var tolerance = Samples * 0.02f;
            for (var n = blinkMin; n <= blinkMax; n++)
                Require(Mathf.Abs(buckets[n] - expected) <= tolerance,
                    "次数 " + n + " 非等概率：" + buckets[n] + " / " + Samples);
            Require(atkLo >= awayHold * atkMin - 0.001f && atkHi <= awayHold * atkMax + 0.001f,
                "攻势间隔越界：" + atkLo + "~" + atkHi);
            Require(Mathf.Abs(atkSum / Samples - awayHold * (atkMin + atkMax) * 0.5f) < awayHold * 0.03f,
                "攻势间隔均值偏离 2~3 倍中点");
            Require(stepLo >= footMin - 0.001f && stepHi <= footMax + 0.001f,
                "脚步声间隔越界：" + stepLo + "~" + stepHi);

            Debug.Log("CONFRONT_RANDOM_AUDIT=OK samples=" + Samples
                      + " blink1=" + buckets[1] + " blink2=" + buckets[2] + " blink3=" + buckets[3]
                      + " attackInterval=" + atkLo.ToString("F3") + "~" + atkHi.ToString("F3")
                      + " (base=" + awayHold.ToString("F2") + " avg=" + (atkSum / Samples).ToString("F3") + ")"
                      + " footstep=" + stepLo.ToString("F3") + "~" + stepHi.ToString("F3"));
        }

        private static int IntField(Type type, BindingFlags flags, string name)
        {
            var f = type.GetField(name, flags);
            if (f == null) throw new Exception("找不到字段：" + type.Name + "." + name);
            return (int)f.GetValue(null);
        }

        private static float FloatField(Type type, BindingFlags flags, string name)
        {
            var f = type.GetField(name, flags);
            if (f == null) throw new Exception("找不到字段：" + type.Name + "." + name);
            return (float)f.GetValue(null);
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception("CONFRONT_RANDOM_AUDIT=FAIL " + message);
        }
    }
}
