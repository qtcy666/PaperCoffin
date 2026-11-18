using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 运行时中文字体自举：修复 Tab 快速返回 / H 帮助等运行时面板出现方框、乱码。
    ///
    /// 根因：GameplayPolish 这类组件在运行时 <c>new GameObject(typeof(TextMeshProUGUI))</c>，
    /// 没有显式指定 font，于是取 TMP Settings 的默认字体 LiberationSans SDF（不含中文字形），
    /// 中文全部渲染成方框。场景里由 MansionBuilder 显式注入 PaperCoffinSC SDF 的文本不受影响，
    /// 所以只有「运行时动态创建」的面板会乱码。
    ///
    /// 处理：BeforeSceneLoad 把 TMP 默认字体切成可渲染中文的字体资产，并把原默认字体保留为
    /// fallback（英文/符号不退化）；AfterSceneLoad 再修一遍已存在但字体失效的文本。
    /// 若工程内 PaperCoffinSC SDF 因字体源文件缺失而不可用（字体二进制按 .gitignore 不随仓库分发），
    /// 则退回系统字体族动态创建的 TMP 字体资产，保证任何克隆都能正常显示中文。
    ///
    /// 只改字体引用，不改任何文本字符串，原有信息完整保留。
    /// </summary>
    public static class ChineseFontBootstrap
    {
        private const string ProjectFontAssetName = "PaperCoffinSC SDF";

        /// <summary>系统兜底字体族（按优先级）。全部无需工程内字体文件。</summary>
        private static readonly string[] SystemFamilies =
        {
            "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Noto Sans SC"
        };

        /// <summary>验证用探针字符：覆盖界面里最常见的中文。</summary>
        private static readonly char[] ProbeCharacters = { '中', '文', '灵' };

        private static TMP_FontAsset cached;

        /// <summary>解析到的可渲染中文的字体资产；全部策略失败时为 null。</summary>
        public static TMP_FontAsset ChineseFont
        {
            get { return cached != null ? cached : (cached = Resolve()); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BootstrapBeforeScene()
        {
            Apply();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapAfterScene()
        {
            Apply();
            RepairExistingTexts();
        }

        /// <summary>把解析出的中文字体设为 TMP 默认，并保留原默认字体作 fallback。</summary>
        private static void Apply()
        {
            var font = ChineseFont;
            if (font == null || TMP_Settings.instance == null)
            {
                return;
            }

            if (ReferenceEquals(TMP_Settings.defaultFontAsset, font))
            {
                return;
            }

            var previous = TMP_Settings.defaultFontAsset;
            TMP_Settings.defaultFontAsset = font;

            var fallbacks = TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>();
            if (previous != null && !ReferenceEquals(previous, font) && !fallbacks.Contains(previous))
            {
                fallbacks.Add(previous);
            }

            TMP_Settings.fallbackFontAssets = fallbacks;
        }

        /// <summary>场景里已存在的文本若挂着无法渲染中文的字体，直接换成中文字体。</summary>
        private static void RepairExistingTexts()
        {
            var font = ChineseFont;
            if (font == null)
            {
                return;
            }

            TMP_Text[] texts;
            try
            {
                texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PaperCoffin] 中文字体巡检跳过：" + e.Message);
                return;
            }

            for (var i = 0; i < texts.Length; i++)
            {
                var text = texts[i];
                if (text == null)
                {
                    continue;
                }

                var current = text.font;
                if (current == null || ReferenceEquals(current, font) || CanRenderChinese(current))
                {
                    continue;
                }

                text.font = font;
            }
        }

        private static TMP_FontAsset Resolve()
        {
            // ① 项目自带的中文字体资产（场景已引用，通常随场景一起加载）。
            TMP_FontAsset fallbackCandidate = null;
            TMP_FontAsset[] assets;
            try
            {
                assets = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PaperCoffin] 中文字体枚举失败：" + e.Message);
                assets = Array.Empty<TMP_FontAsset>();
            }

            for (var i = 0; i < assets.Length; i++)
            {
                var asset = assets[i];
                if (asset == null || !CanRenderChinese(asset))
                {
                    continue;
                }

                if (asset.name.IndexOf(ProjectFontAssetName, StringComparison.Ordinal) >= 0)
                {
                    return asset;
                }

                if (fallbackCandidate == null)
                {
                    fallbackCandidate = asset;
                }
            }

            if (fallbackCandidate != null)
            {
                return fallbackCandidate;
            }

            // ② 工程字体源文件缺失时，用系统字体族动态创建（DynamicOS，不依赖仓库二进制）。
            for (var i = 0; i < SystemFamilies.Length; i++)
            {
                TMP_FontAsset created = null;
                try
                {
                    created = TMP_FontAsset.CreateFontAsset(SystemFamilies[i], "Regular", 90);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[PaperCoffin] 系统字体 " + SystemFamilies[i] + " 不可用：" + e.Message);
                }

                if (created == null)
                {
                    continue;
                }

                if (CanRenderChinese(created))
                {
                    Debug.Log("[PaperCoffin] 中文字体使用系统字体族：" + SystemFamilies[i]);
                    return created;
                }

                UnityEngine.Object.Destroy(created);
            }

            Debug.LogWarning("[PaperCoffin] 未能解析到可渲染中文的 TMP 字体，界面可能显示方框。");
            return null;
        }

        /// <summary>Dynamic 模式下 tryAddCharacter=true 会实时把字形加入图集，正好用来验活。</summary>
        private static bool CanRenderChinese(TMP_FontAsset asset)
        {
            if (asset == null)
            {
                return false;
            }

            for (var i = 0; i < ProbeCharacters.Length; i++)
            {
                bool has;
                try
                {
                    has = asset.HasCharacter(ProbeCharacters[i], false, true);
                }
                catch (Exception)
                {
                    return false;
                }

                if (!has)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
