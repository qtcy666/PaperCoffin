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
            Debug.Log("[MansionPipeline] 1/7 MansionDataSeeder.Run");
            MansionDataSeeder.Run();

            Debug.Log("[MansionPipeline] 2/7 SceneArtImporter.ImportAll");
            SceneArtImporter.ImportAll();

            Debug.Log("[MansionPipeline] 3/7 ItemArtImporter.ImportAll");
            ItemArtImporter.ImportAll();

            Debug.Log("[MansionPipeline] 4/7 PlaceholderArtFactory.Run");
            PlaceholderArtFactory.Run();

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[MansionPipeline] 5/7 RoomViewArtFactory.Run");
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            var artLibrary = AssetDatabase.LoadAssetAtPath<SceneArtLibrary>(SceneArtLibraryPath);
            var log = new StringBuilder();
            RoomViewArtFactory.Run(layout, artLibrary, log);
            Debug.Log("[RoomViewArtFactory]\n" + log);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[MansionPipeline] 6/7 MansionBuilder.Rebuild");
            MansionBuilder.Rebuild();

            Debug.Log("[MansionPipeline] 7/7 ItemArtBinder.ApplyToScene");
            ItemArtBinder.ApplyToScene();

            Debug.Log("[MansionPipeline] 完成。");
        }
    }
}
