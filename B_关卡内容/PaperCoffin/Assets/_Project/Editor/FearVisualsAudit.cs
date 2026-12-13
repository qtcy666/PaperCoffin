using System;
using System.Reflection;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// EditMode 自检：对峙黑白雪花、天平黑白跳脸素材、天井南向血色变式接线。
    /// 批处理：-executeMethod PaperCoffin.Editor.FearVisualsAudit.RunAll
    /// </summary>
    public static class FearVisualsAudit
    {
        private const string LibraryPath = "Assets/_Project/Art/SceneArt/SceneArtLibrary.asset";

        [MenuItem("Paper Coffin/恐惧/校验黑白画面与天井变式")]
        public static void RunAll()
        {
            // ① 对峙阶段：恐惧驱动的雪花 / 隧道层 / 后处理钩子都在。
            var directorType = typeof(Ghost3DConfrontationDirector);
            foreach (var name in new[] { "stressDirector", "fearTunnelLayer", "staticLayer", "fearColorAdjust", "fearGrain", "fearVignette" })
            {
                if (directorType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) == null)
                {
                    throw new Exception("Ghost3DConfrontationDirector 缺少字段 " + name);
                }
            }
            if (directorType.GetMethod("UpdateFearVisuals", BindingFlags.NonPublic | BindingFlags.Instance) == null)
            {
                throw new Exception("找不到 UpdateFearVisuals");
            }

            // ①-b 雪花衰减口径：40%/10% 再淡 70% → 12% 效果 / 3% 不透明度。
            if (Math.Abs(FearNoiseTuning.EffectScale - 0.12f) > 0.0001f
                || Math.Abs(FearNoiseTuning.Alpha - 0.03f) > 0.0001f)
            {
                throw new Exception("雪花衰减口径不对：应为 0.12 效果 / 0.03 不透明度");
            }

            // ② 天平跳脸：黑白抖动图 + 电视雪花纹理都能从 Resources 加载。
            var bw = Resources.Load<Sprite>("Jumpscare_BW_PaperMask");
            if (bw == null) throw new Exception("Resources/Jumpscare_BW_PaperMask 加载失败");
            var noise = Resources.Load<Texture2D>("TVNoise_Overlay");
            if (noise == null) throw new Exception("Resources/TVNoise_Overlay 加载失败");
            if (typeof(ScalePanel).GetField("scareNoise", BindingFlags.NonPublic | BindingFlags.Instance) == null)
            {
                throw new Exception("ScalePanel 缺少 scareNoise 接线");
            }

            // ③ 天井：北 / 南两个视角都要能解析到血红变式。
            var library = AssetDatabase.LoadAssetAtPath<SceneArtLibrary>(LibraryPath);
            if (library == null) throw new Exception("找不到 " + LibraryPath);
            var entry = library.Find("skywell");
            if (entry == null || entry.northAlt == null || entry.southAlt == null)
            {
                throw new Exception("天井插画库缺少 northAlt / southAlt");
            }
            if (library.Resolve("skywell", true, "blood") != entry.northAlt)
            {
                throw new Exception("天井北向高压没有切到血月图");
            }
            if (library.Resolve("skywell", false, "blood") != entry.southAlt)
            {
                throw new Exception("天井南向高压没有切到血月图");
            }
            if (library.Resolve("skywell", false, null) != entry.south)
            {
                throw new Exception("天井南向常态图被破坏");
            }

            var backdrop = new GameObject("AuditBackdrop").AddComponent<RoomArtBackdrop>();
            var threshold = backdrop.GetType().GetField("bloodThreshold", BindingFlags.NonPublic | BindingFlags.Instance);
            if (threshold == null) throw new Exception("RoomArtBackdrop 缺少 bloodThreshold");
            var bloodThreshold = (float)threshold.GetValue(backdrop);
            if (bloodThreshold < 0.5f || bloodThreshold > 0.9f)
            {
                throw new Exception("血天井切换阈值不合理：" + bloodThreshold);
            }
            UnityEngine.Object.DestroyImmediate(backdrop.gameObject);

            // ④ 蜡烛：item_candle_lit 素材蜡身 + 50% 的径向颜色渐变烛光（非平铺）。
            var libraryItems = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(
                "Assets/_Project/Art/ItemArtLibrary.asset");
            if (libraryItems == null || libraryItems.Find("item_candle_lit") == null)
            {
                throw new Exception("ItemArtLibrary 缺少 item_candle_lit 素材图");
            }
            var opacity = directorType.GetField("CandleGlowOpacity",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (opacity == null || Math.Abs((float)opacity.GetRawConstantValue() - 0.5f) > 0.0001f)
            {
                throw new Exception("烛光不透明度应为 0.5");
            }
            foreach (var method in new[] { "ResolveCandleBodySprite", "MakeGradientQuad" })
            {
                if (directorType.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static) == null)
                {
                    throw new Exception("找不到蜡烛 " + method);
                }
            }
            var glow = ProceduralTextures.RadialCandleGlow(64);
            var glowTex = glow.texture;
            var core = glowTex.GetPixel(32, 32);
            var edge = glowTex.GetPixel(0, 0);
            var band = glowTex.GetPixel(48, 32);
            if (core.a < 0.9f || edge.a > 0.02f || Math.Abs(core.a - edge.a) < 0.5f)
            {
                throw new Exception("烛光必须是径向 alpha 渐变，不能用平铺纯色");
            }
            if (Math.Abs(core.r - band.r) + Math.Abs(core.g - band.g) + Math.Abs(core.b - band.b) < 0.1f)
            {
                throw new Exception("烛光缺少颜色渐变");
            }
            ProceduralTextures.DestroySprite(glow);

            Debug.Log("FEAR_VISUALS_AUDIT=OK bw=" + bw.rect.width + "x" + bw.rect.height +
                      " noise=" + noise.width + "x" + noise.height +
                      " skywellBloodThreshold=" + bloodThreshold.ToString("F2") +
                      " southAlt=" + entry.southAlt.name +
                      " noiseEffect=" + FearNoiseTuning.EffectScale.ToString("F2") +
                      " noiseAlpha=" + FearNoiseTuning.Alpha.ToString("F2") +
                      " candleSprite=item_candle_lit candleGlow=gradient@0.50");
        }
    }
}
