using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 机关盒谜题定义（祠堂四瞳眼交换）。
    ///
    /// 数组顺序恒定为 <c>[左上, 右上, 左下, 右下]</c>，与画面四角一一对应。
    ///
    /// 权威推导（唯一解，无虚构）：以井为北 → 后院=北；
    /// 左上=西北=主卧室(闭瞳)、右上=东北=厨房(圆瞳)、
    /// 左下=西南=祠堂(无瞳)、右下=东南=书房(竖瞳)。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/谜题定义", fileName = "Puzzle_")]
    public class PuzzleDefinition : ScriptableObject
    {
        /// <summary>瞳眼槽位数。顺序：左上 / 右上 / 左下 / 右下。</summary>
        public const int SlotCount = 4;

        [Tooltip("谜题唯一 id")]
        public string puzzleId;

        [Tooltip("正确摆放。顺序 [左上, 右上, 左下, 右下]")]
        public EyeKind[] solution = new EyeKind[SlotCount];

        [Tooltip("初始打乱摆放，必须 != solution")]
        public EyeKind[] initialLayout = new EyeKind[SlotCount];

        [Tooltip("解开后的奖励物品 id")]
        public string rewardItemId;

        [Tooltip("谜题所在区域 id")]
        public string hostRoomId;

        [Tooltip("提示物 id 列表，骨架期为 [\"book_dressing_room\"]")]
        public string[] hintReadableIds = new string[0];

        [Tooltip("机关盒的占位美术 prefab（PuzzleBox）。留空则运行时退回程序化色块")]
        public GameObject boxPrefab;
    }
}
