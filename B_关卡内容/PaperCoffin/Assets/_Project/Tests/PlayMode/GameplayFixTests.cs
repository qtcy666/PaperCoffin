using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using TMPro;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 2026-11-03 走查修订的回归防线：
    /// 进门朝向、蜡烛永久物品 / 一次驱灵、纸灵 30s 遭遇冷却 + 全区域游荡、
    /// 以及「对峙刚结算又在同一帧重开」时面板仍能正确重置三只眼睛。
    /// </summary>
    public sealed class GameplayFixTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private IncenseManager incense;
        private StandoffController standoff;
        private ComposureManager composure;
        private GhostDirector ghost;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("GameplayFixTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            incense = host.AddComponent<IncenseManager>();
            incense.Bind(gsm);
            standoff = host.AddComponent<StandoffController>();
            standoff.Bind(gsm);
            composure = host.AddComponent<ComposureManager>();
            composure.Bind(gsm);
            ghost = host.AddComponent<GhostDirector>();
            ghost.Bind(gsm, incense, standoff, composure);

            host.SetActive(true);
            gsm.SetPhase(Phase.Playing);
        }

        [TearDown]
        public void TearDown()
        {
            if (host != null)
            {
                Object.DestroyImmediate(host);
            }
        }

        // ── 1~4 进门朝向 ────────────────────────────────────────────

        [Test]
        public void 进门朝向_中央走廊四向来路门()
        {
            Assert.AreEqual(RoomViewArt.Facing.West,
                EntryFacingPolicy.Resolve("central_corridor", "D16"), "书房(东墙)→中央走廊=西视角");
            Assert.AreEqual(RoomViewArt.Facing.East,
                EntryFacingPolicy.Resolve("central_corridor", "D15"), "祠堂(西墙)→中央走廊=东视角");
            Assert.AreEqual(RoomViewArt.Facing.North,
                EntryFacingPolicy.Resolve("central_corridor", "D03"), "天井(南墙)→中央走廊=北视角");
            Assert.AreEqual(RoomViewArt.Facing.South,
                EntryFacingPolicy.Resolve("central_corridor", "D06"), "中堂(北墙)→中央走廊=南视角");
        }

        [Test]
        public void 进门朝向_祠堂无论哪扇门统一北视角()
        {
            foreach (var doorId in new[] { "D04", "D07", "D15", null })
            {
                Assert.AreEqual(RoomViewArt.Facing.North,
                    EntryFacingPolicy.Resolve("ancestral_hall", doorId),
                    "祠堂进门统一北视角（来路门 " + (doorId ?? "null") + "）");
            }
        }

        [Test]
        public void 进门朝向_中央走廊到书房显示北视角()
        {
            Assert.AreEqual(RoomViewArt.Facing.North,
                EntryFacingPolicy.Resolve("study", "D16"), "中央走廊 D16 → 书房 = 北视角（原通用算法翻成南，反了）");
        }

        [Test]
        public void 进门朝向_其它房间不套用走廊规则()
        {
            Assert.AreEqual(-1, EntryFacingPolicy.Resolve("main_hall", "D01"));
            Assert.AreEqual(-1, EntryFacingPolicy.Resolve("study", "D05"), "天井来路仍走通用算法");
            Assert.AreEqual(-1, EntryFacingPolicy.Resolve("study", null));
            Assert.AreEqual(-1, EntryFacingPolicy.Resolve(null, "D16"));
        }

        // ── 5 蜡烛：永久物品、一次驱灵 ────────────────────────────────

        [Test]
        public void 蜡烛_主动驱散不消耗且只有一次机会()
        {
            gsm.AddItem("candle", 2);
            standoff.BeginStandoff("ancestral_hall", false);
            Assert.IsTrue(standoff.UseCandle(), "首次应可用蜡烛驱散");
            Assert.AreEqual(StandoffOutcome.Win, standoff.Outcome);
            Assert.AreEqual(2, gsm.ItemCount("candle"), "蜡烛是永久物品，不应被消耗");
            Assert.IsTrue(gsm.HasFlag(StandoffController.CandleChargeFlag), "应记下驱灵机会已用掉");

            standoff.BeginStandoff("ancestral_hall", false);
            Assert.IsFalse(standoff.UseCandle(), "驱灵机会只有一次");
            Assert.AreEqual(2, gsm.ItemCount("candle"), "蜡烛仍在背包里");
        }

        [Test]
        public void 蜡烛_首次免伤后留包但失效()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";
            gsm.AddItem("candle", 1);
            ghost.MoveTo("ancestral_hall");
            standoff.Tick(2.6f, -1);

            Assert.AreEqual(StandoffOutcome.Lose, standoff.Outcome);
            Assert.AreEqual(2, gsm.State.composure, "首次持蜡烛被攻击不扣格");
            Assert.AreEqual(1, gsm.ItemCount("red_paper"), "首次掉红纸");
            Assert.AreEqual(1, gsm.ItemCount("candle"), "蜡烛不从背包消失");

            // 冷却结束后再遭遇一次：蜡烛已失去驱灵功能，正常扣格且不再掉红纸。
            ghost.TickCooldown(31f);
            ghost.MoveTo("ancestral_hall");
            standoff.Tick(2.6f, -1);
            Assert.AreEqual(1, gsm.State.composure, "蜡烛失效后应扣 1 格");
            Assert.AreEqual(1, gsm.ItemCount("red_paper"), "不再重复掉红纸");
            Assert.AreEqual(1, gsm.ItemCount("candle"), "蜡烛仍在背包里");
        }

        // ── 6 纸灵遭遇冷却 / 全区域游荡 ──────────────────────────────

        [Test]
        public void 遭遇冷却_结算后30秒内不再遭遇()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";
            ghost.MoveTo("ancestral_hall");
            Assert.IsTrue(standoff.Active, "首次应触发对峙");

            standoff.Tick(2.6f, -1); // 失败结算
            Assert.Greater(ghost.EncounterCooldownRemaining, 0f, "结算后应进入冷却");

            ghost.MoveTo("ancestral_hall");
            Assert.IsFalse(standoff.Active, "冷却期内玩家不应再遇到纸灵");
        }

        [Test]
        public void 遭遇冷却_结束后纸灵重生到未开放区()
        {
            gsm.SetFlag("ghost_released");
            gsm.State.currentRoomId = "ancestral_hall";
            ghost.MoveTo("ancestral_hall");
            standoff.Tick(2.6f, -1);

            ghost.TickCooldown(31f);
            Assert.AreEqual(0f, ghost.EncounterCooldownRemaining, "30s 后冷却归零");
            var room = gsm.Layout.FindRoom(ghost.GhostRoomId);
            Assert.IsNotNull(room);
            Assert.IsTrue(room.sealedOff, "冷却结束后纸灵应出现在未开放区，实际 " + room.roomId);
            Assert.AreNotEqual("ancestral_hall", ghost.GhostRoomId, "不应直接落在玩家房间");
        }

        [Test]
        public void 游荡_覆盖开放区与未开放区()
        {
            gsm.SetFlag("ghost_released");
            var wander = typeof(GhostDirector).GetMethod("Wander",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(wander);

            var seen = new HashSet<string>();
            for (var i = 0; i < 200; i++)
            {
                wander.Invoke(ghost, null);
                seen.Add(ghost.GhostRoomId);
            }

            var sawOpen = false;
            var sawUnopened = false;
            foreach (var id in seen)
            {
                var room = gsm.Layout.FindRoom(id);
                if (room == null)
                {
                    continue;
                }

                sawOpen |= !room.sealedOff;
                sawUnopened |= room.sealedOff;
            }

            Assert.IsTrue(sawUnopened, "纸灵应游荡到未开放区");
            Assert.IsTrue(sawOpen, "纸灵也应游荡到开放区（全区域游荡）");
        }

        // ── 7 对峙场次序号（面板重入复位依据） ─────────────────────────

        [Test]
        public void 对峙场次序号_每局自增()
        {
            var a = standoff.StandoffId;
            standoff.BeginStandoff("central_corridor", true);
            Assert.AreEqual(a + 1, standoff.StandoffId);
            standoff.BeginStandoff("ancestral_hall", false);
            Assert.AreEqual(a + 2, standoff.StandoffId, "同一帧重开也要算新的一局");
        }

        // ── 8 中堂开启后纸灵快速逼近 / 至少驻留 5s ─────────────────────

        [Test]
        public void 中堂开启_立刻进入快速逼近调度()
        {
            Assert.IsFalse(ghost.HallRushActive, "默认不应处于剧情调度");
            GameEvents.RaiseHallConfirmed();
            Assert.IsTrue(ghost.HallRushActive, "D06 确认开启后应立刻进入逼近调度");
            Assert.AreEqual(0f, ghost.HallDwellRemaining, "未抵达前不应有驻留计时");
        }

        [Test]
        public void 中堂开启_沿拓扑快速抵达中堂()
        {
            // 从离中堂最远的未开放区出发，玩家留在别处避免干扰。
            ghost.MoveTo("backyard");
            gsm.State.currentRoomId = "starting_bedroom";
            GameEvents.RaiseHallConfirmed();

            var elapsed = 0f;
            var steps = 0;
            while (!string.Equals(ghost.GhostRoomId, "central_hall", System.StringComparison.Ordinal)
                   && steps < 30)
            {
                ghost.TickHallRush(0.4f);
                elapsed += 0.4f;
                steps++;
            }

            Assert.AreEqual("central_hall", ghost.GhostRoomId,
                "纸灵应沿房间拓扑逐格抵达中堂（实际 " + steps + " 步）");
            Assert.Less(elapsed, 12f, "逼近应明显快于自由游荡的 12s 一次");
            Assert.IsTrue(ghost.HallRushActive, "抵达后仍应由剧情调度接管（驻留阶段）");
        }

        [Test]
        public void 中堂开启_抵达后至少驻留5秒再恢复自由游荡()
        {
            ghost.MoveTo("backyard");
            gsm.State.currentRoomId = "starting_bedroom";
            GameEvents.RaiseHallConfirmed();

            for (var i = 0; i < 30
                           && !string.Equals(ghost.GhostRoomId, "central_hall", System.StringComparison.Ordinal);
                 i++)
            {
                ghost.TickHallRush(0.4f);
            }

            Assert.AreEqual("central_hall", ghost.GhostRoomId);
            ghost.TickHallRush(0.1f); // 首次进入驻留分支
            Assert.Greater(ghost.HallDwellRemaining, 0f, "抵达中堂应开始驻留计时");

            // 推进 4s：不足 5s，必须仍在驻留，且纸灵不移动。
            for (var i = 0; i < 4; i++)
            {
                ghost.TickHallRush(1f);
                Assert.AreEqual("central_hall", ghost.GhostRoomId, "驻留期间纸灵应留在中堂");
            }

            Assert.IsTrue(ghost.HallRushActive, "驻留未满 5s 不应恢复自由游荡");
            Assert.Greater(ghost.HallDwellRemaining, 0f);

            // 补足剩余驻留时间，调度结束，交回 Wander。
            for (var i = 0; i < 3; i++)
            {
                ghost.TickHallRush(1f);
            }

            Assert.IsFalse(ghost.HallRushActive, "驻留满 5s 后应恢复自由移动");
            Assert.AreEqual(0f, ghost.HallDwellRemaining);
        }

        [Test]
        public void 中堂逼近_途中经过玩家房间不触发对峙_不打断驻留()
        {
            ghost.MoveTo("backyard");
            gsm.SetFlag("ghost_released");
            // north_corridor 是 backyard → 中堂 最短路的第一格。
            gsm.State.currentRoomId = "north_corridor";
            GameEvents.RaiseHallConfirmed();

            for (var i = 0; i < 30
                           && !string.Equals(ghost.GhostRoomId, "central_hall", System.StringComparison.Ordinal);
                 i++)
            {
                ghost.TickHallRush(0.4f);
                Assert.IsFalse(standoff.Active, "剧情逼近途中不应触发遭遇战而打断调度");
            }

            Assert.AreEqual("central_hall", ghost.GhostRoomId, "遭遇不应把纸灵拽离中堂");
            Assert.IsTrue(ghost.HallRushActive, "驻留阶段必须完整保留");
        }

        [Test]
        public void 中堂逼近_自身已在中堂时直接进入5秒驻留()
        {
            ghost.MoveTo("central_hall");
            gsm.State.currentRoomId = "starting_bedroom";
            GameEvents.RaiseHallConfirmed();

            Assert.IsTrue(ghost.HallRushActive);
            Assert.Greater(ghost.HallDwellRemaining, 4.9f, "已在目标房间应直接开始 5s 驻留");
            for (var i = 0; i < 4; i++)
            {
                ghost.TickHallRush(1f);
            }

            Assert.IsTrue(ghost.HallRushActive, "4s 时仍在驻留");
            ghost.TickHallRush(1.1f);
            Assert.IsFalse(ghost.HallRushActive, "满 5s 后恢复自由游荡");
        }

        // ── 9 互动热点四芒星闪光 ─────────────────────────────────────

        [Test]
        public void 四芒星_偶发闪烁且自动熄灭_不拦截点击()
        {
            var parent = new GameObject("GlintHost", typeof(RectTransform));
            try
            {
                var glint = HotspotGlint.Create((RectTransform)parent.transform);
                Assert.IsFalse(glint.raycastTarget, "闪光不应抢走热点的点击与悬停");
                Assert.AreEqual(Vector2.zero, glint.rectTransform.anchoredPosition, "闪光应在热点中央");
                Assert.AreEqual(0f, glint.CurrentAlpha, "初始应完全不可见（非常亮）");

                var sawFlash = false;
                var sawDarkAfterFlash = false;
                for (var i = 0; i < 400; i++) // 400 × 0.05s = 20s
                {
                    glint.Tick(0.05f);
                    if (glint.CurrentAlpha > 0.05f)
                    {
                        sawFlash = true;
                    }

                    if (sawFlash && glint.CurrentAlpha <= 0f)
                    {
                        sawDarkAfterFlash = true;
                    }
                }

                Assert.IsTrue(sawFlash, "应出现可见的闪光");
                Assert.IsTrue(sawDarkAfterFlash, "闪光应能熄灭，而不是一直亮着");
                Assert.GreaterOrEqual(glint.FlashCount, 2, "20s 内至少应闪两次（间隔 2~4.6s）");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void 四芒星_各热点相位错开()
        {
            var hostA = new GameObject("GlintHostA", typeof(RectTransform));
            var hostB = new GameObject("GlintHostB", typeof(RectTransform));
            try
            {
                var a = HotspotGlint.Create((RectTransform)hostA.transform);
                var b = HotspotGlint.Create((RectTransform)hostB.transform);
                var timerField = typeof(HotspotGlint).GetField("waitTimer",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsNotNull(timerField);

                var waitA = (float)timerField.GetValue(a);
                var waitB = (float)timerField.GetValue(b);
                Assert.Greater(waitA, 0f);
                Assert.Greater(waitB, 0f);
                Assert.AreNotEqual(waitA, waitB, "不同热点应有确定性错开的初相，避免整屏同时闪");

                // 相位错开仍都遵守节奏：20s 内各自都至少闪一次。
                for (var i = 0; i < 400; i++)
                {
                    a.Tick(0.05f);
                    b.Tick(0.05f);
                }

                Assert.GreaterOrEqual(a.FlashCount, 1);
                Assert.GreaterOrEqual(b.FlashCount, 1);
            }
            finally
            {
                Object.DestroyImmediate(hostA);
                Object.DestroyImmediate(hostB);
            }
        }
    }

    /// <summary>在真实 Mansion.unity 上验证画面层与对峙面板的接线。</summary>
    public sealed class GameplayFixSceneTests
    {
        private const BindingFlags Flags =
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;

        private sealed class MockPointer : IPointerSource
        {
            public Vector2 Pos;
            public Vector2 ScreenPosition { get { return Pos; } }
            public bool LeftDownThisFrame { get { return false; } }
            public bool RightDownThisFrame { get { return false; } }
            public bool EscapeDownThisFrame { get { return false; } }
            public bool DebugLayerDownThisFrame { get { return false; } }
            public bool ForceEndDownThisFrame { get { return false; } }
        }

        [UnitySetUp]
        public IEnumerator LoadMansion()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
        }

        [UnityTest]
        public IEnumerator 进门首屏_按走查规则显示()
        {
            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(screen);

            screen.RenderRoom("central_corridor", -1, "D16");
            Assert.AreEqual(RoomViewArt.Facing.West, screen.CurrentPage.facing, "书房→中央走廊=西视角");
            screen.RenderRoom("central_corridor", -1, "D15");
            Assert.AreEqual(RoomViewArt.Facing.East, screen.CurrentPage.facing, "祠堂→中央走廊=东视角");
            screen.RenderRoom("central_corridor", -1, "D03");
            Assert.AreEqual(RoomViewArt.Facing.North, screen.CurrentPage.facing, "天井→中央走廊=北视角");
            screen.RenderRoom("ancestral_hall", -1, "D15");
            Assert.AreEqual(RoomViewArt.Facing.North, screen.CurrentPage.facing, "任意门进祠堂=北视角");
            screen.RenderRoom("ancestral_hall", -1, "D04");
            Assert.AreEqual(RoomViewArt.Facing.North, screen.CurrentPage.facing, "任意门进祠堂=北视角");
            screen.RenderRoom("study", -1, "D16");
            Assert.AreEqual(RoomViewArt.Facing.North, screen.CurrentPage.facing,
                "中央走廊 D16 → 书房 = 北视角（原先通用算法翻成南，反了）");
            yield break;
        }

        [UnityTest]
        public IEnumerator 互动热点_非门热点挂四芒星_门热点不挂()
        {
            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(screen);

            // 起始卧室页同时含门（D01）与多个非门互动热点，适合验证全量挂载。
            screen.RenderRoom("starting_bedroom", RoomViewArt.Facing.North);
            yield return null;

            var layer = (RectTransform)typeof(ScreenRoomPresenter)
                .GetField("hotspotLayer", Flags).GetValue(screen);
            Assert.IsNotNull(layer);

            var doorCount = 0;
            var propCount = 0;
            foreach (Transform child in layer)
            {
                if (!child.name.StartsWith("Hotspot_", System.StringComparison.Ordinal))
                {
                    continue;
                }

                var glint = child.GetComponentInChildren<HotspotGlint>(true);
                if (child.name == "Hotspot_D01")
                {
                    doorCount++;
                    Assert.IsNull(glint, "「去别处的门」热点不应挂四芒星");
                }
                else
                {
                    propCount++;
                    Assert.IsNotNull(glint, "互动热点 " + child.name + " 中央应有四芒星闪光");
                    Assert.IsFalse(glint.raycastTarget, "闪光不应拦截点击");
                }
            }

            Assert.Greater(doorCount, 0, "起始卧室页应有门热点");
            Assert.Greater(propCount, 0, "起始卧室页应有非门互动热点");
        }

        [UnityTest]
        public IEnumerator 对峙重入_教学后立刻开普通对峙_三只眼睛仍可破坏()
        {
            Canvas.ForceUpdateCanvases();
            var panel = Object.FindAnyObjectByType<StandoffPanel>(FindObjectsInactive.Include);
            var controller = Object.FindAnyObjectByType<StandoffController>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel);
            Assert.IsNotNull(controller);

            var rects = (RectTransform[])typeof(StandoffPanel).GetField("zoneRects", Flags).GetValue(panel);
            Assert.AreEqual(3, rects.Length);

            var mock = new MockPointer();
            typeof(StandoffPanel).GetField("pointer", Flags).SetValue(panel, mock);
            var onBegin = typeof(StandoffPanel).GetMethod("OnBegin", Flags);
            var update = typeof(StandoffPanel).GetMethod("Update", Flags);
            var tick = typeof(StandoffPanel).GetMethod("TickStandoff", Flags);
            Assert.IsNotNull(onBegin);
            Assert.IsNotNull(update);
            Assert.IsNotNull(tick);

            // 关掉 Unity 自动 Update，只手工驱动一次，精确复现「同一帧重开」。
            panel.enabled = false;

            // 第一局：教学（1 区）→ OnBegin 会停用左右两区。
            controller.BeginStandoff("central_corridor", true);
            onBegin.Invoke(panel, null);
            typeof(StandoffPanel).GetField("shownStandoffId", Flags).SetValue(panel, 1);
            Assert.IsFalse(rects[1].gameObject.activeSelf, "教学局应只显示中间一只眼");

            // 同一帧：教学结算、纸灵立刻重开一局普通（3 区）对峙。
            controller.Tick(3.1f, 0);
            controller.BeginStandoff("ancestral_hall", false);

            mock.Pos = RectTransformUtility.WorldToScreenPoint(null, rects[0].position);
            update.Invoke(panel, null); // 面板靠场次序号识别新局，必须重新 OnBegin

            for (var i = 0; i < 3; i++)
            {
                Assert.IsTrue(rects[i].gameObject.activeSelf,
                    "第 " + i + " 只眼睛没有恢复 → 三区永远凑不齐、必定失败");
            }

            // 关掉随机跳脸豁免窗口，保证三区累计不受随机演出干扰。
            typeof(StandoffPanel).GetField("jumpscareAt", Flags).SetValue(panel, -1f);

            // 三区各注视 3.1s，应能正常判胜。
            for (var i = 0; i < 3; i++)
            {
                mock.Pos = RectTransformUtility.WorldToScreenPoint(null, rects[i].position);
                tick.Invoke(panel, new object[] { 3.1f });
            }

            Assert.AreEqual(StandoffOutcome.Win, controller.Outcome,
                "后续三眼纸灵应能被注视击退，而不是必定失败");
            yield break;
        }

        [UnityTest]
        public IEnumerator 两模式下对峙说明不含已删除的纯脑机描述()
        {
            GameModeSettings.Select(GameModeSettings.Mode.Assist);

            Canvas.ForceUpdateCanvases();
            var panel = Object.FindAnyObjectByType<StandoffPanel>(FindObjectsInactive.Include);
            var controller = Object.FindAnyObjectByType<StandoffController>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel);
            Assert.IsNotNull(controller);

            // 关掉自动 Update，只手工触发一次 OnBegin 读取说明文案。
            panel.enabled = false;

            controller.BeginStandoff("central_corridor", false);
            typeof(StandoffPanel).GetMethod("OnBegin", Flags).Invoke(panel, null);

            var messageText = (TMP_Text)typeof(StandoffPanel).GetField("messageText", Flags).GetValue(panel);
            Assert.IsNotNull(messageText, "StandoffPanel 应有 messageText");
            StringAssert.DoesNotContain("纯脑机", messageText.text, "已删除模式的说明不应再出现");
            StringAssert.DoesNotContain("空格锁定", messageText.text, "已删除扫描玩法的说明不应再出现");

            GameModeSettings.Select(GameModeSettings.Mode.Mouse);
            yield break;
        }
    }
}
