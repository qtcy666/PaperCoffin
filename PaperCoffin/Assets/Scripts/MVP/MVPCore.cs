using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.MVP
{
    // ========== 枚举 ==========
    public enum ItemId { None, BedroomKey, Incense, SpiritEye, BrokenKey, FullKey, BrokenBook, FullBook, Candle, RedPaper, Skull, BoneAsh, Brush, CentralHallKey }
    public enum RoomId { StartingBedroom, MainHall, Gate, SouthCorridor, Skywell, CentralCorridor, AncestralHall, Study, CentralHall }
    public enum Direction { North, East, South, West }
    public enum HotspotAction { Door, Pickup, ScaleLeft, ScaleRight, ScaleSwap, EyePuzzle, Phone, Incense, GateSeal, Note, UnopenableDoor, Chest, Ritual }

    // ========== 物品定义 ==========
    public static class Items
    {
        public static string Name(ItemId id) => id switch
        {
            ItemId.BedroomKey => "卧室开门钥匙",
            ItemId.Incense => "香",
            ItemId.SpiritEye => "灵眼",
            ItemId.BrokenKey => "残缺的钥匙",
            ItemId.FullKey => "完整钥匙",
            ItemId.BrokenBook => "残缺的书",
            ItemId.FullBook => "完整的书",
            ItemId.Candle => "蜡烛",
            ItemId.Skull => "骷髅头",
            ItemId.RedPaper => "红纸",
            ItemId.BoneAsh => "骨粉",
            ItemId.Brush => "毛笔",
            ItemId.CentralHallKey => "中堂钥匙",
            _ => "?"
        };
        public static string Desc(ItemId id) => id switch
        {
            ItemId.BedroomKey => "用来开 D01 的门。",
            ItemId.Incense => "插进香炉：存档并开启聚气。",
            ItemId.SpiritEye => "一颗干枯的眼珠，像从谁的脸上挖下来的。",
            ItemId.BrokenKey => "缺了一截的钥匙，没法用。",
            ItemId.FullKey => "置换出来的完整钥匙。",
            ItemId.BrokenBook => "祠堂里的书，关于机关，但内容残缺。",
            ItemId.FullBook => "男主人日记 + 机关盒解法。",
            ItemId.Candle => "点燃它，能驱散纸灵一次。",
            ItemId.Skull => "从骨架上取下的骷髅头，齿缝里塞着红纸碎屑。",
            ItemId.RedPaper => "纸灵被驱散后留下的红纸。",
            ItemId.BoneAsh => "骷髅头化成的骨粉。",
            ItemId.Brush => "中堂里的毛笔。",
            ItemId.CentralHallKey => "开中堂 D06 的钥匙。",
            _ => "?"
        };

        /// <summary>物品栏图标 key（Resources/Art/UI/ui_icon_*）。</summary>
        public static string IconKey(ItemId id) => id switch
        {
            ItemId.BedroomKey => "key_bedroom",
            ItemId.Incense => "incense_unlit",
            ItemId.SpiritEye => "eye_dry",
            ItemId.BrokenKey => "key_broken",
            ItemId.FullKey => "key_complete",
            ItemId.BrokenBook => "book_broken",
            ItemId.FullBook => "book_complete",
            ItemId.Candle => "candle_lit",
            ItemId.Skull => "skull",
            ItemId.RedPaper => "paper_red",
            ItemId.BoneAsh => "bone_dust",
            ItemId.Brush => "brush",
            ItemId.CentralHallKey => "key_hall",
            _ => null
        };
    }

    // ========== 房间定义 ==========
    public class RoomDef
    {
        public RoomId id;
        public string displayName;
        // 背景图：n/s 双视向；状态变体后缀
        public string bgName;          // 如 scene_main_hall
        public bool hasSouthView;      // 是否有 _s
        public bool hasEastView;       // 是否有 _e（中央走廊四视角）
        public bool hasWestView;       // 是否有 _w（中央走廊四视角）
        public string stateVariant;    // 当前状态变体后缀（_blood/_tension），null 无
        public bool canIncense;
        public bool ghostNeverEnter;   // 绝对安全区
        public bool alwaysSafe;        // 主厅常燃香
        public List<Hotspot> hotspots = new List<Hotspot>();
        public RoomDef(RoomId id, string name, string bg, bool south, bool incense, bool ghostNever, bool safe)
        {
            this.id = id; displayName = name; bgName = bg; hasSouthView = south;
            canIncense = incense; ghostNeverEnter = ghostNever; alwaysSafe = safe;
        }
    }

    public class Hotspot
    {
        public string key;                    // 唯一标识
        public string label;                  // 悬停/提示名
        public HotspotAction action;
        public Vector2 pos;                   // 归一化坐标 (0-1)
        public Vector2 size = new Vector2(0.07f, 0.09f);
        public Direction view = Direction.North;
        // 从这扇门进入目标房间时的初始朝向；默认北向，南向门可覆盖。
        public Direction entryFacing = Direction.North;
        public RoomId targetRoom = RoomId.StartingBedroom;
        public string doorId = "";            // D01...
        public ItemId requiredItem = ItemId.None;
        public ItemId giveItem = ItemId.None;
        public string giveItemName = "";      // 描述性（如"一支香"）
        public string message = "";           // 交互后提示
        public string lockedMessage = "";     // 条件不满足提示
        public bool consumeItem = false;
        public Func<GameState, bool> isEnabled;
        public Action<GameState> onUse;
        public Hotspot(string key, string label, HotspotAction action, Vector2 pos, Direction view)
        {
            this.key = key; this.label = label; this.action = action;
            this.pos = pos; this.view = view;
        }
    }

    // ========== 全局状态 ==========
    public class GameState
    {
        public static GameState I;
        public RoomId currentRoom = RoomId.StartingBedroom;
        public Direction facing = Direction.North;

        public int heart = 2;                 // 心气格 0..3
        public int heartMax = 3;
        public float warmth = 50f;            // 积温 0..100
        public float warmthBase = 50f;        // 基态积温（中堂开启后降一阶）
        public bool ghostReleased = false;    // 电话事件后纸灵可进入玩家区域
        public bool phoneRinging = false;
        public bool phonePicked = false;
        public bool centralHallOpened = false;
        public int confrontTeaching = 0;      // 0=未教学,1=教学中,2=已教学
        public bool ritualDone = false;

        public Dictionary<ItemId, int> items = new Dictionary<ItemId, int>(); // 物品计数（香等可堆叠）
        public HashSet<string> doors = new HashSet<string>();        // 已解锁门
        public HashSet<string> flags = new HashSet<string>();        // 事件标记
        public Dictionary<string, float> incenseTimers = new Dictionary<string, float>(); // 房间->剩余秒

        public int IncenseCount => Count(ItemId.Incense);
        public int Count(ItemId id) { int n = 0; if (items.TryGetValue(id, out n)) return n; return 0; }
        public bool Has(ItemId id) => Count(id) > 0;
        public void Add(ItemId id) { items[id] = Count(id) + 1; }
        public void Remove(ItemId id) { if (Count(id) > 1) items[id]--; else items.Remove(id); }

        public bool DoorOpen(string door) => doors.Contains(door);
        public void OpenDoor(string door) => doors.Add(door);
        public void SetFlag(string k) => flags.Add(k);
        public bool HasFlag(string k) => flags.Contains(k);

        public bool InSafeZone => currentRoom is RoomId.StartingBedroom or RoomId.Gate;
        public bool RoomHasIncense(RoomId r)
        {
            if (r == RoomId.MainHall) return true;              // 常燃香
            if (r == RoomId.StartingBedroom) return true;       // 出生点自带一支
            return incenseTimers.ContainsKey(r.ToString()) && incenseTimers[r.ToString()] > 0f;
        }
        public void Reset() { heart = 2; warmth = warmthBase; items.Clear(); doors.Clear(); flags.Clear(); incenseTimers.Clear(); ghostReleased = false; phoneRinging = false; phonePicked = false; centralHallOpened = false; confrontTeaching = 0; ritualDone = false; }
    }
}
