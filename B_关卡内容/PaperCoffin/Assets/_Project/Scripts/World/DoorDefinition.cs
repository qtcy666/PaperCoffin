using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 一扇门的定义。两端各属于一个区域，门热区分别贴在两端画面内的归一化位置。
    ///
    /// 骨架期 14 扇门：D01–D14（D14 为永久封死的大门）。
    /// <see cref="anchorA"/> / <see cref="anchorB"/> 由生成器按两端 gridPos 的相对方向算出，
    /// 保证门热区贴在朝向对方那面墙的中点。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/门定义", fileName = "Door_")]
    public class DoorDefinition : ScriptableObject
    {
        [Tooltip("门 id，D01…D14")]
        public string doorId;

        [Tooltip("A 端区域")]
        public RoomDefinition roomA;

        [Tooltip("B 端区域")]
        public RoomDefinition roomB;

        [Tooltip("A 端画面内的归一化位置（0-1）")]
        public Vector2 anchorA = new Vector2(0.5f, 0.5f);

        [Tooltip("B 端画面内的归一化位置（0-1）")]
        public Vector2 anchorB = new Vector2(0.5f, 0.5f);

        [Tooltip("锁定类型：None 通行 / Key 需钥匙 / Sealed 永久封死")]
        public LockKind lockKind = LockKind.None;

        [Tooltip("需要钥匙时的 itemId。lockKind != Key 时留空")]
        public string requiredItemId;

        [Tooltip("初始是否打开。默认关")]
        public bool initialOpen;

        [Tooltip("MMVP 边界：对玩家不可交互（提示「这里过不去」），但对纸灵可通行")]
        public bool sealedForPlayer;

        [Tooltip("开锁前需要弹确认框（如中堂 D06 禁忌之门）")]
        public bool confirmOpen;

        [Tooltip("确认开启后基态积温永久下降一阶（经 GameEvents.HallConfirmed）")]
        public bool dropsWarmthBaseline;

        [Tooltip("门的美术 prefab。留空则运行时退回程序化色块")]
        public GameObject propPrefab;
    }
}
