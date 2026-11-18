using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 走查修复回归：Tab/H 面板中文字体、移除边缘转头、书房灵眼、祠堂残书合并、
    /// 骷髅/骨粉与机关盒所需素材、背包阅读按钮与机关盒美术接线。
    /// 骷髅→骨粉的两次点击结算在 PhoneTests 里覆盖。
    /// </summary>
    public sealed class WorkflowFixTests
    {
        private const string LayoutPath = "Assets/_Project/Data/MansionLayout.asset";
        private const string ViewArtPath = "Assets/_Project/Data/RoomViewArt.asset";
        private const string ItemArtPath = "Assets/_Project/Art/ItemArtLibrary.asset";
        private const string FontPath = "Assets/_Project/Art/Fonts/PaperCoffinSC SDF.asset";

        [Test]
        public void 字体_运行时默认字体可渲染中文()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Assert.IsNotNull(asset, "项目中文 TMP 字体资产缺失");
            Assert.IsTrue(asset.HasCharacter('中', false, true), "项目字体资产应能渲染中文");

            var resolved = ChineseFontBootstrap.ChineseFont;
            Assert.IsNotNull(resolved, "运行时应解析出中文字体（项目资产或系统字体兜底）");
            Assert.IsTrue(resolved.HasCharacter('中', false, true));

            Assert.IsNotNull(TMP_Settings.defaultFontAsset);
            Assert.IsTrue(TMP_Settings.defaultFontAsset.HasCharacter('中', false, true),
                "运行时默认字体不能是不含中文的 LiberationSans，否则 Tab/H 面板全是方框");
        }

        [Test]
        public void 边缘转头_字段与功能已移除()
        {
            var field = typeof(ScreenRoomPresenter).GetField("edgePeekThreshold",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNull(field, "edgePeekThreshold 应被删除，避免鼠标扫到画面边缘误触翻页");
        }

        [Test]
        public void 书房_每一页都有可点击的灵眼热点()
        {
            var art = AssetDatabase.LoadAssetAtPath<RoomViewArt>(ViewArtPath);
            Assert.IsNotNull(art);
            var pages = art.PagesFor("study");
            Assert.GreaterOrEqual(pages.Count, 2, "书房应有北/南两页");

            foreach (var page in pages)
            {
                var spot = page.spots.FirstOrDefault(s => s != null && s.id == "pickup_eye_spirit");
                Assert.IsNotNull(spot, "书房 facing=" + page.facing + " 页缺少 pickup_eye_spirit 热点");
                Assert.Greater(spot.uv.width, 0f);
                Assert.Greater(spot.uv.height, 0f);
                Assert.GreaterOrEqual(spot.uv.x, 0f);
                Assert.GreaterOrEqual(spot.uv.y, 0f);
                Assert.LessOrEqual(spot.uv.x + spot.uv.width, 1f);
                Assert.LessOrEqual(spot.uv.y + spot.uv.height, 1f);
            }
        }

        [Test]
        public void 祠堂_两本残书已合并为同一本道具()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutPath);
            Assert.IsNotNull(layout);

            var broken = layout.FindReadable("book_broken_ancestral");
            Assert.IsNotNull(broken, "读物内容要保留，供背包阅读");
            Assert.IsTrue(string.IsNullOrEmpty(broken.hostRoomId), "残书不再作为房间读物单独摆放");

            var room = layout.FindRoom("ancestral_hall");
            Assert.IsNotNull(room);
            Assert.IsFalse(room.propIds.Contains("readable_broken"), "「只读不拿」的那一本应移除");
            Assert.IsTrue(room.propIds.Contains("pickup_book_broken"), "可拾取的那一本应保留");

            Assert.IsNotNull(layout.FindItem("book_broken"), "book_broken 物品要保留");
            Assert.IsNotNull(layout.FindScaleRecipe("eye_spirit", "book_broken"),
                "灵眼 + 残书 → 完整的书，置换链必须保留");

            var art = AssetDatabase.LoadAssetAtPath<RoomViewArt>(ViewArtPath);
            Assert.IsNotNull(art);
            var pages = art.PagesFor("ancestral_hall");
            Assert.GreaterOrEqual(pages.Count, 2, "祠堂应保留多视角页面");

            var pickupCount = 0;
            foreach (var page in pages)
            {
                Assert.IsFalse(page.spots.Any(s => s != null && s.id == "book_broken_ancestral"),
                    "祠堂画面不应再有单独的「只读」书热点");
                pickupCount += page.spots.Count(s => s != null && s.id == "pickup_book_broken");
            }

            // 残书只摆在供桌所在的那一页：其他朝向的页面只有门，硬塞一个按供桌页
            // 实测的 UV 会指向错误位置、造成误触。合并的判据是「全屋仅一个拾取热点」。
            Assert.AreEqual(1, pickupCount, "整间祠堂只保留一个残书拾取热点");
        }

        [Test]
        public void 素材_骷髅骨粉灵眼与木板纹理均已入库()
        {
            var library = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(ItemArtPath);
            Assert.IsNotNull(library);
            foreach (var id in new[] { "item_skull", "item_bone_dust", "item_eye_wet", "ui_puzzle_wood_bg" })
            {
                Assert.IsNotNull(library.Find(id), "缺少素材 " + id);
            }
        }

        [UnityTest]
        public IEnumerator 场景_背包阅读按钮与机关盒美术已接线()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;

            var inventory = Object.FindAnyObjectByType<InventoryPanel>();
            Assert.IsNotNull(inventory, "场景里找不到背包面板");
            Assert.IsFalse(inventory.ReadButtonVisible, "未选中残书时「阅读」按钮应隐藏");
            var readField = typeof(InventoryPanel).GetField("readButton",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(readField, "InventoryPanel 应有 readButton 字段");
            Assert.IsNotNull(readField.GetValue(inventory), "MansionBuilder 应注入阅读按钮");

            var puzzle = Object.FindAnyObjectByType<PuzzleBoxPanel>();
            Assert.IsNotNull(puzzle, "场景里找不到机关盒面板");
            var pieces = typeof(PuzzleBoxPanel)
                .GetField("pieces", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(puzzle) as PuzzleBoxPanel.EyePieceVisual[];
            Assert.IsNotNull(pieces);
            Assert.AreEqual(4, pieces.Length, "机关盒应有四颗瞳眼");
            // 用户反馈 #2：旧实现四颗瞳眼一律复用 item_eye_wet（灵眼道具图），
            // 属于「上错素材」。正式交付是四张 ui_puzzle_eye_*，按 EyeKind 对号入座。
            var usedArtIds = new System.Collections.Generic.HashSet<string>();
            foreach (var piece in pieces)
            {
                var image = piece.eyeShape as Image;
                Assert.IsNotNull(image, "瞳眼图形缺失");
                Assert.IsNotNull(image.sprite, "瞳眼应换成正式眼睛素材，不是程序绘制的圆块");
                var expected = PuzzleBoxPanel.EyeArtIdFor(piece.kind);
                StringAssert.StartsWith(expected, image.sprite.name,
                    "瞳眼素材必须与 EyeKind 对号入座（无瞳/圆瞳/闭瞳/竖瞳）");
                Assert.IsTrue(usedArtIds.Add(expected), "四颗瞳眼不能复用同一张素材");
                Assert.IsNull(piece.pupilShape, "程序绘制的瞳孔色块不应再盖住正式眼睛素材");
            }

            var panelRect = typeof(PuzzleBoxPanel)
                .GetField("panelRect", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(puzzle) as RectTransform;
            Assert.IsNotNull(panelRect);
            var background = panelRect.GetComponent<Image>();
            Assert.IsNotNull(background.sprite, "机关盒背景应换成破旧木板纹理");
            StringAssert.StartsWith("ui_puzzle_wood_bg", background.sprite.name);
        }
    }
}
