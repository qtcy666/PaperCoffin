using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PaperCoffin.Dialogue;

namespace PaperCoffin.MVP
{
    /// <summary>
    /// 剧情桥接层：
    /// - Play(dialogueId) 播完整对话资产（打字机 + 106 句配音，点击推进）
    /// - Say(voiceName)  播单句系统旁白（字幕 + 配音，不阻塞操作）
    /// 对话资产：Resources/Dialogue/*.asset（已由 DialogueCsvImporter 生成并绑定配音）
    /// </summary>
    public static class Story
    {
        static DialogueRunner runner;
        static AudioSource storyAudio;
        static Canvas canvas;
        static CoroutineRunner cr;
        static Text sayText;
        static bool sayShowing;
        static Action pendingEnd;
        static readonly Dictionary<string, string> SayTexts = new Dictionary<string, string>
        {
            { "v_s11_1_01", "心气涣散。手脚发软，耳边嗡嗡作响——「它」闻到了你的恐惧。" },
            { "v_s11_1_03", "香火聚气，心气缓缓回稳。" },
            { "v_s11_1_04", "「它」认得你了。这一次，它要你更镇定。" },
            { "v_s11_2_01", "香已插入，时光于此刻定格。若身死，你将回到此香燃起之时、此室之中。" },
            { "v_s11_2_02", "气散，形销。香火再塑形体——你回到了最近一次插香的时刻。" },
            { "v_s2_2_01", "它来了。" },
            { "v_s6_1_01", "一口枯井，井壁干裂，井底堆着灰白的粉末，看不出是什么。井绳还在，桶挂在半空，晃晃悠悠。" },
            { "v_s4_1_02", "拾取：一炷香 拾取：残缺的祖籍" },
            { "v_s4_3_03", "机关打开了。里面是一把钥匙——钥匙上刻着「中堂」。" },
            { "v_s5_2_02", "拾取：生锈的铜钥匙（主厅）" },
            { "v_s3_2_05", "它没有点睛。" },
            { "v_s8_2_02", "拾取：毛笔 拾取：一炷香（提示：中堂的香炉只能插一支香——此处香火，贵精不贵多。）" },
            { "v_s8_3_01", "好像还少了点东西。" },
            { "v_s8_3_02", "骨粉、红纸、蜡烛、毛笔——都齐了。阵眼处，血色符号开始微微发烫。" },
            { "v_s8_1_03", "基态理智值永久下降一阶。" },
            { "v_s2_5_01", "大门上了锁，锁眼里还堵着什么东西。门缝、门框、门板——全被一种奇异的红纸封得严严实实。我试着撕、拽、划，纸纹丝不动，像长在门上的皮。" },
            { "v_s3_1_01", "满架的书，落着灰。书桌上摊着一卷没写完的字，墨早已干透。这里像是有人常常读书写字的地方——只是很久没人来过了。" },
        };

        public static bool IsPlaying => runner != null && runner.IsPlaying || sayShowing;
        public static bool IsDialoguePlaying => runner != null && runner.IsPlaying;

        /// <summary>纯脑机：一次确认推进一句对白；没有对白时无副作用。</summary>
        public static void AdvanceCurrent()
        {
            if (runner != null && runner.IsPlaying) runner.Advance();
        }

        public static void Init(MVPGame game)
        {
            if (canvas != null) return;
            canvas = UIFactory.CreateCanvas("Story", 90, game.transform);
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            // 唯一台词行：对白与旁白共用（贴底、无任何底衬/名字/图标）
            sayText = UIFactory.CreateText(canvas.transform, "Body", "", 30, TextAnchor.LowerCenter, new Vector2(0, -470), new Vector2(1800, 130));
            sayText.color = new Color(0.93f, 0.90f, 0.84f, 1f);
            var outline = sayText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            storyAudio = canvas.gameObject.AddComponent<AudioSource>();
            storyAudio.volume = 1f;
            runner = canvas.gameObject.AddComponent<DialogueRunner>();
            runner.panelGroup = group;
            runner.bodyText = sayText;
            runner.bodyRect = sayText.rectTransform;
            runner.audioSource = storyAudio;
            cr = canvas.gameObject.AddComponent<CoroutineRunner>();
        }

        /// <summary>播放完整对话资产（打字机 + 配音 + 点击推进）。</summary>
        public static void Play(MVPGame game, string dialogueId, Action onEnd = null)
        {
            Init(game);
            if (runner == null) { onEnd?.Invoke(); return; }
            var asset = Resources.Load<DialogueAsset>($"Dialogue/{dialogueId}");
            // 兜底：.asset 脚本引用丢失时，用内置数据在运行时构造
            if (asset == null && MVPStoryData.Data.TryGetValue(dialogueId, out var lines))
            {
                asset = ScriptableObject.CreateInstance<DialogueAsset>();
                asset.dialogueId = dialogueId;
                foreach (var l in lines)
                {
                    asset.lines.Add(new DialogueLine
                    {
                        speaker = l.speaker,
                        mood = (DialogueMood)l.mood,
                        text = l.text,
                        charDelay = 0.035f,     // 打字机提速：点击推进更跟手
                        punctuationPause = 0.12f,
                        autoHold = 0f,
                        voiceClip = string.IsNullOrEmpty(l.voice) ? null : Resources.Load<AudioClip>($"Audio/Voice/{l.voice}"),
                    });
                }
            }
            if (asset == null)
            {
                Debug.LogWarning("[MVP] 缺对话资产: " + dialogueId);
                onEnd?.Invoke();
                return;
            }
            HideSay();
            if (runner.IsPlaying) runner.Stop();
            runner.OnDialogueEnd -= OnEndHandler;
            pendingEnd = onEnd;
            runner.OnDialogueEnd += OnEndHandler;
            runner.Play(asset);
        }

        static void OnEndHandler()
        {
            runner.OnDialogueEnd -= OnEndHandler;
            var cb = pendingEnd;
            pendingEnd = null;
            if (cb != null) cb();
        }

        /// <summary>单句系统旁白：字幕 + 配音，不阻塞操作，音频播完自动消失。</summary>
        public static void Say(MVPGame game, string voiceName)
        {
            Init(game);
            // 对白播放中不播旁白：任何时刻屏幕只保留一处台词
            if (runner != null && runner.IsPlaying) return;
            var clip = Resources.Load<AudioClip>($"Audio/Voice/{voiceName}");
            if (clip == null)
            {
                Debug.LogWarning("[MVP] 缺配音: " + voiceName);
                return;
            }
            storyAudio.PlayOneShot(clip);
            if (sayText != null)
            {
                sayText.text = SayTexts.TryGetValue(voiceName, out var t) ? t : "";
                sayShowing = true;
                cr.StartTask(SayTimer(clip.length + 0.6f));
            }
        }

        static IEnumerator SayTimer(float t)
        {
            yield return new WaitForSeconds(t);
            HideSay();
        }

        static void HideSay()
        {
            sayShowing = false;
            if (sayText != null) sayText.text = "";
        }

        public static void Stop()
        {
            if (runner != null) runner.Stop();
            HideSay();
        }
    }
}
