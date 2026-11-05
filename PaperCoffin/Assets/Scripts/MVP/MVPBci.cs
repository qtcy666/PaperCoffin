using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 压力引擎（PRD FR-01/FR-02/BR-02/BR-03/BR-05）
    // - 数据源：BCI 已连接且辅助模式 → 真实 fear 值；否则模拟数据（BR-05）
    // - 滑动平均滤波，杜绝抖动；基线校准归一化到 0-100
    // - 超时沿用上一有效值（BR-03：BCIClient 本身保持 lastFear）
    // ======================================================================
    public static class MVPStress
    {
        public static bool BaselineDone { get; private set; }
        static float baselineMean;
        static float baselineSpread = 0.1f;

        static readonly Queue<float> window = new Queue<float>();
        const int WinSamples = 45;              // ~0.75s @60fps 滑动窗口
        static float smoothed = 0.14f;
        static float excite;                    // 事件唤醒量（模拟模式）
        static float ringAccum;                 // 电话响铃持续唤醒计时

        public static float Value01 { get; private set; } = 0.14f;   // 0~1
        public static int Percent => Mathf.RoundToInt(Value01 * 100f);
        public static bool OverThreshold => Value01 > 0.7f;          // PRD: 压力>70%

        public static string SourceLabel =>
            MVPGame.Mode == InputMode.MouseOnly ? "模拟"
            : BCIClient.Live ? "真实"
            : BCIClient.Waiting ? "重连"
            : "模拟";

        /// <summary>脑机闭环总开关：辅助/纯脑机模式启用（纯鼠标=纯玩，无压力系统）。</summary>
        public static bool BciEnabled => MVPGame.Mode != InputMode.MouseOnly;

        /// <summary>事件唤醒（对峙开始/被袭/掉心气等）：立即抬高压力，随后缓慢回落。</summary>
        public static void Kick(float amount) { if (BciEnabled) excite = Mathf.Min(excite + amount, 0.75f); }

        /// <summary>校准阶段采集一个原始样本（FR-02：30s 建立基线）。</summary>
        public static void FeedCalib(float raw)
        {
            calibSum += raw; calibN++;
            if (raw < calibMin) calibMin = raw;
            if (raw > calibMax) calibMax = raw;
        }
        static float calibSum; static int calibN; static float calibMin = 1f; static float calibMax = 0f;

        public static void FinishBaseline()
        {
            if (calibN > 0)
            {
                baselineMean = calibSum / calibN;
                baselineSpread = Mathf.Max(calibMax - calibMin, 0.06f);
            }
            BaselineDone = true;
        }

        public static void ResetCalib() { calibSum = 0; calibN = 0; calibMin = 1f; calibMax = 0f; }

        static float RawSource()
        {
            if (MVPGame.Mode != InputMode.MouseOnly && BCIClient.Live)
            {
                float fear; string _; BCIClient.Get(out fear, out _);
                return fear;
            }
            // 模拟数据（BR-05）：基线 + 事件唤醒 + 缓慢噪声，仅供无设备演示
            var st = MVPGame.I != null ? MVPGame.I.state : null;
            float raw = 0.12f + excite
                      + (Mathf.PerlinNoise(Time.realtimeSinceStartup * 0.15f, 7.7f) - 0.5f) * 0.10f;
            if (st != null)
            {
                if (st.phoneRinging && !st.phonePicked) raw += 0.16f;
                if (st.heart <= 1) raw += 0.14f;
            }
            return Mathf.Clamp01(raw);
        }

        /// <summary>每帧推进；timeScale=0（暂停）时 deltaTime=0，采样自然冻结（BR-08）。</summary>
        static bool bciWasLive;
        static bool bciLossWarned;

        public static void Tick(float dt)
        {
            if (dt <= 0f) return;
            if (!BciEnabled) { Value01 = 0.14f; return; }   // 鼠标模式：压力系统整体关闭
            if (BCIClient.Live)
            {
                bciWasLive = true;
                bciLossWarned = false;
            }
            else if (bciWasLive && !bciLossWarned)
            {
                bciLossWarned = true;
                Toast.Show("脑机信号中断——已切换模拟模式，正在尝试重连。");
            }
            excite = Mathf.Max(excite - dt * 0.055f, 0f);
            // 电话响铃不接 → 持续唤醒
            var st = MVPGame.I != null ? MVPGame.I.state : null;
            if (st != null && st.phoneRinging && !st.phonePicked)
            {
                ringAccum += dt;
                if (ringAccum >= 1f) { ringAccum = 0f; Kick(0.04f); }
            }

            float raw = RawSource();
            window.Enqueue(raw);
            while (window.Count > WinSamples) window.Dequeue();
            float avg = 0f; foreach (var v in window) avg += v;
            avg /= Mathf.Max(window.Count, 1);
            smoothed = Mathf.Lerp(smoothed, avg, 1f - Mathf.Exp(-dt * 6f)); // 二级平滑防抖

            float norm;
            if (BaselineDone)
            {
                // 基线归一化：基线≈30%，越偏离基线越高，0-100 钳制（BR-02）
                norm = 0.30f + (smoothed - baselineMean) / baselineSpread * 0.45f;
            }
            else norm = smoothed;
            Value01 = Mathf.Clamp01(norm);
        }
    }

    // ======================================================================
    // 仪式（校准）界面（PRD 界面A / FR-02 / BR-01 / BR-06）
    // 仅辅助模式进入；30 秒静坐建立基线；无信号可重试，连续 2 次失败
    // 开放「以凡人之路前行」降级选项。
    // ======================================================================
    public static class CalibUI
    {
        static Canvas canvas;
        static Text statusText;
        static Text countdownText;
        static Text signalText;
        static Image ring;
        static Image ringFill;
        static Transform btnRoot;
        static Action onDone;
        static int attempts;
        static bool running;
        static float remain;

        public static void Show(Action done)
        {
            onDone = done;
            attempts = 1;
            Build();
            BeginRound();
        }

        static void Build()
        {
            if (canvas != null) { UnityEngine.Object.Destroy(canvas.gameObject); canvas = null; }
            canvas = UIFactory.CreateCanvas("CalibUI", 250, null);
            var bg = UIFactory.CreateImage(canvas.transform, "bg", Vector2.zero, new Vector2(1920, 1080));
            bg.color = new Color(0.02f, 0.015f, 0.012f, 1f);

            var title = UIFactory.CreateText(canvas.transform, "title", "仪　式", 64, TextAnchor.MiddleCenter, new Vector2(0, 300), new Vector2(800, 90));
            title.color = new Color(0.78f, 0.16f, 0.12f, 1f);
            var sub = UIFactory.CreateText(canvas.transform, "sub", "纸灵需要与你的心神同步", 26, TextAnchor.MiddleCenter, new Vector2(0, 224), new Vector2(900, 40));
            sub.color = new Color(0.75f, 0.68f, 0.58f, 0.9f);

            // 呼吸环（收缩）
            ring = UIFactory.CreateImage(canvas.transform, "ring", Vector2.zero, new Vector2(340, 340));
            ring.sprite = MakeRingSprite();
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = 2; // Top
            ring.fillAmount = 1f;
            ring.color = new Color(0.85f, 0.68f, 0.42f, 0.9f);
            ring.raycastTarget = false;
            countdownText = UIFactory.CreateText(canvas.transform, "cd", "30", 44, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(200, 60));
            countdownText.color = new Color(0.9f, 0.85f, 0.72f, 0.95f);
            statusText = UIFactory.CreateText(canvas.transform, "status", "", 26, TextAnchor.MiddleCenter, new Vector2(0, -240), new Vector2(1200, 70));
            statusText.color = new Color(0.8f, 0.74f, 0.62f, 0.95f);
            signalText = UIFactory.CreateText(canvas.transform, "sig", "", 22, TextAnchor.MiddleCenter, new Vector2(0, -320), new Vector2(1200, 36));
            signalText.color = new Color(0.6f, 0.85f, 0.6f, 0.9f);
            btnRoot = new GameObject("BtnRoot", typeof(RectTransform)).transform;
            btnRoot.SetParent(canvas.transform, false);
            btnRoot.localPosition = Vector2.zero;
        }

        static void BeginRound()
        {
            remain = 30f;
            running = true;
            MVPStress.ResetCalib();
            foreach (Transform c in btnRoot) UnityEngine.Object.Destroy(c.gameObject);
            ring.fillAmount = 1f;
            statusText.text = "静坐不动，保持呼吸——\n纸灵正在读取你的心神。";
            signalText.text = BciOn() ? "信号：已连接脑环" : "信号：微弱……";
            signalText.color = BciOn() ? new Color(0.6f, 0.85f, 0.6f, 0.9f) : new Color(0.9f, 0.65f, 0.4f, 0.9f);
        }

        static bool BciOn() => MVPGame.Mode != InputMode.MouseOnly && BCIClient.Live;

        public static void Tick(float dt)
        {
            if (canvas == null || !running) return;
            remain -= dt;
            if (BciOn()) { float f; string _; BCIClient.Get(out f, out _); MVPStress.FeedCalib(f); }
            ring.fillAmount = Mathf.Clamp01(remain / 30f);
            // 呼吸脉动
            float pulse = 1f + Mathf.Sin(Time.realtimeSinceStartup * 2f) * 0.04f;
            ring.transform.localScale = Vector3.one * pulse;
            countdownText.text = Mathf.CeilToInt(Mathf.Max(remain, 0f)).ToString();
            if (remain <= 0f) FinishRound();
        }

        static void FinishRound()
        {
            running = false;
            if (BciOn())
            {
                MVPStress.FinishBaseline();
                Close();
                Toast.Show("仪式完成——纸灵已与你同步。");
                if (onDone != null) onDone();
                return;
            }
            // 无有效信号（BR-01）
            if (attempts >= 2)
            {
                ShowFallback(); // 连续 2 次失败 → 降级选项
                return;
            }
            attempts++;
            statusText.text = "未检测到有效的脑电信号。\n请确认头环已佩戴，再试一次。";
            signalText.text = "信号：无";
            signalText.color = new Color(0.9f, 0.4f, 0.35f, 0.95f);
            var retry = UIFactory.CreateButton(btnRoot, "retry", new Vector2(0, -420), new Vector2(320, 72), new Color(0.35f, 0.08f, 0.06f, 0.95f));
            var rt = retry.GetComponentInChildren<Text>();
            if (rt != null) { rt.text = "重新同步"; rt.fontSize = 30; rt.color = new Color(0.95f, 0.85f, 0.7f, 1f); }
            retry.onClick.AddListener(BeginRound);
        }

        static void ShowFallback()
        {
            statusText.text = "纸灵无法读到你的心神。\n你可以走凡人的路——以普通方式进入这栋宅子。";
            var fallback = UIFactory.CreateButton(btnRoot, "fallback", new Vector2(0, -420), new Vector2(460, 72), new Color(0.30f, 0.26f, 0.20f, 0.95f));
            var rt = fallback.GetComponentInChildren<Text>();
            if (rt != null) { rt.text = "以凡人之路前行"; rt.fontSize = 30; rt.color = new Color(0.95f, 0.9f, 0.8f, 1f); }
            fallback.onClick.AddListener(() =>
            {
                MVPGame.Mode = InputMode.MouseOnly; // BR-01/BR-06：降级为普通模式
                BCIClient.Disconnect();
                Close();
                Toast.Show("未启用脑环联动——祝你好运。");
                if (onDone != null) onDone();
            });
        }

        static void Close()
        {
            running = false;
            if (canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
            canvas = null;
        }

        static Sprite MakeRingSprite()
        {
            int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.ARGB32, false);
            var cx = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cx)) / (S * 0.5f);
                    float band = Mathf.Clamp01(1f - Mathf.Abs(d - 0.80f) / 0.10f); // 圆环带
                    float a = band * band;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    // ======================================================================
    // 压力 HUD（PRD 线框 STRESS: 65% / FR-01）
    // ======================================================================
    public static class StressHudUI
    {
        static CanvasGroup root;
        static Text label;
        static Image bar;
        static Image barBg;

        public static void Create(Transform hudParent)
        {
            var go = new GameObject("StressHud", typeof(RectTransform));
            go.transform.SetParent(hudParent, false);
            root = go.AddComponent<CanvasGroup>();
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0, -18f);
            rt.sizeDelta = new Vector2(560, 40);

            label = UIFactory.CreateText(go.transform, "lbl", "压力  0%", 24, TextAnchor.MiddleLeft, new Vector2(-270, 0), new Vector2(170, 34));
            label.color = new Color(0.88f, 0.82f, 0.72f, 0.92f);
            barBg = UIFactory.CreateImage(go.transform, "barBg", new Vector2(80, 0), new Vector2(400, 22));
            barBg.color = new Color(0f, 0f, 0f, 0.55f);
            bar = UIFactory.CreateImage(go.transform, "bar", new Vector2(80, 0), new Vector2(400, 22));
            bar.color = new Color(0.62f, 0.14f, 0.10f, 0.95f);
            bar.raycastTarget = false;
            var src = UIFactory.CreateText(go.transform, "src", "", 18, TextAnchor.MiddleLeft, new Vector2(300, 0), new Vector2(80, 24));
            src.color = new Color(0.6f, 0.58f, 0.5f, 0.8f);
            src.name = "src";
        }

        static Text srcText;
        public static void Tick()
        {
            if (label == null) return;
            root.alpha = MVPStress.BciEnabled ? 1f : 0f;   // 鼠标模式：不显示压力 HUD
            root.blocksRaycasts = false;
            if (!MVPStress.BciEnabled) return;
            int p = MVPStress.Percent;
            label.text = $"压力  {p}%";
            bar.fillAmount = MVPStress.Value01;
            if (bar.type != Image.Type.Filled)
            {
                bar.type = Image.Type.Filled;
                bar.fillMethod = Image.FillMethod.Horizontal;
                bar.fillOrigin = 0;
            }
            bar.color = MVPStress.OverThreshold
                ? new Color(0.80f, 0.13f, 0.09f, 0.97f)
                : new Color(0.55f, 0.16f, 0.12f, 0.9f);
            if (srcText == null)
            {
                var t = label.transform.parent.Find("src");
                if (t != null) srcText = t.GetComponent<Text>();
            }
            if (srcText != null) srcText.text = $"[{MVPStress.SourceLabel}]";
        }
    }

    // ======================================================================
    // 反应式环境（FR-03 / 界面B）：压力>70% → 暗角加重 + 血色晕染 + 心跳脉动
    // 全程 Mathf.Lerp 平滑过渡，禁止单帧突变；暂停时冻结（BR-08）。
    // ======================================================================
    public static class VignetteFX
    {
        static Image vig;
        static float cur;      // 当前强度 0..1
        static float seed;

        public static void Create(Transform parent)
        {
            var go = UIFactory.CreateImage(parent, "Vignette", Vector2.zero, new Vector2(1920, 1080));
            go.sprite = MakeVignetteSprite();
            go.color = new Color(0f, 0f, 0f, 0f);
            go.raycastTarget = false;   // 绝不拦截热点点击
            vig = go;
            seed = UnityEngine.Random.value * 100f;
        }

        public static void Tick(float dt)
        {
            if (vig == null || dt <= 0f) return;
            // 鼠标模式：只有一层安静的固定暗角，不随“压力”反应
            if (!MVPStress.BciEnabled)
            {
                cur = Mathf.Lerp(cur, 0.22f, 1f - Mathf.Exp(-dt * 2f));
                vig.color = new Color(0f, 0f, 0f, cur);
                vig.transform.localScale = Vector3.one;
                return;
            }
            float s = MVPStress.Value01;
            float target = 0.16f + s * 0.30f;
            if (MVPStress.OverThreshold)
            {
                float over = (s - 0.7f) / 0.3f;             // 0..1
                target += over * 0.28f;
                target += Mathf.Sin(Time.realtimeSinceStartup * (4f + over * 4f)) * 0.05f * over; // 心跳脉动
            }
            target = Mathf.Clamp01(target);
            cur = Mathf.Lerp(cur, target, 1f - Mathf.Exp(-dt * 2.5f));   // 平滑（拒绝之墙：无跳变）
            // 压力越高越偏血红
            var c = Color.Lerp(new Color(0f, 0f, 0f, cur), new Color(0.42f, 0.02f, 0.02f, cur), Mathf.Clamp01((s - 0.55f) / 0.35f));
            vig.color = c;
            // 高压时极轻微的画面收缩（呼吸感）
            float sc = 1f + Mathf.PerlinNoise(seed, Time.realtimeSinceStartup * 0.3f) * 0.02f * s;
            vig.transform.localScale = Vector3.one * sc;
        }

        static Sprite MakeVignetteSprite()
        {
            int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.ARGB32, false);
            var cx = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cx)) / (S * 0.5f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.02f, d));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
