using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ========== BCI 客户端（TCP 9000，JSON {"fear":0~1,"target":"left|right|center","blink":bool,"jaw":bool}） ==========
    public static class BCIClient
    {
        static TcpClient client;
        static NetworkStream stream;
        static StreamReader reader;
        static Thread worker;
        static volatile float lastFear = 0.5f;
        static volatile string lastTarget = "none";
        static volatile bool connected = false;
        static volatile bool wantConnection = false;
        static long lastPacketTicks = 0;
        static int confirmPulse = 0;
        public static bool DebugForceLive = false; // 仅自动化烟雾测试使用
        static readonly object lockObj = new object();

        public static bool Connected => connected;
        /// <summary>最近 4 秒内收到过有效数据；断流时玩法自动回退模拟。</summary>
        public static bool Live => DebugForceLive || (connected && lastPacketTicks > 0 &&
            (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastPacketTicks)) < TimeSpan.TicksPerSecond * 4);
        /// <summary>辅助模式正在尝试连接/重连。</summary>
        public static bool Waiting => wantConnection && !Live;

        public static void Connect()
        {
            if (wantConnection) return;
            wantConnection = true;
            if (worker == null || !worker.IsAlive)
            {
                worker = new Thread(Maintain);
                worker.IsBackground = true;
                worker.Name = "PaperCoffin-BCI";
                worker.Start();
            }
        }

        /// <summary>后台维护 TCP 9000：断线、桥重启、头环掉线都会自动重连，绝不卡主线程。</summary>
        static void Maintain()
        {
            while (wantConnection)
            {
                if (!connected)
                {
                    try
                    {
                        var c = new TcpClient();
                        var r = c.BeginConnect("127.0.0.1", 9000, null, null);
                        if (!r.AsyncWaitHandle.WaitOne(800, false))
                        {
                            c.Close();
                            throw new IOException("connect timeout");
                        }
                        c.EndConnect(r);
                        c.NoDelay = true;
                        client = c;
                        stream = c.GetStream();
                        stream.ReadTimeout = 5000;   // 桥在但不再发数据 -> 主动重连
                        reader = new StreamReader(stream);
                        connected = true;
                        lastPacketTicks = DateTime.UtcNow.Ticks;
                        Interlocked.Exchange(ref confirmPulse, 0);
                        Debug.Log("[MVP] BCI 已连接 localhost:9000");

                        string line;
                        while (wantConnection && connected && (line = reader.ReadLine()) != null)
                        {
                            line = line.Trim();
                            if (!line.StartsWith("{")) continue;
                            try
                            {
                                var fear = Extract(line, "fear");
                                var target = Extract(line, "target");
                                lock (lockObj)
                                {
                                    if (fear != null) lastFear = Mathf.Clamp01(float.Parse(fear));
                                    if (target != null) lastTarget = target;
                                }
                                // 眨眼/咬牙只作为离散确认事件，不参与连续值滤波。
                                if (IsTrue(Extract(line, "blink")) || IsTrue(Extract(line, "jaw")))
                                    Interlocked.Increment(ref confirmPulse);
                                Interlocked.Exchange(ref lastPacketTicks, DateTime.UtcNow.Ticks);
                            }
                            catch { }
                        }
                    }
                    catch (Exception e)
                    {
                        if (wantConnection) Debug.Log("[MVP] BCI 未连接/已断开，5 秒后重试：" + e.Message);
                    }
                    finally
                    {
                        connected = false;
                        CloseSockets();
                    }
                }

                for (int i = 0; i < 50 && wantConnection; i++) Thread.Sleep(100);
            }
            worker = null;
        }

        static void CloseSockets()
        {
            try { if (reader != null) reader.Close(); } catch { }
            try { if (stream != null) stream.Close(); } catch { }
            try { if (client != null) client.Close(); } catch { }
            reader = null; stream = null; client = null;
        }

        static string Extract(string json, string key)
        {
            int idx = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (idx < 0) return null;
            int colon = json.IndexOf(':', idx);
            if (colon < 0) return null;
            int start = colon + 1;
            while (start < json.Length && (json[start] == ' ' || json[start] == '\t')) start++;
            if (start >= json.Length) return null;
            char c = json[start];
            if (c == '"')
            {
                int end = json.IndexOf('"', start + 1);
                return end > start ? json.Substring(start + 1, end - start - 1) : null;
            }
            if (string.Compare(json, start, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0) return "true";
            if (string.Compare(json, start, "false", 0, 5, StringComparison.OrdinalIgnoreCase) == 0) return "false";
            int end2 = start;
            while (end2 < json.Length && (char.IsDigit(json[end2]) || json[end2] == '.' || json[end2] == '-')) end2++;
            return end2 > start ? json.Substring(start, end2 - start) : null;
        }

        static bool IsTrue(string s) => string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>取一次确认脉冲；每帧最多消费一次，避免连发。</summary>
        public static bool ConsumeConfirm() => Interlocked.Exchange(ref confirmPulse, 0) > 0;

        /// <summary>自动化测试注入确认；真实游戏不使用。</summary>
        public static void DebugConfirm() => Interlocked.Increment(ref confirmPulse);

        public static void Get(out float fear, out string target)
        {
            lock (lockObj) { fear = lastFear; target = lastTarget; }
        }

        public static void Disconnect()
        {
            wantConnection = false;
            connected = false;
            Interlocked.Exchange(ref confirmPulse, 0);
            CloseSockets();
        }
    }

    // ========== 凝视对峙 ==========
    public static class ConfrontationUI
    {
        static Canvas canvas;
        static MVPGame game;
        static Action<bool> onEnd;
        static bool teaching;
        static bool ended;

        class Zone
        {
            public float freq;      // Hz
            public float progress;  // 累计注视 0..3
            public bool opened;
            public Image dot;
            public Vector2 pos;
            public float phase;
            public bool watching;
        }
        static List<Zone> zones = new List<Zone>();

        static float timer;         // 30s 倒计时
        static float wanderTimer;   // 走神
        static float blinkTimer;    // 降级：鼠标离开屏幕 2s = 闭眼
        static float immunity;      // 跳脸免疫
        static float fearAccum;     // 积温消耗
        static bool fearSpikePlayed; // 每场对峙只播一次恐怖升级警告
        static Image bgDark;        // 恐怖阶段暗角
        static Image spiritBg;      // 纸灵脸部（8 种缝线组合）
        static Image flash;         // 跳脸闪
        static Text infoText;

        static int scanIndex;       // 纯脑机：当前扫描的缝合口
        static int activeZone = -1; // 纯脑机：已锁定、正在累计注视的缝合口
        static float scanTimer;

        public static bool IsActive => canvas != null;

        public static void StartConfront(MVPGame g, bool teachingMode, Action<bool> end)
        {
            if (canvas != null) return;
            game = g;
            onEnd = end;
            teaching = teachingMode;
            ended = false;
            MVPStress.Kick(0.45f);   // 遭遇纸灵：压力骤升（模拟/BCI 皆反映）
            var st = game.state;
            st.confrontTeaching = teaching ? 1 : st.confrontTeaching;

            if (MVPGame.Mode == InputMode.MouseOnly) BCIClient.Disconnect(); // 纯鼠标：不依赖脑机
            else BCIClient.Connect();
            canvas = UIFactory.CreateCanvas("Confront", 80, g.transform);

            // 底：纸灵脸部特写（吴宇桐第 4 批）。缺图时退回纯黑，保证可玩。
            bgDark = UIFactory.CreateImage(canvas.transform, "dark", Vector2.zero, new Vector2(1920, 1080));
            bgDark.color = new Color(0.008f, 0.004f, 0.004f, 1f);
            spiritBg = UIFactory.CreateImage(canvas.transform, "spiritFace", Vector2.zero, new Vector2(1920, 1080));
            spiritBg.sprite = SpiritArt.Face(false, false, false);
            spiritBg.preserveAspect = false;
            spiritBg.raycastTarget = false;
            spiritBg.enabled = spiritBg.sprite != null;

            // 压暗一层，保证提示文字可读，同时保留脸部的暗部细节。
            var tint = UIFactory.CreateImage(canvas.transform, "spiritTint", Vector2.zero, new Vector2(1920, 1080));
            tint.color = new Color(0.02f, 0.012f, 0.008f, 0.34f);
            tint.raycastTarget = false;

            flash = UIFactory.CreateImage(canvas.transform, "flash", Vector2.zero, new Vector2(1920, 1080));
            flash.color = new Color(1f, 0.2f, 0.1f, 0f);
            flash.raycastTarget = false;
            infoText = UIFactory.CreateText(canvas.transform, "info", "不要闭眼。看着它。", 46, TextAnchor.MiddleCenter, new Vector2(0, -440), new Vector2(1600, 60));
            infoText.color = new Color(0.92f, 0.5f, 0.3f, 1f);

            // 3 个缝合口：位置对齐脸部素材（1920×1080）上的左眼窝 / 右眼窝 / 额头竖缝。
            zones.Clear();
            var freqs = new float[] { 12f, 13f, 15f };
            var positions = new Vector2[] { new Vector2(-320, 85), new Vector2(350, 85), new Vector2(0, 356) };
            string[] zoneNames = { "左眼窝", "右眼窝", "额头竖缝" };
            for (int i = 0; i < 3; i++)
            {
                var z = new Zone();
                z.freq = freqs[i];
                z.pos = positions[i];
                z.phase = i * 2.1f;
                z.dot = UIFactory.CreateImage(canvas.transform, $"zone{i}", z.pos, new Vector2(210, 210));
                z.dot.sprite = UIFactory.GetRingSprite();
                z.dot.preserveAspect = true;
                z.dot.color = new Color(0.42f, 0.06f, 0.06f, 0.15f);
                z.dot.raycastTarget = false;
                var label = UIFactory.CreateText(canvas.transform, $"zl{i}", zoneNames[i], 22, TextAnchor.MiddleCenter, z.pos + new Vector2(0, -118), new Vector2(200, 30));
                label.color = new Color(0.86f, 0.74f, 0.62f, 0.55f);
                zones.Add(z);
            }

            // 教学：只要求点亮第 1 区
            if (teaching)
            {
                infoText.text = "教学对峙：扫描到【左眼窝】后眨眼锁定，累计 3 秒。";
            }

            timer = 30f;
            wanderTimer = 0f;
            blinkTimer = 0f;
            immunity = 0f;
            fearSpikePlayed = false;
            scanIndex = 0;
            activeZone = -1;
            scanTimer = 0f;
            var runner = canvas.gameObject.AddComponent<CoroutineRunner>();
            runner.StartTask(Loop());
        }

        static IEnumerator Loop()
        {
            while (!ended && canvas != null)
            {
                yield return null;
                float dt = Time.deltaTime;
                timer -= dt;
                float fear; string target;
                BCIClient.Get(out fear, out target);
                // 辅助模式：BCI 优先，未连接则鼠标；纯鼠标模式不使用脑机
                bool bciOnly = MVPGame.Mode == InputMode.BciOnly;
                bool usingBCI = BCIClient.Connected && MVPGame.Mode == InputMode.Assistive;
                bool useMouse = !usingBCI && !bciOnly;

                // 纯脑机：自动扫描未打开的缝合口；确认后自动累计 3 秒。
                if (bciOnly && activeZone < 0)
                {
                    if (BCIClient.Live)
                    {
                        scanIndex = NextUnopened(scanIndex);
                        scanTimer += dt;
                        if (scanTimer >= 2.2f)
                        {
                            scanTimer = 0f;
                            scanIndex = NextUnopened(scanIndex + 1);
                        }
                        if (BCIClient.ConsumeConfirm() && scanIndex >= 0)
                        {
                            activeZone = scanIndex;
                            scanTimer = 0f;
                            Info($"已锁定：{ZoneName(scanIndex)}，保持 3 秒。");
                        }
                    }
                }
                if (bciOnly && activeZone >= 0)
                {
                    var az = zones[activeZone];
                    if (az.opened) activeZone = -1;
                }

                // ---- 闪烁渲染 ----
                for (int zi = 0; zi < zones.Count; zi++)
                {
                    var z = zones[zi];
                    z.phase += z.freq * dt * Mathf.PI * 2f;
                    float flicker = Mathf.Sin(z.phase) * 0.5f + 0.5f;
                    bool selected = bciOnly && activeZone < 0 && zi == scanIndex && !z.opened;
                    // 注视中 → 60% 调制；未注视 → 15%；扫描选中 → 更亮的红金色
                    float mod = z.watching ? 0.60f : (selected ? 0.42f : 0.15f);
                    float alpha = Mathf.Clamp01(0.12f + flicker * mod);
                    z.dot.color = selected
                        ? new Color(0.85f, 0.46f, 0.12f, Mathf.Max(alpha, 0.55f))
                        : new Color(0.42f, 0.06f, 0.06f, alpha);
                }

                // ---- 注视判定 ----
                for (int zi = 0; zi < zones.Count; zi++)
                {
                    var z = zones[zi];
                    bool watching = false;
                    if (bciOnly)
                    {
                        watching = activeZone == zi && !z.opened;
                    }
                    else if (usingBCI && target == "left" && z == zones[0]) watching = true;
                    else if (usingBCI && target == "right" && z == zones[1]) watching = true;
                    else if (usingBCI && target == "center" && z == zones[2]) watching = true;
                    // 降级：鼠标悬停在缝合口上 = 注视（纯鼠标 / 辅助模式未连 BCI）
                    if (useMouse)
                    {
                        Vector2 m = Input.mousePosition;
                        Vector2 screen = new Vector2(m.x - Screen.width / 2f, m.y - Screen.height / 2f);
                        float scale = Screen.height / 1080f;
                        if (Vector2.Distance(screen / scale, z.pos) < 130f) watching = true;
                    }
                    z.watching = watching;
                }

                bool anyWatch = false;
                foreach (var z in zones)
                {
                    if (z.watching && !z.opened)
                    {
                        anyWatch = true;
                        z.progress += dt;
                        if (z.progress >= 3f)
                        {
                            z.opened = true;
                            // 崩开表现：放大 + 变亮，并把整张脸换成对应缝线组合。
                            var rt = (RectTransform)z.dot.transform;
                            rt.sizeDelta = new Vector2(300, 300);
                            z.dot.color = new Color(0.7f, 0.12f, 0.06f, 0.95f);
                            RefreshSpiritFace();
                            if (teaching)
                            {
                                // 教学完成
                                End(true);
                                yield break;
                            }
                            int opened = 0;
                            foreach (var zz in zones) if (zz.opened) opened++;
                            if (bciOnly)
                            {
                                activeZone = -1;
                                scanTimer = 0f;
                                scanIndex = NextUnopened(0);
                            }
                            if (opened == 1) Info("它裂开了——还有两处。");
                            if (opened == 2) Info("快！还剩额头那道缝。");
                            if (opened == 3) { End(true); yield break; }
                        }
                    }
                }

                // ---- 走神/闭眼（降级） ----
                // 恐怖升级：BCI 恐惧过高时播一次警告配音
                if ((usingBCI || bciOnly) && fear > 0.75f && !fearSpikePlayed)
                {
                    fearSpikePlayed = true;
                    MVPStress.Kick(0.35f);
                    Story.Say(game, "v_s11_1_02");
                }
                if (useMouse)
                {
                    if (!anyWatch)
                    {
                        wanderTimer += dt;
                        if (wanderTimer > 2.5f && immunity <= 0f) { Attack("你走神了——视线离开超过 2.5 秒。"); yield break; }
                    }
                    else wanderTimer = 0f;
                    // 鼠标离开屏幕 2s = 闭眼
                    if (Input.mousePosition.x < 0 || Input.mousePosition.y < 0 ||
                        Input.mousePosition.x > Screen.width || Input.mousePosition.y > Screen.height)
                    {
                        blinkTimer += dt;
                        if (blinkTimer > 2f && immunity <= 0f) { Attack("你闭上了眼睛超过 2 秒。"); yield break; }
                    }
                    else blinkTimer = 0f;
                }

                // ---- 积温消耗 ----
                fearAccum += dt;
                if (fearAccum > 1f)
                {
                    fearAccum = 0f;
                    game.state.warmth = Mathf.Clamp(game.state.warmth - 1.0f * 1f, 0f, 100f);
                    if (game.state.warmth <= 0f && game.state.heart > 0)
                    {
                        game.state.warmth = 50f;
                        game.state.heart--;
                        Toast.Show("积温耗尽，心气下降一格。");
                        if (game.state.heart <= 0) { End(false); yield break; }
                    }
                }

                // ---- 超时 ----
                if (timer <= 0f) { Attack("30 秒到了——你没有把它看穿。"); yield break; }
                if (bciOnly)
                {
                    if (!BCIClient.Live) infoText.text = "等待脑机信号…";
                    else if (activeZone >= 0)
                        infoText.text = $"注视中：{ZoneName(activeZone)}（{Mathf.FloorToInt(zones[activeZone].progress)}s / 3s）";
                    else
                        infoText.text = $"扫描：{ZoneName(scanIndex)}    ·    眨眼锁定    ·    剩余 {Mathf.CeilToInt(timer)}s";
                }
                else
                {
                    infoText.text = teaching ? $"教学对峙：注视左眼窝（{Mathf.FloorToInt(zones[0].progress)}s / 3s）" : $"注视缝合口  剩余 {Mathf.CeilToInt(timer)}s";
                }
                immunity -= dt;
            }
        }

        /// <summary>按三处缝线的开合状态切换纸灵脸部（base / open_1 / open_12 / open_123 …）。</summary>
        static void RefreshSpiritFace()
        {
            if (spiritBg == null) return;
            bool left = zones.Count > 0 && zones[0].opened;
            bool right = zones.Count > 1 && zones[1].opened;
            bool forehead = zones.Count > 2 && zones[2].opened;
            var sp = SpiritArt.Face(left, right, forehead);
            if (sp != null) { spiritBg.sprite = sp; spiritBg.enabled = true; }
            if (canvas != null)
            {
                var runner = canvas.gameObject.GetComponent<CoroutineRunner>();
                if (runner == null) runner = canvas.gameObject.AddComponent<CoroutineRunner>();
                runner.StartTask(PulseFace());
            }
        }

        static IEnumerator PulseFace()
        {
            if (spiritBg == null) yield break;
            var rt = (RectTransform)spiritBg.transform;
            for (float t = 0f; t < 0.22f; t += Time.deltaTime)
            {
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.022f, t / 0.22f);
                yield return null;
            }
            for (float t = 0f; t < 0.18f; t += Time.deltaTime)
            {
                rt.localScale = Vector3.one * Mathf.Lerp(1.022f, 1f, t / 0.18f);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }

        static IEnumerator JumpscareRoutine()
        {
            if (canvas == null) yield break;
            var scare = UIFactory.CreateImage(canvas.transform, "jumpscare", Vector2.zero, new Vector2(1920, 1080));
            scare.sprite = SpiritArt.Jumpscare;
            scare.preserveAspect = false;
            scare.raycastTarget = false;
            scare.transform.SetAsLastSibling();
            MVPStress.Kick(0.9f);
            var rt = (RectTransform)scare.transform;
            for (float t = 0f; t < 0.55f; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / 0.55f);
                scare.color = new Color(1f, 1f, 1f, 1f - k * 0.15f);
                rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-26f, 26f), UnityEngine.Random.Range(-20f, 20f));
                rt.localScale = Vector3.one * (1f + k * 0.06f);
                yield return null;
            }
            if (scare != null) UnityEngine.Object.Destroy(scare.gameObject);
        }

        static IEnumerator VictoryRoutine()
        {
            if (spiritBg != null && SpiritArt.Rage != null) spiritBg.sprite = SpiritArt.Rage;
            if (infoText != null) infoText.text = "它退去了。";
            yield return new WaitForSeconds(0.5f);
        }

        static int NextUnopened(int from)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                int idx = (from + i) % zones.Count;
                if (!zones[idx].opened) return idx;
            }
            return -1;
        }

        static string ZoneName(int i)
        {
            if (i == 0) return "左眼窝";
            if (i == 1) return "右眼窝";
            return "额头竖缝";
        }

        static void Info(string s) => infoText.text = s;

        static void Attack(string reason)
        {
            var st = game.state;
            bool hasCandle = st.Has(ItemId.Candle);
            Toast.Show(reason);
            MVPStress.Kick(0.6f);    // 被袭击：压力尖峰
            if (hasCandle && !teaching)
            {
                // 蜡烛护体：不消耗（仪式还需要它），掉红纸
                if (!st.Has(ItemId.RedPaper))
                {
                    st.Add(ItemId.RedPaper);
                    Toast.Show("烛火暴涨——纸灵惨叫着退散！蜡烛护住了你，地上落下一张红纸。");
                }
                else Toast.Show("烛火暴涨——纸灵被烛光逼退！");
                End(true);
            }
            else
            {
                st.heart = Mathf.Max(0, st.heart - 1);
                Toast.Show("纸灵扑了上来！心气 −1 格。");
                End(false);
            }
        }

        static void End(bool victory)
        {
            if (ended) return;
            ended = true;
            // 战胜自由遭遇：若持有蜡烛且还没红纸，烛火余温里落下一张红纸（保证红纸必得、无通关死锁）
            if (victory && !teaching && game.state.Has(ItemId.Candle) && !game.state.Has(ItemId.RedPaper))
            {
                game.state.Add(ItemId.RedPaper);
                Toast.Show("纸灵退去，烛火余温里落下一张红纸。");
            }
            if (canvas != null)
            {
                var runner = canvas.gameObject.AddComponent<CoroutineRunner>();
                runner.StartTask(FadeOut(victory));
            }
        }

        static IEnumerator FadeOut(bool victory)
        {
            if (victory) yield return VictoryRoutine();
            else yield return JumpscareRoutine();

            var fade = UIFactory.CreateImage(canvas.transform, "fade", Vector2.zero, new Vector2(1920, 1080));
            fade.color = new Color(0, 0, 0, 0);
            fade.transform.SetAsLastSibling();
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                float a = t / 1.2f;
                fade.color = new Color(0, 0, 0, victory ? a * 0.85f : a);
                yield return null;
            }
            if (victory) Toast.Show("纸灵退去了……你把它看穿了。");
            // 纯脑机对峙结束后仍要继续扫描探索，不能把唯一输入源关掉。
            if (MVPGame.Mode != InputMode.BciOnly) BCIClient.Disconnect();
            if (canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
            canvas = null;
            spiritBg = null;
            bgDark = null;
            infoText = null;
            var cb = onEnd;
            onEnd = null;
            if (cb != null) cb(victory);
        }
    }
}
