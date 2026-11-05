using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 可阅读物定义。骨架期只做机关盒提示链必需的一个阅读物
    /// （主卧室书，2 页）；日记、残缺祖籍、物灵书、纸条留阶段 2。
    ///
    /// 注意：四处墙上眼睛不属于可阅读物，它们是
    /// <see cref="RoomDefinition.propIds"/> 里可点击查看名称的道具，不可收集。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/可阅读物定义", fileName = "Readable_")]
    public class ReadableDefinition : ScriptableObject
    {
        [Tooltip("可阅读物唯一 id，例如 book_dressing_room")]
        public string readableId;

        [TextArea(3, 10)]
        [Tooltip("逐页文本，按数组顺序翻页。主卧室书为 2 页")]
        public string[] pages = new string[0];

        [Tooltip("所在区域 id")]
        public string hostRoomId;

        [Tooltip("占位美术 prefab（BookReadable）。留空则运行时退回程序化色块")]
        public GameObject bookPrefab;
    }
}
