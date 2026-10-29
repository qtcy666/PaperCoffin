#if UNITY_EDITOR
using System.Collections.Generic;
using PaperCoffin.Dialogue;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.EditorTools
{
    /// <summary>
    /// 《纸灵》对话系统一键搭建工具。
    /// 菜单：纸灵 → 对话系统。
    /// </summary>
    public static class DialogueSetupWizard
    {
        private const string BodyFontPath = "Assets/Fonts/ZCOOLXiaoWei-Regular.ttf";
        private const string NameFontPath = "Assets/Fonts/MaShanZheng-Regular.ttf";
        private const string DialogueFolder = "Assets/Dialogue";
        private const string SampleAssetPath = DialogueFolder + "/Dialogue_Intro.asset";
        private const string CanvasName = "DialogueCanvas";

        [MenuItem("纸灵/对话系统/一键创建对话框 UI", false, 0)]
        public static void CreateDialogueUI()
        {
            if (GameObject.Find(CanvasName) != null)
            {
                EditorUtility.DisplayDialog("纸灵 · 对话系统",
                    "场景里已经有 " + CanvasName + " 了。\n如需重来，请先删除它。", "好");
                return;
            }

            // ---------- Canvas ----------
            var canvasGO = new GameObject(CanvasName,
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Undo.RegisterCreatedObjectUndo(canvasGO, "创建对话框 UI");

            // ---------- 面板（宣纸黑 + 暗红描边） ----------
            var panel = NewUI("DialoguePanel", canvasGO.transform);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(-140f, 250f);
            prt.anchoredPosition = new Vector2(0f, 46f);

            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.035f, 0.03f, 0.88f);
            bg.raycastTarget = false;

            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(0.35f, 0.06f, 0.06f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            var cg = panel.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // ---------- 名字牌 ----------
            var plate = NewUI("SpeakerPlate", panel.transform);
            var lrt = plate.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 1f);
            lrt.sizeDelta = new Vector2(240f, 62f);
            lrt.anchoredPosition = new Vector2(26f, 18f);

            var pimg = plate.AddComponent<Image>();
            pimg.color = new Color(0.30f, 0.05f, 0.05f, 0.95f);
            pimg.raycastTarget = false;

            var sText = NewUI("SpeakerText", plate.transform).AddComponent<Text>();
            var srt = sText.rectTransform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(14f, 4f);
            srt.offsetMax = new Vector2(-14f, -4f);
            sText.font = LoadFont(NameFontPath);
            sText.fontSize = 38;
            sText.alignment = TextAnchor.MiddleCenter;
            sText.color = new Color(0.95f, 0.90f, 0.78f);
            sText.horizontalOverflow = HorizontalWrapMode.Wrap;
            sText.verticalOverflow = VerticalWrapMode.Overflow;
            sText.raycastTarget = false;
            sText.text = "纸灵";

            // ---------- 正文 ----------
            var bText = NewUI("BodyText", panel.transform).AddComponent<Text>();
            var brt = bText.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(34f, 26f);
            brt.offsetMax = new Vector2(-34f, -34f);
            bText.font = LoadFont(BodyFontPath);
            bText.fontSize = 30;
            bText.lineSpacing = 1.35f;
            bText.alignment = TextAnchor.UpperLeft;
            bText.color = new Color(0.79f, 0.75f, 0.66f);
            bText.supportRichText = true;
            bText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bText.verticalOverflow = VerticalWrapMode.Overflow;
            bText.raycastTarget = false;
            bText.text = "屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。";

            // ---------- 继续提示 ----------
            var hint = NewUI("ContinueHint", panel.transform);
            var hrt = hint.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(1f, 0f);
            hrt.anchorMax = new Vector2(1f, 0f);
            hrt.pivot = new Vector2(1f, 0f);
            hrt.sizeDelta = new Vector2(48f, 34f);
            hrt.anchoredPosition = new Vector2(-22f, 12f);

            var hText = hint.AddComponent<Text>();
            hText.font = LoadFont(BodyFontPath);
            hText.fontSize = 26;
            hText.alignment = TextAnchor.MiddleCenter;
            hText.color = new Color(0.72f, 0.10f, 0.12f, 1f);
            hText.raycastTarget = false;
            hText.text = "▼";
            hint.SetActive(false);

            // ---------- 播放器 ----------
            var runner = panel.AddComponent<DialogueRunner>();
            runner.panelGroup = cg;
            runner.speakerText = sText;
            runner.speakerPlate = plate;
            runner.bodyText = bText;
            runner.bodyRect = brt;
            runner.continueHint = hint;
            runner.continueText = hText;

            Selection.activeGameObject = panel;
            EditorUtility.DisplayDialog("纸灵 · 对话系统",
                "对话框已创建完成。\n\n下一步：\n1. 菜单「纸灵 → 对话系统 → 生成示例对话数据」\n2. 写脚本调用 DialogueRunner.Play(对话资产)\n\n运行后点击/按空格推进。", "好");
        }

        [MenuItem("纸灵/对话系统/生成示例对话数据", false, 1)]
        public static void CreateSampleDialogue()
        {
            if (!AssetDatabase.IsValidFolder(DialogueFolder))
                AssetDatabase.CreateFolder("Assets", "Dialogue");

            var asset = AssetDatabase.LoadAssetAtPath<DialogueAsset>(SampleAssetPath);
            bool isNew = asset == null;
            if (isNew)
                asset = ScriptableObject.CreateInstance<DialogueAsset>();

            asset.dialogueId = "intro_bedroom";
            asset.loop = false;
            asset.lines = BuildIntroLines();

            if (isNew)
                AssetDatabase.CreateAsset(asset, SampleAssetPath);
            else
                EditorUtility.SetDirty(asset);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = asset;

            EditorUtility.DisplayDialog("纸灵 · 对话系统",
                "示例对话已生成：\n" + SampleAssetPath +
                "\n\n写一行代码即可播放：\nrunner.Play(该资产);", "好");
        }

        // ================= 示例台词（取自剧本） =================

        private static List<DialogueLine> BuildIntroLines()
        {
            return new List<DialogueLine>
            {
                new DialogueLine
                {
                    speaker = "",
                    mood = DialogueMood.Narration,
                    text = "头很沉。像在水底憋了很久的气，忽然被人捞上来。",
                    charDelay = 0.075f, punctuationPause = 0.3f
                },
                new DialogueLine
                {
                    speaker = "",
                    mood = DialogueMood.Narration,
                    text = "我睁开眼——天花板是陌生的，雕着看不懂的花纹。",
                    charDelay = 0.07f
                },
                new DialogueLine
                {
                    speaker = "我",
                    mood = DialogueMood.Protagonist,
                    text = "这里是哪儿？我……又是谁？",
                    charDelay = 0.065f, punctuationPause = 0.35f
                },
                new DialogueLine
                {
                    speaker = "",
                    mood = DialogueMood.Narration,
                    text = "屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。",
                    charDelay = 0.06f, punctuationPause = 0.28f
                },
                new DialogueLine
                {
                    speaker = "",
                    mood = DialogueMood.Fear,
                    text = "床脚还躺着一具骷髅，骨头上缠着没烧干净的红纸。",
                    charDelay = 0.06f, shake = 2.5f, eventKey = "scare_bone"
                },
                new DialogueLine
                {
                    speaker = "我",
                    mood = DialogueMood.Whisper,
                    text = "它们是什么？为什么……我会和这些东西睡在一起？",
                    charDelay = 0.075f
                },
                new DialogueLine
                {
                    speaker = "纸灵",
                    mood = DialogueMood.Paper,
                    text = "……你终于，醒了。",
                    charDelay = 0.16f, punctuationPause = 0.5f, shake = 6f,
                    eventKey = "paper_first_whisper"
                },
                new DialogueLine
                {
                    speaker = "",
                    mood = DialogueMood.Death,
                    text = "香灰落下，像有人在黑暗里，轻轻叹了口气。",
                    charDelay = 0.09f, punctuationPause = 0.45f
                }
            };
        }

        // ================= 工具方法 =================

        private static GameObject NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Font LoadFont(string assetPath)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
            if (font == null)
            {
                Debug.LogWarning("[DialogueSetupWizard] 未找到字体：" + assetPath + "，改用内置字体。");
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return font;
        }
    }
}
#endif
