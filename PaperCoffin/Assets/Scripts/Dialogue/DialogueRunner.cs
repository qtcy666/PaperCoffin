using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Dialogue
{
    /// <summary>
    /// 《纸灵》对话框播放器。
    /// 功能：逐字打字机、标点停顿、情绪配色、文字抖动、点击/按键推进、事件回调。
    /// 用法：runner.Play(dialogueAsset); 玩家点击或按 空格/回车/E 推进。
    /// </summary>
    [DisallowMultipleComponent]
    public class DialogueRunner : MonoBehaviour
    {
        [Header("UI 引用（由「一键创建对话框 UI」自动绑定）")]
        public CanvasGroup panelGroup;
        public Text speakerText;
        public GameObject speakerPlate;
        public Text bodyText;
        public RectTransform bodyRect;
        public GameObject continueHint;
        public Text continueText;

        [Header("音效（可选）")]
        public AudioSource audioSource;
        public AudioClip typeBlip;

        [Header("节奏")]
        [Tooltip("面板淡入淡出时长（秒）")]
        public float fadeDuration = 0.12f;
        [Tooltip("继续提示的呼吸闪烁速度")]
        public float hintBlinkSpeed = 2.4f;

        /// <summary>每条台词开始时会触发（参数为 eventKey，可能为空）。</summary>
        public event Action<string> OnEventKey;
        /// <summary>整段对话结束时触发。</summary>
        public event Action OnDialogueEnd;

        public bool IsPlaying { get; private set; }

        private DialogueAsset _current;
        private int _index;
        private Coroutine _playRoutine;
        private bool _isTyping;
        private bool _waitingForInput;
        private bool _skipRequested;
        private string _fullText = string.Empty;
        private Vector2 _bodyHome;
        private float _shake;

        // 点击是否落在字幕文字上（用于「点击字幕推进对白」）
        private bool ClickedOnSubtitle()
        {
            if (bodyText == null) return true;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return true;
            var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = Input.mousePosition };
            var results = new List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(ped, results);
            foreach (var r in results)
                if (r.gameObject == bodyText.gameObject) return true;
            return false;
        }

        private void Awake()
        {
            if (bodyRect != null) _bodyHome = bodyRect.anchoredPosition;
            HidePanelImmediate();
        }

        private void Update()
        {
            if (!IsPlaying) return;

            // ---- 推进输入（点击仅在字幕上生效——其余区域留给热点交互）----
            if (Input.GetKeyDown(KeyCode.Space) ||
                Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.E) ||
                (Input.GetMouseButtonDown(0) && ClickedOnSubtitle()))
            {
                Advance();
            }

            // ---- 文字抖动（纸灵/惊吓） ----
            if (bodyRect != null)
            {
                if (_shake > 0.01f)
                    bodyRect.anchoredPosition = _bodyHome + UnityEngine.Random.insideUnitCircle * _shake;
                else if (bodyRect.anchoredPosition != _bodyHome)
                    bodyRect.anchoredPosition = _bodyHome;
            }

            // ---- 继续提示闪烁 ----
            if (continueHint != null && continueHint.activeSelf && continueText != null)
            {
                float a = Mathf.Lerp(0.25f, 1f, (Mathf.Sin(Time.unscaledTime * hintBlinkSpeed * Mathf.PI) + 1f) * 0.5f);
                var c = continueText.color;
                continueText.color = new Color(c.r, c.g, c.b, a);
            }
        }

        // ================= 对外接口 =================

        /// <summary>播放一整段对话。</summary>
        public void Play(DialogueAsset asset)
        {
            if (asset == null || asset.lines == null || asset.lines.Count == 0)
            {
                Debug.LogWarning("[DialogueRunner] 对话资产为空，已忽略。", this);
                return;
            }

            if (_playRoutine != null) StopCoroutine(_playRoutine);
            _current = asset;
            _index = 0;
            IsPlaying = true;
            _playRoutine = StartCoroutine(RunDialogue());
        }

        /// <summary>立刻补全当前正在打字的台词；若已显示完则推进到下一句。</summary>
        public void Advance()
        {
            if (!IsPlaying) return;

            if (_isTyping)
            {
                _skipRequested = true;   // 第一次点击：直接显示整句
                return;
            }

            if (_waitingForInput) _waitingForInput = false;  // 第二次点击：下一句
        }

        /// <summary>停止并淡出对话框。</summary>
        public void Stop()
        {
            if (_playRoutine != null)
            {
                StopCoroutine(_playRoutine);
                _playRoutine = null;
            }
            IsPlaying = false;
            _isTyping = false;
            _waitingForInput = false;
            if (continueHint != null) continueHint.SetActive(false);
            if (bodyRect != null) bodyRect.anchoredPosition = _bodyHome;
            HidePanelImmediate();
        }

        // ================= 内部流程 =================

        private IEnumerator RunDialogue()
        {
            yield return Fade(0f, 1f);

            while (_index < _current.lines.Count)
            {
                var line = _current.lines[_index];
                if (!string.IsNullOrEmpty(line.eventKey))
                {
                    try { OnEventKey?.Invoke(line.eventKey); }
                    catch (Exception e) { Debug.LogException(e, this); }
                }

                yield return PlayLine(line);

                _index++;
                if (_index >= _current.lines.Count && _current.loop)
                {
                    _index = 0;
                    yield return new WaitForSecondsRealtime(0.4f);
                }
                else if (_index < _current.lines.Count)
                {
                    yield return new WaitForSecondsRealtime(0.03f);
                }
            }

            yield return Fade(1f, 0f);
            IsPlaying = false;
            _playRoutine = null;
            try { OnDialogueEnd?.Invoke(); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        private IEnumerator PlayLine(DialogueLine line)
        {
            bool hasSpeaker = !string.IsNullOrWhiteSpace(line.speaker);
            if (speakerPlate != null) speakerPlate.SetActive(hasSpeaker);
            if (speakerText != null) speakerText.text = hasSpeaker ? line.speaker : string.Empty;
            if (bodyText != null) bodyText.color = MoodColor(line.mood);
            if (continueHint != null) continueHint.SetActive(false);

            if (line.voiceClip != null && audioSource != null)
                audioSource.PlayOneShot(line.voiceClip);

            _fullText = line.text ?? string.Empty;
            if (bodyText != null) bodyText.text = string.Empty;
            _skipRequested = false;
            _isTyping = true;
            _shake = line.shake;

            for (int i = 0; i < _fullText.Length; i++)
            {
                if (_skipRequested) break;

                if (bodyText != null)
                    bodyText.text = _fullText.Substring(0, i + 1);

                float delay = line.charDelay;
                if (IsPauseChar(_fullText[i])) delay += line.punctuationPause;
                if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            }

            // 补全整句
            if (bodyText != null) bodyText.text = _fullText;
            _isTyping = false;
            _skipRequested = false;

            // 等待推进
            if (line.autoHold > 0f)
            {
                yield return new WaitForSecondsRealtime(line.autoHold);
            }
            else
            {
                _waitingForInput = true;
                if (continueHint != null) continueHint.SetActive(true);
                while (_waitingForInput) yield return null;
                if (continueHint != null) continueHint.SetActive(false);
            }
        }

        private IEnumerator Fade(float from, float to)
        {
            if (panelGroup == null) yield break;

            panelGroup.alpha = from;
            panelGroup.blocksRaycasts = to > 0.5f;
            panelGroup.interactable = to > 0.5f;

            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.unscaledDeltaTime;
                panelGroup.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / fadeDuration));
                yield return null;
            }
            panelGroup.alpha = to;
            panelGroup.blocksRaycasts = to > 0.5f;
            panelGroup.interactable = to > 0.5f;
        }

        private void HidePanelImmediate()
        {
            if (panelGroup == null) return;
            panelGroup.alpha = 0f;
            panelGroup.blocksRaycasts = false;
            panelGroup.interactable = false;
            if (continueHint != null) continueHint.SetActive(false);
        }

        private static bool IsPauseChar(char c)
        {
            switch (c)
            {
                case '，': case '。': case '、': case '；': case '：':
                case '！': case '？': case '…': case '—':
                case ',': case '.': case ';': case ':': case '!': case '?':
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>情绪 → 文字颜色（中式恐怖色调）。</summary>
        public static Color MoodColor(DialogueMood mood)
        {
            switch (mood)
            {
                case DialogueMood.Protagonist: return new Color(0.91f, 0.88f, 0.82f); // 米白
                case DialogueMood.Whisper:     return new Color(0.63f, 0.67f, 0.72f); // 青灰
                case DialogueMood.Fear:        return new Color(0.78f, 0.30f, 0.24f); // 暗红
                case DialogueMood.Paper:       return new Color(0.72f, 0.10f, 0.12f); // 血红
                case DialogueMood.Death:       return new Color(0.45f, 0.12f, 0.11f); // 深褐红
                default:                       return new Color(0.79f, 0.75f, 0.66f); // 旧纸色
            }
        }
    }
}
