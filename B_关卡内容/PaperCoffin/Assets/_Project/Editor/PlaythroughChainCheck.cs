using System.Collections.Generic;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 通关链校验的编辑器入口：把磁盘上的 <c>MansionLayout</c> 与 <c>RoomViewArt</c> 喂给
    /// <see cref="PlaythroughChainAudit"/>，在菜单与流水线里都能跑。
    ///
    /// 校验逻辑本身放在运行时程序集（纯函数、无 UnityEditor 依赖），
    /// 这样 PlayMode 测试能直接断言"当前数据能通关"，而不必启动一个编辑器脚本。
    /// </summary>
    public static class PlaythroughChainCheck
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";

        [MenuItem("Paper Coffin/MMVP/通关链校验")]
        public static void RunFromMenu()
        {
            var report = Validate();
            if (report.Ok)
            {
                Debug.Log("[ChainAudit]\n" + report.ToText());
            }
            else
            {
                Debug.LogError("[ChainAudit]\n" + report.ToText());
            }
        }

        /// <summary>读取当前工程数据并校验。不修改任何资产。</summary>
        public static AuditReport Validate()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            var pages = LoadPageAssets();
            var ritual = new List<string>(RitualInteractable.RequiredItemIds);
            return PlaythroughChainAudit.Run(layout, pages, ritual);
        }

        /// <summary>
        /// 载入全部 RoomViewArt。按资产路径排序：FindAssets 的顺序不保证，
        /// 不排序会导致同一份数据两次校验的报告顺序不同，做基线对比时很烦。
        /// </summary>
        public static List<RoomViewArt> LoadPageAssets()
        {
            var result = new List<RoomViewArt>();
            var guids = AssetDatabase.FindAssets("t:RoomViewArt");
            var paths = new List<string>(guids.Length);

            for (var i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!string.IsNullOrEmpty(path))
                {
                    paths.Add(path);
                }
            }

            paths.Sort(System.StringComparer.Ordinal);

            for (var i = 0; i < paths.Count; i++)
            {
                var asset = AssetDatabase.LoadAssetAtPath<RoomViewArt>(paths[i]);
                if (asset != null)
                {
                    result.Add(asset);
                }
            }

            return result;
        }
    }
}
