using System;
using System.Collections.Generic;
using PaperCoffin.Game.World;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 一次游玩的全部可变状态。纯数据 + 极少量查询，流程逻辑一律放在 <see cref="GameStateManager"/>
    /// 与各玩法管理器（心气 / 香火 / 纸灵 / 对峙等）。
    ///
    /// 注意：Dictionary / HashSet 不被 Unity 序列化，本对象只在运行时存在；
    /// 存档由 SaveManager 另做 DTO 映射。唯一真源仍是 <see cref="MansionLayout"/>，这里只记录「玩家改动了什么」。
    /// </summary>
    public sealed class GameState
    {
        /// <summary>初始心气格数（MMVP 数值表）。</summary>
        public const int InitialComposure = 2;

        /// <summary>心气格数上限。</summary>
        public const int MaxComposure = 3;

        /// <summary>初始 / 静息积温。</summary>
        public const float InitialWarmth = 50f;

        /// <summary>积温上限。涨满回一格心气，跌空扣一格。</summary>
        public const float WarmthMax = 100f;

        /// <summary>当前所在区域 id。</summary>
        public string currentRoomId;

        /// <summary>已获得的钥匙 itemId 集合（isKey 物品的镜像，门禁判定用）。</summary>
        public HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>通用背包：itemId → 持有数量。所有物品（含钥匙）都记在这里。</summary>
        public Dictionary<string, int> items = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>流程标志位（电话已接、纸灵已放出、中堂已确认、仪式已完成等）。</summary>
        public HashSet<string> flags = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>门的开闭覆盖值。某门若无记录，则视为 <c>DoorDefinition.initialOpen</c>。</summary>
        public Dictionary<string, bool> doorOpen = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>走过的区域 id，按首次到达顺序（会话摘要用真实序列）。</summary>
        public List<string> visitedRooms = new List<string>();

        /// <summary>
        /// 机关盒当前摆放。顺序恒为 <c>[左上, 右上, 左下, 右下]</c>，
        /// 与 <see cref="PuzzleDefinition.solution"/> 一一对应。
        /// </summary>
        public Dictionary<string, EyeKind[]> puzzleLayouts =
            new Dictionary<string, EyeKind[]>(StringComparer.Ordinal);

        /// <summary>已解开的谜题 id。已解后不允许再交换瞳眼。</summary>
        public HashSet<string> solvedPuzzles = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>心气格数。被攻击 −1，积温涨满 +1（封顶 composureCap），归零死亡。</summary>
        public int composure = InitialComposure;

        /// <summary>
        /// 当前心气上限（每局可动态下降）。初始为 <see cref="MaxComposure"/>，
        /// 每次死亡永久 −1（最低 1，见 SaveManager.Respawn）。聚气封顶以它为界。
        /// </summary>
        public int composureCap = MaxComposure;

        /// <summary>积温（0~WarmthMax）。聚气房缓涨、对峙/响铃缓降。</summary>
        public float warmth = InitialWarmth;

        /// <summary>基态积温。死亡重生回到此值；中堂开启确认后永久下降一阶。</summary>
        public float warmthBaseline = InitialWarmth;

        /// <summary>各房间当前燃烧的香支数（不含常燃香，常燃由 RoomDefinition.everBurningIncense 决定）。</summary>
        public Dictionary<string, int> incenseCount = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>各房间当前这支香的剩余秒数。归零则燃尽一支，并按支数规则续下一支。</summary>
        public Dictionary<string, float> incenseRemain = new Dictionary<string, float>(StringComparer.Ordinal);

        /// <summary>最近一次插香的房间 id = 死亡回档点 / 最近存档点。</summary>
        public string lastIncenseRoomId;

        /// <summary>是否已持有某把钥匙。</summary>
        public bool HasKey(string itemId)
        {
            return !string.IsNullOrEmpty(itemId) && keys.Contains(itemId);
        }

        /// <summary>某谜题是否已解开。</summary>
        public bool IsPuzzleSolved(string puzzleId)
        {
            return !string.IsNullOrEmpty(puzzleId) && solvedPuzzles.Contains(puzzleId);
        }

        /// <summary>某物品持有数量（无记录为 0）。</summary>
        public int ItemCount(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return 0;
            }

            int count;
            return items.TryGetValue(itemId, out count) ? count : 0;
        }

        /// <summary>是否持有某物品（数量 &gt; 0）。</summary>
        public bool HasItem(string itemId)
        {
            return ItemCount(itemId) > 0;
        }

        /// <summary>增加物品数量，返回增加后的总数。</summary>
        public int AddItem(string itemId, int count)
        {
            if (string.IsNullOrEmpty(itemId) || count <= 0)
            {
                return ItemCount(itemId);
            }

            var next = ItemCount(itemId) + count;
            items[itemId] = next;
            return next;
        }

        /// <summary>消耗物品。数量足够才扣减并返回 true，否则原样返回 false。</summary>
        public bool TryConsumeItem(string itemId, int count)
        {
            if (string.IsNullOrEmpty(itemId) || count <= 0 || ItemCount(itemId) < count)
            {
                return false;
            }

            var next = ItemCount(itemId) - count;
            if (next <= 0)
            {
                items.Remove(itemId);
            }
            else
            {
                items[itemId] = next;
            }

            return true;
        }

        /// <summary>设置流程标志。</summary>
        public void SetFlag(string flag)
        {
            if (!string.IsNullOrEmpty(flag))
            {
                flags.Add(flag);
            }
        }

        /// <summary>查询流程标志。</summary>
        public bool HasFlag(string flag)
        {
            return !string.IsNullOrEmpty(flag) && flags.Contains(flag);
        }

        /// <summary>清除流程标志（如接听电话后解除响铃状态）。</summary>
        public void ClearFlag(string flag)
        {
            if (!string.IsNullOrEmpty(flag))
            {
                flags.Remove(flag);
            }
        }

        /// <summary>清空为初始态。</summary>
        public void Reset()
        {
            currentRoomId = null;
            keys.Clear();
            items.Clear();
            flags.Clear();
            doorOpen.Clear();
            visitedRooms.Clear();
            puzzleLayouts.Clear();
            solvedPuzzles.Clear();
            composure = InitialComposure;
            composureCap = MaxComposure;
            warmth = InitialWarmth;
            warmthBaseline = InitialWarmth;
            incenseCount.Clear();
            incenseRemain.Clear();
            lastIncenseRoomId = null;
        }
    }
}
