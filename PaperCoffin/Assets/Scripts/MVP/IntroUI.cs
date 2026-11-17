using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    /// <summary>
    /// 开场介绍界面（精致版）：卧室场景图背景 + 暗色罩 + 金色标题 + 装饰线 +
    /// 输入模式选择 + 淡入动画 + 开始按钮。
    /// 点击「开始游戏」后才进入正式流程（进房、BGM、开场对白）。
    /// </summary>
    public static class IntroUI
    {
        static readonly Color Gold = new Color(0.92f, 0.80f, 0.58f, 1f);
        static readonly Color GoldDim = new Color(0.65f, 0.60f, 0.52f, 1f);
        static readonly Color Paper = new Color(0.90f, 0.86f, 0.80f, 1f);
        static readonly Color Crimson = new Color(0.60f, 0.17f, 0.13f, 1f);
        static readonly Color SelBg = new Color(0.62f, 0.20f, 0.15f, 1f);
        static readonly Color UnselBg = new Color(0.13f, 0.10f, 0.08f, 0.92f);
        static readonly Color SelText = new Color(1f, 0.92f, 0.82f, 1f);
        static readonly Color UnselText = new Color(0.55f, 0.52f, 0.48f, 1f);

        class ModeButton
        {
            public InputMode mode;
            public Image bg;
            public Text label;
        }

        static List<ModeButton> modeBtns;
        static Text modeDesc;
        static Text bciHint;
        static float bciHintTimer;
        static Canvas canvas;
        public static bool IsVisible => canvas != null;

        /// <summary>开场页轮询脑机连接状态，给出「先双击启动脑机」的内置引导（B）。</summary>
        public static void Tick()
        {
            if (canvas == null || bciHint == null) return;
            bciHintTimer -= Time.unscaledDeltaTime;
            if (bciHintTimer > 0f) return;
            bciHintTimer = 0.3f;
            if (BCIClient.Live)
            {
                bciHint.color = new Color(0.78f, 0.86f, 0.62f, 1f);
                bciHint.text = "● 脑机已连接 · 可用眨眼选择模式；纯脑机扫到目标时眨眼确认";
            }
            else
            {
                bciHint.color = new Color(0.74f, 0.54f, 0.42f, 1f);
                bciHint.text = "○ 未检测到脑机 · 点右下角「脑机设置」一键启动（约 10 秒）；只用鼠标可直接开始";
            }
        }

        public static void Show(MVPGame game, Action onStart, Action onContinue = null)
        {
            // UI 按钮点击依赖 EventSystem，场景里没有则补建
            if (UnityEngine.EventSystems.EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));
                UnityEngine.Object.DontDestroyOnLoad(es);
            }

            canvas = UIFactory.CreateCanvas("Intro", 200, game.transform);
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            // ---- 背景：卧室场景图 ----
            var bgTex = Resources.Load<Texture2D>("Art/Scenes/scene_starting_bedroom_n");
            var bg = UIFactory.CreateImage(canvas.transform, "BG", Vector2.zero, new Vector2(2000, 1200));
            bg.raycastTarget = false;
            if (bgTex != null)
                bg.sprite = Sprite.Create(bgTex, new Rect(0, 0, bgTex.width, bgTex.height), new Vector2(0.5f, 0.5f));
            bg.color = new Color(0.82f, 0.79f, 0.75f, 1f); // 压暗场景，衬出文字

            // 暗色罩（上部略透，让场景可见）
            var shade = UIFactory.CreateImage(canvas.transform, "Shade", Vector2.zero, new Vector2(2000, 1200));
            shade.color = new Color(0.01f, 0.005f, 0.004f, 0.58f);
            shade.raycastTarget = false;

            // 底部渐暗（文字区更稳）
            var bottom = UIFactory.CreateImage(canvas.transform, "BottomShade", new Vector2(0, -430), new Vector2(2000, 620));
            bottom.color = new Color(0f, 0f, 0f, 0.55f);
            bottom.raycastTarget = false;

            // ---- 标题区 ----
            var lineTop = UIFactory.CreateImage(canvas.transform, "LineTop", new Vector2(0, 168), new Vector2(620, 3));
            lineTop.color = new Color(Crimson.r, Crimson.g, Crimson.b, 0.85f);
            lineTop.raycastTarget = false;
            var lineUnder = UIFactory.CreateImage(canvas.transform, "LineUnder", new Vector2(0, 108), new Vector2(620, 3));
            lineUnder.color = new Color(Crimson.r, Crimson.g, Crimson.b, 0.6f);
            lineUnder.raycastTarget = false;

            var title = UIFactory.CreateText(canvas.transform, "Title", "纸　灵", 86, TextAnchor.MiddleCenter, new Vector2(0, 228), new Vector2(1200, 140));
            title.color = Gold;
            AddOutline(title.gameObject, new Color(0.08f, 0.02f, 0.02f, 1f), new Vector2(3.5f, -3.5f));
            AddOutline(title.gameObject, new Color(0.5f, 0.16f, 0.12f, 0.55f), new Vector2(-2f, 2f));

            var sub = UIFactory.CreateText(canvas.transform, "Sub", "脑机接口 · 恐怖解谜小游戏　|　" + MVPVersion.Label, 26, TextAnchor.MiddleCenter, new Vector2(0, 132), new Vector2(1200, 40));
            sub.color = GoldDim;
            AddOutline(sub.gameObject, new Color(0, 0, 0, 0.7f), new Vector2(1.5f, -1.5f));

            var desc = UIFactory.CreateText(canvas.transform, "Desc",
                "你自昏沉中醒来，身在一座陌生的老宅。\n纸人垂首，烛影摇动——有什么东西在暗处注视着你。\n以目光与它对峙，寻齐物件，完成仪式，\n在天亮之前，逃出这座纸做的大宅。",
                30, TextAnchor.MiddleCenter, new Vector2(0, 8), new Vector2(1500, 250));
            desc.color = Paper;
            AddOutline(desc.gameObject, new Color(0, 0, 0, 0.8f), new Vector2(2f, -2f));
            desc.raycastTarget = false;

            var sep = UIFactory.CreateImage(canvas.transform, "Sep", new Vector2(0, -175), new Vector2(1000, 2));
            sep.color = new Color(Crimson.r, Crimson.g, Crimson.b, 0.4f);
            sep.raycastTarget = false;

            // ---- 模式选择 ----
            var modeLabel = UIFactory.CreateText(canvas.transform, "ModeLabel", "选择操作模式", 24, TextAnchor.MiddleCenter, new Vector2(0, -238), new Vector2(600, 36));
            modeLabel.color = GoldDim;
            AddOutline(modeLabel.gameObject, new Color(0, 0, 0, 0.7f), new Vector2(1.5f, -1.5f));

            modeBtns = new List<ModeButton>();
            BuildModeButton(canvas.transform, InputMode.MouseOnly, "纯鼠标", new Vector2(-330, -318));
            BuildModeButton(canvas.transform, InputMode.Assistive, "两者辅助", new Vector2(0, -318));
            BuildModeButton(canvas.transform, InputMode.BciOnly, "纯脑机扫描", new Vector2(330, -318));
            MVPGame.Mode = InputMode.Assistive; // 默认推荐

            modeDesc = UIFactory.CreateText(canvas.transform, "ModeDesc", "", 22, TextAnchor.MiddleCenter, new Vector2(0, -402), new Vector2(1500, 44));
            modeDesc.color = Paper;
            AddOutline(modeDesc.gameObject, new Color(0, 0, 0, 0.75f), new Vector2(1.5f, -1.5f));

            bciHint = UIFactory.CreateText(canvas.transform, "BciHint", "", 19, TextAnchor.MiddleCenter, new Vector2(0, -366), new Vector2(1600, 30));
            bciHint.color = new Color(0.74f, 0.54f, 0.42f, 1f);
            AddOutline(bciHint.gameObject, new Color(0, 0, 0, 0.7f), new Vector2(1.2f, -1.2f));
            bciHintTimer = 0f;

            string saveSummary;
            bool hasSave = MVPSave.TryGetSummary(out saveSummary) && onContinue != null;
            var tip = UIFactory.CreateText(canvas.transform, "Tip",
                hasSave ? saveSummary : "鼠标：A/D 或「转身」切换视向，点击可疑物品。纯脑机：自动扫描，眨眼确认。",
                19, TextAnchor.MiddleCenter, new Vector2(0, -462), new Vector2(1500, 36));
            tip.color = hasSave ? new Color(0.86f, 0.72f, 0.50f, 1f) : new Color(0.62f, 0.60f, 0.55f, 1f);
            AddOutline(tip.gameObject, new Color(0, 0, 0, 0.6f), new Vector2(1.2f, -1.2f));

            // ---- 开始 / 继续按钮（有存档时并排）----
            float startX = hasSave ? -190f : 0f;
            var frame = UIFactory.CreateImage(canvas.transform, "StartFrame", new Vector2(startX, -540), new Vector2(396, 106));
            frame.color = new Color(Gold.r, Gold.g, Gold.b, 0.55f);
            frame.raycastTarget = false;
            var btn = UIFactory.CreateButton(canvas.transform, "StartBtn", new Vector2(startX, -540), new Vector2(382, 92), new Color(0.50f, 0.14f, 0.11f, 1f));
            var btnText = UIFactory.CreateText(btn.transform, "Label", hasSave ? "开始新游戏" : "开 始 游 戏", 34, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(382, 92));
            btnText.color = new Color(0.98f, 0.92f, 0.82f, 1f);
            AddOutline(btnText.gameObject, new Color(0.1f, 0.02f, 0.02f, 1f), new Vector2(2f, -2f));
            btnText.raycastTarget = false;

            if (hasSave)
            {
                var contFrame = UIFactory.CreateImage(canvas.transform, "ContinueFrame", new Vector2(190, -540), new Vector2(396, 106));
                contFrame.color = new Color(Gold.r, Gold.g, Gold.b, 0.55f);
                contFrame.raycastTarget = false;
                var contBtn = UIFactory.CreateButton(canvas.transform, "ContinueBtn", new Vector2(190, -540), new Vector2(382, 92), new Color(0.30f, 0.22f, 0.12f, 1f));
                var contText = UIFactory.CreateText(contBtn.transform, "Label", "继 续 游 戏", 34, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(382, 92));
                contText.color = new Color(0.98f, 0.92f, 0.82f, 1f);
                AddOutline(contText.gameObject, new Color(0.1f, 0.02f, 0.02f, 1f), new Vector2(2f, -2f));
                contText.raycastTarget = false;
                contBtn.onClick.AddListener(() =>
                {
                    var closing = canvas;
                    canvas = null;
                    UnityEngine.Object.Destroy(closing.gameObject);
                    if (onContinue != null) onContinue();
                });
            }

            // 右下角：脑机设置（游戏内启动桥，不必先开终端）
            var cfgBtn = UIFactory.CreateButton(canvas.transform, "BciSettingsBtn", new Vector2(760, -520), new Vector2(230, 64), new Color(0.14f, 0.12f, 0.10f, 0.92f));
            var cfgText = UIFactory.CreateText(cfgBtn.transform, "Label", "脑机设置", 24, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(230, 64));
            cfgText.color = new Color(0.88f, 0.82f, 0.72f, 1f);
            cfgText.raycastTarget = false;
            cfgBtn.onClick.AddListener(BCISettingsUI.Show);

            // 角落装饰（四角暗红短竖线）
            DecorateCorners(canvas.transform);

            RefreshModeUI();

            btn.onClick.AddListener(() =>
            {
                var closing = canvas;
                canvas = null;
                UnityEngine.Object.Destroy(closing.gameObject);
                if (onStart != null) onStart();
            });

            // 淡入动画
            canvas.gameObject.AddComponent<IntroFade>().Begin(group, 0.9f);
        }

        static void BuildModeButton(Transform parent, InputMode mode, string label, Vector2 pos)
        {
            var b = new ModeButton { mode = mode };
            var go = UIFactory.CreateButton(parent, "Mode_" + mode, pos, new Vector2(300, 76), UnselBg);
            b.bg = go.GetComponent<Image>();
            var t = UIFactory.CreateText(go.transform, "Label", label, 28, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(300, 76));
            t.raycastTarget = false;
            AddOutline(t.gameObject, new Color(0, 0, 0, 0.6f), new Vector2(1.5f, -1.5f));
            b.label = t;
            modeBtns.Add(b);
            go.onClick.AddListener(() =>
            {
                MVPGame.Mode = mode;
                RefreshModeUI();
                // 选了脑机模式但还没连上：自动尝试拉起桥，玩家不必去终端
                if (mode != InputMode.MouseOnly && !BCIClient.Live)
                    BCIBridgeLauncher.StartAsync(false);
            });
        }

        static void RefreshModeUI()
        {
            foreach (var b in modeBtns)
            {
                bool sel = b.mode == MVPGame.Mode;
                b.bg.color = sel ? SelBg : UnselBg;
                b.label.color = sel ? SelText : UnselText;
            }
            if (modeDesc == null) return;
            switch (MVPGame.Mode)
            {
                case InputMode.MouseOnly:
                    modeDesc.text = "纯鼠标：鼠标凝视 + 键盘转身，无需任何设备";
                    break;
                case InputMode.BciOnly:
                    modeDesc.text = "纯脑机：自动扫描交互项，眨眼确认；不碰鼠标键盘";
                    break;
                default:
                    modeDesc.text = "两者辅助：脑机压力联动，鼠标/扫描辅助操作";
                    break;
            }
        }

        static void DecorateCorners(Transform parent)
        {
            foreach (var pos in new Vector2[] { new Vector2(-950, 535), new Vector2(950, 535), new Vector2(-950, -535), new Vector2(950, -535) })
            {
                var v = UIFactory.CreateImage(parent, "Corner", pos, new Vector2(3, 46));
                v.color = new Color(Crimson.r, Crimson.g, Crimson.b, 0.5f);
                v.raycastTarget = false;
            }
        }

        static void AddOutline(GameObject go, Color color, Vector2 dist)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = color;
            o.effectDistance = dist;
        }

        /// <summary>淡入动画驱动。</summary>
        class IntroFade : MonoBehaviour
        {
            CanvasGroup group;
            float dur;

            public void Begin(CanvasGroup g, float d) { group = g; dur = d; StartCoroutine(FadeIn()); }

            IEnumerator FadeIn()
            {
                float t = 0f;
                while (t < dur)
                {
                    t += Time.deltaTime;
                    if (group != null) group.alpha = Mathf.Clamp01(t / dur);
                    yield return null;
                }
                if (group != null) group.alpha = 1f;
            }
        }
    }
}
