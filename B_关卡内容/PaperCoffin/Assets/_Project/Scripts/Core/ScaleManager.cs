using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 天平置换（MMVP 5.3 / 4.4）：两端各放一件材料，按 <see cref="MansionLayout.scaleRecipes"/> 匹配产物。
    ///
    /// 槽位只是「选择」（不预扣背包），置换成功才消耗材料并产出；
    /// 配方匹配无序，全部数据驱动，不写物品专用分支。
    /// 跳脸演出由 UI 层负责（遮屏期间调用 <see cref="TryTransmute"/> 完成换物）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScaleManager : MonoBehaviour
    {
        [SerializeField]
        private GameStateManager stateManager;

        public void Bind(GameStateManager manager)
        {
            stateManager = manager;
        }

        /// <summary>左槽材料 itemId（空为 null）。</summary>
        public string SlotA { get; private set; }

        /// <summary>右槽材料 itemId（空为 null）。</summary>
        public string SlotB { get; private set; }

        /// <summary>清空两槽（打开 / 关闭面板或置换成功后调用）。</summary>
        public void ClearSlots()
        {
            SlotA = null;
            SlotB = null;
        }

        /// <summary>取回某槽材料（0 = 左，1 = 右）。</summary>
        public void TakeBack(int slot)
        {
            if (slot == 0)
            {
                SlotA = null;
            }
            else
            {
                SlotB = null;
            }
        }

        /// <summary>全部配方涉及的材料 id（去重），供面板列出可放物品。</summary>
        public List<string> CandidateItems()
        {
            var result = new List<string>();
            var layout = stateManager != null ? stateManager.Layout : null;
            if (layout == null)
            {
                return result;
            }

            foreach (var recipe in layout.scaleRecipes)
            {
                if (recipe == null)
                {
                    continue;
                }

                if (!result.Contains(recipe.inputA))
                {
                    result.Add(recipe.inputA);
                }

                if (!result.Contains(recipe.inputB))
                {
                    result.Add(recipe.inputB);
                }
            }

            return result;
        }

        /// <summary>
        /// 把一件材料放入空槽。仅允许配方涉及、且玩家持有的物品；两槽不能放同一件。
        /// </summary>
        public bool Place(string itemId, out string message)
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || string.IsNullOrEmpty(itemId))
            {
                message = "无法放置。";
                return false;
            }

            if (!CandidateItems().Contains(itemId))
            {
                message = "这件物品不属于天平，放上去也没有意义。";
                return false;
            }

            if (!state.HasItem(itemId))
            {
                message = "你还没有这件物品。";
                return false;
            }

            if (SlotA == itemId || SlotB == itemId)
            {
                message = "两端需要放不同的物品。";
                return false;
            }

            if (SlotA == null)
            {
                SlotA = itemId;
            }
            else if (SlotB == null)
            {
                SlotB = itemId;
            }
            else
            {
                message = "两端都已放了物品，先取下一端。";
                return false;
            }

            message = null;
            return true;
        }

        /// <summary>
        /// #6 拖拽路径：把物品放到**指定**的盘（0 左 / 1 右），已有物品直接被替换。
        /// 与 <see cref="Place"/> 的区别：拖拽允许把任意持有物品放上去「自由组合」，
        /// 是否解开完全交给配方；而旧按钮路径仍只收配方材料，保持既有测试语义。
        /// </summary>
        public bool PlaceAt(string itemId, int slot, out string message)
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || string.IsNullOrEmpty(itemId) || (slot != 0 && slot != 1))
            {
                message = "无法放置。";
                return false;
            }

            if (!state.HasItem(itemId))
            {
                message = "你还没有这件物品。";
                return false;
            }

            var other = slot == 0 ? SlotB : SlotA;
            if (string.Equals(other, itemId, System.StringComparison.Ordinal))
            {
                message = "两端需要放不同的物品。";
                return false;
            }

            if (slot == 0)
            {
                SlotA = itemId;
            }
            else
            {
                SlotB = itemId;
            }

            message = null;
            return true;
        }

        /// <summary>
        /// 置换：两槽材料匹配配方则消耗材料、产出完整物并清槽。
        /// 返回 true 时 outputItemId 为产物（UI 据此跳脸与提示）。
        /// </summary>
        public bool TryTransmute(out string outputItemId, out string message)
        {
            outputItemId = null;
            var state = stateManager != null ? stateManager.State : null;
            var layout = stateManager != null ? stateManager.Layout : null;
            if (state == null || layout == null)
            {
                message = "天平还无法使用。";
                return false;
            }

            if (SlotA == null || SlotB == null)
            {
                message = "两端各放一件物品，才能置换。";
                return false;
            }

            var recipe = layout.FindScaleRecipe(SlotA, SlotB);
            if (recipe == null)
            {
                message = "这两件物品不能置换。口诀说：一端放灵眼，另一端放想要之物的碎片。";
                return false;
            }

            if (!state.HasItem(SlotA) || !state.HasItem(SlotB))
            {
                message = "材料不足。";
                return false;
            }

            state.TryConsumeItem(SlotA, 1);
            state.TryConsumeItem(SlotB, 1);
            stateManager.AddItem(recipe.output, 1);
            outputItemId = recipe.output;
            ClearSlots();
            message = null;
            return true;
        }
    }
}
