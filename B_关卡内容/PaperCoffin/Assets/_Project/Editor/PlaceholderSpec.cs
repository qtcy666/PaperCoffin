using System;
using PaperCoffin.Game.World;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 占位美术的唯一「数据表」：颜色、文案、尺寸、形状。
    ///
    /// 为什么单独一份：占位视觉要由两个编辑器工具共用——<see cref="PlaceholderArtFactory"/>
    /// 造 prefab 资产，<c>MansionBuilder</c>（Phase 6）往场景里按 roomId / propId 摆实例。
    /// 两边都读这里，颜色与文案不会各写一遍而漂移。
    ///
    /// 铁律：本文件只被编辑器工具使用，运行时（Game 程序集）不依赖它；
    /// 美术到位后只需替换 prefab 资产，本表可整体废弃而不动任何运行时代码。
    /// </summary>
    public static class PlaceholderSpec
    {
        /// <summary>中堂的 roomId。它也是 <see cref="RoomKind.Room"/>，但占位色单独一档（暗示锁闭）。</summary>
        public const string CentralHallRoomId = "central_hall";

        /// <summary>世界文字标签字号（TMP 3D，1 unit = 约 0.1 world unit → 6 ≈ 0.6 unit 行高）。</summary>
        public const float LabelFontSize = 6f;

                /// <summary>
        /// 区域名/门牌用的世界标签缩放。
        /// </summary>
        public const float WorldLabelScale = 0.45f;

        /// <summary>
        /// 道具标签（尸体/香炉/红烛/纸条/眼睛/机关盒/书/钥匙）用的缩放。
        /// 道具离相机只有 2~4 米，用 0.45 会把 2 米宽的字幕糊满半个屏幕并和门牌打架，缩到 0.32。
        /// </summary>
        public const float PropLabelScale = 0.32f;

        /// <summary>所有占位 sprite 都是 1×1 世界单位，尺寸一律用 localScale 表达。</summary>
        public const float SpriteWorldSize = 1f;

        // ------------------------------------------------------------------ 区域背景

        /// <summary>普通房间背景（#3A3A3E）。</summary>
        public static readonly Color RoomFill = new Color32(0x3A, 0x3A, 0x3E, 0xFF);

        /// <summary>走廊背景（#2E2E32）。</summary>
        public static readonly Color CorridorFill = new Color32(0x2E, 0x2E, 0x32, 0xFF);

        /// <summary>中堂背景（#4A2A2A）。</summary>
        public static readonly Color CentralHallFill = new Color32(0x4A, 0x2A, 0x2A, 0xFF);

        /// <summary>区域名标签颜色：白 40%。</summary>
        public static readonly Color LabelColor = new Color(1f, 1f, 1f, 0.4f);

        /// <summary>按区域取背景色。</summary>
        public static Color BackgroundColorFor(RoomDefinition room)
        {
            if (room == null)
            {
                return RoomFill;
            }

            if (room.kind == RoomKind.Corridor)
            {
                return CorridorFill;
            }

            if (IsCentralHall(room.roomId))
            {
                return CentralHallFill;
            }

            return RoomFill;
        }

        /// <summary>地板色：同区域背景压暗到 80%（第一人称盒子里的地面，太暗会看不见脚下）。</summary>
        public static Color FloorColorFor(RoomDefinition room)
        {
            var fill = BackgroundColorFor(room);
            return new Color(fill.r * 0.8f, fill.g * 0.8f, fill.b * 0.8f, 1f);
        }

        /// <summary>天花板色：几乎全黑，避免抬头看见天空。</summary>
        public static readonly Color CeilingColor = new Color32(0x12, 0x12, 0x15, 0xFF);

        /// <summary>墙体高度（米）。第一人称盒子的统一层高。</summary>
        public const float WallHeight = 3.6f;

        /// <summary>门板尺寸（米）。比真门略宽一点，方便点中。</summary>
        public const float DoorWidth = 1.7f;

        /// <summary>门板高度（米）。</summary>
        public const float DoorHeight = 2.6f;

        /// <summary>门板离墙面的距离（米），避免和墙共面打架。</summary>
        public const float DoorWallInset = 0.08f;

        /// <summary>第一人称眼高（米）。</summary>
        public const float EyeHeight = 1.55f;

        /// <summary>按区域取背景 prefab 名（不含扩展名）。</summary>
        public static string BackgroundPrefabNameFor(RoomDefinition room)
        {
            if (room == null)
            {
                return PrefabNames.RoomBackgroundRoom;
            }

            if (room.kind == RoomKind.Corridor)
            {
                return PrefabNames.RoomBackgroundCorridor;
            }

            if (IsCentralHall(room.roomId))
            {
                return PrefabNames.RoomBackgroundCentralHall;
            }

            return PrefabNames.RoomBackgroundRoom;
        }

        private static bool IsCentralHall(string roomId)
        {
            return string.Equals(roomId, CentralHallRoomId, StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------ 门热区

        /// <summary>门热区块尺寸（世界单位）。</summary>
        public static readonly Vector2 DoorHotspotSize = new Vector2(2f, 3f);

        /// <summary>
        /// 门热区标签的本地 y。门热区根节点在门板竖直中心（y=门高/2），
        /// 所以这里要填「世界高度 − 门高/2」：1.45 + 1.3 = 2.75，正好浮在门板上沿之上。
        /// </summary>
        public const float DoorLabelOffsetY = 1.45f;

        /// <summary>可通行：绿 #2E6E4E。</summary>
        public static readonly Color DoorOpenColor = new Color32(0x2E, 0x6E, 0x4E, 0xFF);

        /// <summary>上锁：琥珀 #8A6A2A。</summary>
        public static readonly Color DoorLockedColor = new Color32(0x8A, 0x6A, 0x2A, 0xFF);

        /// <summary>封死：红 #8A2A2A。</summary>
        public static readonly Color DoorSealedColor = new Color32(0x8A, 0x2A, 0x2A, 0xFF);

        /// <summary>
        /// 门热区标签文案：<c>D01 通行</c> / <c>D06 锁:中堂钥匙</c> / <c>D14 封死</c>。
        /// 需要钥匙时用物品显示名，取不到则回落 id，保证标签不为空。
        /// </summary>
        public static string DoorLabel(DoorDefinition door, MansionLayout layout)
        {
            if (door == null)
            {
                return "门";
            }

            switch (door.lockKind)
            {
                case LockKind.Sealed:
                    return door.doorId + " 封死";

                case LockKind.Key:
                    var itemName = door.requiredItemId;
                    var item = layout != null ? layout.FindItem(door.requiredItemId) : null;
                    if (item != null && !string.IsNullOrEmpty(item.displayName))
                    {
                        itemName = item.displayName;
                    }

                    if (string.IsNullOrEmpty(itemName))
                    {
                        itemName = "钥匙";
                    }

                    return door.doorId + " 锁:" + itemName;

                default:
                    return door.doorId + " 通行";
            }
        }

        // ------------------------------------------------------------------ 眼睛

        /// <summary>眼睛底色（圆形色块）。</summary>
        public static readonly Color EyeFillColor = new Color32(0x6E, 0x5A, 0x3A, 0xFF);

        /// <summary>瞳孔色。</summary>
        public static readonly Color EyePupilColor = new Color32(0xEC, 0xE6, 0xD8, 0xFF);

        /// <summary>眼睛色块尺寸。</summary>
        public static readonly Vector2 EyeSize = new Vector2(1.2f, 1.2f);

        /// <summary>眼睛标签的本地 y。</summary>
        public const float EyeLabelOffsetY = 0.95f;

        /// <summary>四个眼睛的 propId 前缀。</summary>
        public const string EyePropIdPrefix = "eye_";

        /// <summary>把 <c>eye_vertical</c> 这类 propId 解析成 <see cref="EyeKind"/>。</summary>
        public static bool TryParseEyePropId(string propId, out EyeKind kind)
        {
            kind = EyeKind.Closed;

            if (string.IsNullOrEmpty(propId) || !propId.StartsWith(EyePropIdPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            var suffix = propId.Substring(EyePropIdPrefix.Length);
            if (!Enum.TryParse(suffix, true, out kind))
            {
                return false;
            }

            return Enum.IsDefined(typeof(EyeKind), kind);
        }

        /// <summary>瞳孔尺寸。无瞳返回零（该 prefab 不带瞳孔子物体）。</summary>
        public static Vector2 PupilSize(EyeKind kind)
        {
            switch (kind)
            {
                case EyeKind.Vertical:
                    return new Vector2(0.22f, 0.58f);

                case EyeKind.Round:
                    return new Vector2(0.42f, 0.42f);

                case EyeKind.Closed:
                    return new Vector2(0.60f, 0.06f);

                default:
                    return Vector2.zero;
            }
        }

        /// <summary>眼睛 prefab 名。</summary>
        public static string EyePrefabName(EyeKind kind)
        {
            return PrefabNames.EyePrefix + kind.ToString().ToLowerInvariant();
        }

        // ------------------------------------------------------------------ 物品与机关盒

        /// <summary>钥匙类掉落物的色块尺寸。</summary>
        public static readonly Vector2 ItemPickupSize = new Vector2(0.5f, 0.5f);

        /// <summary>掉落物标签的本地 y。</summary>
        public const float ItemLabelOffsetY = 0.45f;

        /// <summary>机关盒色块尺寸。</summary>
        public static readonly Vector2 PuzzleBoxSize = new Vector2(1.2f, 1.2f);

        /// <summary>机关盒颜色。</summary>
        public static readonly Color PuzzleBoxColor = new Color32(0x5A, 0x3B, 0x24, 0xFF);

        /// <summary>机关盒标签。</summary>
        public const string PuzzleBoxLabel = "机关盒";

        /// <summary>机关盒标签的本地 y。</summary>
        public const float PuzzleBoxLabelOffsetY = 0.95f;

        /// <summary>可阅读物色块尺寸。</summary>
        public static readonly Vector2 ReadableSize = new Vector2(0.9f, 0.6f);

        /// <summary>可阅读物颜色。</summary>
        public static readonly Color ReadableColor = new Color32(0x6B, 0x4F, 0x36, 0xFF);

        /// <summary>可阅读物标签。</summary>
        public const string ReadableLabel = "书·可阅读";

        /// <summary>可阅读物标签的本地 y。</summary>
        public const float ReadableLabelOffsetY = 0.5f;

        // ------------------------------------------------------------------ 道具表

        /// <summary>一个道具标记的占位外观。</summary>
        public sealed class PropSpec
        {
            public PropSpec(string propId, string displayName, Color color, Vector2 size, bool isRound)
            {
                PropId = propId;
                DisplayName = displayName;
                Color = color;
                Size = size;
                IsRound = isRound;
            }

            /// <summary>propId（<see cref="RoomDefinition.propIds"/> 里那一串）。</summary>
            public string PropId { get; private set; }

            /// <summary>画面上的中文名。</summary>
            public string DisplayName { get; private set; }

            /// <summary>色块颜色。</summary>
            public Color Color { get; private set; }

            /// <summary>色块尺寸（世界单位）。</summary>
            public Vector2 Size { get; private set; }

            /// <summary>圆形色块（枯井 / 香炉）还是方形。</summary>
            public bool IsRound { get; private set; }
        }

        private static readonly PropSpec[] Props =
        {
            // 后院
            new PropSpec("dry_well", "枯井", new Color32(0x4A, 0x4E, 0x55, 0xFF), new Vector2(2.0f, 2.0f), true),

            // 主厅
            new PropSpec("corpse", "尸体（红纸吊中央）", new Color32(0x6E, 0x1B, 0x1B, 0xFF), new Vector2(1.3f, 2.6f), false),
            new PropSpec("incense_burner", "香炉", new Color32(0x7A, 0x6A, 0x3A, 0xFF), new Vector2(1.0f, 1.0f), true),
            new PropSpec("candle", "红蜡烛", new Color32(0x8A, 0x2A, 0x2A, 0xFF), new Vector2(0.4f, 1.1f), false),
            new PropSpec("note", "纸条", new Color32(0xD8, 0xD2, 0xC0, 0xFF), new Vector2(0.8f, 0.5f), false),

            // 大门
            new PropSpec("red_paper_seal", "红纸封", new Color32(0x8A, 0x1A, 0x1A, 0xFF), new Vector2(2.6f, 3.2f), false),
        };

        /// <summary>
        /// 按 propId 取道具外观。眼睛（<c>eye_*</c>）、机关盒、可阅读物、钥匙掉落物
        /// 各有专属 prefab，不走本表。
        /// </summary>
        public static bool TryGetProp(string propId, out PropSpec spec)
        {
            spec = null;

            if (string.IsNullOrEmpty(propId))
            {
                return false;
            }

            for (var i = 0; i < Props.Length; i++)
            {
                if (string.Equals(Props[i].PropId, propId, StringComparison.Ordinal))
                {
                    spec = Props[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>道具表里的全部 propId（供生成器自检：漏一个就是这里没登记）。</summary>
        public static string[] PropIds()
        {
            var ids = new string[Props.Length];
            for (var i = 0; i < Props.Length; i++)
            {
                ids[i] = Props[i].PropId;
            }

            return ids;
        }

        /// <summary>
        /// 掉落物 propId → 物品 id 的桥。propId 是「房间里摆了什么东西」，
        /// 物品 id 是 <see cref="ItemDefinition.itemId"/>，两者命名不同，需要一处显式对应。
        /// </summary>
        public static bool TryGetItemIdForProp(string propId, out string itemId)
        {
            itemId = null;

            if (string.Equals(propId, "key_bedroom_pickup", StringComparison.Ordinal))
            {
                itemId = "key_bedroom";
                return true;
            }

            return false;
        }

        /// <summary>专属 prefab / 区域背景 prefab 的名字，集中一处防止两边写错。</summary>
        public static class PrefabNames
        {
            public const string RoomBackgroundRoom = "RoomBackground_Room";
            public const string RoomBackgroundCorridor = "RoomBackground_Corridor";
            public const string RoomBackgroundCentralHall = "RoomBackground_CentralHall";
            public const string RoomLabel = "RoomLabel";
            public const string DoorHotspot = "DoorHotspot";
            public const string EyePrefix = "Eye_";
            public const string KeyPickup = "KeyPickup";
            public const string BookReadable = "BookReadable";
            public const string PuzzleBox = "PuzzleBox";
            public const string PropLabeled = "Prop_Labeled";
            public const string PropRound = "Prop_Round";
        }
    }
}
