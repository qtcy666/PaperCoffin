using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 用户反馈 8 项修复（2026-11-12 第二轮）的回归。
    /// 覆盖：全局静止（#1/#8）、阅读面板布局（#2/#6）、天井热点一致性（#3/#4）、
    /// 书房灵眼可点击（#5）、底部三层文字避让（#7）。
    /// </summary>
    public sealed class Feedback8FixTests
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";

        [TearDown]
        public void TearDown()
        {
            GamePauseContext.Simulated = false;
            HotspotOverlay.Clear();
        }

        private static IEnumerator LoadMansion()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.2f);
        }

        // ───────────────────── #1 / #8 全局静止 ─────────────────────

        [Test]
        public void 全局静止_模拟开关生效且批处理默认放行()
        {
            Assert.IsFalse(GamePauseContext.IsPaused, "batchmode 测试环境不应默认暂停");

            GamePauseContext.Simulated = true;
            Assert.IsTrue(GamePauseContext.IsPaused, "Simulated 应强制进入静止态");

            GamePauseContext.Simulated = false;
            Assert.IsFalse(GamePauseContext.IsPaused);
        }

        [UnityTest]
        public IEnumerator 全局静止_剧情或模态时热点与四芒星整体隐藏()
        {
            yield return LoadMansion();

            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(screen, "场景里找不到 ScreenRoomPresenter");
            Assert.Greater(screen.GetAvailableHotspots().Length, 0, "静止前应能看到可交互热点");

            GamePauseContext.Simulated = true;
            yield return null;
            Assert.AreEqual(0, screen.GetAvailableHotspots().Length,
                "静止时 hotspotLayer 必须整体失活（四芒星是子物体，随之隐藏且不接收射线）");

            GamePauseContext.Simulated = false;
            yield return null;
            Assert.Greater(screen.GetAvailableHotspots().Length, 0, "静止结束后热点应恢复");
        }

        // ───────────────────── #2 / #6 阅读面板 ─────────────────────

        [UnityTest]
        public IEnumerator 阅读面板_正文自动缩放且被书页裁切()
        {
            yield return LoadMansion();

            var panel = Object.FindAnyObjectByType<ReadablePanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "场景里找不到 ReadablePanel");
            Assert.IsNotNull(panel.Content, "ReadablePanel.content 未接线");

            var bodyTransform = panel.Content.Find("Body");
            Assert.IsNotNull(bodyTransform, "书页里找不到 Body 正文");
            var body = bodyTransform.GetComponent<TMP_Text>();
            Assert.IsNotNull(body);

            Assert.IsTrue(body.enableAutoSizing, "长页必须自动缩字号，否则会溢出压住翻页按钮");
            Assert.LessOrEqual(body.fontSizeMax, 30f);
            Assert.GreaterOrEqual(body.fontSizeMin, 10f);
            Assert.IsNotNull(panel.Content.GetComponent<RectMask2D>(),
                "书页应有遮罩兜底，防止极端长页画到面板外");

            // 正文框下边距（相对书页底边）必须高于按钮顶边（按钮 y=30、高 52 → 顶边约 56）。
            Assert.Greater(body.rectTransform.offsetMin.y, 56f,
                "正文框底边压到了「上一页 / 合上 / 下一页」按钮区");
        }

        [Test]
        public void 祖籍书与主厅纸条_长正文数据完整()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "找不到 MansionLayout.asset");

            var ancestral = layout.FindReadable("book_ancestral");
            Assert.IsNotNull(ancestral, "book_ancestral 未注册进 MansionLayout，开书会没有内容");
            Assert.GreaterOrEqual(ancestral.pages.Length, 1);
            Assert.IsTrue(ancestral.pages[0].Contains("沈知微"), "祖籍书应包含残缺名册的关键内容");
            Assert.IsTrue(ancestral.pages[0].Contains("残破"), "祖籍书应包含「名册残破」的残缺提示");

            var note = layout.FindReadable("note_main_hall");
            Assert.IsNotNull(note);
            Assert.GreaterOrEqual(note.pages.Length, 2, "主厅纸条应有第 2 页（香规口诀）");
            Assert.Greater(note.pages[1].Length, 100, "第 2 页是长正文，正是原先溢出的那一页");
        }

        // ───────────────────── #3 / #4 天井热点一致性 ─────────────────────

        [Test]
        public void 天井_两视角都没有香炉_香只在南视角木材堆可拾取()
        {
            HotspotOverlay.ReloadFromDisk();

            Rect uv;
            bool enabled;

            Assert.IsTrue(HotspotOverlay.TryGet("skywell", 0, "incense_burner_skywell", out uv, out enabled));
            Assert.IsFalse(enabled, "天井北视角不该出现香炉");
            Assert.IsTrue(HotspotOverlay.TryGet("skywell", 2, "incense_burner_skywell", out uv, out enabled));
            Assert.IsFalse(enabled, "天井南视角也不该出现香炉（与北视角一致）");

            Assert.IsTrue(HotspotOverlay.TryGet("skywell", 0, "pickup_incense", out uv, out enabled));
            Assert.IsFalse(enabled, "天井北视角地上不该有可拾取的香");
            Assert.IsTrue(HotspotOverlay.TryGet("skywell", 2, "pickup_incense", out uv, out enabled));
            Assert.IsTrue(enabled, "南视角木材堆处应保留唯一的香拾取点");
            Assert.Greater(uv.y, 0.2f, "南视角的香应在木材堆（画面中下部），不是地上");
        }

        [Test]
        public void 书房_两视角灵眼热点都启用且位于中上方()
        {
            HotspotOverlay.ReloadFromDisk();

            for (var facing = 0; facing <= 2; facing += 2)
            {
                Rect uv;
                bool enabled;
                Assert.IsTrue(HotspotOverlay.TryGet("study", facing, "pickup_eye_spirit", out uv, out enabled),
                    "书房 facing=" + facing + " 缺灵眼热点覆盖");
                Assert.IsTrue(enabled, "书房 facing=" + facing + " 的灵眼热点必须可点");
                Assert.Greater(uv.y, 0.7f, "灵眼应在「书房」二字周围的中上方背景眼处");
            }
        }

        // ───────────────────── #5 灵眼真正可点击 ─────────────────────

        [UnityTest]
        public IEnumerator 书房灵眼_射线不被叠加文字遮住且点击可拾取()
        {
            yield return LoadMansion();

            var state = Object.FindAnyObjectByType<GameStateManager>();
            Assert.IsNotNull(state);
            Assert.IsTrue(state.MoveTo("study", string.Empty), "无法移动到书房");
            yield return null;
            yield return new WaitForSecondsRealtime(0.6f); // 等黑场结束 + 热点重建

            ScreenHotspotButton eye = null;
            var all = Object.FindObjectsByType<ScreenHotspotButton>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var hotspot in all)
            {
                if (hotspot.Target != null && hotspot.Target.InteractionId == "pickup_eye_spirit")
                {
                    eye = hotspot;
                    break;
                }
            }

            Assert.IsNotNull(eye, "书房页面上没有生成灵眼热点");
            Assert.IsTrue(eye.gameObject.activeInHierarchy, "灵眼热点应处于激活态");

            // 顶部居中的 orientationText 曾是 640×360、raycastTarget=true，
            // 正好盖住 y=0.8~0.96 的灵眼热点。这里直接从事件系统验证命中顺序。
            var canvas = eye.GetComponentInParent<Canvas>();
            Assert.IsNotNull(canvas);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            Assert.IsNotNull(raycaster);

            var data = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, eye.transform.position)
            };
            var hits = new List<RaycastResult>();
            raycaster.Raycast(data, hits);
            Assert.Greater(hits.Count, 0, "灵眼热点中心没有被任何 UI 命中");
            Assert.AreEqual(eye.gameObject, hits[0].gameObject,
                "灵眼热点被上层 UI 盖住了（运行时叠加文字必须 raycastTarget=false）");

            var before = state.ItemCount("eye_spirit");
            ExecuteEvents.Execute(eye.gameObject, data, ExecuteEvents.pointerClickHandler);
            yield return null;
            Assert.AreEqual(before + 1, state.ItemCount("eye_spirit"), "点击灵眼热点没有把灵眼收进背包");
        }

        [Test]
        public void 运行时叠加文字不吃射线()
        {
            // batchmode 下 GameplayPolish 的叠加层可能因启动时找不到 Canvas 而降级不建，
            // 所以不依赖实例状态，直接反射调它的文字工厂验证产出物的射线设置。
            var method = typeof(GameplayPolish).GetMethod("MakeText",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "找不到 GameplayPolish.MakeText");

            var text = method.Invoke(null, new object[]
            {
                null, "顶部房间提示", 20, TextAlignmentOptions.Center
            }) as TMP_Text;
            Assert.IsNotNull(text, "MakeText 没有产出 TMP_Text");

            try
            {
                Assert.IsFalse(text.raycastTarget,
                    "顶部 640×360 的全宽提示文字必须不拦截点击，否则会盖住书房中上方热点");
            }
            finally
            {
                Object.DestroyImmediate(text.gameObject);
            }
        }

        // ───────────────────── #7 底部三层文字 ─────────────────────

        [Test]
        public void 底部三层文字_顺序为剧情_物品提示_缺物提醒且互不重叠()
        {
            var storyTop = BottomTextLayout.StoryCenterY + BottomTextLayout.StoryHeight * 0.5f;
            var hoverBottom = BottomTextLayout.HoverCenterY - BottomTextLayout.HoverHeight * 0.5f;
            var hoverTop = BottomTextLayout.HoverCenterY + BottomTextLayout.HoverHeight * 0.5f;
            var noticeBottom = BottomTextLayout.NoticeCenterY - BottomTextLayout.NoticeHeight * 0.5f;

            Assert.Less(storyTop, hoverBottom, "剧情文字与物品提示重叠");
            Assert.Less(hoverTop, noticeBottom, "物品提示与缺少物品提醒重叠");
        }
    }
}
