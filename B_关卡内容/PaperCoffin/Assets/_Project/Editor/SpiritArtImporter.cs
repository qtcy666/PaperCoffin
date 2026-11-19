using System.IO;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 纸灵素材导入（组员第 4 批「纸灵形象定稿」，已获授权）：
    /// 8 张缝线组合脸（base / open_1 / open_2 / open_3 / open_12 / open_13 / open_23 / open_123）、
    /// face_1（全崩开）、face_2（血泪）、jumpscare（跳脸）、silhouette（剪影）。
    ///
    /// 口径：对峙界面全屏使用，最大边 2048（原图 1920×1080 / 1024×1536，全部原尺寸保留）；
    /// 除 silhouette 外均为不透明 RGB，关 alphaIsTransparency 避免边缘渗色。
    /// </summary>
    public static class SpiritArtImporter
    {
        private const string ArtRoot = "Assets/_Project/Art/Spirit";

        [MenuItem("PaperCoffin/Art/Import Spirit Art", priority = 21)]
        public static void ImportAll()
        {
            if (!Directory.Exists(ArtRoot))
            {
                Debug.LogError("[SpiritArt] 找不到目录：" + ArtRoot);
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var pngs = Directory.GetFiles(ArtRoot, "*.png", SearchOption.TopDirectoryOnly);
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
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; changed = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }

                var isAlpha = path.Contains("silhouette");
                if (importer.alphaIsTransparency != isAlpha) { importer.alphaIsTransparency = isAlpha; changed = true; }

                if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; changed = true; }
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

            // 8 张缝线组合是 StandoffPanel 换脸的必需素材，缺一张换脸链路就断，
            // 这里在流水线日志里显式报错（batchmode 可扫描）。
            var required = new[]
            {
                "paper_spirit_face_0_base", "paper_spirit_face_0_open_1", "paper_spirit_face_0_open_2",
                "paper_spirit_face_0_open_12", "paper_spirit_face_0_open_3", "paper_spirit_face_0_open_13",
                "paper_spirit_face_0_open_23", "paper_spirit_face_0_open_123",
            };
            foreach (var name in required)
            {
                if (AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + "/" + name + ".png") == null)
                {
                    Debug.LogError("[SpiritArt] 缺少必需素材：" + name + ".png");
                }
            }

            Debug.Log("[SpiritArt] 导入完成：配置 " + configured + " 张，共 " + pngs.Length + " 张 PNG");
        }

        /// <summary>与 SceneArtImporter 同款：Standalone 强制 BC7，避免暗色大面积 DXT1 色带。</summary>
        private static bool ConfigureStandaloneQuality(TextureImporter importer)
        {
            var settings = importer.GetPlatformTextureSettings("Standalone");
            var needsUpdate = !settings.overridden
                              || settings.format != TextureImporterFormat.BC7
                              || settings.maxTextureSize < 2048
                              || settings.crunchedCompression;

            if (!needsUpdate)
            {
                return false;
            }

            settings.overridden = true;
            settings.maxTextureSize = 2048;
            settings.format = TextureImporterFormat.BC7;
            settings.textureCompression = TextureImporterCompression.CompressedHQ;
            settings.crunchedCompression = false;
            settings.compressionQuality = 100;
            importer.SetPlatformTextureSettings(settings);
            return true;
        }
    }
}
