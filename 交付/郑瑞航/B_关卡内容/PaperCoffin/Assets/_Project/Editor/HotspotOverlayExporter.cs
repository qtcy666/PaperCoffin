using System.IO;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把 RoomViewArt 里的热点 UV 框画到对应插画上，导出到磁盘用于人工核对。
    /// 红框 = 门，绿框 = 道具 / 读物 / 香炉等。
    /// </summary>
    public static class HotspotOverlayExporter
    {
        private static readonly string OutDir =
            Path.Combine(Application.dataPath, "../.reports/overlay");

        [MenuItem("Paper Coffin/Debug/导出热点叠加图")]
        public static void Export()
        {
            var art = AssetDatabase.LoadAssetAtPath<RoomViewArt>(RoomViewArtFactory.AssetPath);
            if (art == null)
            {
                Debug.LogError("ROOMVIEWART_MISSING");
                return;
            }

            Directory.CreateDirectory(OutDir);
            var count = 0;

            for (var i = 0; i < art.Pages.Length; i++)
            {
                var page = art.Pages[i];
                if (page == null || page.sprite == null)
                {
                    continue;
                }

                var src = page.sprite.texture;
                if (src == null)
                {
                    continue;
                }

                const int W = 1280;
                const int H = 720;
                var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(src, rt);

                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);

                var pixels = tex.GetPixels32();
                for (var s = 0; s < page.spots.Length; s++)
                {
                    var spot = page.spots[s];
                    var color = string.Equals(spot.kind, "door", System.StringComparison.Ordinal)
                        ? new Color32(255, 70, 50, 255)
                        : new Color32(80, 255, 150, 255);
                    DrawRect(pixels, W, H, spot.uv, color);
                }

                tex.SetPixels32(pixels);
                tex.Apply();

                var path = Path.Combine(OutDir, page.roomId + "_" + page.facing + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                count++;
            }

            Debug.Log("HOTSPOT_OVERLAY_OK count=" + count + " dir=" + OutDir);
        }

        private static void DrawRect(Color32[] px, int w, int h, Rect uv, Color32 color)
        {
            var x0 = Mathf.Clamp(Mathf.RoundToInt(uv.x * w), 0, w - 1);
            var x1 = Mathf.Clamp(Mathf.RoundToInt((uv.x + uv.width) * w), 0, w - 1);
            var y0 = Mathf.Clamp(Mathf.RoundToInt(uv.y * h), 0, h - 1);
            var y1 = Mathf.Clamp(Mathf.RoundToInt((uv.y + uv.height) * h), 0, h - 1);
            const int thickness = 4;

            for (var x = x0; x <= x1; x++)
            {
                for (var t = 0; t < thickness; t++)
                {
                    Set(px, w, h, x, y0 + t, color);
                    Set(px, w, h, x, y1 - t, color);
                }
            }

            for (var y = y0; y <= y1; y++)
            {
                for (var t = 0; t < thickness; t++)
                {
                    Set(px, w, h, x0 + t, y, color);
                    Set(px, w, h, x1 - t, y, color);
                }
            }
        }

        private static void Set(Color32[] px, int w, int h, int x, int y, Color32 color)
        {
            if (x < 0 || x >= w || y < 0 || y >= h)
            {
                return;
            }

            px[y * w + x] = color;
        }
    }
}
