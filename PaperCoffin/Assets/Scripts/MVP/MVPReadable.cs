using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 全屏阅读面板（融合郑瑞航关卡工程 ReadablePanel 的阅读体验）
    //   - 纸条 / 日记 / 花名册等长文本不再只用一行 Toast，而是摊开一张纸
    //   - 超长文本自动按句号/换行分页，支持上一页 / 下一页
    //   - 关闭方式：点「合上」、Esc、鼠标右键、点击纸面外的暗背景
    //   - 与纯脑机扫描兼容：三个按钮都会进入扫描环（画布名 Readable）
    // ======================================================================
    public static class ReadableUI
    {
        public static bool IsOpen { get { return canvas != null; } }

        static Canvas canvas;
        static Text titleText;
        static Text bodyText;
        static Text pageText;
        static Button prevBtn;
        static Button nextBtn;
        static List<string> pages = new List<string>();
        static int pageIndex;
        static Action onClose;

        static readonly Color Paper = new Color(0.855f, 0.815f, 0.735f, 1f);
        static readonly Color Ink = new Color(0.16f, 0.13f, 0.11f, 1f);
        static readonly Color InkDim = new Color(0.36f, 0.31f, 0.26f, 1f);
        static readonly Color Seal = new Color(0.55f, 0.16f, 0.13f, 1f);

        /// <summary>打开单页阅读面板。</summary>
        public static void Show(string title, string body, Action close = null)
        {
            Show(title, new List<string> { body ?? string.Empty }, close);
        }

        /// <summary>打开多页阅读面板。</summary>
        public static void Show(string title, IList<string> pageList, Action close = null)
        {
            if (MVPGame.I == null) return;
            CloseImmediate();

            pages = new List<string>();
            if (pageList != null)
            {
                foreach (var p in pageList)
                    if (!string.IsNullOrEmpty(p)) pages.Add(p);
            }
            if (pages.Count == 0) pages.Add(string.Empty);
            pageIndex = 0;
            onClose = close;

            canvas = UIFactory.CreateCanvas("Readable", 150, MVPGame.I.transform);

            // 全屏暗背景：点击纸面之外合上。
            var backdrop = UIFactory.CreateImage(canvas.transform, "backdrop", Vector2.zero, new Vector2(1960, 1120));
            backdrop.color = new Color(0f, 0f, 0f, 0.78f);
            backdrop.raycastTarget = true;
            var backBtn = backdrop.gameObject.AddComponent<Button>();
            backBtn.transition = Selectable.Transition.None;
            backBtn.onClick.AddListener(Close);

            // 纸面：双层，外层做旧纸边，内层正文。
            var edge = UIFactory.CreateImage(canvas.transform, "paperEdge", Vector2.zero, new Vector2(1300, 880));
            edge.color = new Color(0.48f, 0.42f, 0.34f, 1f);
            edge.raycastTarget = true;

            var panel = UIFactory.CreateImage(edge.transform, "paper", Vector2.zero, new Vector2(1276, 856));
            panel.color = Paper;

            // 纸纹：几道极淡的竖线，避免纯色平板。
            for (int i = 0; i < 7; i++)
            {
                var grain = UIFactory.CreateImage(panel.transform, "grain" + i,
                    new Vector2(-540 + i * 180, 0), new Vector2(1, 800));
                grain.color = new Color(0.55f, 0.48f, 0.38f, 0.10f);
                grain.raycastTarget = false;
            }

            titleText = UIFactory.CreateText(panel.transform, "title", title, 42, TextAnchor.MiddleCenter,
                new Vector2(0, 350), new Vector2(1100, 64));
            titleText.color = Seal;
            titleText.fontStyle = FontStyle.Bold;

            var lineTop = UIFactory.CreateImage(panel.transform, "lineTop", new Vector2(0, 300), new Vector2(980, 2));
            lineTop.color = new Color(Seal.r, Seal.g, Seal.b, 0.55f);
            lineTop.raycastTarget = false;
            var lineBottom = UIFactory.CreateImage(panel.transform, "lineBottom", new Vector2(0, -330), new Vector2(980, 2));
            lineBottom.color = new Color(InkDim.r, InkDim.g, InkDim.b, 0.35f);
            lineBottom.raycastTarget = false;

            bodyText = UIFactory.CreateText(panel.transform, "body", "", 27, TextAnchor.UpperLeft,
                new Vector2(0, -20), new Vector2(1090, 590));
            bodyText.color = Ink;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.lineSpacing = 1.45f;
            bodyText.raycastTarget = false;

            pageText = UIFactory.CreateText(panel.transform, "page", "", 20, TextAnchor.MiddleCenter,
                new Vector2(0, -300), new Vector2(300, 30));
            pageText.color = InkDim;
            pageText.raycastTarget = false;

            prevBtn = MakeButton(panel.transform, "ReadablePrev", "上一页", new Vector2(-250, -382), new Vector2(150, 54));
            prevBtn.onClick.AddListener(Prev);
            nextBtn = MakeButton(panel.transform, "ReadableNext", "下一页", new Vector2(0, -382), new Vector2(150, 54));
            nextBtn.onClick.AddListener(Next);
            var closeBtn = MakeButton(panel.transform, "ReadableClose", "合 上", new Vector2(250, -382), new Vector2(150, 54));
            closeBtn.onClick.AddListener(Close);

            RenderPage();
        }

        static Button MakeButton(Transform parent, string name, string label, Vector2 pos, Vector2 size)
        {
            var btn = UIFactory.CreateButton(parent, name, pos, size, new Color(0.20f, 0.16f, 0.13f, 0.92f));
            var text = UIFactory.CreateText(btn.transform, "Label", label, 22, TextAnchor.MiddleCenter, Vector2.zero, size);
            text.color = new Color(0.93f, 0.86f, 0.72f, 1f);
            text.raycastTarget = false;
            return btn;
        }

        static void RenderPage()
        {
            if (bodyText == null) return;
            pageIndex = Mathf.Clamp(pageIndex, 0, pages.Count - 1);
            bodyText.text = pages[pageIndex];
            bool multi = pages.Count > 1;
            if (pageText != null)
            {
                pageText.text = multi ? (pageIndex + 1) + " / " + pages.Count : "";
                pageText.gameObject.SetActive(true);
            }
            if (prevBtn != null)
            {
                prevBtn.gameObject.SetActive(multi);
                prevBtn.interactable = pageIndex > 0;
            }
            if (nextBtn != null)
            {
                nextBtn.gameObject.SetActive(multi);
                nextBtn.interactable = pageIndex < pages.Count - 1;
            }
        }

        public static void Next()
        {
            if (pageIndex < pages.Count - 1) { pageIndex++; RenderPage(); }
        }

        public static void Prev()
        {
            if (pageIndex > 0) { pageIndex--; RenderPage(); }
        }

        /// <summary>由 MVPGame.Update 调用：Esc / 右键合上。</summary>
        public static void Tick()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) Close();
        }

        public static void Close()
        {
            if (canvas == null) return;
            var closing = canvas;
            canvas = null;
            UnityEngine.Object.Destroy(closing.gameObject);
            var cb = onClose;
            onClose = null;
            if (cb != null) cb();
        }

        static void CloseImmediate()
        {
            if (canvas != null)
            {
                UnityEngine.Object.Destroy(canvas.gameObject);
                canvas = null;
            }
            onClose = null;
        }

        /// <summary>把一段文本按句末标点切成适合一页阅读的段落。</summary>
        public static List<string> Paginate(string text, int maxChars = 300)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) { result.Add(string.Empty); return result; }
            int i = 0;
            while (i < text.Length)
            {
                int len = Mathf.Min(maxChars, text.Length - i);
                if (i + len < text.Length)
                {
                    int cut = text.LastIndexOfAny(new[] { '\n', '。', '！', '？', '；' }, i + len - 1, len);
                    if (cut > i + maxChars / 2) len = cut - i + 1;
                }
                result.Add(text.Substring(i, len).Trim());
                i += len;
            }
            return result;
        }
    }
}
