using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    /// <summary>
    /// 脑机设置面板：在游戏内启动/停止桥、查看状态与日志。
    /// 键盘 B 或开场页「脑机设置」按钮打开；Esc 关闭。
    /// </summary>
    public static class BCISettingsUI
    {
        static readonly Color PanelBg = new Color(0.09f, 0.07f, 0.06f, 0.97f);
        static readonly Color Gold = new Color(0.92f, 0.80f, 0.58f, 1f);
        static readonly Color TextCol = new Color(0.86f, 0.82f, 0.76f, 1f);

        static Canvas canvas;
        static Text stateText;
        static Text logText;
        static Text hintText;
        static Button startBtn;
        static Button restartBtn;
        static Button stopBtn;
        static float nextRefresh;

        public static bool IsVisible => canvas != null;

        public static void Toggle()
        {
            if (canvas != null) Hide();
            else Show();
        }

        public static void Show()
        {
            if (canvas != null) return;
            Build();
            Refresh();
        }

        public static void Hide()
        {
            if (canvas == null) return;
            var c = canvas;
            canvas = null;
            Object.Destroy(c.gameObject);
        }

        public static void Tick()
        {
            if (canvas == null) return;
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;
            Refresh();
        }

        static void Build()
        {
            canvas = UIFactory.CreateCanvas("BCISettings", 1200, null);

            // 半透明遮罩：点击空白处关闭
            var dim = UIFactory.CreateImage(canvas.transform, "dim", Vector2.zero, new Vector2(1920, 1080));
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            dim.raycastTarget = true;
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Hide);

            var panel = UIFactory.CreateImage(canvas.transform, "panel", Vector2.zero, new Vector2(980, 660));
            panel.color = PanelBg;
            panel.raycastTarget = true;
            var outline = panel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.35f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var title = UIFactory.CreateText(panel.transform, "title", "脑机连接", 40, TextAnchor.MiddleCenter, new Vector2(0, 278), new Vector2(700, 52));
            title.color = Gold;
            title.raycastTarget = false;

            stateText = UIFactory.CreateText(panel.transform, "state", "", 25, TextAnchor.MiddleCenter, new Vector2(0, 218), new Vector2(880, 40));
            stateText.raycastTarget = false;

            var sep = UIFactory.CreateImage(panel.transform, "sep", new Vector2(0, 184), new Vector2(880, 2));
            sep.color = new Color(Gold.r, Gold.g, Gold.b, 0.22f);
            sep.raycastTarget = false;

            var logBg = UIFactory.CreateImage(panel.transform, "logBg", new Vector2(0, 30), new Vector2(880, 268));
            logBg.color = new Color(0.03f, 0.03f, 0.03f, 0.85f);
            logBg.raycastTarget = false;

            logText = UIFactory.CreateText(panel.transform, "log", "", 17, TextAnchor.UpperLeft, new Vector2(0, 158), new Vector2(840, 248));
            logText.color = new Color(0.72f, 0.76f, 0.68f, 1f);
            logText.horizontalOverflow = HorizontalWrapMode.Wrap;
            logText.verticalOverflow = VerticalWrapMode.Truncate;
            logText.raycastTarget = false;

            startBtn = MakeButton(panel.transform, "startBtn", "启动脑机", new Vector2(-320, -180), new Color(0.34f, 0.22f, 0.12f, 1f));
            startBtn.onClick.AddListener(() => BCIBridgeLauncher.StartAsync(false));

            restartBtn = MakeButton(panel.transform, "restartBtn", "重新扫描", new Vector2(0, -180), new Color(0.20f, 0.18f, 0.14f, 1f));
            restartBtn.onClick.AddListener(() => BCIBridgeLauncher.Restart());

            stopBtn = MakeButton(panel.transform, "stopBtn", "停止", new Vector2(320, -180), new Color(0.22f, 0.12f, 0.11f, 1f));
            stopBtn.onClick.AddListener(() => BCIBridgeLauncher.Stop());

            var closeBtn = MakeButton(panel.transform, "closeBtn", "关闭", new Vector2(0, -262), new Color(0.13f, 0.11f, 0.09f, 1f));
            closeBtn.onClick.AddListener(Hide);

            hintText = UIFactory.CreateText(panel.transform, "hint", "", 17, TextAnchor.MiddleCenter, new Vector2(0, -312), new Vector2(900, 32));
            hintText.color = new Color(0.62f, 0.60f, 0.55f, 1f);
            hintText.raycastTarget = false;
        }

        static Button MakeButton(Transform parent, string name, string label, Vector2 pos, Color bg)
        {
            var b = UIFactory.CreateButton(parent, name, pos, new Vector2(280, 68), bg);
            var t = UIFactory.CreateText(b.transform, "Label", label, 26, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(280, 68));
            t.color = new Color(0.96f, 0.90f, 0.80f, 1f);
            t.raycastTarget = false;
            return b;
        }

        static void Refresh()
        {
            if (canvas == null) return;

            var st = BCIBridgeLauncher.Current;
            bool running = BCIBridgeLauncher.Running;
            bool external = st == BCIBridgeLauncher.State.External;

            string state;
            Color color;
            switch (st)
            {
                case BCIBridgeLauncher.State.Running:
                    state = "● 已连接头环，正在向游戏发送数据";
                    color = new Color(0.66f, 0.86f, 0.56f, 1f);
                    break;
                case BCIBridgeLauncher.State.Starting:
                    state = "◐ 桥已启动，正在查找头环…（约 10 秒）";
                    color = new Color(0.88f, 0.76f, 0.44f, 1f);
                    break;
                case BCIBridgeLauncher.State.External:
                    state = "● 已连接（由外部启动的脑机桥）";
                    color = new Color(0.66f, 0.86f, 0.56f, 1f);
                    break;
                case BCIBridgeLauncher.State.NoBinary:
                    state = "✕ 未找到 bci_bridge";
                    color = new Color(0.88f, 0.48f, 0.42f, 1f);
                    break;
                case BCIBridgeLauncher.State.Failed:
                    state = "✕ 连接失败" + (string.IsNullOrEmpty(BCIBridgeLauncher.LastError) ? "" : "：" + BCIBridgeLauncher.LastError);
                    color = new Color(0.88f, 0.48f, 0.42f, 1f);
                    break;
                case BCIBridgeLauncher.State.Stopped:
                    state = "○ 脑机桥已停止";
                    color = new Color(0.62f, 0.60f, 0.55f, 1f);
                    break;
                default:
                    state = "○ 尚未启动脑机桥";
                    color = new Color(0.70f, 0.68f, 0.62f, 1f);
                    break;
            }
            stateText.text = state;
            stateText.color = color;

            var logs = BCIBridgeLauncher.Logs();
            if (logs.Length == 0)
            {
                logText.text = "（暂无日志）\n点「启动脑机」后，这里会显示桥的输出。";
            }
            else
            {
                int take = Mathf.Min(logs.Length, 10);
                var sb = new System.Text.StringBuilder();
                for (int i = logs.Length - take; i < logs.Length; i++)
                {
                    string line = logs[i];
                    if (line.Length > 64) line = line.Substring(0, 64) + "…";
                    sb.AppendLine(line);
                }
                logText.text = sb.ToString();
            }

            startBtn.interactable = !running && !external;
            restartBtn.interactable = !external;
            stopBtn.interactable = running;

            if (st == BCIBridgeLauncher.State.NoBinary)
                hintText.text = "请把 bci_bridge 与游戏放在同一文件夹后重启游戏";
            else if (st == BCIBridgeLauncher.State.Failed)
                hintText.text = "常见原因：头环没开机 / 被手机 Muse App 占用 / 距离超过 1 米";
            else
                hintText.text = "桥运行期间可关闭本面板；按 B 重新打开，Esc 关闭";
        }
    }
}
