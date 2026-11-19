using NUnit.Framework;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 纸灵缝线换脸（组员 v3.1 素材迁移批）的回归测试。
    /// 索引约定：bit0=左眼窝、bit1=右眼窝、bit2=额缝；0=base。
    /// </summary>
    public class SpiritFaceTests
    {
        [Test]
        public void FaceIndex_AllCombinations()
        {
            Assert.AreEqual(0, StandoffPanel.FaceIndex(false, false, false), "全缝未开 = base");
            Assert.AreEqual(1, StandoffPanel.FaceIndex(true, false, false), "左眼窝 = open_1");
            Assert.AreEqual(2, StandoffPanel.FaceIndex(false, true, false), "右眼窝 = open_2");
            Assert.AreEqual(3, StandoffPanel.FaceIndex(true, true, false), "双眼 = open_12");
            Assert.AreEqual(4, StandoffPanel.FaceIndex(false, false, true), "额缝 = open_3");
            Assert.AreEqual(5, StandoffPanel.FaceIndex(true, false, true), "左+额 = open_13");
            Assert.AreEqual(6, StandoffPanel.FaceIndex(false, true, true), "右+额 = open_23");
            Assert.AreEqual(7, StandoffPanel.FaceIndex(true, true, true), "全崩开 = open_123");
        }

        [Test]
        public void FaceIndex_IndexAlwaysWithinEightSlots()
        {
            for (var mask = 0; mask < 8; mask++)
            {
                var left = (mask & 1) != 0;
                var right = (mask & 2) != 0;
                var forehead = (mask & 4) != 0;
                var index = StandoffPanel.FaceIndex(left, right, forehead);
                Assert.GreaterOrEqual(index, 0);
                Assert.Less(index, 8);
            }
        }

        [UnityTest]
        public System.Collections.IEnumerator Panel_WithoutFaceArt_RunsSilently()
        {
            // 素材未就绪时（faceSprites 为空 / faceImage 为空）面板必须照常工作，不抛异常。
            var go = new GameObject("StandoffPanelFaceTest");
            try
            {
                go.AddComponent<StandoffPanel>();
                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
