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
    /// 屏幕画面层的回归防线（原 3D 插画层测试的替代）。
    ///
    /// 曾经的坑：插画被墙裁掉、纯色渲染、下边缘热区挡住画面。
    /// 现在的架构是「全屏 16:9 插画 + 屏幕 UV 热点」，这里断言：
    /// 画面尺寸有效、用对了图、门热点在画面上、点得到、图不是纯色。
    /// </summary>
    public class ArtBackdropTests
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

        private static void Click(ScreenHotspotButton hotspot)
        {
            var data = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, hotspot.transform.position)
            };
            ExecuteEvents.Execute(hotspot.gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        // ── 断言 39：画面容器的几何关系 ───────────────────────────────────

        [UnityTest]
        public IEnumerator 断言39_屏幕画面铺满且使用当前房间的插画()
        {
            yield return null;

            var screen = RequireScreen();
            var page = screen.CurrentPage;
            Assert.IsNotNull(page, "当前房间没有画面页");
            Assert.IsNotNull(page.sprite, "当前房间没有背景图");

            var image = screen.Background;
            Assert.IsNotNull(image, "画面层没有 Image");
            Assert.IsNotNull(image.sprite, "背景 Image 没有 sprite");
            Assert.AreEqual(page.sprite, image.sprite, "背景图与当前页不一致");

            var rt = image.rectTransform;
            Assert.Greater(rt.rect.width, 100f, "画面宽度接近 0");
            Assert.Greater(rt.rect.height, 100f, "画面高度接近 0");

            var fitter = rt.parent.GetComponent<AspectRatioFitter>();
            Assert.IsNotNull(fitter, "画面容器缺少 AspectRatioFitter，非 16:9 屏幕会变形或裁切");
            Assert.AreEqual(16f / 9f, fitter.aspectRatio, 0.01f);

            // 画面必须完整落在显示区内（FitInParent），不能裁掉边缘。
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            for (var i = 0; i < corners.Length; i++)
            {
                var sp = RectTransformUtility.WorldToScreenPoint(null, corners[i]);
                Assert.GreaterOrEqual(sp.x, -2f, "画面左边超出屏幕");
                Assert.LessOrEqual(sp.x, Screen.width + 2f, "画面右边超出屏幕");
                Assert.GreaterOrEqual(sp.y, -2f, "画面下边超出屏幕");
                Assert.LessOrEqual(sp.y, Screen.height + 2f, "画面上边超出屏幕");
            }
        }

        // ── 断言 40：出生房间真的能走出去 ─────────────────────────────────

        [UnityTest]
        public IEnumerator 断言40_出生房间点门能离开()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            Assert.IsNotNull(state);
            state.TryAcquire("key_bedroom");
            yield return null;

            var door = FindHotspot("D01");
            Assert.IsNotNull(door, "起始卧室画面上没有 D01 热点 —— 玩家会被关在屋里");
            Click(door);

            var deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline && state.State.currentRoomId != "main_hall")
            {
                yield return null;
            }

            Assert.AreEqual("main_hall", state.State.currentRoomId, "点击 D01 没有离开起始卧室");
        }

        // ── 断言 41：抓一帧图，确认不是纯色 ───────────────────────────────

        [UnityTest]
        public IEnumerator 断言41_插画不是纯色()
        {
            yield return null;

            var screen = RequireScreen();
            var page = screen.CurrentPage;
            Assert.IsNotNull(page);
            Assert.IsNotNull(page.sprite);

            var texture = page.sprite.texture;
            Assert.IsNotNull(texture);

            const int W = 96, H = 54;
            var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(texture, rt);

            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = old;

            var distinct = new HashSet<int>();
            for (var y = 0; y < H; y += 3)
            {
                for (var x = 0; x < W; x += 3)
                {
                    var c = tex.GetPixel(x, y);
                    distinct.Add(((int)(c.r * 31) << 10) | ((int)(c.g * 31) << 5) | (int)(c.b * 31));
                }
            }

            var center = tex.GetPixel(W / 2, H / 2);
            Object.DestroyImmediate(tex);
            RenderTexture.ReleaseTemporary(rt);

            Assert.Greater(distinct.Count, 8,
                "画面只有 " + distinct.Count + " 种颜色，插画没有真正加载（中心色 " + center + "）");
        }
    }
}
