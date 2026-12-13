using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把美术交付的终稿插画导入为 Sprite，并生成 <see cref="PaperCoffin.Game.World.SceneArtLibrary"/>。
    ///
    /// 目录约定（由美术交付的 v2.8 七个区域决定）：
    /// <code>
    /// Art/SceneArt/
    ///   starting_bedroom/bedroom_n.png
    ///   main_hall/hall_n.png, hall_s.png
    ///   skywell/skywell_n.png, skywell_s.png, skywell_n_blood.png, skywell_s_blood.png
    ///   central_hall/hall_n.png, hall_s.png
    ///   study/study_n.png, study_s.png
    ///   ancestral_hall/ancestral_n.png, ancestral_s.png
    ///   central_corridor/central_n.png, central_e.png, central_s.png, central_w.png
    ///   south_corridor/south_n.png, south_s.png
    ///   corridor_main/corridor_n.png, corridor_n_tension.png
    /// </code>
    ///
    /// <c>corridor_main</c> 现在只服务剩余 3 条未单独出图的走廊；中央走廊和南走廊
    /// 使用各自目录下的多角度图，避免一张通用图硬套不同门位。
    /// </summary>
    public static class SceneArtImporter
    {
        private const string ArtRoot = "Assets/_Project/Art/SceneArt";
        private const string LibraryPath = ArtRoot + "/SceneArtLibrary.asset";

        /// <summary>美术目录名 -> 工程里的房间 id 列表。</summary>
        private static readonly Dictionary<string, string[]> RegionToRooms = new Dictionary<string, string[]>
        {
            { "starting_bedroom", new[] { "starting_bedroom" } },
            { "main_hall", new[] { "main_hall" } },
            { "skywell", new[] { "skywell" } },
            { "central_hall", new[] { "central_hall" } },
            { "study", new[] { "study" } },
            { "ancestral_hall", new[] { "ancestral_hall" } },
            { "central_corridor", new[] { "central_corridor" } },
            { "south_corridor", new[] { "south_corridor" } },
            {
                "corridor_main", new[]
                {
                    "north_corridor", "west_corridor_lower", "east_corridor_lower"
                }
            }
        };

        [MenuItem("PaperCoffin/Art/Import Scene Art", priority = 20)]
        public static void ImportAll()
        {
            if (!Directory.Exists(ArtRoot))
            {
                Debug.LogError("[SceneArt] 找不到目录：" + ArtRoot);
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var pngs = Directory.GetFiles(ArtRoot, "*.png", SearchOption.AllDirectories);
            var configured = 0;

            foreach (var file in pngs)
            {
                var path = file.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                var changed = false;
                if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
                if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = false; changed = true; }
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; changed = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
                // 4096：给后续 2K 出图留余量（原来 2048 会把 2560 宽的图直接砍半，全屏必然糊）。
                if (importer.maxTextureSize < 4096) { importer.maxTextureSize = 4096; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.CompressedHQ) { importer.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
                if (!Mathf.Approximately(importer.spritePixelsPerUnit, 100f)) { importer.spritePixelsPerUnit = 100f; changed = true; }
                if (ConfigureStandaloneQuality(importer)) { changed = true; }

                if (changed)
                {
                    importer.SaveAndReimport();
                    configured++;
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            BuildLibrary();
            Debug.Log("[SceneArt] 导入完成：配置 " + configured + " 张，共 " + pngs.Length + " 张 PNG");
        }

        /// <summary>
        /// Windows/Standalone 单独指定 BC7：默认的自动压缩在暗色插画上会挑 DXT1，
        /// 大面积暗部出现色带与「糊一层」的观感；BC7 同样是 1 字节/像素，体积不变、细节明显更实。
        /// </summary>
        private static bool ConfigureStandaloneQuality(TextureImporter importer)
        {
            var settings = importer.GetPlatformTextureSettings("Standalone");
            var needsUpdate = !settings.overridden
                              || settings.format != TextureImporterFormat.BC7
                              || settings.maxTextureSize < 4096
                              || settings.crunchedCompression;

            if (!needsUpdate)
            {
                return false;
            }

            settings.overridden = true;
            settings.maxTextureSize = 4096;
            settings.format = TextureImporterFormat.BC7;
            settings.textureCompression = TextureImporterCompression.CompressedHQ;
            settings.crunchedCompression = false;
            settings.compressionQuality = 100;
            importer.SetPlatformTextureSettings(settings);
            return true;
        }

        [MenuItem("Paper Coffin/Art/重建场景插画库")]
        public static void BuildLibrary()
        {
            var library = AssetDatabase.LoadAssetAtPath<PaperCoffin.Game.World.SceneArtLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<PaperCoffin.Game.World.SceneArtLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            var entries = new List<PaperCoffin.Game.World.SceneArtLibrary.Entry>();

            foreach (var pair in RegionToRooms)
            {
                var folder = ArtRoot + "/" + pair.Key;
                if (!Directory.Exists(folder))
                {
                    Debug.LogWarning("[SceneArt] 缺少区域目录：" + folder);
                    continue;
                }

                var north = LoadFirst(folder, "*_n.png");
                if (north == null)
                {
                    Debug.LogWarning("[SceneArt] 区域 " + pair.Key + " 没有 _n 插画");
                    continue;
                }

                var south = LoadFirst(folder, "*_s.png");
                var east = LoadFirst(folder, "*_e.png");
                var west = LoadFirst(folder, "*_w.png");
                var alt = LoadFirst(folder, "*_n_blood.png") ?? LoadFirst(folder, "*_n_tension.png");
                var altTag = LoadFirst(folder, "*_n_blood.png") != null ? "blood"
                    : LoadFirst(folder, "*_n_tension.png") != null ? "tension" : null;
                var southAlt = LoadFirst(folder, "*_s_blood.png") ?? LoadFirst(folder, "*_s_tension.png");
                var southAltTag = southAlt != null ? altTag : null;

                foreach (var roomId in pair.Value)
                {
                    entries.Add(new PaperCoffin.Game.World.SceneArtLibrary.Entry
                    {
                        roomId = roomId,
                        north = north,
                        south = south,
                        east = east,
                        west = west,
                        northAlt = alt,
                        northAltTag = altTag,
                        southAlt = southAlt,
                        southAltTag = southAltTag
                    });
                }
            }

            library.SetEntries(entries.ToArray());
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("[SceneArt] 插画库已生成：" + entries.Count + " 条映射 -> " + LibraryPath);
        }

        /// <summary>优先取非 _n_blood / _n_tension 的精确匹配。</summary>
        private static Sprite LoadFirst(string folder, string pattern)
        {
            var files = Directory.GetFiles(folder, pattern, SearchOption.TopDirectoryOnly);
            if (files.Length == 0)
            {
                return null;
            }

            if (files.Length > 1 && pattern == "*_n.png")
            {
                foreach (var f in files)
                {
                    var name = Path.GetFileNameWithoutExtension(f);
                    if (!name.EndsWith("_blood") && !name.EndsWith("_tension"))
                    {
                        return Load(f);
                    }
                }
            }

            return Load(files[0]);
        }

        private static Sprite Load(string absolutePath)
        {
            var path = absolutePath.Replace('\\', '/');
            var index = path.IndexOf("/Assets/", System.StringComparison.Ordinal);
            if (index >= 0)
            {
                path = path.Substring(index + 1);
            }
            else if (path.StartsWith("Assets/"))
            {
                // 已经是相对路径
            }
            else
            {
                index = path.IndexOf("Assets/", System.StringComparison.Ordinal);
                if (index >= 0) { path = path.Substring(index); }
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
