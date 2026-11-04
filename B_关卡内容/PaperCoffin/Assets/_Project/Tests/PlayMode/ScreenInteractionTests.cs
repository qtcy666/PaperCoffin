using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 屏幕热点的真实点击链路：用 uGUI 事件系统把点击发给热点 GameObject，
    /// 验证「点画面上的东西 → 拾取入包 / 开门换房间」。
    /// 这条链路是之前缺失的：旧测试直接调 Interact()，绕过了命中与 UI 层。
    /// </summary>
    public class ScreenInteractionTests
    {
        private GameStateManager state;
        private ScreenRoomPresenter screen;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.2f);

            state = Object.FindAnyObjectByType<GameStateManager>();
            screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(state);
            Assert.IsNotNull(screen);
        }

        private ScreenHotspotButton FindHotspot(string id)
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

        private static void Click(ScreenHotspotButton hotspot)
        {
            var data = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(
                    null, hotspot.transform.position)
            };
            ExecuteEvents.Execute(hotspot.gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        [UnityTest]
        public IEnumerator StartingRoom_HotspotsExist_AndPickupWorks()
        {
            var key = FindHotspot("pickup_key_broken");
            Assert.IsNotNull(key, "起始卧室页面上没有「残缺的钥匙」热点");
            Click(key);
            yield return null;
            Assert.AreEqual(1, state.ItemCount("key_broken"), "点击热点后钥匙没有入包");
        }

        [UnityTest]
        public IEnumerator Pickup_ClearsStaleHoverLabel()
        {
            var key = FindHotspot("pickup_key_broken");
            Assert.IsNotNull(key, "起始卧室页面上没有「残缺的钥匙」热点");

            screen.ShowHover("旧的悬停文字");
            Click(key);
            yield return null;

            Assert.AreEqual(string.Empty, screen.HoverText,
                "拾取后底部仍残留悬停文字，旧热点隐藏时 OnPointerExit 不会触发");
        }

        [UnityTest]
        public IEnumerator ReadableHotspot_OpensBookPanel()
        {
            var booklet = FindHotspot("booklet_scale");
            Assert.IsNotNull(booklet, "起始卧室页面上没有口诀册热点");
            Click(booklet);
            yield return null;

            var panel = Object.FindAnyObjectByType<ReadablePanel>();
            Assert.IsNotNull(panel);
            Assert.IsTrue(panel.IsOpen, "点击口诀册没有打开阅读面板");

            var ui = Object.FindAnyObjectByType<UIManager>();
            ui.CloseAllPanels();
            yield return null;
        }

        [UnityTest]
        public IEnumerator LockedDoor_WithKey_ChangesRoom()
        {
            // 直接把卧室钥匙给到背包，验证「点门 → 换房间」的完整链路。
            state.TryAcquire("key_bedroom");
            yield return null;

            var door = FindHotspot("D01");
            Assert.IsNotNull(door, "起始卧室页面上没有 D01 热点");
            Click(door);

            var deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline && state.State.currentRoomId != "main_hall")
            {
                yield return null;
            }

            Assert.AreEqual("main_hall", state.State.currentRoomId, "点击 D01 后没有进入主厅");
            Assert.IsTrue(state.IsDoorOpen("D01"), "通行后 D01 应标记为已开");
        }

        [UnityTest]
        public IEnumerator EveryRoom_HasBackgroundAndAllInteractablesHaveHotspots()
        {
            var problems = new List<string>();
            var roomIds = new List<string>();
            for (var i = 0; i < state.Layout.rooms.Length; i++)
            {
                var room = state.Layout.rooms[i];
                if (room != null && !string.IsNullOrEmpty(room.roomId))
                {
                    roomIds.Add(room.roomId);
                }
            }

            foreach (var roomId in roomIds)
            {
                // 直接驱动画面层：这条用例只验证「每个房间都有背景 + 热点」，
                // 事件链路已由前面三条真实点击用例覆盖；快速连发 RoomChanged
                // 会和 RoomPresenter 的 0.25s 黑场过渡互相打断，造成假失败。
                screen.RenderRoom(roomId, -1);
                yield return null;

                if (screen.CurrentRoomId != roomId)
                {
                    problems.Add(roomId + ":未渲染（cur=" + screen.CurrentRoomId + "）");
                    continue;
                }

                var page = screen.CurrentPage;
                if (page == null || page.sprite == null)
                {
                    problems.Add(roomId + ":没有背景图");
                    continue;
                }

                if (page.spots.Length == 0)
                {
                    problems.Add(roomId + ":页面没有任何热点");
                }
            }

            Assert.AreEqual(0, problems.Count, string.Join("\n", problems.ToArray()));
        }
    }
}
