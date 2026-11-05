using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 独立背包面板（融合郑瑞航 InventoryPanel 的设计）
    // - HUD「背包 [B]」按钮或 B 键打开；B / Esc / 关闭按钮退出
    // - 14 格：正式图标 + 名称 + 持有数量；右侧显示完整说明
    // - 面板是模态画布，打开时纯脑机扫描只扫面板内的按钮
    // ======================================================================
    public static class BackpackUI
    {
        const int SlotCount = 14;
        static Canvas canvas;
        static GameState state;
        static Text detailTitle;
        static Text detailBody;
        static Text emptyHint;
        static readonly List<Image> slotFrames = new List<Image>();
        static readonly List<Image> slotIcons = new List<Image>();
        static readonly List<Text> slotLabels = new List<Text>();
        static readonly List<Text> slotCounts = new List<Text>();
        static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        static bool open;
        static int selected = -1;

        public static bool IsOpen { get { return open; } }

        static Sprite LoadSprite(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Sprite s;
            if (spriteCache.TryGetValue(name, out s)) return s;
            s = Resources.Load<Sprite>("Art/UI/" + name);
            spriteCache[name] = s;
            return s;
        }

        public static void Create(Transform parent)
        {
            if (canvas != null) return;
            canvas = UIFactory.CreateCanvas("Backpack", 80, parent);

            var overlay = UIFactory.CreateImage(canvas.transform, "overlay", Vector2.zero, new Vector2(1920, 1080));
            overlay.color = new Color(0.01f, 0.005f, 0.004f, 0.88f);
            overlay.raycastTarget = true;

            var panel = UIFactory.CreateImage(canvas.transform, "panel", Vector2.zero, new Vector2(1580, 900));
            panel.color = new Color(0.055f, 0.042f, 0.034f, 0.98f);
            panel.raycastTarget = true;

            var border = UIFactory.CreateImage(canvas.transform, "border", Vector2.zero, new Vector2(1592, 912));
            border.color = new Color(0.62f, 0.42f, 0.24f, 0.35f);
            border.raycastTarget = false;
            border.transform.SetSiblingIndex(panel.transform.GetSiblingIndex());

            var title = UIFactory.CreateText(canvas.transform, "title", "背　包", 54, TextAnchor.MiddleCenter,
                new Vector2(0, 390), new Vector2(800, 70));
            title.color = new Color(0.94f, 0.82f, 0.58f, 1f);

            var tip = UIFactory.CreateText(canvas.transform, "tip", "按 B 或 Esc 关闭 · 点击物品查看说明", 22,
                TextAnchor.MiddleCenter, new Vector2(0, 340), new Vector2(900, 34));
            tip.color = new Color(0.66f, 0.60f, 0.52f, 1f);

            var close = UIFactory.CreateButton(canvas.transform, "BackpackClose", new Vector2(700, 392),
                new Vector2(120, 52), new Color(0.28f, 0.12f, 0.09f, 1f));
            var closeLabel = UIFactory.CreateText(close.transform, "Label", "关闭", 24, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(120, 52));
            closeLabel.color = new Color(0.96f, 0.88f, 0.74f, 1f);
            closeLabel.raycastTarget = false;
            close.onClick.AddListener(Close);

            var divider = UIFactory.CreateImage(canvas.transform, "divider", new Vector2(420, -30),
                new Vector2(2, 660));
            divider.color = new Color(0.62f, 0.42f, 0.24f, 0.22f);
            divider.raycastTarget = false;

            for (int i = 0; i < SlotCount; i++)
            {
                int col = i % 7;
                int row = i / 7;
                var pos = new Vector2(-690 + col * 172, 165 - row * 205);
                var btn = UIFactory.CreateButton(canvas.transform, "bag_slot" + i, pos,
                    new Vector2(150, 176), new Color(0.09f, 0.07f, 0.055f, 0.92f));

                var frame = UIFactory.CreateImage(btn.transform, "frame", Vector2.zero, new Vector2(150, 176));
                var frameSprite = LoadSprite("ui_slot_frame");
                if (frameSprite != null) frame.sprite = frameSprite;
                else frame.color = new Color(0.35f, 0.26f, 0.16f, 0.55f);
                frame.raycastTarget = false;

                var icon = UIFactory.CreateImage(btn.transform, "icon", new Vector2(0, 24),
                    new Vector2(92, 92));
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.enabled = false;

                var label = UIFactory.CreateText(btn.transform, "name", "", 19, TextAnchor.MiddleCenter,
                    new Vector2(0, -54), new Vector2(144, 26));
                label.color = new Color(0.94f, 0.86f, 0.72f, 1f);
                label.raycastTarget = false;

                var count = UIFactory.CreateText(btn.transform, "count", "", 20, TextAnchor.MiddleRight,
                    new Vector2(54, 68), new Vector2(44, 24));
                count.color = new Color(1f, 0.82f, 0.52f, 1f);
                count.raycastTarget = false;

                int idx = i;
                btn.onClick.AddListener(() => Select(idx));
                slotFrames.Add(frame);
                slotIcons.Add(icon);
                slotLabels.Add(label);
                slotCounts.Add(count);
            }

            detailTitle = UIFactory.CreateText(canvas.transform, "detailTitle", "", 34, TextAnchor.UpperLeft,
                new Vector2(620, 250), new Vector2(520, 52));
            detailTitle.color = new Color(0.96f, 0.84f, 0.62f, 1f);
            detailTitle.raycastTarget = false;

            detailBody = UIFactory.CreateText(canvas.transform, "detailBody", "", 25, TextAnchor.UpperLeft,
                new Vector2(620, -20), new Vector2(500, 480));
            detailBody.color = new Color(0.88f, 0.84f, 0.78f, 1f);
            detailBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            detailBody.verticalOverflow = VerticalWrapMode.Overflow;
            detailBody.raycastTarget = false;

            emptyHint = UIFactory.CreateText(canvas.transform, "emptyHint", "背包是空的。\n去场景里找找可疑的东西。",
                26, TextAnchor.MiddleCenter, new Vector2(620, -20), new Vector2(480, 160));
            emptyHint.color = new Color(0.62f, 0.58f, 0.52f, 1f);
            emptyHint.raycastTarget = false;

            canvas.gameObject.SetActive(false);
        }

        public static void Toggle(GameState g)
        {
            if (open) Close();
            else Open(g);
        }

        public static void Open(GameState g)
        {
            if (canvas == null) return;
            state = g;
            selected = -1;
            Refresh();
            canvas.gameObject.SetActive(true);
            open = true;
        }

        public static void Close()
        {
            if (canvas == null) return;
            open = false;
            canvas.gameObject.SetActive(false);
        }

        static void Refresh()
        {
            if (state == null) return;
            var list = new List<ItemId>(state.items.Keys);
            for (int i = 0; i < SlotCount; i++)
            {
                if (i < list.Count)
                {
                    var id = list[i];
                    var sprite = LoadSprite("ui_icon_" + Items.IconKey(id));
                    slotIcons[i].sprite = sprite;
                    slotIcons[i].enabled = sprite != null;
                    slotLabels[i].text = Items.Name(id);
                    int n = state.Count(id);
                    slotCounts[i].text = n > 1 ? "x" + n : "";
                    slotFrames[i].color = new Color(1f, 1f, 1f, 0.95f);
                }
                else
                {
                    slotIcons[i].enabled = false;
                    slotLabels[i].text = "";
                    slotCounts[i].text = "";
                    slotFrames[i].color = new Color(0.35f, 0.26f, 0.16f, 0.35f);
                }
            }

            if (list.Count == 0)
            {
                detailTitle.text = "";
                detailBody.text = "";
                emptyHint.gameObject.SetActive(true);
            }
            else
            {
                emptyHint.gameObject.SetActive(false);
                Select(0);
            }
        }

        static void Select(int idx)
        {
            if (state == null) return;
            var list = new List<ItemId>(state.items.Keys);
            if (idx < 0 || idx >= list.Count)
            {
                selected = -1;
                detailTitle.text = "";
                detailBody.text = "点击左侧物品查看说明。";
                return;
            }
            selected = idx;
            var id = list[idx];
            int n = state.Count(id);
            detailTitle.text = Items.Name(id) + (n > 1 ? "  ×" + n : "");
            detailBody.text = Items.Desc(id);
            for (int i = 0; i < SlotCount; i++)
                slotFrames[i].color = i == idx
                    ? new Color(1f, 0.82f, 0.48f, 1f)
                    : new Color(1f, 1f, 1f, 0.95f);
        }
    }
}
