using System.Collections;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 用户反馈 6 项修复（2026-11-13 第三轮）的回归。
    /// 覆盖：机关盒/中堂门流程（#1）、四瞳眼素材对号入座（#2）、
    /// 天平三态素材与物理重量（#3/#6）、底部常驻物品栏（#4）、
    /// 获得物品弹窗（#5）、正确组合后锁定控制（#6）。
    /// </summary>
    public sealed class Feedback6FixTests
    {
        [TearDown]
        public void TearDown()
        {
            GamePauseContext.ResetAll();
            ScaleDragContext.Reset();
        }

        private static IEnumerator LoadMansion()
        {
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.1f);
        }

        private static GameStateManager State()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            Assert.IsNotNull(state, "场景里找不到 GameStateManager");
            return state;
        }

        // ───────────────────── #2 四瞳眼素材 ─────────────────────

        [Test]
        public void 四瞳眼_按EyeKind对号入座()
        {
            Assert.AreEqual("ui_puzzle_eye_slit", PuzzleBoxPanel.EyeArtIdFor(EyeKind.Vertical));
            Assert.AreEqual("ui_puzzle_eye_round", PuzzleBoxPanel.EyeArtIdFor(EyeKind.Round));
            Assert.AreEqual("ui_puzzle_eye_shut", PuzzleBoxPanel.EyeArtIdFor(EyeKind.Closed));
            Assert.AreEqual("ui_puzzle_eye_blank", PuzzleBoxPanel.EyeArtIdFor(EyeKind.Blank));
        }

        [UnityTest]
        public IEnumerator 四瞳眼_运行时确实换成正式素材而非灵眼道具图()
        {
            yield return LoadMansion();

            var panel = Object.FindAnyObjectByType<PuzzleBoxPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "场景里找不到机关盒面板");
            panel.Open(State().Layout.FindPuzzle("organbox_ancestral_hall"));
            yield return null;

            var pieces = typeof(PuzzleBoxPanel)
                .GetField("pieces", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .GetValue(panel) as PuzzleBoxPanel.EyePieceVisual[];
            Assert.IsNotNull(pieces);
            Assert.AreEqual(4, pieces.Length);

            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var piece in pieces)
            {
                var image = piece.eyeShape as Image;
                Assert.IsNotNull(image);
                Assert.IsNotNull(image.sprite, "瞳眼应贴正式素材");
                var expected = PuzzleBoxPanel.EyeArtIdFor(piece.kind);
                StringAssert.StartsWith(expected, image.sprite.name);
                Assert.IsTrue(seen.Add(expected), "四颗瞳眼不能共用一张图");
            }
        }

        // ───────────────────── #1 机关盒 / 中堂门 ─────────────────────

        [UnityTest]
        public IEnumerator 机关盒_接完电话后不再被残留响铃标志卡死()
        {
            yield return LoadMansion();

            var state = State();
            var box = Object.FindAnyObjectByType<PuzzleBoxInteractable>(FindObjectsInactive.Include);
            Assert.IsNotNull(box, "场景里找不到祠堂机关盒交互物");

            // 模拟「已接完电话，但 phone_ringing 标志因回档/异常残留」。
            state.SetFlag("phone_ringing");
            state.SetFlag("phone_answered");

            box.Interact();
            yield return null;

            Assert.IsFalse(state.HasFlag("phone_ringing"), "接听后残留的响铃标志应被清掉");
            var panel = Object.FindAnyObjectByType<PuzzleBoxPanel>(FindObjectsInactive.Include);
            Assert.IsTrue(panel.IsOpen, "接完电话后机关盒必须能打开");
        }

        [UnityTest]
        public IEnumerator 中堂门_没拿到钥匙时任何路径都不能放行()
        {
            yield return LoadMansion();

            var state = State();
            Assert.IsFalse(state.HasKey("key_hall"));
            Assert.IsTrue(state.MoveTo("central_corridor", string.Empty));

            DoorInteractable door = null;
            var all = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);
            foreach (var candidate in all)
            {
                if (candidate != null && candidate.InteractionId == "D06" && candidate.IsAvailable)
                {
                    door = candidate;
                    break;
                }
            }

            Assert.IsNotNull(door, "找不到可用的 D06 交互物");

            door.Interact();
            yield return null;
            Assert.AreEqual("central_corridor", state.State.currentRoomId, "无钥匙不该进中堂");
            Assert.IsFalse(state.IsDoorOpen("D06"), "无钥匙不该把门标记为已开");

            // 即便「确认已看过」标志已置位（跳过确认框直接放行的分支），仍要拦住。
            state.SetFlag("confirm_open_D06");
            door.Interact();
            yield return null;
            Assert.AreEqual("central_corridor", state.State.currentRoomId);
        }

        // ───────────────────── #3 / #6 天平 ─────────────────────

        [Test]
        public void 天平重量_灵眼2其余1()
        {
            Assert.AreEqual(2, ScaleItemWeights.Of("eye_spirit"));
            Assert.AreEqual(1, ScaleItemWeights.Of("key_broken"));
            Assert.AreEqual(1, ScaleItemWeights.Of("book_broken"));
            Assert.AreEqual(1, ScaleItemWeights.Of("candle"));
        }

        [UnityTest]
        public IEnumerator 天平面板_打开时显示正式三态素材()
        {
            yield return LoadMansion();

            var panel = Object.FindAnyObjectByType<ScalePanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "场景里找不到天平面板");
            Assert.IsNotNull(panel.Physics, "运行时应自举物理盘面");

            panel.Open();
            yield return null;

            Assert.AreEqual(ScalePhysicsView.IdleArtId, panel.Physics.CurrentArtId);
            Assert.IsNotNull(panel.Physics.CurrentSprite, "天平应显示 item_scale_* 正式素材");
            StringAssert.StartsWith("item_scale_idle", panel.Physics.CurrentSprite.name);
        }

        [UnityTest]
        public IEnumerator 天平物理_按重量切换左倾右倾与平衡()
        {
            yield return LoadMansion();

            var state = State();
            state.AddItem("eye_spirit", 1);
            state.AddItem("key_broken", 1);
            state.AddItem("book_broken", 1);

            var panel = Object.FindAnyObjectByType<ScalePanel>(FindObjectsInactive.Include);
            var physics = panel.Physics;
            physics.Clear();
            Assert.AreEqual(ScalePhysicsView.Tilt.Balanced, physics.CurrentTilt);

            Assert.IsTrue(physics.Place("eye_spirit", 0), "灵眼应能放到左盘");
            Assert.AreEqual(2, physics.LeftWeight);
            Assert.AreEqual(ScalePhysicsView.Tilt.LeftHeavy, physics.CurrentTilt);
            Assert.AreEqual(ScalePhysicsView.LeftArtId, physics.CurrentArtId);

            Assert.IsTrue(physics.Place("key_broken", 1), "残钥匙应能放到右盘");
            Assert.AreEqual(ScalePhysicsView.Tilt.LeftHeavy, physics.CurrentTilt,
                "灵眼 2 > 残钥匙 1，仍应左倾");

            Assert.IsTrue(physics.Place("book_broken", 0), "重新拖一件应替换左盘物品");
            Assert.AreEqual(1, physics.LeftWeight);
            Assert.AreEqual(1, physics.RightWeight);
            Assert.AreEqual(ScalePhysicsView.Tilt.Balanced, physics.CurrentTilt);
            Assert.AreEqual(ScalePhysicsView.IdleArtId, physics.CurrentArtId);

            physics.TakeBack(1);
            Assert.AreEqual(ScalePhysicsView.Tilt.LeftHeavy, physics.CurrentTilt);

            physics.Clear();
            Assert.AreEqual(ScalePhysicsView.Tilt.Balanced, physics.CurrentTilt);
        }

        [UnityTest]
        public IEnumerator 天平拖拽_只有配方组合能解开()
        {
            yield return LoadMansion();

            var state = State();
            var layout = state.Layout;
            Assert.IsNotNull(layout.FindScaleRecipe("eye_spirit", "key_broken"), "灵眼+残钥匙应能置换");
            Assert.IsNotNull(layout.FindScaleRecipe("key_broken", "eye_spirit"), "配方应无序");
            Assert.IsNull(layout.FindScaleRecipe("key_broken", "book_broken"), "自由组合不等于能解开");
        }

        [UnityTest]
        public IEnumerator 正确组合后_锁定控制直到产物提示出现才释放()
        {
            yield return LoadMansion();

            Assert.IsFalse(GamePauseContext.IsPaused);

            GamePauseContext.HoldForScaleSequence();
            Assert.IsTrue(GamePauseContext.ScaleSequenceHold);
            Assert.IsTrue(GamePauseContext.IsPaused, "batchmode 下演出锁也必须生效");

            var bar = HudItemBar.Active;
            Assert.IsNotNull(bar, "底部物品栏应自举");
            var state = State();
            state.AddItem("key_complete", 1);
            yield return null;
            Assert.IsTrue(HudItemBar.IsItemPopupVisible, "置换产物应弹出获得物品提示");

            GamePauseContext.ReleaseScaleSequence();
            Assert.IsFalse(GamePauseContext.ScaleSequenceHold);
            Assert.IsFalse(GamePauseContext.IsPaused, "产物提示出现后应恢复控制");
        }

        // ───────────────────── #4 / #5 物品栏与弹窗 ─────────────────────

        [UnityTest]
        public IEnumerator 底部物品栏_获得物品后自动出现()
        {
            yield return LoadMansion();

            var bar = HudItemBar.Active;
            Assert.IsNotNull(bar, "UIManager.Awake 应拉起底部常驻物品栏");
            Assert.IsFalse(Contains(bar.VisibleItemIds, "key_hall"));

            State().TryAcquire("key_hall");
            yield return null;

            Assert.IsTrue(Contains(bar.VisibleItemIds, "key_hall"), "获得的物品应出现在下方物品栏");
            Assert.IsTrue(HudItemBar.IsItemPopupVisible, "获得物品应弹出中间卡片");
        }

        [UnityTest]
        public IEnumerator 获得物品弹窗_显示名称介绍与图片()
        {
            yield return LoadMansion();

            var bar = HudItemBar.Active;
            Assert.IsNotNull(bar);
            State().TryAcquire("key_hall");
            yield return null;

            StringAssert.Contains("中堂", bar.PopupTitle, "弹窗应显示物品名称");
            Assert.IsNotEmpty(bar.PopupDescription, "弹窗应显示物品介绍");

            var icon = typeof(HudItemBar)
                .GetField("popupIcon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .GetValue(bar) as Image;
            Assert.IsNotNull(icon);
            Assert.IsNotNull(icon.sprite, "弹窗应显示物品图片");
        }

        [UnityTest]
        public IEnumerator 物品栏格子_有拖拽源()
        {
            yield return LoadMansion();

            State().TryAcquire("key_broken");
            yield return null;

            var sources = Object.FindObjectsByType<ScaleItemDragSource>(FindObjectsInactive.Include);
            var bound = 0;
            foreach (var source in sources)
            {
                if (source != null && source.gameObject.activeInHierarchy && !string.IsNullOrEmpty(source.itemId))
                {
                    bound++;
                }
            }

            Assert.GreaterOrEqual(bound, 1, "可见的物品格应挂上可拖拽源");
        }

        private static bool Contains(string[] ids, string wanted)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                if (string.Equals(ids[i], wanted, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
