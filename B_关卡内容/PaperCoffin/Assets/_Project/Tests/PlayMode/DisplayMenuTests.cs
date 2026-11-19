using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 本轮新增的三块能力的回归：
    /// ① 全屏分辨率策略（纯函数，不依赖真实显示器）；
    /// ② 热点叠图配置（美术改 JSON 即生效 / 可关闭热点）；
    /// ③ 主菜单（新游戏重置状态、继续跨会话读档）。
    /// </summary>
    public sealed class DisplayMenuTests
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";

        private GameObject host;
        private GameStateManager gsm;
        private SaveManager save;
        private MansionLayout layout;

        [SetUp]
        public void SetUp()
        {
            layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "找不到 MansionLayout.asset");
        }

        [TearDown]
        public void TearDown()
        {
            HotspotOverlay.Clear();

            if (save != null && save.HasSave())
            {
                save.DeleteSave();
            }

            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private void CreateHost()
        {
            host = new GameObject("DisplayMenuTestHost");
            host.SetActive(false);

            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            save = host.AddComponent<SaveManager>();
            save.Bind(gsm);
            save.SavePath = Path.Combine(Path.GetTempPath(), "pc_menu_" + Guid.NewGuid().ToString("N") + ".json");

            host.SetActive(true);
        }

        // ───────────────────────────── ① 显示策略 ─────────────────────────────

        [Test]
        public void NativeSize_UsesDisplayPixels_AndFallsBack()
        {
            Assert.AreEqual(new Vector2Int(2560, 1440), DisplayBootstrap.ResolveNativeSize(2560, 1440),
                "全屏应取显示器原生像素");
            Assert.AreEqual(new Vector2Int(1920, 1080), DisplayBootstrap.ResolveNativeSize(0, 0),
                "取不到显示器尺寸时回落 1080p");
        }

        [Test]
        public void NativeSize_RoundsToEvenNumbers()
        {
            var size = DisplayBootstrap.ResolveNativeSize(1367, 769);
            Assert.AreEqual(0, size.x % 2, "宽必须是偶数（部分驱动对奇数尺寸会退回低分辨率）");
            Assert.AreEqual(0, size.y % 2, "高必须是偶数");
            Assert.AreEqual(1366, size.x);
            Assert.AreEqual(768, size.y);
        }

        [Test]
        public void NeedsNativeReapply_DetectsLowResolutionFullscreen()
        {
            Assert.IsTrue(DisplayBootstrap.NeedsNativeReapply(1280, 720, 2560, 1440),
                "1280×720 全屏在 2K 显示器上就是「糊」的根因，必须重建");
            Assert.IsFalse(DisplayBootstrap.NeedsNativeReapply(2560, 1440, 2560, 1440),
                "已经是原生分辨率就不该反复重建交换链");
        }

        [Test]
        public void WindowedSize_Stays16By9_AndFitsDesktop()
        {
            var size = DisplayBootstrap.ResolveWindowedSize(1366, 768);
            Assert.LessOrEqual(size.x, 1366, "窗口不能比桌面宽");
            Assert.LessOrEqual(size.y, 768, "窗口不能比桌面高");
            Assert.AreEqual(16f / 9f, (float)size.x / size.y, 0.01f, "窗口必须保持 16:9");
        }

        // ───────────────────────────── ② 热点叠图 ─────────────────────────────

        private static RoomViewArt.Page BuildPage()
        {
            var page = new RoomViewArt.Page { roomId = "study", facing = 0 };
            page.spots = new[]
            {
                new RoomViewArt.Hotspot { id = "pickup_eye_spirit", kind = "pickup", uv = new Rect(0.4f, 0.8f, 0.08f, 0.1f) },
                new RoomViewArt.Hotspot { id = "D16", kind = "door", uv = new Rect(0.04f, 0.18f, 0.14f, 0.56f) },
                new RoomViewArt.Hotspot { id = "D09", kind = "door", uv = new Rect(0.84f, 0.16f, 0.14f, 0.62f) }
            };
            return page;
        }

        private const string OverlayJson =
            "{\"version\":1,\"spots\":[" +
            "{\"roomId\":\"study\",\"facing\":0,\"id\":\"pickup_eye_spirit\",\"kind\":\"pickup\",\"x\":0.1,\"y\":0.2,\"w\":0.05,\"h\":0.06,\"enabled\":true}," +
            "{\"roomId\":\"study\",\"facing\":0,\"id\":\"D16\",\"kind\":\"door\",\"x\":0.0,\"y\":0.0,\"w\":0.1,\"h\":0.1,\"enabled\":false}]}";

        [Test]
        public void HotspotOverlay_OverridesRect_AndDisablesSpot()
        {
            HotspotOverlay.Reload(OverlayJson);
            var page = BuildPage();
            var result = new List<RoomViewArt.Hotspot>();

            HotspotOverlay.Apply(page, result);

            Assert.AreEqual(2, result.Count, "D16 被 enabled=false 关掉，应只剩两个热点");

            var eye = result.Find(s => s.id == "pickup_eye_spirit");
            Assert.IsNotNull(eye);
            Assert.AreEqual(0.1f, eye.uv.x, 0.0001f, "坐标应被 JSON 覆盖");
            Assert.AreEqual(0.05f, eye.uv.width, 0.0001f);

            var d09 = result.Find(s => s.id == "D09");
            Assert.IsNotNull(d09, "没被覆盖的热点必须保留");
            Assert.AreSame(page.spots[2], d09, "未覆盖的是原对象，不做多余拷贝");
        }

        [Test]
        public void HotspotOverlay_WrongFacing_DoesNotLeak()
        {
            HotspotOverlay.Reload(OverlayJson);
            var page = BuildPage();
            page.facing = 2; // 南页，覆盖表里只有北页

            var result = new List<RoomViewArt.Hotspot>();
            HotspotOverlay.Apply(page, result);

            Assert.AreEqual(3, result.Count, "不同视向的覆盖不能串页");
            Assert.AreEqual(0.4f, result[0].uv.x, 0.0001f, "坐标应保持代码默认值");
        }

        // ───────────────────────────── ③ 主菜单 ─────────────────────────────

        private IntroScreen CreateIntro()
        {
            var go = new GameObject("IntroHost");
            var intro = go.AddComponent<IntroScreen>();

            typeof(IntroScreen).GetField("stateManager", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(intro, gsm);
            typeof(IntroScreen).GetField("saveManager", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(intro, save);
            return intro;
        }

        [Test]
        public void Intro_NewGame_ResetsStateAndDeletesSave()
        {
            CreateHost();
            gsm.AddItem("incense", 2);
            gsm.SetFlag("phone_answered");
            gsm.State.currentRoomId = "ancestral_hall";
            save.Save();
            Assert.IsTrue(save.HasSave());

            var intro = CreateIntro();
            var ok = intro.StartNewGame();

            Assert.IsTrue(ok, "新游戏应成功");
            Assert.IsFalse(save.HasSave(), "新游戏要删掉旧档");
            Assert.AreEqual(0, gsm.ItemCount("incense"), "背包应清空");
            Assert.IsFalse(gsm.HasFlag("phone_answered"), "流程标志应清空");
            Assert.AreEqual(layout.startRoomId, gsm.State.currentRoomId, "应回到起始区域");
            Assert.AreEqual("new", intro.LastAction);
            Assert.IsTrue(intro.IsDismissed, "选完开局方式后主菜单要关掉");

            UnityEngine.Object.DestroyImmediate(intro.gameObject);
        }

        [Test]
        public void Intro_Continue_LoadsSaveFromPreviousSession()
        {            CreateHost();
            gsm.State.currentRoomId = "ancestral_hall";
            gsm.State.lastIncenseRoomId = "ancestral_hall";
            gsm.AddItem("bone_ash", 1);
            save.Save();

            // 模拟「关掉游戏再打开」：同一个存档文件，但 SaveManager 是新实例（runToken 不同）。
            var second = new GameObject("SecondSessionHost");
            second.SetActive(false);
            var gsm2 = second.AddComponent<GameStateManager>();
            typeof(GameStateManager).GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm2, layout);
            var save2 = second.AddComponent<SaveManager>();
            save2.Bind(gsm2);
            save2.SavePath = save.SavePath;
            second.SetActive(true);

            var intro = second.AddComponent<IntroScreen>();
            typeof(IntroScreen).GetField("stateManager", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(intro, gsm2);
            typeof(IntroScreen).GetField("saveManager", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(intro, save2);

            Assert.IsTrue(intro.ContinueGame(), "跨会话的存档应该能继续");
            Assert.AreEqual("ancestral_hall", gsm2.State.currentRoomId, "应恢复存档所在房间");
            Assert.AreEqual(1, gsm2.ItemCount("bone_ash"), "背包应恢复");
            Assert.AreEqual("continue", intro.LastAction);

            save2.DeleteSave();
            UnityEngine.Object.DestroyImmediate(second);
        }

        // ───────────────────────────── ④ 结局演出 ─────────────────────────────

        private static EndScreen CreateEndScreen()
        {
            var go = new GameObject("EndScreenHost", typeof(RectTransform));

            var black = go.AddComponent<UnityEngine.UI.Image>();
            var group = go.AddComponent<CanvasGroup>();

            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(go.transform, false);
            var title = titleGo.AddComponent<TMPro.TextMeshProUGUI>();

            var end = go.AddComponent<EndScreen>();
            typeof(EndScreen).GetField("blackOverlay", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(end, black);
            typeof(EndScreen).GetField("contentGroup", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(end, group);
            typeof(EndScreen).GetField("titleText", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(end, title);
            return end;
        }

        [Test]
        public void EndScreen_PicksTitleByEndingId()
        {
            var circular = CreateEndScreen();
            circular.ShowEnding(default(SessionSummary), "circular");
            Assert.AreEqual("circular", circular.EndingId);
            // F-1（按剧本）：圆睛 = 替身结局——灵还弟弟、灵眼入眶。
            StringAssert.Contains("姐姐", circular.TitleText, "圆睛结局应为替身结局文案（弟弟喊姐姐）");

            var closed = CreateEndScreen();
            closed.ShowEnding(default(SessionSummary), "closed");
            Assert.AreEqual("closed", closed.EndingId);
            StringAssert.Contains("闭睛", closed.TitleText, "闭睛结局应有自己的收束文案");

            UnityEngine.Object.DestroyImmediate(circular.gameObject);
            UnityEngine.Object.DestroyImmediate(closed.gameObject);
        }
    }
}
