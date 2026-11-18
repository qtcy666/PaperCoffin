using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 中堂仪式（P7）断言：四件材料校验、结局消耗与标志、EndingChosen 事件。
    /// </summary>
    public sealed class RitualTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private RitualInteractable ritual;
        private string chosenEnding;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("RitualTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            ritual = host.AddComponent<RitualInteractable>();
            typeof(RitualInteractable)
                .GetField("stateManager", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(ritual, gsm);

            host.SetActive(true);
            gsm.SetPhase(Phase.Playing);
            chosenEnding = null;
            GameEvents.EndingChosen += HandleEnding;
        }

        [TearDown]
        public void TearDown()
        {
            GameEvents.EndingChosen -= HandleEnding;
            if (host != null)
            {
                Object.DestroyImmediate(host);
            }
        }

        private void HandleEnding(string endingId) { chosenEnding = endingId; }

        private void GiveAllMaterials()
        {
            gsm.AddItem("red_paper", 1);
            gsm.AddItem("candle", 1);
            gsm.AddItem("bone_ash", 1);
            gsm.AddItem("brush", 1);
        }

        [Test]
        public void MissingItems_ReportedByName()
        {
            Assert.AreEqual(4, ritual.GetMissingItems().Count, "空手时应缺全部四件");

            gsm.AddItem("red_paper", 1);
            gsm.AddItem("brush", 1);
            var missing = ritual.GetMissingItems();
            Assert.AreEqual(2, missing.Count, "给两件后应还缺两件");
            Assert.IsFalse(missing.Contains("红纸"));
            Assert.IsTrue(missing.Contains("骨粉"));

            GiveAllMaterials();
            Assert.AreEqual(0, ritual.GetMissingItems().Count, "四件齐全");
        }

        [Test]
        public void CompleteRitual_ConsumesMaterialsAndRaisesEnding()
        {
            GiveAllMaterials();
            ritual.CompleteRitual("closed");

            Assert.AreEqual(0, gsm.ItemCount("red_paper"), "红纸被消耗");
            Assert.AreEqual(0, gsm.ItemCount("candle"), "蜡烛被消耗");
            Assert.AreEqual(0, gsm.ItemCount("bone_ash"), "骨粉被消耗");
            Assert.AreEqual(0, gsm.ItemCount("brush"), "毛笔被消耗");
            Assert.IsTrue(gsm.HasFlag("ritual_done"), "仪式完成标志");
            Assert.AreEqual("closed", chosenEnding, "EndingChosen 应带上所选结局");

            ritual.CompleteRitual("circular");
            Assert.AreEqual("circular", chosenEnding, "圆睛结局同样可走通");
        }

        [Test]
        public void CompleteRitual_Closed_GrantsGateKey_CircularDoesNot()
        {
            // C-7（按剧本）：闭睛结局获得「大门钥匙」，去大门撕开封印出宅；圆睛结局不发放。
            GiveAllMaterials();
            ritual.CompleteRitual("closed");
            Assert.AreEqual(1, gsm.ItemCount("key_gate"), "闭睛结局应发放大门钥匙");
            Assert.IsFalse(gsm.HasFlag("gate_opened"), "钥匙到手 ≠ 大门已开，须去大门点击封印");

            GiveAllMaterials();
            ritual.CompleteRitual("circular");
            Assert.AreEqual(1, gsm.ItemCount("key_gate"), "圆睛结局不再发放钥匙（此前一支已发放）");
        }
    }
}
