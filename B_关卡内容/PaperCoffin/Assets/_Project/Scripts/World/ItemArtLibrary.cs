using System;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 道具 / 物品栏图标 / UI 素材库：把「文件名 id」映射到导入后的 Sprite。
    ///
    /// 与 <see cref="SceneArtLibrary"/> 同构，由 <c>PaperCoffin.Editor.ItemArtImporter</c>
    /// 扫描 <c>Art/Items</c>、<c>Art/Items/Icons</c>、<c>Art/UI</c> 自动生成，不要手改。
    ///
    /// id 一律取「不含扩展名的文件名」，与美术交付命名一致，例如：
    /// <c>item_phone_ringing</c>、<c>ui_icon_key_hall</c>、<c>btn_confirm</c>。
    /// 状态变体遵循 <c>item_&lt;id&gt;[_&lt;状态&gt;]</c>，见 04_物品与UI道具/README.md。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/Item & UI Art Library", fileName = "ItemArtLibrary")]
    public sealed class ItemArtLibrary : ScriptableObject
    {
        /// <summary>
        /// 玩法 itemId 与美术文件 id 不一致时的统一映射。
        /// 素材文件名来自美术交付，不为了代码改名；所有界面 / 编辑器绑定都走这里。
        /// </summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> ArtIdOverrides =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "eye_spirit", "eye_dry" },
                { "key_chest", "key_bedroom" },
                { "book_ancestral", "book_wuling" },
                { "bone_ash", "bone_dust" },
                { "red_paper", "paper_red" },
                { "key_gate", "key_complete" },
                { "incense", "incense_lit" },
                { "candle", "candle_lit" }
            };

        /// <summary>把玩法 itemId 解析成美术 id；未登记时原样返回。</summary>
        public static string ResolveArtId(string itemId)
        {
            string artId;
            return !string.IsNullOrEmpty(itemId) && ArtIdOverrides.TryGetValue(itemId, out artId)
                ? artId
                : itemId;
        }

        [Serializable]
        public sealed class Entry
        {
            [Tooltip("文件名（不含 .png），例如 item_candle_lit")]
            public string id;

            [Tooltip("已按 Sprite 导入的素材图")]
            public Sprite sprite;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry[] Entries => entries;

        public int Count => entries != null ? entries.Length : 0;

        public void SetEntries(Entry[] value)
        {
            entries = value ?? Array.Empty<Entry>();
        }

        /// <summary>按完整素材 id 精确查找（文件名，不含扩展名）。</summary>
        public Sprite Find(string id)
        {
            if (string.IsNullOrEmpty(id) || entries == null)
            {
                return null;
            }

            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry != null && string.Equals(entry.id, id, StringComparison.Ordinal))
                {
                    return entry.sprite;
                }
            }

            return null;
        }

        /// <summary>道具图：<c>item_&lt;itemId&gt;</c>，带状态时为 <c>item_&lt;itemId&gt;_&lt;state&gt;</c>。</summary>
        public Sprite FindItem(string itemId, string state = null)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            var id = "item_" + itemId;
            if (!string.IsNullOrEmpty(state))
            {
                id += "_" + state;
            }

            return Find(id);
        }

        /// <summary>物品栏图标：<c>ui_icon_&lt;artId&gt;</c>（128×128）。兼容美术文件名与玩法 id 不一致的物品。</summary>
        public Sprite FindIcon(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            var sprite = Find("ui_icon_" + itemId);
            return sprite != null ? sprite : Find("ui_icon_" + ResolveArtId(itemId));
        }

        /// <summary>UI 件 / 按钮 / 光标：按素材 id 精确查找。</summary>
        public Sprite FindUi(string id)
        {
            return Find(id);
        }

        /// <summary>
        /// 物品栏用图：128 图标优先 → 同 id 道具图 → 该道具的任一状态变体。
        /// 保证背包里每一件有美术的物品都能显示，不依赖运行时按文件名猜路径。
        /// </summary>
        public Sprite ResolveItemIcon(string itemId)
        {
            var icon = FindIcon(itemId);
            if (icon != null)
            {
                return icon;
            }

            var artId = ResolveArtId(itemId);
            var baseSprite = FindItem(itemId) ?? FindItem(artId);
            if (baseSprite != null)
            {
                return baseSprite;
            }

            if (string.IsNullOrEmpty(artId) || entries == null)
            {
                return null;
            }

            var prefix = "item_" + artId + "_";
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry != null && entry.id != null && entry.id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return entry.sprite;
                }
            }

            return null;
        }

        public bool HasAny()
        {
            return Count > 0;
        }
    }
}
