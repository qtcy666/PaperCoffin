using UnityEditor;
using UnityEngine;
using PaperCoffin.Dialogue.EditorTools;

namespace PaperCoffin.EditorTools
{
    /// <summary>
    /// 修复 Resources/Dialogue 下脚本引用丢失的对话资产：
    /// 删除旧 .asset → 由 DialogueCsvImporter 从 Assets/Dialogue/*.csv 重新生成。
    /// </summary>
    public static class MVPFixAssets
    {
        public static void FixDialogueAssets()
        {
            string[] guids = AssetDatabase.FindAssets("", new[] { "Assets/Resources/Dialogue" });
            int deleted = 0;
            foreach (var g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (p.EndsWith(".asset"))
                {
                    AssetDatabase.DeleteAsset(p);
                    deleted++;
                }
            }
            AssetDatabase.Refresh();
            Debug.Log($"[MVPFixAssets] 已删除 {deleted} 个旧资产，开始重新生成…");
            DialogueCsvImporter.ImportAll();
        }
    }
}
