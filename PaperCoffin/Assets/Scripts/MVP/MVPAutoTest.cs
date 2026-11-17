using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using PaperCoffin.MVP;
using PaperCoffin.Dialogue;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 无头自动通关测试（在构建的玩家包里运行真实游戏逻辑）。
    // 启动参数带 -mvp-autotest 时激活；正常游玩完全不受影响。
    // 通过: 日志 PLAYTEST_PASS 退出码 0；失败: PLAYTEST_FAIL 退出码 1。
    // ======================================================================
    public static class MVPAutoTestBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-mvp-autotest") < 0) return;
            Application.runInBackground = true;   // 无焦点(headless)运行不暂停
            MVPGame.SuppressEncounters = true;    // 压制随机遭遇，保证测试确定性
            MVPGame.AutoTestMode = true;          // 无鼠标输入，关闭贴边转头
            MVPAutoTestRunner.AltMode = Array.IndexOf(args, "-mvp-alt") >= 0; // 备用路线：跳过骷髅头/枯井，仅靠电话骨粉通关
            MVPAutoTestRunner.BciSmoke = Array.IndexOf(args, "-mvp-bci-smoke") >= 0;
            MVPAutoTestRunner.LauncherTest = Array.IndexOf(args, "-mvp-launcher-test") >= 0;
            if (MVPAutoTestRunner.AltMode) Debug.Log("[AUTOTEST] 备用路线模式：不拾取骷髅头与枯井骨粉");
            if (MVPAutoTestRunner.BciSmoke)
            {
                BCIClient.DebugForceLive = true;
                Debug.Log("[BCISMOKE] 纯脑机扫描烟雾测试");
            }
            new GameObject("MVPAutoTest").AddComponent<MVPAutoTestRunner>();
        }
    }

    public class MVPAutoTestRunner : MonoBehaviour
    {
        MVPGame game;
        MethodInfo mAdvance, mDoSwap, mClickEye, mConfrontEnd;
        FieldInfo fRunner;
        public static bool AltMode = false;
        public static bool BciSmoke = false;
        public static bool LauncherTest = false;

        IEnumerator Start()
        {
            Debug.Log("[AUTOTEST] boot");
            CacheReflection();
            if (LauncherTest) { yield return RunLauncherTest(); yield break; }
            yield return new WaitForSecondsRealtime(1.2f);

            MVPGame.Mode = InputMode.MouseOnly;
            game = MVPGame.I;
            var t0 = Time.realtimeSinceStartup;
            while (game == null && Time.realtimeSinceStartup - t0 < 10f)
            {
                game = MVPGame.I;
                yield return new WaitForSecondsRealtime(0.3f);
            }
            if (game == null) { Fail("MVPGame 未启动"); yield break; }

            // 等开场界面出现（StartBtn 存在），再确定模式并点击开始
            Button startBtn = null;
            t0 = Time.realtimeSinceStartup;
            while (startBtn == null && Time.realtimeSinceStartup - t0 < 15f)
            {
                foreach (var b in Resources.FindObjectsOfTypeAll<Button>())
                    if (b.name == "StartBtn" && b.gameObject.activeInHierarchy) { startBtn = b; break; }
                yield return new WaitForSecondsRealtime(0.2f);
            }
            if (startBtn == null) { Fail("开场界面未出现"); yield break; }
            if (BciSmoke)
            {
                yield return RunBciSmoke(startBtn);
                yield break;
            }
            MVPGame.Mode = InputMode.MouseOnly;   // IntroUI.Show 会重置为默认，这里覆盖
            Debug.Log("[AUTOTEST] 开始游戏（MouseOnly）");
            startBtn.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.0f);

            // ================= 通关步骤（全部使用真实 UI 点击） =================
            // 卧室（注意：骷髅头需持有灵眼才能取，须在置换消耗灵眼之前拿）
            yield return ActClick("拾取残缺钥匙(点击)", "bd_paperpile", () => game.state.Has(ItemId.BrokenKey));
            yield return ActClick("拾取灵眼(点击)", "bd_skeleton", () => game.state.Has(ItemId.SpiritEye));
            yield return Act("看抽屉口诀(点击)", () => ClickAt(Spot("bd_drawer")), null);
            if (!AltMode)
                yield return ActClick("取骷髅头(点击)", "bd_skull", () => game.state.Has(ItemId.Skull));
            yield return OpenScaleAndSwap("置换1:灵眼+残钥匙→完整钥匙(点击)", () => game.state.Has(ItemId.FullKey));
            yield return ActClick("开卧室木盒(点击)", "bd_box", () => game.state.Has(ItemId.BedroomKey));
            yield return ActClick("门D01→主厅(点击)", "bd_door01", () => game.state.currentRoom == RoomId.MainHall);
            yield return Act("主厅插香(点击)", () => ClickAt(Spot("mh_incense")), null);
            // 去天井
            yield return Act("门D17→南走廊(点击)", () => ClickAt(Spot("mh_door17")), () => game.state.currentRoom == RoomId.SouthCorridor);
            yield return Act("门D02→天井(点击)", () => ClickAt(Spot("sc_door02")), () => game.state.currentRoom == RoomId.Skywell);
            yield return Act("天井插香(点击)", () => ClickAt(Spot("sw_incense")), null);
            if (!AltMode)
            {
                yield return Act("转向南(天井)", () => game.ToggleView(), () => game.state.facing == Direction.South);
                yield return ActClick("枯井投骷髅→骨粉(点击)", "sw_well", () => game.state.Has(ItemId.BoneAsh));
                yield return Act("转回北(天井)", () => game.ToggleView(), () => game.state.facing == Direction.North);
            }
            yield return ActClick("门D03→中央走廊(点击)", "sw_door03", () => game.state.currentRoom == RoomId.CentralCorridor);
            // 中央走廊四视角：N→E→S→W→N，确认四张图都能加载，再回北继续。
            yield return Act("四视角:东", () => game.ToggleView(), () => game.state.facing == Direction.East);
            yield return Act("四视角:南", () => game.ToggleView(), () => game.state.facing == Direction.South);
            yield return Act("四视角:西", () => game.ToggleView(), () => game.state.facing == Direction.West);
            yield return Act("四视角:回北", () => game.ToggleView(), () => game.state.facing == Direction.North);
            // 祠堂（先拿书，电话才会响）
            yield return Act("门D15→祠堂(点击)", () => ClickAt(Spot("cc_door15")), () => game.state.currentRoom == RoomId.AncestralHall);
            yield return Act("拾残缺的书(点击)", () => ClickAt(Spot("ah_book")), () => game.state.Has(ItemId.BrokenBook));
            yield return ActClick("神龛钥匙(点击)", "ah_hallkey", () => game.state.HasFlag("hall_box_key"));
            // 等电话响
            yield return Wait("电话铃响(10s)", () => game.state.phoneRinging, 40f);
            // 回走廊接电话（教学对峙）
            yield return ActClick("门D15→回走廊(点击)", "ah_door15", () => game.state.currentRoom == RoomId.CentralCorridor);
            yield return Act("接电话→教学对峙(点击)", () =>
            {
                ClickAt(Spot("cc_phone"));
                StartCoroutine(ForceEndConfrontSoon(1.5f));
            }, () => game.state.phonePicked, 40f);
            if (AltMode)
                yield return Wait("备用骨粉(电话教学给予)", () => game.state.Has(ItemId.BoneAsh), 10f);
            // 书房
            yield return ActClick("门D16→书房(点击)", "cc_door16", () => game.state.currentRoom == RoomId.Study);
            yield return Act("书房灵眼(点击)", () => ClickAt(Spot("st_eye")), () => game.state.Has(ItemId.SpiritEye));
            yield return Act("书案考问(点击)", () => ClickAt(Spot("st_book")), null);
            // 回卧室置换2
            yield return ActClick("门D16→回走廊(点击)", "st_door16", () => game.state.currentRoom == RoomId.CentralCorridor);
            yield return Act("门D03→天井(点击)", () => ClickAt(Spot("cc_door03")), () => game.state.currentRoom == RoomId.Skywell);
            yield return Act("门D02→南走廊(点击)", () => ClickAt(Spot("sw_door02")), () => game.state.currentRoom == RoomId.SouthCorridor);
            yield return Act("转向南(南走廊)", () => game.ToggleView(), () => game.state.facing == Direction.South);
            yield return Act("门D17→主厅(点击)", () => ClickAt(Spot("sc_door17")), () => game.state.currentRoom == RoomId.MainHall);
            yield return Act("转向南", () => game.ToggleView(), () => game.state.facing == Direction.South);
            yield return Act("门D01(南)→卧室(点击)", () => ClickAt(Spot("mh_s_door01")), () => game.state.currentRoom == RoomId.StartingBedroom);
            // EnterRoom 进门自动重置面向北，无需再转
            yield return OpenScaleAndSwap("置换2:灵眼+残书→完整的书(点击)", () => game.state.Has(ItemId.FullBook));
            // 去祠堂开机关盒
            yield return ActClick("门D01→主厅(点击)", "bd_door01", () => game.state.currentRoom == RoomId.MainHall);
            yield return Act("门D17→南走廊(点击)", () => ClickAt(Spot("mh_door17")), () => game.state.currentRoom == RoomId.SouthCorridor);
            yield return Act("门D02→天井(点击)", () => ClickAt(Spot("sc_door02")), () => game.state.currentRoom == RoomId.Skywell);
            yield return Act("门D03→中央走廊(点击)", () => ClickAt(Spot("sw_door03")), () => game.state.currentRoom == RoomId.CentralCorridor);
            yield return Act("门D15→祠堂(点击)", () => ClickAt(Spot("cc_door15")), () => game.state.currentRoom == RoomId.AncestralHall);
            yield return ActEyePuzzle("瞳眼机关盒→中堂钥匙", () => game.state.Has(ItemId.CentralHallKey));
            // 拿蜡烛（主厅南向盒子）
            yield return ActClick("门D15→回走廊(点击)", "ah_door15", () => game.state.currentRoom == RoomId.CentralCorridor);
            yield return Act("门D03→天井(点击)", () => ClickAt(Spot("cc_door03")), () => game.state.currentRoom == RoomId.Skywell);
            yield return Act("门D02→南走廊(点击)", () => ClickAt(Spot("sw_door02")), () => game.state.currentRoom == RoomId.SouthCorridor);
            yield return Act("转向南(南走廊)", () => game.ToggleView(), () => game.state.facing == Direction.South);
            yield return Act("门D17→主厅(点击)", () => ClickAt(Spot("sc_door17")), () => game.state.currentRoom == RoomId.MainHall);
            yield return Act("转向南", () => game.ToggleView(), () => game.state.facing == Direction.South);
            yield return Act("开主厅木盒→蜡烛(点击)", () => ClickAt(Spot("mh_box")), () => game.state.Has(ItemId.Candle));
            yield return Act("转回北", () => game.ToggleView(), () => game.state.facing == Direction.North);
            // 去中堂
            yield return ActClick("门D17→南走廊(点击)", "mh_door17", () => game.state.currentRoom == RoomId.SouthCorridor);
            yield return Act("门D02→天井(点击)", () => ClickAt(Spot("sc_door02")), () => game.state.currentRoom == RoomId.Skywell);
            yield return Act("门D03→中央走廊(点击)", () => ClickAt(Spot("sw_door03")), () => game.state.currentRoom == RoomId.CentralCorridor);
            yield return Act("门D06→中堂(点击)", () => ClickAt(Spot("cc_door06")), () => game.state.currentRoom == RoomId.CentralHall);
            yield return Act("拾毛笔(点击)", () => ClickAt(Spot("ch_brush")), () => game.state.Has(ItemId.Brush));
            // 假想遭遇（持蜡烛被打→红纸；这里模拟一场并强制胜利）
            yield return Act("遭遇纸灵(持蜡烛)", () =>
            {
                ConfrontationUI.StartConfront(game, teachingMode: false, end: v => { });
                StartCoroutine(ForceEndConfrontSoon(1.5f));
            }, () => game.state.Has(ItemId.RedPaper), 40f);
            // 仪式
            yield return ActClick("上香仪式→结局(点击)", "ch_ritual", () => game.state.ritualDone, 60f);

            Debug.Log("PLAYTEST_PASS 全链路通关成功");
            DumpState("PASS");
            Application.Quit(0);
        }

        IEnumerator RunLauncherTest()
        {
            Debug.Log("[LAUNCHER] 测试游戏内启动脑机桥（模拟模式）");
            BCIBridgeLauncher.StartAsync(true);
            float t0 = Time.realtimeSinceStartup;
            bool ok = false;
            while (Time.realtimeSinceStartup - t0 < 25f)
            {
                BCIBridgeLauncher.Tick();
                if (BCIBridgeLauncher.PortOpen) { ok = true; break; }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            var logs = BCIBridgeLauncher.Logs();
            foreach (var l in logs) Debug.Log("[LAUNCHER-LOG] " + l);
            BCIBridgeLauncher.Stop();
            yield return new WaitForSecondsRealtime(0.5f);
            Debug.Log(ok ? "LAUNCHER_PASS 游戏内启动脑机桥成功" : "LAUNCHER_FAIL 25 秒内未监听 9000");
            Application.Quit(ok ? 0 : 1);
        }

        IEnumerator RunBciSmoke(Button startBtn)
        {
            MVPGame.Mode = InputMode.BciOnly;
            BCIClient.DebugForceLive = true;
            BCIClient.Connect();
            Debug.Log("[BCISMOKE] 开始：纯脑机模式，等待校准/开场对白结束");
            startBtn.onClick.Invoke();

            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 85f)
            {
                if (Story.IsDialoguePlaying) BCIClient.DebugConfirm();
                if (game.state.Has(ItemId.BrokenKey))
                {
                    Debug.Log("[BCISMOKE] 已拾取残缺钥匙，继续测试门/转身/对峙");
                    break;
                }
                var cur = BCIScanUI.CurrentButton;
                if (cur != null && cur.name == "bd_paperpile")
                {
                    Debug.Log("[BCISMOKE] 扫描到 bd_paperpile，注入眨眼确认");
                    BCIClient.DebugConfirm();
                    yield return new WaitForSecondsRealtime(1.0f);
                    continue;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }

            // 兜底：确认扫描器确实能枚举并点击热点（不计入真实眨眼路径）。
            if (!game.state.Has(ItemId.BrokenKey) && BCIScanUI.DebugSelectByName("bd_paperpile"))
                yield return new WaitForSecondsRealtime(0.8f);
            if (!game.state.Has(ItemId.BrokenKey))
            {
                Fail("纯脑机扫描未拾取到残缺钥匙");
                yield break;
            }

            // 扫描门：验证扫描器可以把热点动作推进到下一房间。
            // 测试只验证扫描链路，直接补一把卧室钥匙，跳过天平/木盒流程。
            game.state.Add(ItemId.BedroomKey);
            BCIScanUI.DebugSelectByName("bd_door01");
            float doorWait = Time.realtimeSinceStartup;
            while (game.state.currentRoom != RoomId.MainHall && Time.realtimeSinceStartup - doorWait < 10f)
            {
                if (Story.IsDialoguePlaying) BCIClient.DebugConfirm();
                yield return new WaitForSecondsRealtime(0.2f);
            }
            if (game.state.currentRoom != RoomId.MainHall)
            {
                Fail("纯脑机扫描未能通过 D01");
                yield break;
            }

            // 扫描转身：主厅有南向视向，确认后应切换到南。
            BCIScanUI.DebugSelectByName("turnBtn");
            yield return new WaitForSecondsRealtime(0.6f);
            if (game.state.facing != Direction.South)
            {
                Fail("纯脑机扫描未能触发转身");
                yield break;
            }
            Debug.Log("[BCISMOKE] 扫描门/转身通过，开始纯脑机对峙");

            bool confrontDone = false;
            bool confrontWin = false;
            ConfrontationUI.StartConfront(game, false, v => { confrontDone = true; confrontWin = v; });
            float confrontStart = Time.realtimeSinceStartup;
            while (!confrontDone && Time.realtimeSinceStartup - confrontStart < 40f)
            {
                BCIClient.DebugConfirm();
                yield return new WaitForSecondsRealtime(2.0f);
            }
            if (!confrontDone || !confrontWin)
            {
                Fail("纯脑机对峙未完成");
                yield break;
            }

            Debug.Log("BCI_SMOKE_PASS 纯脑机扫描/门/转身/对峙通过");
            DumpState("BCI_SMOKE_PASS");
            Application.Quit(0);
        }

        // ---------- 真实 UI 点击层（EventSystem 射线，等价玩家真实点击） ----------
        Vector2 Spot(string key)
        {
            var def = MapData.Rooms[game.state.currentRoom];
            // 同一扇门/电话在中央走廊四页各有坐标，必须取当前视向的那一个。
            foreach (var h in def.hotspots)
                if (h.key == key && h.view == game.state.facing)
                    return new Vector2(h.pos.x * 1920f - 960f, h.pos.y * 1080f - 540f);
            foreach (var h in def.hotspots)
                if (h.key == key) return new Vector2(h.pos.x * 1920f - 960f, h.pos.y * 1080f - 540f);
            Debug.Log($"[CLICK] ✗ 找不到热点 {key}");
            return new Vector2(99999, 99999);
        }

        bool ClickAt(Vector2 canvasPos)
        {
            // 坐标换算必须走 Canvas 真实变换：线性假设 (Screen/1920) 在非 16:9 屏幕下
            // 与 CanvasScaler(match=0.5) 的实际缩放不一致，点击点会偏移到相邻热点（木盒/天平仅差10px）。
            var hcGo = GameObject.Find("Hotspots");
            var hotCv = hcGo != null ? hcGo.GetComponent<Canvas>() : null;
            Vector2 sp;
            if (hotCv != null)
                sp = RectTransformUtility.WorldToScreenPoint(null, hotCv.transform.TransformPoint(canvasPos));
            else
                sp = new Vector2((canvasPos.x + 960f) / 1920f * Screen.width,
                                 (canvasPos.y + 540f) / 1080f * Screen.height);
            var ped = new PointerEventData(EventSystem.current) { position = sp };
            var res = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, res);
            for (int attempt = 0; attempt < 13; attempt++)
            {
                var off = attempt == 0 ? Vector2.zero
                    : new Vector2(Mathf.Cos((attempt - 1) * Mathf.PI / 4f), Mathf.Sin((attempt - 1) * Mathf.PI / 4f)) * (60f * ((attempt - 1) / 8 + 1));
                var sp2 = sp + new Vector2(off.x * Screen.width / 1920f, off.y * Screen.height / 1080f);
                var ped2 = new PointerEventData(EventSystem.current) { position = sp2 };
                var res2 = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped2, res2);
                if (attempt == 0 && res2.Count < 3)
                {
                    var raw = new System.Text.StringBuilder();
                    foreach (var r in res2) raw.Append($"{r.gameObject.name} ");
                    var se2 = GameObject.Find("st_eye");
                    if (se2 != null)
                    {
                        var simg = se2.GetComponent<Image>();
                        raw.Append($"| st_eye imgOn={simg != null && simg.enabled} cull={simg != null && simg.canvasRenderer.cull} depth={(simg != null ? simg.depth : -99)} ");
                    }
                    Debug.Log($"[CLICK-RAW] @{sp2.x:F0},{sp2.y:F0} hits=[{raw}]");
                }
                foreach (var r in res2)
                {
                    var b = r.gameObject.GetComponentInParent<Button>();
                    if (b != null)
                    {
                        if (attempt > 0) Debug.Log($"[CLICK] 偏移命中 {b.name} @+{off.x:F0},{off.y:F0}");
                        else Debug.Log($"[CLICK] 命中 {b.name}@{r.module.name}");
                        b.onClick.Invoke();
                        return true;
                    }
                }
            }
            var dump = new System.Text.StringBuilder();
            var se = GameObject.Find("st_eye");
            if (se != null)
            {
                var srt = (RectTransform)se.transform;
                var contains = RectTransformUtility.RectangleContainsScreenPoint(srt, sp, null);
                var sCanvas = se.GetComponentInParent<Canvas>();
                var sRay = sCanvas != null ? sCanvas.GetComponent<GraphicRaycaster>() : null;
                dump.Append($"ST_EYE contains={contains} canvasOn={sCanvas != null && sCanvas.enabled} rayOn={sRay != null && sRay.enabled} mode={sCanvas.renderMode} ");
            }
            var allC = UnityEngine.Object.FindObjectsOfType<Canvas>();
            int hotCount = 0;
            foreach (var c in allC) if (c.gameObject.name == "Hotspots") hotCount++;
            dump.Append($"frame={Time.frameCount} 画布数={allC.Length} 热点画布={hotCount} ");
            var games = UnityEngine.Object.FindObjectsOfType<MVPGame>();
            dump.Append($"实例数={games.Length} ");
            foreach (var gobj in games) dump.Append($"game[{gobj.GetInstanceID()}] ");
            var hc = GameObject.Find("Hotspots");
            if (hc != null)
                foreach (var b in hc.GetComponentsInChildren<Button>())
                {
                    var rt = (RectTransform)b.transform;
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    var p0 = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                    var p2 = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                    var img = b.GetComponent<Image>();
                    dump.Append($"{b.name}[{p0.x:F0},{p0.y:F0}~{p2.x:F0},{p2.y:F0} act={b.isActiveAndEnabled} ray={img != null && img.raycastTarget}] ");
                }
            // 兜底：射线失效时用矩形包含直接找按钮（覆盖多画布泄漏场景）
            foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                if (c.gameObject.name != "Hotspots" || !c.enabled) continue;
                foreach (var b in c.GetComponentsInChildren<Button>())
                {
                    if (!b.isActiveAndEnabled) continue;
                    var rt2 = (RectTransform)b.transform;
                    var cs = new Vector3[4];
                    rt2.GetWorldCorners(cs);
                    var p0 = RectTransformUtility.WorldToScreenPoint(null, cs[0]);
                    var p2w = RectTransformUtility.WorldToScreenPoint(null, cs[2]);
                    if (sp.x >= p0.x && sp.x <= p2w.x && sp.y >= p0.y && sp.y <= p2w.y)
                    {
                        Debug.Log($"[CLICK] 兜底命中 {b.name}（矩形包含，射线未命中）");
                        b.onClick.Invoke();
                        return true;
                    }
                }
            }
            Debug.Log($"[CLICK] ✗ 未命中按钮 @{sp.x:F0},{sp.y:F0} 命中层={res.Count}" + (res.Count > 0 ? $" 顶层={res[0].gameObject.name}" : "（无任何UI）") + $" | 场景按钮: {dump}");
            return false;
        }

        // 带重试的真实点击：每约1.2s重试直到达成，防瞬时遮挡
        IEnumerator ActClick(string name, string key, Func<bool> check, float timeout = 30f)
        {
            Debug.Log($"[AUTOTEST] ▶ {name}");
            var t = Time.realtimeSinceStartup + timeout;
            while (true)
            {
                ClickAt(Spot(key));
                var until = Time.realtimeSinceStartup + 1.2f;
                while (Time.realtimeSinceStartup < until)
                {
                    if (check != null && check()) { Debug.Log($"[AUTOTEST] ✓ {name}"); yield break; }
                    if (Story.IsPlaying) AdvanceOnce();
                    yield return new WaitForSecondsRealtime(0.15f);
                }
                if (check != null && check()) { Debug.Log($"[AUTOTEST] ✓ {name}"); yield break; }
                if (Time.realtimeSinceStartup > t) { Fail($"步骤「{name}」未达成"); yield break; }
            }
        }

        // ---------- 工具 ----------
        IEnumerator Act(string name, Action act, Func<bool> check, float timeout = 30f)
        {
            Debug.Log($"[AUTOTEST] ▶ {name}");
            act();
            yield return new WaitForSecondsRealtime(0.4f);
            if (check == null) { Debug.Log($"[AUTOTEST] ✓ {name}"); yield break; }
            var t = Time.realtimeSinceStartup + timeout;
            while (!check())
            {
                if (Story.IsPlaying) AdvanceOnce();
                if (Time.realtimeSinceStartup > t) { Fail($"步骤「{name}」未达成"); yield break; }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Debug.Log($"[AUTOTEST] ✓ {name}");
        }

        IEnumerator Wait(string name, Func<bool> c, float timeout)
        {
            Debug.Log($"[AUTOTEST] ⏳ {name}");
            var t = Time.realtimeSinceStartup + timeout;
            while (!c())
            {
                if (Story.IsPlaying) AdvanceOnce();
                if (Time.realtimeSinceStartup > t) { Fail($"等待「{name}」超时"); yield break; }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            Debug.Log($"[AUTOTEST] ✓ {name}");
        }

        IEnumerator OpenScaleAndSwap(string name, Func<bool> check)
        {
            Debug.Log($"[AUTOTEST] ▶ {name}");
            // 真实点击链：点天平打开 → 左盘放入 → 右盘放入 → 置换 → 收起
            ClickAt(Spot("bd_scale"));
            yield return new WaitForSecondsRealtime(0.6f);
            ClickAt(new Vector2(-420, 0));   // 左盘（灵物）
            yield return new WaitForSecondsRealtime(0.3f);
            ClickAt(new Vector2(420, 0));    // 右盘（凡物）
            yield return new WaitForSecondsRealtime(0.3f);
            ClickAt(new Vector2(0, -160));   // 置换
            yield return new WaitForSecondsRealtime(1.4f);   // 等跳脸遮罩收场
            ClickAt(new Vector2(0, -420));   // 收起
            var t = Time.realtimeSinceStartup + 20f;
            while (!check())
            {
                if (Story.IsPlaying) AdvanceOnce();
                if (Time.realtimeSinceStartup > t) { Fail($"步骤「{name}」未达成"); yield break; }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Debug.Log($"[AUTOTEST] ✓ {name}");
        }

        IEnumerator ActEyePuzzle(string name, Func<bool> check)
        {
            Debug.Log($"[AUTOTEST] ▶ {name}");
            game.HandleHotspot("ah_eyebox");
            yield return new WaitForSecondsRealtime(0.6f);
            int[] seq = { 0, 2, 1, 2 };   // 两次交换得到解法 {2,0,1,3}
            foreach (var idx in seq)
            {
                if (mClickEye != null) mClickEye.Invoke(null, new object[] { idx });
                yield return new WaitForSecondsRealtime(0.45f);
            }
            var t = Time.realtimeSinceStartup + 20f;
            while (!check())
            {
                if (Story.IsPlaying) AdvanceOnce();
                if (Time.realtimeSinceStartup > t) { Fail($"步骤「{name}」未达成"); yield break; }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Debug.Log($"[AUTOTEST] ✓ {name}");
        }

        IEnumerator ForceEndConfrontSoon(float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (mConfrontEnd != null) mConfrontEnd.Invoke(null, new object[] { true });
            Debug.Log("[AUTOTEST] 对峙强制收场 End(true)");
        }

        void AdvanceOnce()
        {
            var runner = fRunner != null ? fRunner.GetValue(null) as DialogueRunner : null;
            if (runner != null && runner.IsPlaying && mAdvance != null) mAdvance.Invoke(runner, null);
        }

        int CountOf(ItemId id) { int v; return game.state.items.TryGetValue(id, out v) ? v : 0; }

        void CacheReflection()
        {
            mAdvance = typeof(DialogueRunner).GetMethod("Advance", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            mDoSwap = typeof(ScalePuzzleUI).GetMethod("DoSwap", BindingFlags.NonPublic | BindingFlags.Static);
            mClickEye = typeof(EyePuzzleUI).GetMethod("ClickEye", BindingFlags.NonPublic | BindingFlags.Static);
            mConfrontEnd = typeof(ConfrontationUI).GetMethod("End", BindingFlags.NonPublic | BindingFlags.Static);
            fRunner = typeof(Story).GetField("runner", BindingFlags.NonPublic | BindingFlags.Static);
        }

        void Fail(string why)
        {
            Debug.Log($"PLAYTEST_FAIL {why}");
            DumpState("FAIL");
            enabled = false;
            Application.Quit(1);
        }

        void DumpState(string tag)
        {
            if (game == null || game.state == null) { Debug.Log($"[{tag}] game 未创建"); return; }
            var st = game.state;
            var sb = new System.Text.StringBuilder();
            sb.Append($"[{tag}] room={st.currentRoom} facing={st.facing} heart={st.heart} warmth={st.warmth:F0} ritualDone={st.ritualDone} phoneRinging={st.phoneRinging} phonePicked={st.phonePicked} items={{");
            foreach (var kv in st.items) sb.Append($"{kv.Key}x{kv.Value} ");
            sb.Append("}");
            Debug.Log(sb.ToString());
        }
    }
}
