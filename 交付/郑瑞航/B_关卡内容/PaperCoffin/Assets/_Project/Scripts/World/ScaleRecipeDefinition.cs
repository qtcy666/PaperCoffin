using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 天平置换配方（MMVP 5.3）：一端灵眼 + 另一端残物 → 完整的对应物。
    /// 配方为数据资产，匹配逻辑不写物品专用分支。MMVP 两条：
    /// 灵眼 + 残缺的钥匙 → 完整钥匙；灵眼 + 残缺的书 → 完整的书。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/天平置换配方", fileName = "ScaleRecipe_")]
    public sealed class ScaleRecipeDefinition : ScriptableObject
    {
        [Tooltip("唯一配方 id")]
        public string recipeId;

        [Tooltip("材料 A（与 B 无序）。通常为灵眼 eye_spirit")]
        public string inputA;

        [Tooltip("材料 B（与 A 无序）。残缺的钥匙 / 残缺的书")]
        public string inputB;

        [Tooltip("置换产物 itemId")]
        public string output;

        [Tooltip("置换成功是否跳脸（纸人挡屏，在遮屏期间完成道具替换）")]
        public bool jumpscare = true;

        /// <summary>两件材料是否与配方匹配（无序）。</summary>
        public bool Matches(string a, string b)
        {
            return (a == inputA && b == inputB) || (a == inputB && b == inputA);
        }
    }
}
