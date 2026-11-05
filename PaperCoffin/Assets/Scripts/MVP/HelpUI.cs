using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace PaperCoffin.MVP
{
    // ========== 游戏说明书（角落小字，悬停浮现；查看时暂停游戏，不影响流程） ==========
    public static class HelpUI
    {
        static Canvas canvas;
        static Button toggleBtn;
        static GameObject panel;
        static float prevTimeScale = 1f;

        const float CONTENT_W = 1100f;

        public static void Create(Transform parent)
        {
            if (canvas != null) return;
            // order 300：高于开场界面(200)/对峙(80)/结局(100)，开场页与游戏内都可见
            canvas = UIFactory.CreateCanvas("HelpUI", 300, parent);

            // 右下角贴角小字：平时淡到几乎隐形，鼠标悬停才亮起
            toggleBtn = UIFactory.CreateButton(canvas.transform, "helpBtn", Vector2.zero, new Vector2(96, 34),
                new Color(0.10f, 0.07f, 0.05f, 0.12f));
            var btnRt = (RectTransform)toggleBtn.transform;
            btnRt.anchorMin = new Vector2(1f, 0f);
            btnRt.anchorMax = new Vector2(1f, 0f);
            btnRt.pivot = new Vector2(1f, 0f);
            btnRt.anchoredPosition = new Vector2(18, 18);
            var btnImg = toggleBtn.GetComponent<Image>();
            btnImg.raycastTarget = true;
            var btnText = UIFactory.CreateText(toggleBtn.transform, "helpBtnText", "说明书", 14, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(96, 34));
            btnText.color = new Color(0.74f, 0.66f, 0.54f, 0.45f);
            var outline = btnText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
            outline.effectDistance = new Vector2(1, -1);
            toggleBtn.onClick.AddListener(Toggle);

            // 悬停浮现
            var ev = toggleBtn.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { btnImg.color = new Color(0.10f, 0.07f, 0.05f, 0.55f); btnText.color = new Color(0.95f, 0.90f, 0.82f, 1f); });
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { btnImg.color = new Color(0.10f, 0.07f, 0.05f, 0.12f); btnText.color = new Color(0.74f, 0.66f, 0.54f, 0.5f); });
            ev.triggers.Add(enter);
            ev.triggers.Add(exit);

            BuildPanel();
        }

        static void BuildPanel()
        {
            panel = new GameObject("HelpPanel", typeof(RectTransform));
            panel.transform.SetParent(canvas.transform, false);
            var panelRt = (RectTransform)panel.transform;
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            // 全屏暗罩（点击穿透拦截）
            var shade = UIFactory.CreateImage(panel.transform, "shade", Vector2.zero, new Vector2(1920, 1080));
            shade.color = new Color(0f, 0f, 0f, 0.62f);
            shade.raycastTarget = true;

            // 中央面板
            var box = UIFactory.CreateImage(panel.transform, "box", Vector2.zero, new Vector2(1280, 880));
            box.color = new Color(0.115f, 0.085f, 0.06f, 0.98f);
            var frame = box.gameObject.AddComponent<Outline>();
            frame.effectColor = new Color(0.55f, 0.20f, 0.12f, 0.9f);
            frame.effectDistance = new Vector2(3, -3);

            var title = UIFactory.CreateText(box.transform, "title", "纸 灵 · 游 戏 说 明 书", 46, TextAnchor.MiddleCenter, new Vector2(0, 350), new Vector2(1100, 80));
            title.color = new Color(0.94f, 0.90f, 0.82f, 1f);
            var titleOut = title.gameObject.AddComponent<Outline>();
            titleOut.effectColor = new Color(0.45f, 0.16f, 0.10f, 1f);
            titleOut.effectDistance = new Vector2(3, -3);

            var sep = UIFactory.CreateImage(box.transform, "sep", new Vector2(0, 300), new Vector2(1080, 3));
            sep.color = new Color(0.55f, 0.20f, 0.12f, 0.75f);

            // 滚动区域（content 左上原点对齐，固定高度，杜绝显示不全）
            var viewport = UIFactory.CreateImage(box.transform, "viewport", new Vector2(-8, -20), new Vector2(1160, 560));
            viewport.color = new Color(0.075f, 0.055f, 0.04f, 0.6f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = new GameObject("content", typeof(RectTransform), typeof(Text));
            content.transform.SetParent(viewport.transform, false);
            var contentRt = (RectTransform)content.transform;
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(0, 1);
            contentRt.pivot = new Vector2(0, 1);
            contentRt.anchoredPosition = new Vector2(20, 0);
            contentRt.sizeDelta = new Vector2(CONTENT_W, 2600);

            var body = content.GetComponent<Text>();
            body.font = UIFactory.GetFont();
            body.text = BuildManual();
            body.fontSize = 28;
            body.lineSpacing = 1.25f;
            body.alignment = TextAnchor.UpperLeft;
            body.color = new Color(0.92f, 0.88f, 0.80f, 1f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.raycastTarget = false;

            var scroll = box.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = (RectTransform)viewport.transform;
            scroll.content = (RectTransform)content.transform;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            // 细滚动条（暗示内容可滚动；初值置顶，防止 ScrollRect 从底部初始化）
            var sbGo = new GameObject("scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(box.transform, false);
            var sbRt = (RectTransform)sbGo.transform;
            sbRt.anchorMin = new Vector2(1, 0.5f);
            sbRt.anchorMax = new Vector2(1, 0.5f);
            sbRt.pivot = new Vector2(1, 0.5f);
            sbRt.anchoredPosition = new Vector2(-18, -20);
            sbRt.sizeDelta = new Vector2(10, 560);
            sbGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

            var handle = new GameObject("handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(sbGo.transform, false);
            handle.GetComponent<Image>().color = new Color(0.62f, 0.28f, 0.16f, 0.85f);

            var sb = sbGo.GetComponent<Scrollbar>();
            sb.handleRect = (RectTransform)handle.transform;
            sb.targetGraphic = handle.GetComponent<Image>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.value = 1f;
            scroll.verticalScrollbar = sb;

            var closeBtn = UIFactory.CreateButton(box.transform, "closeBtn", new Vector2(0, -390), new Vector2(260, 72),
                new Color(0.45f, 0.16f, 0.10f, 0.9f));
            var closeText = UIFactory.CreateText(closeBtn.transform, "closeText", "收 起", 32, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(260, 72));
            closeText.color = new Color(0.96f, 0.93f, 0.86f, 1f);
            closeBtn.onClick.AddListener(Close);

            // 面板构建完成后再隐藏（保证 preferredHeight 计算正确）
            panel.SetActive(false);
        }

        static void Toggle()
        {
            if (panel.activeSelf) Close();
            else Open();
        }

        static void Open()
        {
            prevTimeScale = Time.timeScale;
            Time.timeScale = 0f; // 查看时游戏完全暂停，不影响任何计时/对峙/走神判定
            panel.SetActive(true);
            // 正文高度：固定 2600 兜底，preferredHeight 只作上限；随后强制立即布局并置顶
            var contentRt = (RectTransform)panel.transform.Find("box/viewport/content");
            var body = contentRt.GetComponent<Text>();
            float h = Mathf.Max(2600f, body.preferredHeight + 40f);
            contentRt.sizeDelta = new Vector2(CONTENT_W, h);
            Canvas.ForceUpdateCanvases(); // 布局立即生效，避免下一帧重置滚动位置
            var scroll = panel.transform.Find("box").GetComponent<ScrollRect>();
            if (scroll.verticalScrollbar != null) scroll.verticalScrollbar.value = 1f;
            scroll.verticalNormalizedPosition = 1f;
        }

        static void Close()
        {
            panel.SetActive(false);
            Time.timeScale = prevTimeScale;
        }

        static string BuildManual()
        {
            var sb = new StringBuilder();
            sb.AppendLine("【" + MVPVersion.Label + "】");
            sb.AppendLine("  " + MVPVersion.BuildNote);
            sb.AppendLine("  本版融合：可通关 9 房间 MVP + 郑瑞航关卡工程（存档 / 阅读面板 / 音频分层）");
            sb.AppendLine("  + 吴宇桐第 4 批纸灵形象 + 全员最新配音与美术。");
            sb.AppendLine();
            sb.AppendLine("【玩法目标】");
            sb.AppendLine("  收集 红纸、蜡烛、骨粉、毛笔 四件祭物，在祠堂对面的中堂完成仪式，");
            sb.AppendLine("  把「它」送回锁灵阵。集齐前会有「它」出没，注意保持心气。");
            sb.AppendLine();
            sb.AppendLine("【心气与积温】");
            sb.AppendLine("  · 心气＝命。心气掉光即死，回到最近一次插香的房间重来。");
            sb.AppendLine("  · 积温＝红色条。香炉燃香时积温缓缓上升，满 100 心气 +1。");
            sb.AppendLine("  · 电话响铃必须去接，久不接听会流失积温，积温耗尽会掉心气。");
            sb.AppendLine();
            sb.AppendLine("【仪式与压力】");
            sb.AppendLine("  · 辅助/纯脑机模式开局先进行 30 秒「仪式」：静坐不动，让纸灵读取你的心神。");
            sb.AppendLine("    读不到信号可重试；两次失败后可走「凡人之路」（无脑环联动）。");
            sb.AppendLine("  · 顶部「压力」条实时反映你的紧张程度（脑环连接时为真实脑波，");
            sb.AppendLine("    未连接时为游戏内模拟）。压力超过 70%，宅子会回应你的恐惧——");
            sb.AppendLine("    暗角加深、血色晕染、心跳声起。遭遇纸灵、被袭击都会让压力骤升。");
            sb.AppendLine();
            sb.AppendLine("【操作方式】");
            sb.AppendLine("  · 纯鼠标模式：A/D 或右下角「转身」切换视向（中央走廊四视角）；观察场景，点击可疑物品交互。\n    可交互物中心有缓慢呼吸的暖色亮点；按 H 可一键显示/隐藏。画面不画整件物品轮廓，也不显示悬停名称。");
            sb.AppendLine("  · 两者辅助：脑机压力联动氛围，鼠标点击交互。\n  · 纯脑机扫描：自动轮流高亮可交互项，眨眼确认；不碰鼠标键盘。");
            sb.AppendLine("  · 纸条 / 日记 / 花名册：现在会摊开成一张可翻页的纸，点「合上」或 Esc 收起。");
            sb.AppendLine("  · A / D 键可转头；H 开关交互亮点；Esc 无用（这不是选项，是提醒：别闭眼）。");
            sb.AppendLine();
            sb.AppendLine("【香炉 = 存档点】");
            sb.AppendLine("  插香会保存当前进度并持续聚气。但香是消耗品，省着用。");
            sb.AppendLine("  心气越低，香炉聚气越快——它怕你死在这里，帮你续命。");
            sb.AppendLine();
            sb.AppendLine("【重要物品】");
            sb.AppendLine("  · 残缺的钥匙：纸人堆里翻出，可去卧室天平『以物易物』。");
            sb.AppendLine("  · 灵眼：骷髅眼窝、书房书架深处各一颗（天平需要的灵物）。");
            sb.AppendLine("  · 天平：灵物置左，凡物置右，置换出完整钥匙 / 完整书册。");
            sb.AppendLine("  · 蜡烛：主厅角落的木盒里（用神龛钥匙开），对峙时护住你并掉落红纸，蜡烛不会消失。");
            sb.AppendLine("  · 红纸：被纸灵袭击时蜡烛救你一命，它也会掉落红纸。");
            sb.AppendLine("  · 骷髅头：取下卧室骷髅的头，投入天井枯井，井底会还你骨粉。");
            sb.AppendLine("  · 毛笔：中堂，香案下的笔架。");
            sb.AppendLine();
            sb.AppendLine("【关于「它」】");
            sb.AppendLine("  · 「它来了。」——听到这句，立刻环顾四周。不要闭眼。");
            sb.AppendLine("  · 对峙时：纯鼠标用鼠标停在缝合口；纯脑机自动扫描三个缝合口，眨眼锁定。");
            sb.AppendLine("  · 蜡烛驱散它一次；剩下的，靠你的心气撑到仪式完成。");
            sb.AppendLine();
            sb.AppendLine("【脑机小贴士】");
            sb.AppendLine("  当前版本真实头环主要驱动压力/氛围；左右注视尚未接入，\n  对峙请使用鼠标，或选择纯脑机扫描模式。");
            sb.AppendLine("  放松、放空，是你唯一的武器。");
            return sb.ToString();
        }
    }
}
