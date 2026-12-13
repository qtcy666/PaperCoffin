using System;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 场景插画库：把「区域 id」映射到该区域各视向的终稿插画。
    /// 由 <c>SceneArtImporter</c> 自动扫描 <c>Assets/_Project/Art/SceneArt</c> 生成，不要手改。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/Scene Art Library", fileName = "SceneArtLibrary")]
    public sealed class SceneArtLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("与 RoomDefinition.roomId 一致，例如 main_hall")]
            public string roomId;

            [Tooltip("面朝北（yaw 180）时使用的插画")]
            public Sprite north;

            [Tooltip("面朝南（yaw 0）时使用的插画；没有就回退到 north")]
            public Sprite south;

            [Tooltip("面朝东时使用的插画；没有就不生成东向页")]
            public Sprite east;

            [Tooltip("面朝西时使用的插画；没有就不生成西向页")]
            public Sprite west;

            [Tooltip("north 的状态变体（天井血月 _blood、走廊高压 _tension）")]
            public Sprite northAlt;

            [Tooltip("northAlt 对应的状态标签，例如 blood / tension")]
            public string northAltTag;

            [Tooltip("south 的状态变体（天井南向血月 _s_blood）。没有就回退到 northAlt")]
            public Sprite southAlt;

            [Tooltip("southAlt 对应的状态标签；为空时沿用 northAltTag")]
            public string southAltTag;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry[] Entries => entries;

        public Entry Find(string roomId)
        {
            if (string.IsNullOrEmpty(roomId) || entries == null)
            {
                return null;
            }

            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry != null && string.Equals(entry.roomId, roomId, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>取某视向的插画。facingNorth=false 且没有 south 时回退到 north。</summary>
        public Sprite Resolve(string roomId, bool facingNorth, string altTag)
        {
            var entry = Find(roomId);
            if (entry == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(altTag))
            {
                if (facingNorth && entry.northAlt != null &&
                    string.Equals(entry.northAltTag, altTag, StringComparison.Ordinal))
                {
                    return entry.northAlt;
                }

                if (!facingNorth)
                {
                    var southTag = string.IsNullOrEmpty(entry.southAltTag) ? entry.northAltTag : entry.southAltTag;
                    if (entry.southAlt != null && string.Equals(southTag, altTag, StringComparison.Ordinal))
                    {
                        return entry.southAlt;
                    }

                    // 兼容只有北向变体的旧区域（走廊 _tension）：南向仍可借用北向变体。
                    if (entry.northAlt != null && string.Equals(entry.northAltTag, altTag, StringComparison.Ordinal))
                    {
                        return entry.northAlt;
                    }
                }
            }

            if (facingNorth)
            {
                return entry.north;
            }

            return entry.south != null ? entry.south : entry.north;
        }

        public void SetEntries(Entry[] value)
        {
            entries = value ?? Array.Empty<Entry>();
        }

        public bool HasAny()
        {
            return entries != null && entries.Length > 0;
        }
    }
}
