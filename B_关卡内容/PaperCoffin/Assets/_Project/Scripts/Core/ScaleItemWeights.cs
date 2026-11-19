using System;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 天平物理解密的重量真源（用户反馈 #6）。
    ///
    /// 规则：**灵眼重量 2，其余所有物品重量 1**。
    /// 拖出的物品按此重量参与两侧力矩计算；两侧总重相等即平衡，不等则向重侧倾斜。
    /// 重量只决定物理表现，是否解开仍由 <c>MansionLayout.scaleRecipes</c> 的配方决定，
    /// 两者互不替代 —— 「只有目前的解密答案能够解开」。
    /// </summary>
    public static class ScaleItemWeights
    {
        public const string EyeSpiritId = "eye_spirit";
        public const int EyeSpiritWeight = 2;
        public const int DefaultWeight = 1;

        public static int Of(string itemId)
        {
            return string.Equals(itemId, EyeSpiritId, StringComparison.Ordinal)
                ? EyeSpiritWeight
                : DefaultWeight;
        }

        /// <summary>一组物品的总重量。</summary>
        public static int Total(System.Collections.Generic.IList<string> itemIds)
        {
            if (itemIds == null)
            {
                return 0;
            }

            var sum = 0;
            for (var i = 0; i < itemIds.Count; i++)
            {
                sum += Of(itemIds[i]);
            }

            return sum;
        }
    }
}
