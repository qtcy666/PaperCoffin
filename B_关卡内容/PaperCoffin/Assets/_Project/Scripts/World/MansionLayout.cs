using System;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 整个宅院的单一真源。改布局只改这一份 asset，不改代码。
    ///
    /// 生成器 <c>PaperCoffin.Editor.MansionBuilder</c> 读取本资源，幂等地
    /// 重建 <c>Assets/_Project/Scenes/Mansion.unity</c>。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/宅院布局", fileName = "MansionLayout")]
    public class MansionLayout : ScriptableObject
    {
        [Header("内容")]
        public RoomDefinition[] rooms = new RoomDefinition[0];
        public DoorDefinition[] doors = new DoorDefinition[0];
        public ItemDefinition[] items = new ItemDefinition[0];
        public PuzzleDefinition[] puzzles = new PuzzleDefinition[0];
        public ReadableDefinition[] readables = new ReadableDefinition[0];

        [Tooltip("天平置换配方（MMVP 两条：完整钥匙 / 完整的书）")]
        public ScaleRecipeDefinition[] scaleRecipes = new ScaleRecipeDefinition[0];

        [Header("起点")]
        [Tooltip("起始房间 id")]
        public string startRoomId;

        [Tooltip("起始所处的门 id，决定出生点落在 EntryPoint_<doorId>")]
        public string startDoorId;

        /// <summary>按 id 查区域，找不到返回 null。</summary>
        public RoomDefinition FindRoom(string roomId)
        {
            for (var i = 0; i < rooms.Length; i++)
            {
                if (rooms[i] != null && string.Equals(rooms[i].roomId, roomId, StringComparison.Ordinal))
                {
                    return rooms[i];
                }
            }

            return null;
        }

        /// <summary>按 id 查门，找不到返回 null。</summary>
        public DoorDefinition FindDoor(string doorId)
        {
            for (var i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null && string.Equals(doors[i].doorId, doorId, StringComparison.Ordinal))
                {
                    return doors[i];
                }
            }

            return null;
        }

        /// <summary>按 id 查物品，找不到返回 null。</summary>
        public ItemDefinition FindItem(string itemId)
        {
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i] != null && string.Equals(items[i].itemId, itemId, StringComparison.Ordinal))
                {
                    return items[i];
                }
            }

            return null;
        }

        /// <summary>按 id 查谜题，找不到返回 null。</summary>
        public PuzzleDefinition FindPuzzle(string puzzleId)
        {
            for (var i = 0; i < puzzles.Length; i++)
            {
                if (puzzles[i] != null && string.Equals(puzzles[i].puzzleId, puzzleId, StringComparison.Ordinal))
                {
                    return puzzles[i];
                }
            }

            return null;
        }

        /// <summary>按 id 查可阅读物，找不到返回 null。</summary>
        public ReadableDefinition FindReadable(string readableId)
        {
            for (var i = 0; i < readables.Length; i++)
            {
                if (readables[i] != null && string.Equals(readables[i].readableId, readableId, StringComparison.Ordinal))
                {
                    return readables[i];
                }
            }

            return null;
        }
        /// <summary>按两件材料查置换配方（无序），找不到返回 null。</summary>
        public ScaleRecipeDefinition FindScaleRecipe(string a, string b)
        {
            for (var i = 0; i < scaleRecipes.Length; i++)
            {
                if (scaleRecipes[i] != null && scaleRecipes[i].Matches(a, b))
                {
                    return scaleRecipes[i];
                }
            }

            return null;
        }
    }
}
