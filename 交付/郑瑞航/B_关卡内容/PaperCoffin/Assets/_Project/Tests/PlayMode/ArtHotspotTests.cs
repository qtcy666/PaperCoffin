using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 门位对位的回归防线（屏幕空间版）。
    ///
    /// 旧版是 3D 碰撞体 + ArtHotspotBinder；现在门位直接写进 RoomViewArt 的 UV，
    /// 这里断言「画面上有这扇门的热点、热点中心真的能点到自己、3D 占位已退场」。
    /// </summary>
    public class ArtHotspotTests
    {
        [UnitySetUp]
        public IEnumerator LoadMansion()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.2f);
        }

        private static ScreenRoomPresenter RequireScreen()
        {
            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(screen, "场景里没有 ScreenRoomPresenter");
            return screen;
        }

        private static ScreenHotspotButton FindHotspot(string id)
        {
            var all = Object.FindObjectsByType<ScreenHotspotButton>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var hotspot in all)
            {
                if (hotspot.Target != null && hotspot.Target.InteractionId == id)
                {
                    return hotspot;
                }
            }

            return null;
        }

        [UnityTest]
        public IEnumerator 断言45_起始卧室的页面与门热点就位()
        {
            yield return null;

            var screen = RequireScreen();
            Assert.AreEqual("starting_bedroom", screen.CurrentRoomId, "开局应在起始卧室");

            var page = screen.CurrentPage;
            Assert.IsNotNull(page, "起始卧室没有画面页");
            Assert.IsNotNull(page.sprite, "起始卧室没有背景图");

            var door = FindHotspot("D01");
            Assert.IsNotNull(door, "起始卧室画面上没有 D01 热点");
        }

        [UnityTest]
        public IEnumerator 断言46_从门热点中心反查能命中自己()
        {
            yield return null;

            var door = FindHotspot("D01");
            Assert.IsNotNull(door);

            var rt = (RectTransform)door.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var center = (corners[0] + corners[2]) * 0.5f;
            var sp = RectTransformUtility.WorldToScreenPoint(null, center);

            var data = new PointerEventData(EventSystem.current) { position = sp };
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, results);

            Assert.Greater(results.Count, 0, "门热点中心没有命中任何 UI");
            Assert.AreEqual(door.gameObject, results[0].gameObject,
                "门热点中心被别的 UI 挡住（最上层是 " + results[0].gameObject.name + "）");
        }

        [UnityTest]
        public IEnumerator 断言47_3D占位退场且热点UV合法()
        {
            yield return null;

            // 3D 房间外壳 / 门板 / 占位色块全部关闭渲染，画面只由屏幕插画层承担。
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var visible = 0;
            foreach (var renderer in renderers)
            {
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                {
                    visible++;
                }
            }

            Assert.AreEqual(0, visible, "还有 " + visible + " 个 3D Renderer 在渲染，会压住插画");

            var screen = RequireScreen();
            var page = screen.CurrentPage;
            Assert.IsNotNull(page);

            foreach (var spot in page.spots)
            {
                Assert.GreaterOrEqual(spot.uv.x, 0f, spot.id + " 的 UV 越界");
                Assert.GreaterOrEqual(spot.uv.y, 0f, spot.id + " 的 UV 越界");
                Assert.LessOrEqual(spot.uv.x + spot.uv.width, 1.001f, spot.id + " 的 UV 越界");
                Assert.LessOrEqual(spot.uv.y + spot.uv.height, 1.001f, spot.id + " 的 UV 越界");
                Assert.Greater(spot.uv.width, 0f, spot.id + " 热点宽度为 0");
                Assert.Greater(spot.uv.height, 0f, spot.id + " 热点高度为 0");
            }
        }

        [UnityTest]
        public IEnumerator 断言48_自校准覆盖层保存加载往返()
        {
            var rect = new Rect(0.10f, 0.20f, 0.30f, 0.40f);
            SceneHotspots.SetOverride("main_hall", true, "D17", rect);

            SceneHotspots.Entry e;
            Assert.IsTrue(SceneHotspots.TryGetEffective("main_hall", true, "D17", out e),
                "设置 override 后 TryGetEffective 应命中");
            Assert.AreEqual(0.10f, e.Uv.x, 0.001f);
            Assert.AreEqual(0.40f, e.Uv.height, 0.001f);

            var json = SceneHotspots.SerializeOverrides();
            Assert.IsFalse(string.IsNullOrEmpty(json), "序列化结果不应为空");

            SceneHotspots.ClearOverride("main_hall", true, "D17");
            Rect uv;
            Assert.IsFalse(SceneHotspots.TryGetOverride("main_hall", true, "D17", out uv),
                "清除后 override 应消失");

            SceneHotspots.LoadOverrides(json);
            Assert.IsTrue(SceneHotspots.TryGetEffective("main_hall", true, "D17", out e),
                "加载 JSON 后应恢复 override");
            Assert.AreEqual(0.30f, e.Uv.width, 0.001f);

            SceneHotspots.ClearOverride("main_hall", true, "D17");
            yield return null;
        }

        /// <summary>
        /// 每个房间都必须有一页画着「进这个房间可能走过的那扇门」。
        /// 这是「进书房/走廊/祠堂后出不去」那次事故的回归防线：
        /// 进门首屏现在显示前方（来路门在身后），但切视向时必须能转回去看到来路。
        /// </summary>
        [Test]
        public void 每扇门在两端房间都有对应的画面页()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            var screen = RequireScreen();
            Assert.IsNotNull(state, "场景里没有 GameStateManager");
            Assert.IsNotNull(state.Layout, "GameStateManager 没有 MansionLayout");

            var missing = new List<string>();
            foreach (var door in state.Layout.doors)
            {
                if (door == null)
                {
                    continue;
                }

                CheckRoomHasDoor(screen, door.roomA != null ? door.roomA.roomId : null, door.doorId, missing);
                CheckRoomHasDoor(screen, door.roomB != null ? door.roomB.roomId : null, door.doorId, missing);
            }

            Assert.AreEqual(0, missing.Count,
                "这些房间进门时首屏找不到来路门（玩家会卡死）：\n" + string.Join("\n", missing));
        }

        private static void CheckRoomHasDoor(
            ScreenRoomPresenter screen, string roomId, string doorId, List<string> missing)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return;
            }

            screen.RenderRoom(roomId, -1);
            var count = screen.PageCount;
            if (count == 0)
            {
                missing.Add(roomId + " 没有画面页");
                return;
            }

            // 来路门不再保证在首屏（首屏朝屋里看），但必须在某一页上，
            // 玩家转身（← →）才能原路返回。
            for (var i = 0; i < count; i++)
            {
                if (PageHasSpot(screen.CurrentPage, doorId))
                {
                    return;
                }

                screen.Turn(1);
            }

            missing.Add(roomId + " 缺门 " + doorId);
        }

        private static bool PageHasSpot(RoomViewArt.Page page, string spotId)
        {
            if (page == null || page.spots == null)
            {
                return false;
            }

            for (var i = 0; i < page.spots.Length; i++)
            {
                var spot = page.spots[i];
                if (spot != null && string.Equals(spot.id, spotId, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 进门首屏必须朝屋里看：能切视向的房间，首屏不能停在画着来路门的那一页。
        /// 单页房间（起始卧室）没有别的方位可看，允许看来路门。
        /// </summary>
        [Test]
        public void 进门首屏朝屋里看而不是回头看门()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            var screen = RequireScreen();
            Assert.IsNotNull(state, "场景里没有 GameStateManager");
            Assert.IsNotNull(state.Layout, "GameStateManager 没有 MansionLayout");

            var problems = new List<string>();
            foreach (var door in state.Layout.doors)
            {
                if (door == null)
                {
                    continue;
                }

                CheckForwardFirst(screen, door.roomA != null ? door.roomA.roomId : null, door.doorId, problems);
                CheckForwardFirst(screen, door.roomB != null ? door.roomB.roomId : null, door.doorId, problems);
            }

            Assert.AreEqual(0, problems.Count,
                "这些房间进门首屏仍在回头看门：\n" + string.Join("\n", problems.ToArray()));
        }

        private static void CheckForwardFirst(
            ScreenRoomPresenter screen, string roomId, string doorId, List<string> problems)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return;
            }

            // 先数这扇门出现在几页上。只在一页出现的门（入口墙正门）才要求首屏避开它；
            // 侧墙门在南北两张插画里都画得到，任何视向都会看到，不能算「回头看门」。
            screen.RenderRoom(roomId, -1);
            var count = screen.PageCount;
            if (count <= 1)
            {
                return;
            }

            var pagesWithDoor = 0;
            for (var i = 0; i < count; i++)
            {
                if (PageHasSpot(screen.CurrentPage, doorId))
                {
                    pagesWithDoor++;
                }

                screen.Turn(1);
            }

            if (pagesWithDoor != 1)
            {
                return;
            }

            screen.RenderRoom(roomId, -1, doorId);
            if (PageHasSpot(screen.CurrentPage, doorId))
            {
                problems.Add(roomId + " 首屏是来路门 " + doorId + " 所在的页");
            }
        }
    }
}
