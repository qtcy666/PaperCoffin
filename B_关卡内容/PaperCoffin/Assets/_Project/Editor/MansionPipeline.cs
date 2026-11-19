using System.Text;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 一键重建流水线：数据（Seeder）→ 场景终稿导入 → 道具/UI 素材导入（ItemArtImporter）
    /// → 占位美术与字体烘焙（ArtFactory）→ 画面数据（RoomViewArt：终稿 UV + 程序化占位插画）
    /// → 场景（Builder）→ 正式素材绑定界面（ItemArtBinder）。
    /// 菜单手动执行与 batchmode -executeMethod 共用此入口，保证两条路径产物一致。
    /// </summary>
    public static class MansionPipeline
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";
        private const string SceneArtLibraryPath = "Assets/_Project/Art/SceneArt/SceneArtLibrary.asset";

        [MenuItem("Paper Coffin/MMVP/一键重建数据与场景")]
        public static void RunAll()
        {
            Debug.Log("[MansionPipeline] 1/10 MansionDataSeeder.Run");
            MansionDataSeeder.Run();

            Debug.Log("[MansionPipeline] 2/10 SceneArtImporter.ImportAll");
            SceneArtImporter.ImportAll();

            Debug.Log("[MansionPipeline] 3/10 ItemArtImporter.ImportAll");
            ItemArtImporter.ImportAll();

            Debug.Log("[MansionPipeline] 4/10 SpiritArtImporter.ImportAll");
            SpiritArtImporter.ImportAll();

            Debug.Log("[MansionPipeline] 5/10 PlaceholderArtFactory.Run");
            PlaceholderArtFactory.Run();

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[MansionPipeline] 6/10 RoomViewArtFactory.Run");
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            var artLibrary = AssetDatabase.LoadAssetAtPath<SceneArtLibrary>(SceneArtLibraryPath);
            var log = new StringBuilder();
            RoomViewArtFactory.Run(layout, artLibrary, log);
            Debug.Log("[RoomViewArtFactory]\n" + log);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[MansionPipeline] 7/10 MansionBuilder.Rebuild");
            MansionBuilder.Rebuild();

            Debug.Log("[MansionPipeline] 8/10 ItemArtBinder.ApplyToScene");
            ItemArtBinder.ApplyToScene();

            // 热点叠图配置（美术可改的 JSON）：只校验不覆盖，避免把美术手调的坐标冲掉。
            Debug.Log("[MansionPipeline] 9/10 HotspotOverlayConfig.Validate");
            var overlay = HotspotOverlayConfig.Validate();
            if (overlay.ok)
            {
                Debug.Log("[HotspotOverlay] " + overlay.summary);
            }
            else
            {
                Debug.LogWarning("[HotspotOverlay] " + overlay.summary);
            }

            // 通关链校验（数据层）：房间可达、道具供需、热区完整性。只读，不改任何资产。
            Debug.Log("[MansionPipeline] 10/10 PlaythroughChainCheck.Validate");
            var chain = PlaythroughChainCheck.Validate();
            if (chain.Ok)
            {
                Debug.Log("[ChainAudit] " + chain.ToText());
            }
            else
            {
                // 不中断流水线：产物已经生成，校验结果留给人与 CI 判定；
                // 用 Error 级日志保证 batchmode 日志扫描（error CS 之外）也能看见。
                Debug.LogError("[ChainAudit] " + chain.ToText());
            }

            Debug.Log("[MansionPipeline] 完成。");
        }
    }
}
