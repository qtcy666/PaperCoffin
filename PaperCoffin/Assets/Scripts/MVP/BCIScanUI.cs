using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    /// <summary>
    /// 纯脑机单开关扫描器：
    /// - 自动轮流高亮当前视向下的可交互按钮（热点 / 转身 / 物品栏 / 弹窗按钮）
    /// - 眨眼或咬牙确认
    /// - 对白播放时，确认键只推进对白
    /// - 对峙由 ConfrontationUI 自己处理，避免和普通扫描抢确认事件
    /// </summary>
    public class BCIScanUI : MonoBehaviour
    {
        public static BCIScanUI Instance { get; private set; }
        public static bool Active => Instance != null && Instance.scanActive;
        public static Button CurrentButton => Instance != null ? Instance.selected : null;
        public static string CurrentLabel => CurrentButton != null ? LabelOf(CurrentButton) : "";

        /// <summary>自动化烟雾测试：直接选择指定按钮，不依赖真实扫描计时。</summary>
        public static bool DebugSelectByName(string name)
        {
            if (Instance == null) return false;
            Instance.RefreshButtons();
            foreach (var b in Instance.buttons)
            {
                if (b != null && b.name == name)
                {
                    b.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        const float ScanInterval = 2.2f;
        const int ScanCanvasOrder = 1001;

        Canvas canvas;
        RectTransform frame;
        Text label;
        Image blocker;
        readonly List<Button> buttons = new List<Button>();
        Button selected;
        int index;
        float timer;
        bool scanActive;
        string signature = "";

        public static void Create(Transform parent)
        {
            if (Instance != null) return;
            var go = new GameObject("BCIScanUI", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<BCIScanUI>();
        }

        void Awake()
        {
            Instance = this;
            Build();
        }

        void Build()
        {
            canvas = UIFactory.CreateCanvas("BCIScanCanvas", ScanCanvasOrder, transform);

            // 纯脑机模式下拦截鼠标点击；扫描器仍然可以直接 Invoke Button.onClick。
            blocker = UIFactory.CreateImage(canvas.transform, "mouseBlocker", Vector2.zero, new Vector2(1920, 1080));
            blocker.color = new Color(0f, 0f, 0f, 0.001f);
            blocker.raycastTarget = true;
            blocker.gameObject.SetActive(false);

            var frameGo = new GameObject("scanFrame", typeof(RectTransform));
            frameGo.transform.SetParent(canvas.transform, false);
            frame = (RectTransform)frameGo.transform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(100, 100);
            AddLine("t", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, 3));
            AddLine("b", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 3));
            AddLine("l", new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(3, 0));
            AddLine("r", new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(3, 0));
            frame.gameObject.SetActive(false);

            label = UIFactory.CreateText(canvas.transform, "scanLabel", "", 24, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1500, 42));
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            label.rectTransform.pivot = new Vector2(0.5f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(0, -66);
            label.color = new Color(1f, 0.84f, 0.52f, 1f);
            label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.9f);
            outline.effectDistance = new Vector2(2, -2);
        }

        void AddLine(string name, Vector2 amin, Vector2 amax, Vector2 pivot, Vector2 size)
        {
            var img = UIFactory.CreateImage(frame, name, Vector2.zero, size);
            var rt = img.rectTransform;
            rt.anchorMin = amin;
            rt.anchorMax = amax;
            rt.pivot = pivot;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            img.color = new Color(1f, 0.72f, 0.28f, 1f);
            img.raycastTarget = false;
        }

        void Update()
        {
            if (BCISettingsUI.IsVisible)
            {
                SetFrame(null);
                SetLabel("脑机设置：请用鼠标或 F1");
                return;
            }

            bool intro = IntroUI.IsVisible;
            bool bciOnly = MVPGame.Mode == InputMode.BciOnly;
            bool show = bciOnly || (intro && BCIClient.Live);
            if (!show)
            {
                Deactivate();
                return;
            }

            scanActive = true;
            blocker.gameObject.SetActive(bciOnly && !intro);

            // 对白优先：眨眼只推进对白，不扫描背后的热点。
            if (Story.IsDialoguePlaying)
            {
                SetFrame(null);
                SetLabel("对白：眨眼继续");
                if (BCIClient.ConsumeConfirm()) Story.AdvanceCurrent();
                return;
            }

            // 对峙有自己的三区扫描，普通扫描器让位。
            if (ConfrontationUI.IsActive)
            {
                SetFrame(null);
                SetLabel("对峙：扫描缝合口");
                return;
            }

            if (!BCIClient.Live)
            {
                SetFrame(null);
                SetLabel(BCIClient.Waiting ? "等待脑机信号…" : "脑机未连接");
                return;
            }

            RefreshButtons();
            if (buttons.Count == 0)
            {
                SetFrame(null);
                SetLabel("当前没有可交互项");
                return;
            }

            timer += Time.unscaledDeltaTime;
            if (timer >= ScanInterval)
            {
                timer = 0f;
                index = (index + 1) % buttons.Count;
            }
            if (index < 0 || index >= buttons.Count) index = 0;
            selected = buttons[index];

            DrawFrame(selected);
            string name = LabelOf(selected);
            SetLabel($"扫描：{name}    ·    眨眼确认");

            if (BCIClient.ConsumeConfirm())
            {
                var target = selected;
                timer = 0f;
                if (target != null) target.onClick.Invoke();
            }
        }

        void Deactivate()
        {
            scanActive = false;
            selected = null;
            buttons.Clear();
            signature = "";
            index = 0;
            timer = 0f;
            if (blocker != null) blocker.gameObject.SetActive(false);
            SetFrame(null);
            if (label != null) label.text = "";
        }

        void RefreshButtons()
        {
            var all = Object.FindObjectsOfType<Button>(true);
            var modal = FindModalCanvas(all);

            buttons.Clear();
            foreach (var b in all)
            {
                if (b == null || !b.isActiveAndEnabled || !b.interactable) continue;
                if (b.name == "helpBtn") continue;
                var c = b.GetComponentInParent<Canvas>();
                if (c == null || !c.isActiveAndEnabled) continue;
                if (c.name == "HelpUI") continue;                 // 说明书不进入扫描环，避免困住
                if (modal != null && c != modal) continue;
                if (IsEmptyInventorySlot(b)) continue;
                buttons.Add(b);
            }

            buttons.Sort((a, b) =>
            {
                var ca = a.GetComponentInParent<Canvas>();
                var cb = b.GetComponentInParent<Canvas>();
                int oa = ca != null ? ca.sortingOrder : 0;
                int ob = cb != null ? cb.sortingOrder : 0;
                if (oa != ob) return ob.CompareTo(oa);
                Vector2 pa = RectTransformUtility.WorldToScreenPoint(null, a.transform.position);
                Vector2 pb = RectTransformUtility.WorldToScreenPoint(null, b.transform.position);
                if (Mathf.Abs(pa.y - pb.y) > 4f) return pb.y.CompareTo(pa.y);
                return pa.x.CompareTo(pb.x);
            });

            var sig = new System.Text.StringBuilder();
            foreach (var b in buttons) sig.Append(b.name).Append('|');
            string nextSig = sig.ToString();
            if (nextSig != signature)
            {
                signature = nextSig;
                index = 0;
                timer = 0f;
                selected = null;
            }
        }

        Canvas FindModalCanvas(Button[] all)
        {
            Canvas best = null;
            foreach (var b in all)
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                var c = b.GetComponentInParent<Canvas>();
                if (c == null || !c.isActiveAndEnabled) continue;
                if (!IsModalCanvas(c.name)) continue;
                if (best == null || c.sortingOrder > best.sortingOrder) best = c;
            }
            return best;
        }

        static bool IsModalCanvas(string name)
        {
            return name == "Intro" || name == "Scale" || name == "EyePuzzle" ||
                   name == "Ending" || name == "CalibUI" || name == "Confront" ||
                   name == "Backpack" || name == "Readable";
        }

        static bool IsEmptyInventorySlot(Button b)
        {
            if (!b.name.StartsWith("slot")) return false;
            var t = b.transform.Find("txt");
            if (t == null) return false;
            var txt = t.GetComponent<Text>();
            return txt == null || string.IsNullOrWhiteSpace(txt.text);
        }

        static string LabelOf(Button b)
        {
            if (b == null) return "?";
            foreach (var t in b.GetComponentsInChildren<Text>(true))
            {
                if (t != null && !string.IsNullOrWhiteSpace(t.text)) return t.text.Trim();
            }
            return b.name;
        }

        void SetLabel(string text)
        {
            if (label == null) return;
            label.text = text;
        }

        void DrawFrame(Button b)
        {
            if (b == null || frame == null) { SetFrame(null); return; }
            var rt = b.transform as RectTransform;
            if (rt == null) { SetFrame(null); return; }
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 p0 = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
            Vector2 p2 = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
            Vector2 l0, l2;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, p0, null, out l0);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, p2, null, out l2);
            frame.anchoredPosition = (l0 + l2) * 0.5f;
            frame.sizeDelta = new Vector2(Mathf.Abs(l2.x - l0.x) + 14f, Mathf.Abs(l2.y - l0.y) + 14f);
            SetFrame(b);
        }

        void SetFrame(Button b)
        {
            if (frame == null) return;
            frame.gameObject.SetActive(b != null);
        }
    }
}
