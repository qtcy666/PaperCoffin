using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Dialogue
{
    /// <summary>
    /// 《纸灵》Demo 自举器：
    /// 打包后启动即自动创建对话框、播放 BGM、播开场剧情。
    /// 不需要手动摆 UI，也不需要绑定任何引用。
    /// </summary>
    public class DemoBootstrap : MonoBehaviour
    {
        private const string BgmResourcePath = "BGM/bgm_main";

        private static bool _started;

        // MVP 版已用自己的 Story 系统播放 intro_bedroom；禁用旧演示系统的自动启动，
        // 避免与 MVP 字幕同时显示造成"两处台词"。
        // [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBoot()
        {
            if (_started) return;
            _started = true;

            if (FindObjectOfType<DemoBootstrap>() != null) return;

            var go = new GameObject("DemoBootstrap");
            go.AddComponent<DemoBootstrap>();
        }

        private void Start()
        {
            StartCoroutine(Boot());
        }

        private IEnumerator Boot()
        {
            // 1. 音频
            var audioGo = new GameObject("BGM");
            audioGo.transform.SetParent(transform, false);
            var audio = audioGo.AddComponent<AudioSource>();
            audio.loop = true;
            audio.volume = 0.45f;

            var bgm = Resources.Load<AudioClip>(BgmResourcePath);
            if (bgm != null)
            {
                audio.clip = bgm;
                audio.Play();
            }
            else
            {
                Debug.LogWarning("[DemoBootstrap] 未找到 BGM：" + BgmResourcePath);
            }

            // 2. 对话框
            var runner = BuildDialogueUI();

            // 3. 等一秒钟再开口
            yield return new WaitForSecondsRealtime(1.0f);

            // 优先用「剧情表 CSV」生成的数据；没有才用内置兜底台词
            var intro = Resources.Load<DialogueAsset>("Dialogue/intro_bedroom");
            runner.Play(intro != null ? intro : BuildIntroDialogue());

            // 4. 剧情播完后压低音乐
            runner.OnDialogueEnd += () => StartCoroutine(FadeBgm(audio, 0.18f));
        }

        private static IEnumerator FadeBgm(AudioSource audio, float target)
        {
            if (audio == null) yield break;
            float from = audio.volume;
            float t = 0f;
            while (t < 2f)
            {
                t += Time.unscaledDeltaTime;
                audio.volume = Mathf.Lerp(from, target, t / 2f);
                yield return null;
            }
            audio.volume = target;
        }

        // ================= UI 构建 =================

        private static DialogueRunner BuildDialogueUI()
        {
            var canvasGo = new GameObject("DialogueCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Font body = LoadCJKFont(30);
            Font name = LoadCJKFont(38);

            // 面板
            var panel = NewUI("DialoguePanel", canvasGo.transform);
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

            // 名字牌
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
            sText.font = name;
            sText.fontSize = 38;
            sText.alignment = TextAnchor.MiddleCenter;
            sText.color = new Color(0.95f, 0.90f, 0.78f);
            sText.horizontalOverflow = HorizontalWrapMode.Wrap;
            sText.verticalOverflow = VerticalWrapMode.Overflow;
            sText.raycastTarget = false;

            // 正文
            var bText = NewUI("BodyText", panel.transform).AddComponent<Text>();
            var brt = bText.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(34f, 26f);
            brt.offsetMax = new Vector2(-34f, -34f);
            bText.font = body;
            bText.fontSize = 30;
            bText.lineSpacing = 1.35f;
            bText.alignment = TextAnchor.UpperLeft;
            bText.color = new Color(0.79f, 0.75f, 0.66f);
            bText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bText.verticalOverflow = VerticalWrapMode.Overflow;
            bText.raycastTarget = false;

            // 继续提示
            var hint = NewUI("ContinueHint", panel.transform);
            var hrt = hint.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(1f, 0f);
            hrt.anchorMax = new Vector2(1f, 0f);
            hrt.pivot = new Vector2(1f, 0f);
            hrt.sizeDelta = new Vector2(48f, 34f);
            hrt.anchoredPosition = new Vector2(-22f, 12f);

            var hText = hint.AddComponent<Text>();
            hText.font = body;
            hText.fontSize = 26;
            hText.alignment = TextAnchor.MiddleCenter;
            hText.color = new Color(0.72f, 0.10f, 0.12f, 1f);
            hText.raycastTarget = false;
            hText.text = "▼";
            hint.SetActive(false);

            var runner = panel.AddComponent<DialogueRunner>();
            runner.panelGroup = cg;
            runner.speakerText = sText;
            runner.speakerPlate = plate;
            runner.bodyText = bText;
            runner.bodyRect = brt;
            runner.continueHint = hint;
            runner.continueText = hText;
            runner.audioSource = panel.AddComponent<AudioSource>();

            return runner;
        }

        private static GameObject NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Font LoadCJKFont(int size)
        {
            // macOS 常见中文字体优先，找不到再用内置字体
            var names = new[]
            {
                "PingFang SC", "Hiragino Sans GB", "Heiti SC",
                "Microsoft YaHei", "SimHei", "Arial Unicode MS"
            };
            var f = Font.CreateDynamicFontFromOSFont(names, size);
            if (f != null) return f;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ================= 开场剧情 =================

        private static DialogueAsset BuildIntroDialogue()
        {
            var asset = ScriptableObject.CreateInstance<DialogueAsset>();
            asset.name = "Runtime_Intro";
            asset.dialogueId = "intro_bedroom";
            asset.lines = new System.Collections.Generic.List<DialogueLine>
            {
                Line("", DialogueMood.Narration, "头很沉。像在水底憋了很久的气，忽然被人捞上来。", 0.075f, 0.3f),
                Line("", DialogueMood.Narration, "我睁开眼——天花板是陌生的，雕着看不懂的花纹。", 0.07f),
                Line("我", DialogueMood.Protagonist, "这里是哪儿？我……又是谁？", 0.065f, 0.35f),
                Line("", DialogueMood.Narration, "屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。", 0.06f, 0.28f),
                Line("", DialogueMood.Fear, "床脚还躺着一具骷髅，骨头上缠着没烧干净的红纸。", 0.06f, 0.25f, 2.5f),
                Line("我", DialogueMood.Whisper, "它们是什么？为什么……我会和这些东西睡在一起？", 0.075f),
                Line("纸灵", DialogueMood.Paper, "……你终于，醒了。", 0.16f, 0.5f, 6f),
                Line("", DialogueMood.Death, "香灰落下，像有人在黑暗里，轻轻叹了口气。", 0.09f, 0.45f)
            };
            return asset;
        }

        private static DialogueLine Line(string speaker, DialogueMood mood, string text,
            float charDelay = 0.06f, float pause = 0.25f, float shake = 0f)
        {
            return new DialogueLine
            {
                speaker = speaker,
                mood = mood,
                text = text,
                charDelay = charDelay,
                punctuationPause = pause,
                shake = shake
            };
        }
    }
}
