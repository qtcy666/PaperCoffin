using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ========== 天平置换（2 次） ==========
    public static class ScalePuzzleUI
    {
        static Canvas canvas;
        static MVPGame game;
        static int swapCount = 0;
        static ItemId leftPlaced = ItemId.None;
        static ItemId rightPlaced = ItemId.None;
        static Text leftSlot, rightSlot;

        public static void Open(MVPGame g)
        {
            if (canvas != null) return;
            game = g;
            swapCount = 0;
            leftPlaced = rightPlaced = ItemId.None;
            canvas = UIFactory.CreateCanvas("Scale", 60, g.transform);
            var bg = UIFactory.CreateImage(canvas.transform, "bg", Vector2.zero, new Vector2(1920, 1080));
            bg.color = new Color(0.03f, 0.02f, 0.02f, 0.96f);

            UIFactory.CreateText(canvas.transform, "title", "天平置换", 56, TextAnchor.MiddleCenter, new Vector2(0, 420), new Vector2(800, 70));
            UIFactory.CreateText(canvas.transform, "hint", "『以物易物，各得其所。灵物置左，凡物置右。』\n点击托盘放入物品，再点【置换】。", 28, TextAnchor.MiddleCenter, new Vector2(0, 340), new Vector2(1400, 90));

            // 左托盘
            var leftPanel = UIFactory.CreateButton(canvas.transform, "leftPanel", new Vector2(-420, 0), new Vector2(460, 360), new Color(0.16f, 0.12f, 0.10f, 0.9f));
            UIFactory.CreateText(leftPanel.transform, "t", "左盘（灵物）", 30, TextAnchor.MiddleCenter, new Vector2(0, 130), new Vector2(420, 40));
            leftSlot = UIFactory.CreateText(leftPanel.transform, "slot", "空（点击放入）", 40, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(420, 60));
            int li = 0;
            leftPanel.onClick.AddListener(() => PickForSlot(li));

            // 右托盘
            var rightPanel = UIFactory.CreateButton(canvas.transform, "rightPanel", new Vector2(420, 0), new Vector2(460, 360), new Color(0.14f, 0.10f, 0.08f, 0.9f));
            UIFactory.CreateText(rightPanel.transform, "t", "右盘（凡物）", 30, TextAnchor.MiddleCenter, new Vector2(0, 130), new Vector2(420, 40));
            rightSlot = UIFactory.CreateText(rightPanel.transform, "slot", "空（点击放入）", 40, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(420, 60));
            int ri = 1;
            rightPanel.onClick.AddListener(() => PickForSlot(ri));

            // 交换按钮
            var swapBtn = UIFactory.CreateButton(canvas.transform, "swap", new Vector2(0, -160), new Vector2(360, 96), new Color(0.28f, 0.14f, 0.08f, 0.95f));
            UIFactory.CreateText(swapBtn.transform, "t", "置换", 40, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(350, 88));
            swapBtn.onClick.AddListener(() => DoSwap());

            // 关闭
            var closeBtn = UIFactory.CreateButton(canvas.transform, "close", new Vector2(0, -420), new Vector2(260, 76), new Color(0.12f, 0.10f, 0.08f, 0.9f));
            UIFactory.CreateText(closeBtn.transform, "t", "收起", 30, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(250, 70));
            closeBtn.onClick.AddListener(Close);
        }

        static void PickForSlot(int slot)
        {
            var st = game.state;
            bool swap2 = st.HasFlag("swap1_done") && st.Has(ItemId.BrokenBook) && !st.HasFlag("swap2_done");
            if (slot == 0)
            {
                if (leftPlaced != ItemId.None) { Toast.Show("左盘已放：" + Items.Name(leftPlaced)); return; }
                if (!st.Has(ItemId.SpiritEye)) { Toast.Show("左盘放灵物——你还没有『灵眼』。"); return; }
                leftPlaced = ItemId.SpiritEye;
                if (leftSlot != null) leftSlot.text = "灵眼";
                Toast.Show("灵眼放入左盘。");
            }
            else
            {
                if (rightPlaced != ItemId.None) { Toast.Show("右盘已放：" + Items.Name(rightPlaced)); return; }
                ItemId need = swap2 ? ItemId.BrokenBook : ItemId.BrokenKey;
                if (!st.Has(need)) { Toast.Show(swap2 ? "右盘放凡物——你还没有『残缺的书』。" : "右盘放凡物——你还没有『残缺的钥匙』。"); return; }
                rightPlaced = need;
                if (rightSlot != null) rightSlot.text = Items.Name(need);
                Toast.Show($"{Items.Name(need)}放入右盘。");
            }
        }

        static void DoSwap()
        {
            var st = game.state;
            // 规则：灵眼 + 残缺钥匙 → 完整钥匙（swap1，必须优先）；灵眼 + 残缺的书 → 完整的书（swap2，之后）
            bool swap2 = st.HasFlag("swap1_done") && st.Has(ItemId.BrokenBook) && !st.HasFlag("swap2_done");
            if (leftPlaced != ItemId.SpiritEye) { Toast.Show("先把『灵眼』放进左盘（点击左盘）。"); return; }
            ItemId need = swap2 ? ItemId.BrokenBook : ItemId.BrokenKey;
            if (rightPlaced != need) { Toast.Show($"先把『{Items.Name(need)}』放进右盘（点击右盘）。"); return; }

            // 跳脸遮屏
            var mask = UIFactory.CreateImage(canvas.transform, "mask", Vector2.zero, new Vector2(1920, 1080));
            mask.color = new Color(0, 0, 0, 0.98f);
            mask.transform.SetAsLastSibling();
            var scare = UIFactory.CreateText(canvas.transform, "scare", "！！", 220, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 400));
            scare.transform.SetAsLastSibling();
            scare.color = new Color(0.9f, 0.15f, 0.1f, 0.95f);
            Toast.Show("……");

            // 换道具
            st.Remove(leftPlaced);
            if (swap2)
            {
                st.Remove(rightPlaced);
                st.Add(ItemId.FullBook);
                st.SetFlag("swap2_done");
            }
            else
            {
                st.Remove(rightPlaced);
                st.Add(ItemId.FullKey);
                st.SetFlag("swap1_done");
            }
            leftPlaced = rightPlaced = ItemId.None;
            if (leftSlot != null) leftSlot.text = "空（点击放入）";
            if (rightSlot != null) rightSlot.text = "空（点击放入）";

            // 恢复
            CoroutineRunner r = canvas.GetComponent<CoroutineRunner>();
            if (r == null) r = canvas.gameObject.AddComponent<CoroutineRunner>();
            r.StartTask(CloseMask(mask, scare));
        }

        static System.Collections.IEnumerator CloseMask(Image mask, Text scare)
        {
            yield return new WaitForSeconds(0.6f);
            if (mask != null) Object.Destroy(mask.gameObject);
            if (scare != null) Object.Destroy(scare.gameObject);
            var st = game.state;
            Toast.Show(st.HasFlag("swap2_done") ? "置换完成：灵眼 + 残缺的书 → 完整的书（含男主人日记与机关解法）" : "置换完成：灵眼 + 残缺的钥匙 → 完整钥匙");
            if (st.HasFlag("swap2_done"))
            {
                // 收尾：提示机关盒可用
                Toast.Show("完整的书最后一页写着瞳眼机关的排列之法。");
            }
        }

        static void Close()
        {
            if (canvas == null) return;
            Object.Destroy(canvas.gameObject);
            canvas = null;
        }
    }

    // ========== 瞳眼机关盒（4 瞳眼两两交换） ==========
    public static class EyePuzzleUI
    {
        static Canvas canvas;
        static MVPGame game;
        static int[] slots = { 0, 1, 2, 3 };   // 0=右上,1=右下,2=左上,3=左下
        static int selected = -1;
        // 解法（完整书末页）：左上→右上→右下→左下（示意）
        static readonly int[] solution = { 2, 0, 1, 3 };

        public static void Open(MVPGame g)
        {
            if (canvas != null) return;
            game = g;
            slots = new int[] { 0, 1, 2, 3 };   // 每次打开重置（防止中途退出后再开是中间状态）
            selected = -1;
            canvas = UIFactory.CreateCanvas("EyePuzzle", 60, g.transform);
            var bg = UIFactory.CreateImage(canvas.transform, "bg", Vector2.zero, new Vector2(1920, 1080));
            bg.color = new Color(0.04f, 0.02f, 0.02f, 0.96f);
            UIFactory.CreateText(canvas.transform, "title", "瞳眼机关盒", 52, TextAnchor.MiddleCenter, new Vector2(0, 420), new Vector2(800, 70));
            UIFactory.CreateText(canvas.transform, "hint", "四个瞳眼可两两交换。按完整的书末页排列。", 28, TextAnchor.MiddleCenter, new Vector2(0, 350), new Vector2(1500, 44));

            // 4 个瞳眼按钮
            Vector2[] pos = { new Vector2(240, 180), new Vector2(240, -180), new Vector2(-240, 180), new Vector2(-240, -180) };
            string[] names = { "右上", "右下", "左上", "左下" };
            Button[] btns = new Button[4];
            Text[] labels = new Text[4];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = UIFactory.CreateButton(canvas.transform, $"eye{i}", pos[i], new Vector2(220, 220), new Color(0.2f, 0.1f, 0.06f, 0.95f));
                var lbl = UIFactory.CreateText(b.transform, "lbl", "瞳", 90, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(200, 200));
                lbl.color = new Color(0.85f, 0.35f, 0.2f, 1f);
                b.onClick.AddListener(() => ClickEye(idx));
                btns[i] = b; labels[i] = lbl;
            }

            var closeBtn = UIFactory.CreateButton(canvas.transform, "close", new Vector2(0, -440), new Vector2(260, 76), new Color(0.12f, 0.10f, 0.08f, 0.9f));
            UIFactory.CreateText(closeBtn.transform, "t", "收起", 30, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(250, 70));
            closeBtn.onClick.AddListener(Close);
        }

        static void ClickEye(int idx)
        {
            if (selected < 0) { selected = idx; Toast.Show("已选中：先点另一个瞳眼交换位置。"); return; }
            if (selected == idx) { selected = -1; Toast.Show("已取消选择。"); return; }
            // 交换
            (slots[selected], slots[idx]) = (slots[idx], slots[selected]);
            selected = -1;
            // 检查解法
            bool ok = true;
            for (int i = 0; i < 4; i++) if (slots[i] != solution[i]) ok = false;
            if (ok)
            {
                game.state.Add(ItemId.CentralHallKey);
                Story.Say(game, "v_s4_3_03");
                Close();
            }
            else Toast.Show("排列不对……再试试。");
        }

        static void Close()
        {
            if (canvas == null) return;
            Object.Destroy(canvas.gameObject);
            canvas = null;
        }
    }
}
