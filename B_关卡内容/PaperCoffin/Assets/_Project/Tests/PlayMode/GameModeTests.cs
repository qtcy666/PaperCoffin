using System.Collections;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 两模式（纯鼠标 / 两者辅助）回归：废弃的第三模式恒不启用扫描，
    /// 模式选择面板不再引用 Bci 按钮，旧存档值 2 归一到纯鼠标。
    /// </summary>
    [TestFixture]
    public sealed class GameModeTests
    {
        [TearDown]
        public void TearDown()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
        }

        [Test]
        public void 只有两档模式且扫描恒关闭()
        {
            Assert.AreEqual(2, System.Enum.GetValues(typeof(GameModeSettings.Mode)).Length);
            Assert.AreEqual(0, (int)GameModeSettings.Mode.Mouse);
            Assert.AreEqual(1, (int)GameModeSettings.Mode.Assist);

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            Assert.IsFalse(GameModeSettings.ScanEnabled);
            Assert.IsTrue(GameModeSettings.PointerInteractionEnabled);
            Assert.IsFalse(GameModeSettings.PrefersLiveSignal);

            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            Assert.IsFalse(GameModeSettings.ScanEnabled, "模式删除后不应再启用扫描");
            Assert.IsTrue(GameModeSettings.PointerInteractionEnabled);
            Assert.IsTrue(GameModeSettings.PrefersLiveSignal, "混合模式应优先实时信号");
        }

        [Test]
        public void 旧存档纯脑机值归一为纯鼠标()
        {
            PlayerPrefs.SetInt("game_mode", 2);
            PlayerPrefs.Save();
            GameModeSettings.Load();
            Assert.AreEqual(GameModeSettings.Mode.Mouse, GameModeSettings.Current);
        }

        [Test]
        public void 模式面板不再有Bci按钮引用()
        {
            Assert.IsNull(typeof(ModeSelectPanel).GetField("bciButton",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
                "ModeSelectPanel 不应再持有已删除模式的按钮");
        }

        [UnityTest]
        public IEnumerator 扫描控制器在两模式下都关闭()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            var go = new GameObject("ScanCtrlAssist");
            go.AddComponent<ScanInteractionController>();
            yield return null;
            Assert.IsFalse(go.GetComponent<ScanInteractionController>().enabled,
                "二者混合模式下扫描控制器也应关闭");
            Object.Destroy(go);

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            var go2 = new GameObject("ScanCtrlMouse");
            go2.AddComponent<ScanInteractionController>();
            yield return null;
            Assert.IsFalse(go2.GetComponent<ScanInteractionController>().enabled);
            Object.Destroy(go2);
        }

        [Test]
        public void ScreenHotspotButton_SetScanHighlight_TogglesWithoutOwner()
        {
            var go = new GameObject("Hotspot");
            var image = go.AddComponent<Image>();
            var button = go.AddComponent<ScreenHotspotButton>();
            button.Configure(null, null, "测试", image);

            var hoveredField = typeof(ScreenHotspotButton).GetField("hovered",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            button.SetScanHighlight(true);
            Assert.IsTrue((bool)hoveredField.GetValue(button), "高亮应为 true");

            button.SetScanHighlight(false);
            Assert.IsFalse((bool)hoveredField.GetValue(button), "取消高亮应为 false");
            Object.DestroyImmediate(go);
        }
    }
}
