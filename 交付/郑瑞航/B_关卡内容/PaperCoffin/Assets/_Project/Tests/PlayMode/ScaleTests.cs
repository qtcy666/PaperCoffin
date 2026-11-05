using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 天平置换（P4）规则断言：配方数据、放置校验、材料消耗、两次置换链。
    /// </summary>
    public sealed class ScaleTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private ScaleManager scale;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout, "缺少 MansionLayout.asset");

            host = new GameObject("ScaleTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            scale = host.AddComponent<ScaleManager>();
            scale.Bind(gsm);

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

        private bool Place(string itemId)
        {
            string message;
            return scale.Place(itemId, out message);
        }

        private bool Transmute(out string output)
        {
            string message;
            return scale.TryTransmute(out output, out message);
        }

        [Test]
        public void Layout_HasTwoRecipes()
        {
            var layout = gsm.Layout;
            Assert.AreEqual(2, layout.scaleRecipes.Length, "MMVP 应只有两条置换配方");
            Assert.IsNotNull(layout.FindScaleRecipe("eye_spirit", "key_broken"), "灵眼+残钥匙应有配方");
            Assert.IsNotNull(layout.FindScaleRecipe("key_broken", "eye_spirit"), "配方匹配应无序");
            Assert.AreEqual("key_complete", layout.FindScaleRecipe("eye_spirit", "key_broken").output);
            Assert.AreEqual("book_complete", layout.FindScaleRecipe("eye_spirit", "book_broken").output);
        }

        [Test]
        public void Place_ValidatesCandidatesOwnershipAndSlots()
        {
            Assert.IsFalse(Place("eye_spirit"), "未持有的物品不能放");

            gsm.AddItem("eye_spirit", 2);
            gsm.AddItem("key_broken", 1);
            gsm.AddItem("book_broken", 1);
            gsm.AddItem("candle", 1);

            Assert.IsFalse(Place("candle"), "非配方材料不能放");
            Assert.IsTrue(Place("eye_spirit"), "灵眼可放");
            Assert.IsFalse(Place("eye_spirit"), "两槽不能放同一件");
            Assert.IsTrue(Place("key_broken"), "残钥匙可放");
            Assert.IsFalse(Place("book_broken"), "两槽已满时应拒绝");

            scale.TakeBack(1);
            Assert.IsNull(scale.SlotB, "取回后右槽应为空");
            Assert.IsTrue(Place("book_broken"), "取回后可换放另一件");
        }

        [Test]
        public void Transmute_KeyChain_ConsumesEyeAndFragment()
        {
            gsm.AddItem("eye_spirit", 2);
            gsm.AddItem("key_broken", 1);
            Place("eye_spirit");
            Place("key_broken");

            string output;
            Assert.IsTrue(Transmute(out output), "灵眼+残钥匙应置换成功");
            Assert.AreEqual("key_complete", output);
            Assert.AreEqual(1, gsm.ItemCount("eye_spirit"), "置换消耗一颗灵眼");
            Assert.AreEqual(0, gsm.ItemCount("key_broken"), "残钥匙被消耗");
            Assert.AreEqual(1, gsm.ItemCount("key_complete"), "得到完整钥匙");
            Assert.IsNull(scale.SlotA);
            Assert.IsNull(scale.SlotB);
        }

        [Test]
        public void Transmute_BookChain_ProducesCompleteBook()
        {
            gsm.AddItem("eye_spirit", 1);
            gsm.AddItem("book_broken", 1);
            Place("book_broken");
            Place("eye_spirit");

            string output;
            Assert.IsTrue(Transmute(out output));
            Assert.AreEqual("book_complete", output);
            Assert.AreEqual(0, gsm.ItemCount("eye_spirit"), "第二颗灵眼耗完");
            Assert.AreEqual(1, gsm.ItemCount("book_complete"));
        }

        [Test]
        public void Transmute_NoRecipe_FailsWithoutConsuming()
        {
            gsm.AddItem("key_broken", 1);
            gsm.AddItem("book_broken", 1);
            Place("key_broken");
            Place("book_broken");

            string output;
            Assert.IsFalse(Transmute(out output), "残钥匙+残书无配方");
            Assert.AreEqual(1, gsm.ItemCount("key_broken"), "失败不消耗材料");
            Assert.AreEqual(1, gsm.ItemCount("book_broken"));
        }

        [Test]
        public void Transmute_EmptySlots_Fails()
        {
            gsm.AddItem("eye_spirit", 1);
            Place("eye_spirit");

            string output;
            Assert.IsFalse(Transmute(out output), "只放一端不能置换");
        }
    }
}
