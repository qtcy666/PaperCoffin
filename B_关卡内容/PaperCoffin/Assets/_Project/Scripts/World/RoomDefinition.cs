using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 单个区域（房间或走廊）的定义。宅院布局的唯一真源是 <see cref="MansionLayout"/>，
    /// 其中每个区域对应一条本资源。
    ///
    /// 注意：本骨架走「第一人称固定机位」——玩家只在区域入口平视、可左右转头，不自由移动。
    /// <see cref="gridPos"/> 只表示相对方位，随时可改，不影响任何代码。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/区域定义", fileName = "Room_")]
    public class RoomDefinition : ScriptableObject
    {
        [Header("标识")]
        [Tooltip("区域唯一 id，例如 central_corridor")]
        public string roomId;

        [Tooltip("中文显示名，例如 中央走廊")]
        public string displayName;

        [Tooltip("房间或走廊。走廊统一为无香、无环境反应")]
        public RoomKind kind = RoomKind.Room;

        [Header("占位布局")]
        [Tooltip("网格坐标。仅表示相对方位，不参与任何逻辑")]
        public Vector2 gridPos;

        [Tooltip("区域尺寸，决定占位外壳（地板/四壁/天花板）的大小")]
        public Vector2 size = new Vector2(12f, 8f);

        [Header("相机")]
        [Tooltip("遗留字段：第一人称改造后生成器不再使用（机位取自 EntryPoint + 内缩）")]
        public Vector2 cameraCenter;

        [Tooltip("遗留字段：正交相机已改为透视 FOV 62，此值不参与生成")]
        public float cameraOrthoSize = 5f;

        [Header("氛围规则")]
        [Tooltip("本区域最多可插香数：4 条走廊 0、中堂 1、其余房间 3")]
        public int maxIncense = 3;

        [Tooltip("环境反应模式：4 条走廊 None、天井 SkyBlood、其余房间（含中堂）CandleLow")]
        public AlertMode alertMode = AlertMode.CandleLow;

        [Header("香火与纸灵规则")]
        [Tooltip("规则级绝对安全区：纸灵永不进入（起始卧室 / 大门）。不靠香火，写在生成规则里")]
        public bool ghostNeverEnter;

        [Tooltip("常燃香支数（永续、不灭、不参与玩家的相邻互斥）。主厅为 1，其余为 0")]
        public int everBurningIncense;

        [Tooltip("MMVP 未开放区：第一阶段纸灵只在这些房间游荡；玩家经 sealedForPlayer 的门无法进入")]
        public bool sealedOff;

        [Header("道具与美术")]
        [Tooltip("本区域内的道具标记，如后院 [\"dry_well\"]、主卧室 [\"eye_closed\"]。四处墙上眼睛也记在这里")]
        public string[] propIds = new string[0];

        [Tooltip("区域背景 prefab。留空则运行时退回程序化色块（美术到位后只换 prefab，代码零改动）")]
        public GameObject backgroundPrefab;
    }
}
