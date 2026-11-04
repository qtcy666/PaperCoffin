using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 物品静态定义。运行时持有数量统一存在 <c>GameState.items</c>，
    /// 由背包面板展示；本资源只描述 id / 显示名 / 描述与拾取外观，不保存玩家状态。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/物品定义", fileName = "Item_")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("物品唯一 id，例如 key_hall")]
        public string itemId;

        [Tooltip("中文显示名，例如 中堂钥匙")]
        public string displayName;

        [Tooltip("是否为钥匙")]
        public bool isKey;

        [Tooltip("占位色块颜色（内置白 sprite 着色，不产生 PNG）")]
        public Color placeholderColor = new Color(0.87f, 0.82f, 0.36f, 1f);

        [TextArea(2, 5)]
        [Tooltip("描述文本")]
        public string description;

        [Tooltip("占位美术 prefab（KeyPickup）。留空则运行时退回程序化色块")]
        public GameObject pickupPrefab;
    }
}
