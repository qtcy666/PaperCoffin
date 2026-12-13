using System;
using PaperCoffin.Game.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 幂等移除 Mansion.unity 里已废弃的第三模式「纯脑机 / 纯脑电」UI：
    /// 删掉 Bci 按钮对象、把模式说明改成两行、清掉序列化引用。
    ///
    /// 菜单：Paper Coffin → 模式 → 移除纯脑机按钮 (Mansion)
    /// 批处理：-executeMethod PaperCoffin.Editor.RemoveBciMode.RunAll
    /// </summary>
    public static class RemoveBciMode
    {
        private const string ScenePath = "Assets/_Project/Scenes/Mansion.unity";
        private const string DescText =
            "纯鼠标：鼠标凝视 + 键盘转头，无需任何设备\n两者辅助（二者混合）：脑机压力联动氛围，鼠标点击交互";

        [MenuItem("Paper Coffin/模式/移除纯脑机按钮 (Mansion)")]
        public static void RunAll()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("打不开场景: " + ScenePath);

            var panel = UnityEngine.Object.FindFirstObjectByType<ModeSelectPanel>(FindObjectsInactive.Include);
            if (panel == null) throw new InvalidOperationException("Mansion 缺少 ModeSelectPanel");

            int removed = 0;
            foreach (var t in panel.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == panel.transform) continue;
                if (t.gameObject.name != "Bci") continue;
                UnityEngine.Object.DestroyImmediate(t.gameObject);
                removed++;
            }

            var desc = FindChildText(panel.transform, "Desc");
            if (desc != null)
            {
                desc.text = DescText;
                EditorUtility.SetDirty(desc);
            }

            // 字段已从脚本删除，若旧序列化数据里还残留则显式清空再存盘。
            var so = new SerializedObject(panel);
            var prop = so.FindProperty("bciButton");
            if (prop != null)
            {
                prop.objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("场景保存失败: " + ScenePath);

            int remaining = 0;
            foreach (var t in panel.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.gameObject.name == "Bci") remaining++;
            }
            if (remaining != 0) throw new InvalidOperationException("Bci 按钮未删除干净");

            Debug.Log("BCI_MODE_REMOVE=OK scene=" + ScenePath +
                      " removedButtons=" + removed + " descUpdated=" + (desc != null));
        }

        private static TMP_Text FindChildText(Transform parent, string name)
        {
            foreach (var t in parent.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.gameObject.name == name)
                {
                    var text = t.GetComponent<TMP_Text>();
                    if (text != null) return text;
                }
            }
            return null;
        }
    }
}
