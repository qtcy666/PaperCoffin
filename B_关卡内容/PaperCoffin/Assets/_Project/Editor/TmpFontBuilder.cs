using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// Phase 0 前置：把占位中文字体转成 TextMesh Pro 的 Dynamic Font Asset。
    ///
    /// 为什么要它：界面 A/B/C/D、场景区域名标签、门与钥匙提示全部需要渲染中文，
    /// 而 TMP 不能直接使用 ttf/ttc，必须先转成 TMP Font Asset。
    ///
    /// 典型调用（Unity 批处理）：
    ///   Unity.exe -batchmode -nographics -projectPath 工程路径
    ///             -executeMethod PaperCoffin.Editor.TmpFontBuilder.Run -quit -logFile 日志路径
    ///
    /// 结果同时写入 Unity 日志与本文件的 ReportFilePath，关键行格式为：
    ///   TMPFONT_RESULT=OK|FAIL
    ///   TMPFONT_SOURCE=实际使用的字体来源
    ///   TMPFONT_OUTPUT=产物资源路径
    ///
    /// 说明：本阶段使用系统自带字体做占位，字体源文件不随交付分发（见 .gitignore）；
    /// 正式交付前应替换为可分发字体（Noto Sans SC / 思源黑体，OFL 许可），
    /// 替换时只需重新生成本资源，引用它的 prefab 不需要改动。
    /// </summary>
    public static class TmpFontBuilder
    {
        const string FontFolderAssetPath = "Assets/_Project/Art/Fonts";
        const string OutputAssetPath = "Assets/_Project/Art/Fonts/PaperCoffinSC SDF.asset";
        const string OutputAssetName = "PaperCoffinSC SDF";
        const string TmpSettingsAssetPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        static readonly string ReportFilePath =
            Path.Combine(Application.dataPath, "../.reports/tmpfont_result.txt");

        // 与 TMP 官方「Create / TextMeshPro / Font Asset / SDF」菜单保持一致的默认参数
        const int SamplingPointSize = 90;
        const int AtlasPadding = 9;
        const int AtlasSize = 1024;

        /// <summary>占位字体候选（按优先级）。msyh.ttc 是首选，simhei.ttf 兜底。</summary>
        static readonly string[] SourceFileNameCandidates = { "msyh.ttc", "simhei.ttf" };

        /// <summary>系统字体族候选（最后兜底，走 TMP 的 DynamicOS 模式）。</summary>
        static readonly string[] SystemFamilyCandidates = { "Microsoft YaHei", "SimHei", "Noto Sans SC" };

        /// <summary>骨架期必须能渲染的探针字符：压（压力）、灵（守灵）、中（中堂）。</summary>
        static readonly char[] ProbeCharacters = { '压', '灵', '中' };

        /// <summary>批处理入口。不抛异常，失败信息写入报告文件。</summary>
        public static void Run()
        {
            var log = new List<string>();
            var ok = false;
            var usedSource = "(无)";

            try
            {
                Log(log, "==== TmpFontBuilder 开始 ====");
                Log(log, "工程根目录：" + ProjectRoot);

                // 前置：TMP Essential Resources，提供 TMP 的 Shader 与默认设置
                if (!File.Exists(TmpSettingsAssetPath))
                    Log(log, "[前置警告] 未找到 " + TmpSettingsAssetPath + "，字体资源的 Shader/材质可能不完整。");
                else
                    Log(log, "[前置] TMP Essential Resources 已就位。");

                // 幂等：先清除上次产物，保证重复执行结果一致
                if (AssetDatabase.LoadMainAssetAtPath(OutputAssetPath) != null)
                {
                    AssetDatabase.DeleteAsset(OutputAssetPath);
                    Log(log, "[清理] 已删除既有产物：" + OutputAssetPath);
                }

                // 三种策略依次尝试，先成功后返回
                var fontAsset = TryCreateFromImportedFont(log, out usedSource);
                if (fontAsset == null)
                    fontAsset = TryCreateFromRawFontFile(log, out usedSource);
                if (fontAsset == null)
                    fontAsset = TryCreateFromSystemFamily(log, out usedSource);

                if (fontAsset == null)
                {
                    Log(log, "[结果] 三种策略全部失败，未能生成字体资源。");
                }
                else
                {
                    fontAsset.name = OutputAssetName;
                    Log(log, "[生成] 来源 = " + usedSource);
                    Log(log, "[生成] 填充模式 = " + fontAsset.atlasPopulationMode
                        + "，图集 = " + fontAsset.atlasWidth + "x" + fontAsset.atlasHeight
                        + "，多图集 = " + fontAsset.isMultiAtlasTexturesEnabled);

                    var shaderName = fontAsset.material != null && fontAsset.material.shader != null
                        ? fontAsset.material.shader.name
                        : "(空)";
                    Log(log, "[生成] 材质 Shader = " + shaderName);

                    if (SaveAndReimport(fontAsset, log))
                        ok = VerifyProbes(log);
                }
            }
            catch (Exception e)
            {
                Log(log, "[异常] " + e);
            }

            Finish(log, ok, usedSource);
        }

        /// <summary>策略 1：使用项目内已被 Unity 导入为 Font 资源的字体文件。</summary>
        static TMP_FontAsset TryCreateFromImportedFont(List<string> log, out string usedSource)
        {
            usedSource = "(无)";

            foreach (var fileName in SourceFileNameCandidates)
            {
                var assetPath = FontFolderAssetPath + "/" + fileName;
                var font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                if (font == null)
                {
                    Log(log, "[S1] 跳过（未识别为 Font 资源，.ttc 可能不受字体导入器支持）：" + assetPath);
                    continue;
                }

                var fontAsset = TMP_FontAsset.CreateFontAsset(
                    font, SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA,
                    AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);

                if (fontAsset != null)
                {
                    usedSource = "项目内 Font 资源：" + assetPath;
                    return fontAsset;
                }

                Log(log, "[S1] 生成失败（可能未勾选 Include Font Data）：" + assetPath);
            }

            return null;
        }

        /// <summary>
        /// 策略 2：让 FontEngine 直接读取原始字体文件（FreeType 原生支持 .ttc）。
        /// 先试工程相对路径以便产物可移植，失败再退回绝对路径。
        /// </summary>
        static TMP_FontAsset TryCreateFromRawFontFile(List<string> log, out string usedSource)
        {
            usedSource = "(无)";

            foreach (var fileName in SourceFileNameCandidates)
            {
                var relativePath = FontFolderAssetPath + "/" + fileName;
                var absolutePath = Path.Combine(ProjectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

                if (!File.Exists(absolutePath))
                {
                    Log(log, "[S2] 跳过（文件不存在）：" + absolutePath);
                    continue;
                }

                var variants = new[] { relativePath, absolutePath };
                foreach (var path in variants)
                {
                    var fontAsset = TMP_FontAsset.CreateFontAsset(
                        path, 0, SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize);

                    if (fontAsset != null)
                    {
                        var pathKind = path == relativePath ? "工程相对路径" : "绝对路径";
                        usedSource = "原始字体文件（" + pathKind + "）：" + path;
                        return fontAsset;
                    }

                    Log(log, "[S2] FontEngine 无法加载：" + path);
                }
            }

            return null;
        }

        /// <summary>策略 3：交给 TMP 按系统字体族名查找（DynamicOS 模式），无需工程内字体文件。</summary>
        static TMP_FontAsset TryCreateFromSystemFamily(List<string> log, out string usedSource)
        {
            usedSource = "(无)";

            foreach (var family in SystemFamilyCandidates)
            {
                var fontAsset = TMP_FontAsset.CreateFontAsset(family, "Regular", SamplingPointSize);
                if (fontAsset != null)
                {
                    usedSource = "系统字体族（DynamicOS）：" + family;
                    return fontAsset;
                }

                Log(log, "[S3] 系统字体族不可用：" + family);
            }

            return null;
        }

        /// <summary>
        /// 把字体资源写入磁盘。图集贴图与材质必须作为子资源一起写入，
        /// 否则重新加载后 material / atlasTextures 的引用会丢失（照 TMP 官方创建菜单的做法）。
        /// </summary>
        static bool SaveAndReimport(TMP_FontAsset fontAsset, List<string> log)
        {
            var folder = Path.GetDirectoryName(OutputAssetPath).Replace('\\', '/');
            EnsureFolder(folder);

            AssetDatabase.CreateAsset(fontAsset, OutputAssetPath);

            var material = fontAsset.material;
            if (material == null)
            {
                Log(log, "[保存] 失败：字体资源未生成材质。");
                return false;
            }

            var textures = fontAsset.atlasTextures;
            if (textures == null || textures.Length == 0 || textures[0] == null)
            {
                Log(log, "[保存] 失败：字体资源未生成图集贴图。");
                return false;
            }

            textures[0].name = fontAsset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(textures[0], fontAsset);

            material.name = textures[0].name + " Material";
            AssetDatabase.AddObjectToAsset(material, fontAsset);

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Log(log, "[保存] 已写入 " + OutputAssetPath);
            return true;
        }

        /// <summary>重新加载产物并验证关键中文字符可渲染。</summary>
        static bool VerifyProbes(List<string> log)
        {
            var reloaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(OutputAssetPath);
            if (reloaded == null)
            {
                Log(log, "[验证] 失败：无法重新加载 " + OutputAssetPath);
                return false;
            }

            var atlasCount = reloaded.atlasTextures == null ? 0 : reloaded.atlasTextures.Length;
            var atlasSize = atlasCount > 0 && reloaded.atlasTextures[0] != null
                ? reloaded.atlasTextures[0].width + "x" + reloaded.atlasTextures[0].height
                : "(无)";

            Log(log, "[验证] 重新加载成功：名称 = " + reloaded.name
                + "，图集数 = " + atlasCount
                + "，图集尺寸 = " + atlasSize
                + "，填充模式 = " + reloaded.atlasPopulationMode);

            var allOk = true;
            foreach (var probe in ProbeCharacters)
            {
                // tryAddCharacter = true：Dynamic 模式下首次查询会把字形实时加入图集
                var hasChar = reloaded.HasCharacter(probe, false, true);
                if (!hasChar)
                    allOk = false;

                Log(log, "[验证] HasCharacter('" + probe + "') = " + hasChar);
            }

            if (allOk)
            {
                // 把动态加入的字形写回磁盘，避免首次运行时才生成
                EditorUtility.SetDirty(reloaded);
                AssetDatabase.SaveAssets();
                Log(log, "[验证] 三个探针字符全部可渲染。");
            }
            else
            {
                Log(log, "[验证] 存在无法渲染的探针字符，视为失败。");
            }

            return allOk;
        }

        static void EnsureFolder(string folderAssetPath)
        {
            if (string.IsNullOrEmpty(folderAssetPath) || AssetDatabase.IsValidFolder(folderAssetPath))
                return;

            var parent = Path.GetDirectoryName(folderAssetPath).Replace('\\', '/');
            var leaf = Path.GetFileName(folderAssetPath);

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static string ProjectRoot
        {
            get { return Path.GetDirectoryName(Application.dataPath); }
        }

        static void Log(List<string> log, string message)
        {
            log.Add(message);
            Debug.Log("[TmpFontBuilder] " + message);
        }

        static void Finish(List<string> log, bool ok, string usedSource)
        {
            Log(log, "TMPFONT_RESULT=" + (ok ? "OK" : "FAIL"));
            Log(log, "TMPFONT_SOURCE=" + usedSource);
            Log(log, "TMPFONT_OUTPUT=" + OutputAssetPath);
            Log(log, "==== TmpFontBuilder 结束 ====");

            try
            {
                var reportDir = Path.GetDirectoryName(ReportFilePath);
                if (!string.IsNullOrEmpty(reportDir) && !Directory.Exists(reportDir))
                    Directory.CreateDirectory(reportDir);

                File.WriteAllText(ReportFilePath, string.Join(Environment.NewLine, log.ToArray()) + Environment.NewLine, new UTF8Encoding(true));
            }
            catch (Exception e)
            {
                Debug.LogError("[TmpFontBuilder] 写报告文件失败：" + e.Message);
            }

            if (ok)
                Debug.Log("[TmpFontBuilder] 成功生成 " + OutputAssetPath);
            else
                Debug.LogError("[TmpFontBuilder] 未生成可用的中文字体资源，详情见 " + ReportFilePath);
        }
    }
}
