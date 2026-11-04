using System.Collections.Generic;
using System.IO;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把 04_物品与UI道具 交付的成品 PNG 导入为 Sprite，并生成
    /// <see cref="ItemArtLibrary"/>（全量 id → Sprite 引用）。
    ///
    /// 目录约定（与美术交付的 01_成品 一一对应）：
    /// <code>
    /// Art/Items/            item_*.png / popup_*.png / hand_candle.png / journal_book.png   (512 透明道具)
    /// Art/Items/Icons/      ui_icon_*.png                                                    (128 物品栏图标)
    /// Art/UI/               ui_*.png / btn_*.png / cursor_hand.png                          (UI 件与按钮)
    /// </code>
    /// 总览图、批次合成图、实测对比图属于交付台账，不进工程；
    /// 顶层 ui_icon_incense_* 与 icons128 版逐字节相同，只保留 icons128 一份。
    ///
    /// 导入参数与 <see cref="SceneArtImporter"/> 保持一致（Single / PPU100 / Clamp / Bilinear /
    /// max2048 / 压缩 HQ / 关 mipmap），道具与 UI 额外开启 alphaIsTransparency。
    /// </summary>
    public static class ItemArtImporter
    {
        public const string ItemsRoot = "Assets/_Project/Art/Items";
        public const string UiRoot = "Assets/_Project/Art/UI";
        public const string LibraryPath = "Assets/_Project/Art/ItemArtLibrary.asset";

        /// <summary>ui_slot_frame 是 128×128 九宫格，按美术文档 border = 32。</summary>
        private const string SlotFrameId = "ui_slot_frame";
        private const float SlotFrameBorder = 32f;

        [MenuItem("PaperCoffin/Art/Import Item & UI Art", priority = 21)]
        public static void ImportAll()
        {
            if (!Directory.Exists(ItemsRoot) || !Directory.Exists(UiRoot))
            {
                Debug.LogError("[ItemArt] 缺少目录：" + ItemsRoot + " 或 " + UiRoot);
                return;
            }

            // 新增 PNG 先让 Unity 生成 .meta，再统一改导入设置。
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var files = CollectPngs();
            var configured = 0;

            foreach (var path in files)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    Debug.LogWarning("[ItemArt] 无法取得 TextureImporter：" + path);
                    continue;
                }

                var changed = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    changed = true;
                }

                if (importer.spriteImportMode != SpriteImportMode.Single)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                    changed = true;
                }

                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    changed = true;
                }

                // 道具 / UI 都是透明底，必须开 alphaIsTransparency（场景底图不需要）。
                if (!importer.alphaIsTransparency)
                {
                    importer.alphaIsTransparency = true;
                    changed = true;
                }

                if (importer.filterMode != FilterMode.Bilinear)
                {
                    importer.filterMode = FilterMode.Bilinear;
                    changed = true;
                }

                if (importer.wrapMode != TextureWrapMode.Clamp)
                {
                    importer.wrapMode = TextureWrapMode.Clamp;
                    changed = true;
                }

                if (importer.maxTextureSize < 2048)
                {
                    importer.maxTextureSize = 2048;
                    changed = true;
                }

                if (importer.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    changed = true;
                }

                if (!Mathf.Approximately(importer.spritePixelsPerUnit, 100f))
                {
                    importer.spritePixelsPerUnit = 100f;
                    changed = true;
                }

                var id = Path.GetFileNameWithoutExtension(path);
                var border = id == SlotFrameId
                    ? new Vector4(SlotFrameBorder, SlotFrameBorder, SlotFrameBorder, SlotFrameBorder)
                    : Vector4.zero;
                if (importer.spriteBorder != border)
                {
                    importer.spriteBorder = border;
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                    configured++;
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var entries = BuildLibrary(files);

            Debug.Log("[ItemArt] 导入完成：配置 " + configured + " / " + files.Count
                      + " 张 Sprite，素材库 " + entries + " 条 -> " + LibraryPath);
        }

        /// <summary>Items（含 Icons 子目录）+ UI 下全部 PNG，按路径排序保证幂等。</summary>
        private static List<string> CollectPngs()
        {
            var set = new HashSet<string>();
            foreach (var root in new[] { ItemsRoot, UiRoot })
            {
                foreach (var file in Directory.GetFiles(root, "*.png", SearchOption.AllDirectories))
                {
                    set.Add(file.Replace('\\', '/'));
                }
            }

            var list = new List<string>(set);
            list.Sort(System.StringComparer.Ordinal);
            return list;
        }

        private static int BuildLibrary(List<string> files)
        {
            var library = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<ItemArtLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            var entries = new List<ItemArtLibrary.Entry>();
            var seen = new HashSet<string>();

            foreach (var path in files)
            {
                var id = Path.GetFileNameWithoutExtension(path);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Debug.LogWarning("[ItemArt] 没有取到 Sprite（文件可能损坏）：" + path);
                    continue;
                }

                if (!seen.Add(id))
                {
                    Debug.LogWarning("[ItemArt] 素材 id 重复，已保留第一份：" + id + " @ " + path);
                    continue;
                }

                entries.Add(new ItemArtLibrary.Entry { id = id, sprite = sprite });
            }

            entries.Sort((a, b) => System.StringComparer.Ordinal.Compare(a.id, b.id));
            library.SetEntries(entries.ToArray());
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return entries.Count;
        }
    }
}
