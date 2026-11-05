using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 氛围层的回归防线。
    ///
    /// 真事：一开始进游戏，哪怕压力是 0，整个屏幕也泛橙红，而且还跟着闪。
    /// 根因是红烛层的强度公式留了 30% 底噪
    /// （<c>Mathf.Lerp(0.3f, 1f, value)</c>），而起始卧室插画的暗部只有 0.05 左右，
    /// 叠 5% 的橙红就能让红色通道涨掉大半。
    ///
    /// 同理，雾层的冷灰会把插画的纯黑门洞抬成灰色，冷静时也必须是 0。
    /// </summary>
    public class AmbientRedTests
    {
        [UnitySetUp]
        public IEnumerator LoadMansion()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return null;
        }

        private static object Field(object target, string name)
        {
            var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, "找不到字段 " + name);
            return f.GetValue(target);
        }

        private static void Apply(AmbientController ambient, AlertMode alert, float value)
        {
            var m = ambient.GetType().GetMethod("ApplyLayers", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(m, "找不到 ApplyLayers");
            m.Invoke(ambient, new object[] { alert, value });
        }

        [UnityTest]
        public IEnumerator 断言42_冷静时红烛层必须完全透明()
        {
            yield return new WaitForSeconds(1f);

            var all = Object.FindObjectsByType<AmbientController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(all.Length, 0, "场景里没有 AmbientController");
            var ambient = all[0];

            var candle = Field(ambient, "candleLayer") as Image;
            Assert.IsNotNull(candle, "candleLayer 不是 Image");
            Assert.IsTrue(candle.gameObject.activeInHierarchy, "candleLayer 节点未激活");

            // 以「冷静压力 + 红烛房间」求值：这就是玩家刚出生那一刻的画面。
            Apply(ambient, AlertMode.CandleLow, 0f);
            Assert.Less(candle.color.a, 0.005f,
                "冷静时红烛层 alpha = " + candle.color.a.ToString("F3") +
                "，会在插画的暗部上糊一层橙红滤镜");

            // 压力拉满时必须真的亮起来，否则等于把这层功能删了。
            Apply(ambient, AlertMode.CandleLow, 1f);
            Assert.Greater(candle.color.a, 0.05f,
                "压力拉满时红烛层仍然几乎不可见，这层等于被关掉了");
        }

        [UnityTest]
        public IEnumerator 断言43_冷静时雾层不能把黑色抬成灰色()
        {
            yield return new WaitForSeconds(1f);

            var all = Object.FindObjectsByType<AmbientController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(all.Length, 0);
            var ambient = all[0];

            var fog = Field(ambient, "fogLayer") as Image;
            Assert.IsNotNull(fog, "fogLayer 不是 Image");

            Apply(ambient, AlertMode.None, 0f);
            Assert.Less(fog.color.a, 0.005f,
                "冷静时雾层 alpha = " + fog.color.a.ToString("F3") + "，会把插画的纯黑门洞抬成灰");

            Apply(ambient, AlertMode.None, 1f);
            Assert.Greater(fog.color.a, 0.02f, "压力拉满时雾层几乎没有反应");
        }

        [UnityTest]
        public IEnumerator 断言44_暗角只做强度插值且冷静不压太狠()
        {
            yield return new WaitForSeconds(1f);

            var all = Object.FindObjectsByType<AmbientController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(all.Length, 0);
            var ambient = all[0];

            var vignette = Field(ambient, "vignetteLayer") as Image;
            Assert.IsNotNull(vignette, "vignetteLayer 不是 Image");

            Apply(ambient, AlertMode.None, 0f);
            var calm = vignette.color.a;
            Apply(ambient, AlertMode.None, 1f);
            var panic = vignette.color.a;

            Assert.Less(calm, panic, "暗角没有跟随压力变化");
            Assert.LessOrEqual(calm, 0.25f, "冷静时暗角 " + calm.ToString("F2") + " 偏重，会吃掉插画边缘");

            // 暗角必须是黑的：发红发蓝都会破坏插画的色调。
            var c = vignette.color;
            Assert.Less(c.r + c.g + c.b, 0.05f, "暗角不是黑色");
        }
    }
}
