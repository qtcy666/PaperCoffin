using System.Collections.Generic;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 把 <see cref="ItemArtLibrary"/> 里的正式素材幂等地挂到 Mansion.unity 的界面对象上。
    ///
    /// 只做「美术挂载」：给按钮加图标子物体、给按钮/光标换 Sprite，
    /// 不新增/删除任何交互组件、不改任何运行时脚本逻辑；重复执行结果一致。
    /// 由 <see cref="MansionPipeline"/> 在场景重建之后调用，也可从菜单单独执行。
    /// </summary>
    public static class ItemArtBinder
    {
        private const string MansionScenePath = "Assets/_Project/Scenes/Mansion.unity";
        private const string GenRootName = "###GEN###";
        private const string IconChildName = "ArtIcon";
        private const string FrameChildName = "ArtFrame";

        /// <summary>
        /// 游戏里的 itemId → 美术 id。美术清单与 MMVP 玩法文档对同一件物品用了不同词，
        /// 这里只做映射，不改数据、不改命名（源文件名保持交付时的样子）。
        /// </summary>
        private static readonly Dictionary<string, string> ItemIdToArtId = new Dictionary<string, string>
        {
            { "bone_ash", "bone_dust" },
            { "eye_spirit", "eye_wet" },
            { "incense", "incense_lit" },
            { "candle", "candle_lit" },
            { "red_paper", "paper_red" },
            { "key_chest", "key_complete" }
        };

        [MenuItem("PaperCoffin/Art/Bind Item & UI Art To Scene", priority = 22)]
        public static void ApplyToSceneMenu()
        {
            ApplyToScene();
        }

        public static void ApplyToScene()
        {
            var library = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(ItemArtImporter.LibraryPath);
            if (library == null || !library.HasAny())
            {
                Debug.LogWarning("[ItemArt] 找不到 ItemArtLibrary.asset，先执行 Import Item & UI Art，本次跳过界面绑定。");
                return;
            }

            var scene = EditorSceneManager.OpenScene(MansionScenePath, OpenSceneMode.Single);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogError("[ItemArt] 打不开场景：" + MansionScenePath);
                return;
            }

            GameObject genRoot = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == GenRootName)
                {
                    genRoot = root;
                    break;
                }
            }

            if (genRoot == null)
            {
                Debug.LogError("[ItemArt] 场景里没有 " + GenRootName + "，请先重建场景。");
                return;
            }

            var bound = 0;
            foreach (var t in genRoot.GetComponentsInChildren<Transform>(true))
            {
                var name = t.gameObject.name;

                // ① 物品行（背包面板 / 天平面板都叫 Item_<itemId>）：挂 128 图标。
                if (name.StartsWith("Item_"))
                {
                    var itemId = name.Substring("Item_".Length);
                    string artId;
                    var sprite = library.ResolveItemIcon(
                        ItemIdToArtId.TryGetValue(itemId, out artId) ? artId : itemId);
                    if (sprite != null)
                    {
                        EnsureImageChild(t, IconChildName, sprite, new Vector2(36f, 36f),
                            new Vector2(-26f, 0f), true);
                        bound++;
                    }

                    continue;
                }

                // ② 暗红漆按钮：返回/取消用 btn_back，确认/置换用 btn_confirm。
                var buttonSprite = ResolveButtonSprite(library, name);
                if (buttonSprite != null)
                {
                    var image = t.GetComponent<Image>();
                    if (image != null)
                    {
                        image.sprite = buttonSprite;
                        image.color = Color.white;
                        image.type = Image.Type.Simple;
                        image.preserveAspect = false;
                        bound++;
                    }

                    continue;
                }

                // ③ 自绘光标换成手形光标图（CursorFeedback 仍按状态换色，逻辑不变）。
                if (name == "Cursor")
                {
                    var hand = library.FindUi("cursor_hand");
                    var image = t.GetComponent<Image>();
                    if (hand != null && image != null)
                    {
                        image.sprite = hand;
                        image.color = Color.white;
                        image.preserveAspect = true;
                        image.raycastTarget = false;
                        bound++;
                    }

                    continue;
                }

                // ④ 机关盒四位置框：新建一层美术框，不动原有的格位锚点与瞳眼逻辑图。
                if (name == "Frame" && HasAncestorNamed(t, "PuzzleBoxPanel"))
                {
                    var frameArt = library.FindUi("ui_puzzle_frame");
                    if (frameArt != null)
                    {
                        EnsureImageChild(t, FrameChildName, frameArt, Vector2.zero, Vector2.zero, false);
                        var rt = t.Find(FrameChildName) as RectTransform;
                        if (rt != null)
                        {
                            rt.anchorMin = Vector2.zero;
                            rt.anchorMax = Vector2.one;
                            rt.offsetMin = Vector2.zero;
                            rt.offsetMax = Vector2.zero;
                        }

                        bound++;
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MansionScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ItemArt] 界面绑定完成：" + bound + " 处（素材库 " + library.Count + " 条）-> " + MansionScenePath);
        }

        private static bool HasAncestorNamed(Transform t, string ancestorName)
        {
            var p = t.parent;
            while (p != null)
            {
                if (p.name == ancestorName)
                {
                    return true;
                }

                p = p.parent;
            }

            return false;
        }

        private static Sprite ResolveButtonSprite(ItemArtLibrary library, string objectName)
        {
            switch (objectName)
            {
                case "Close":
                case "Cancel":
                    return library.FindUi("btn_back");
                case "Confirm":
                case "Transmute":
                    return library.FindUi("btn_confirm");
                default:
                    return null;
            }
        }

        /// <summary>确保存在一个只负责显示的 Image 子物体；重复执行只刷新 Sprite。</summary>
        private static Image EnsureImageChild(Transform parent, string childName, Sprite sprite,
            Vector2 size, Vector2 anchoredPosition, bool rightAligned)
        {
            var child = parent.Find(childName);
            GameObject go;
            if (child == null)
            {
                go = new GameObject(childName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(parent, false);
                var rt = (RectTransform)go.transform;
                var anchor = rightAligned ? new Vector2(1f, 0.5f) : new Vector2(0.5f, 0.5f);
                rt.anchorMin = rt.anchorMax = anchor;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = size;
                rt.anchoredPosition = anchoredPosition;
                go.transform.SetAsFirstSibling(); // 压在文字下面，不挡按钮文案
            }
            else
            {
                go = child.gameObject;
            }

            var image = go.GetComponent<Image>();
            if (image == null)
            {
                image = go.AddComponent<Image>();
            }

            image.sprite = sprite;
            image.color = Color.white;
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.type = Image.Type.Simple;
            return image;
        }
    }
}
