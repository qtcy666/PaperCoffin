using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 运行时生成占位贴图。
    ///
    /// 骨架期铁律：不产生任何 PNG 资源，渐变与暗角全部在内存里画出来。
    /// 美术到位后只需把挂载对象的 <c>Image.sprite</c> 换成正式图，
    /// 脚本本身不需要改（脚本只在 <c>Awake</c> 里补一张占位图）。
    /// </summary>
    public static class ProceduralTextures
    {
        /// <summary>1×N 竖向衰减：顶部不透明、底部全透明。用于压力氛围灯。</summary>
        public static Sprite VerticalFalloff(int height = 64)
        {
            var h = Mathf.Max(2, height);
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            for (var y = 0; y < h; y++)
            {
                var v = (float)y / (h - 1);
                var alpha = Mathf.Pow(v, 1.6f);
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, alpha));
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, 1f, h), new Vector2(0.5f, 1f), 100f);
        }

        /// <summary>径向暗角：中心透明、四周不透明。用于压力驱动的环境暗角。</summary>
        public static Sprite RadialVignette(int size = 128, float inner = 0.45f, float power = 1.8f)
        {
            var s = Mathf.Max(8, size);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var centre = (s - 1) * 0.5f;
            for (var y = 0; y < s; y++)
            {
                for (var x = 0; x < s; x++)
                {
                    var dx = (x - centre) / centre;
                    var dy = (y - centre) / centre;
                    var d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421356f; // 归一化到 0..1
                    var k = Mathf.Clamp01((d - inner) / Mathf.Max(0.0001f, 1f - inner));
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Pow(k, power)));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// 径向恐惧叠层：中心只保留一层很淡的红雾（≈7%），向外由暗红过渡到近黑。
        /// 2026-12-13：旧版中心完全透明，高恐惧时画面中央只剩烛光的暖黄，
        /// 玩家看到的是「中间发黄」而不是「屏幕发红」；现在中心也带红，边缘仍渗血。
        /// 纹理本身带颜色，外层 Image.color.a 控制强度，不破坏既有暗角 alpha 契约。
        /// </summary>
        public static Sprite RadialFearVignette(int size = 128, float inner = 0.32f, float power = 1.7f)
        {
            var s = Mathf.Max(8, size);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var centre = (s - 1) * 0.5f;
            for (var y = 0; y < s; y++)
            {
                for (var x = 0; x < s; x++)
                {
                    var dx = (x - centre) / centre;
                    var dy = (y - centre) / centre;
                    var d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421356f;
                    var k = Mathf.Clamp01((d - inner) / Mathf.Max(0.0001f, 1f - inner));
                    var a = Mathf.Lerp(0.07f, 1f, Mathf.Pow(k, Mathf.Max(0.1f, power)));
                    // 内圈暗红、外圈近黑，越靠边越黑，模拟隧道视野的充血边缘。
                    var col = Color.Lerp(new Color(0.58f, 0.02f, 0.02f, 1f),
                                         new Color(0.045f, 0.005f, 0.008f, 1f), k);
                    tex.SetPixel(x, y, new Color(col.r, col.g, col.b, a));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// 径向烛光渐变：中心暖白 → 中段琥珀 → 外缘暗红，alpha 由中心向外衰减到 0。
        /// 用来替掉「纯色平铺」的 1×1 Solid：纹理本身带颜色渐变，
        /// 外层 Image.color.a / Material 的 _Color.a 只控制整体不透明度（默认峰值 50%）。
        /// wrapMode=Clamp 且只铺一次（不做 textureScale 平铺），保证是光晕而不是花纹。
        /// </summary>
        public static Sprite RadialCandleGlow(int size = 128)
        {
            var s = Mathf.Max(8, size);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var core = new Color(1f, 0.88f, 0.60f, 1f);
            var mid = new Color(0.95f, 0.45f, 0.14f, 1f);
            var outer = new Color(0.42f, 0.07f, 0.02f, 1f);

            var centre = (s - 1) * 0.5f;
            for (var y = 0; y < s; y++)
            {
                for (var x = 0; x < s; x++)
                {
                    var dx = (x - centre) / centre;
                    var dy = (y - centre) / centre;
                    var d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    var col = d < 0.5f
                        ? Color.Lerp(core, mid, d * 2f)
                        : Color.Lerp(mid, outer, (d - 0.5f) * 2f);
                    var a = Mathf.Pow(1f - d, 1.8f);
                    tex.SetPixel(x, y, new Color(col.r, col.g, col.b, a));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>1×1 纯白。用于纯色块（雾、遮罩、按钮底）。</summary>
        public static Sprite Solid()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>占位圆块：不透明圆 + 透明四角。用于瞳眼与交互热区。</summary>
        public static Sprite Circle(int size = 64, float edgeSoftness = 1.5f)
        {
            var s = Mathf.Max(8, size);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var centre = (s - 1) * 0.5f;
            var radius = centre;
            for (var y = 0; y < s; y++)
            {
                for (var x = 0; x < s; x++)
                {
                    var dx = x - centre;
                    var dy = y - centre;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var alpha = Mathf.Clamp01((radius - d) / Mathf.Max(0.01f, edgeSoftness));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>安全销毁运行时贴图（Sprite 与其 Texture 都要还）。</summary>
        public static void DestroySprite(Sprite sprite)
        {
            if (sprite == null)
            {
                return;
            }

            var tex = sprite.texture;
            Object.Destroy(sprite);
            if (tex != null)
            {
                Object.Destroy(tex);
            }
        }
    }
}
