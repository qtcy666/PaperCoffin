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
    /// 仲裁 G-1 / E-4 纯脑机模式相关回归：
    /// 模式开关、扫描控制器按模式启停、热点扫描高亮。
    /// </summary>
    [TestFixture]
    public sealed class BciModeTests
    {
        [TearDown]
        public void TearDown()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
        }

        [Test]
        public void GameModeSettings_ScanEnabled_TracksMode()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Bci);
            Assert.IsTrue(GameModeSettings.ScanEnabled, "纯脑机应启用扫描");
            Assert.IsFalse(GameModeSettings.PointerInteractionEnabled, "纯脑机应关闭指针交互");

            GameModeSettings.Select(GameModeSettings.Mode.Assist);
            Assert.IsFalse(GameModeSettings.ScanEnabled, "两者辅助不启用扫描");
            Assert.IsTrue(GameModeSettings.PointerInteractionEnabled);

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            Assert.IsFalse(GameModeSettings.ScanEnabled);
            Assert.IsTrue(GameModeSettings.PointerInteractionEnabled);
        }

        [UnityTest]
        public IEnumerator ScanInteractionController_EnabledMatchesScanMode()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Bci);
            var go = new GameObject("ScanCtrlBci");
            go.AddComponent<ScanInteractionController>();
            yield return null; // 等 Start 读模式
            Assert.IsTrue(go.GetComponent<ScanInteractionController>().enabled, "纯脑机模式下扫描控制器应启用");
            Object.Destroy(go);

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            var go2 = new GameObject("ScanCtrlMouse");
            go2.AddComponent<ScanInteractionController>();
            yield return null;
            Assert.IsFalse(go2.GetComponent<ScanInteractionController>().enabled, "非纯脑机模式下扫描控制器应禁用");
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
        }
    }
}
