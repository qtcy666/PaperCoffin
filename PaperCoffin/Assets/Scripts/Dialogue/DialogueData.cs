using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.Dialogue
{
    /// <summary>
    /// 台词情绪：决定文字颜色与联动表现。
    /// </summary>
    public enum DialogueMood
    {
        Narration,   // 旁白：旧纸色
        Protagonist, // 主角：米白
        Whisper,     // 低语：青灰
        Fear,        // 恐惧：暗红
        Paper,       // 纸灵：血红（建议配合 shake）
        Death        // 终局：深褐红
    }

    /// <summary>
    /// 单句台词。
    /// </summary>
    [Serializable]
    public class DialogueLine
    {
        [Tooltip("说话人；留空表示旁白（不显示名字牌）")]
        public string speaker;

        [TextArea(2, 6)]
        [Tooltip("台词正文，支持中文标点，会自动换行")]
        public string text;

        [Tooltip("情绪：控制文字颜色")]
        public DialogueMood mood = DialogueMood.Narration;

        [Tooltip("每个字的显示间隔（秒），越小越快")]
        [Range(0.005f, 0.25f)]
        public float charDelay = 0.055f;

        [Tooltip("逗号、句号等标点后的额外停顿（秒）")]
        [Range(0f, 1f)]
        public float punctuationPause = 0.25f;

        [Tooltip("文字抖动强度（像素）；纸灵逼近、惊吓时调大")]
        [Range(0f, 24f)]
        public float shake = 0f;

        [Tooltip("自动停留秒数；为 0 时等待玩家点击/按键推进")]
        [Range(0f, 10f)]
        public float autoHold = 0f;

        [Tooltip("本句开始时播放的音效（翻纸、心跳、尖叫）")]
        public AudioClip voiceClip;

        [Tooltip("事件标记，供关卡脚本监听，例如 open_door、scare_01")]
        public string eventKey;
    }

    /// <summary>
    /// 一段对话的数据资产：右键 Create → 纸灵 → 对话数据。
    /// </summary>
    [CreateAssetMenu(menuName = "纸灵/对话数据", fileName = "Dialogue_")]
    public class DialogueAsset : ScriptableObject
    {
        [Tooltip("对话唯一标识，便于存档与日志")]
        public string dialogueId = "dialogue_01";

        [Tooltip("播完最后一句后是否从头循环")]
        public bool loop = false;

        public List<DialogueLine> lines = new List<DialogueLine>();
    }
}
