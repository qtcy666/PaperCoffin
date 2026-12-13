using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// Phase 7｜T7.1 场景行为验收（5 条：03 / 04 / 05 / 06 / 16）。
    ///
    /// 这一组**真的加载 Mansion.unity**：出生落点、无钥匙被挡、有钥匙放行、封死门永不开、奖励钥匙解锁 D06。
    /// 每个用例都重新加载场景（GameStateManager 在 Awake 里重建 State），用例之间零残留。
    ///
    /// 说明：断言 16 在**状态层**验证「谜题记录 + 奖励入包 + 门放行」，
    /// 面板点击 → 开盖 → 发钥匙的 UI 链路留给 Phase 8 人工走查第 4 步。
    /// </summary>
    public class MansionSceneTests
    {
        private const string MansionSceneName = "Mansion";
        private const string PlayerMarkerName = "PlayerMarker";

        private GameStateManager _state;
        private MansionLayout _layout;

        [UnitySetUp]
        public IEnumerator LoadMansionScene()
        {
            yield return SceneManager.LoadSceneAsync(MansionSceneName, LoadSceneMode.Single);
            yield return null;

            _state = Object.FindAnyObjectByType<GameStateManager>();
            Assert.IsNotNull(_state, "Mansion 场景里找不到 GameStateManager");
            Assert.IsNotNull(_state.Layout, "GameStateManager.layout 未注入 —— 先跑 PaperCoffin/重建宅院场景");
            Assert.IsNotNull(_state.State, "GameStateManager 没有创建 GameState");
            Assert.IsFalse(string.IsNullOrEmpty(_state.State.currentRoomId), "初始所在区域为空");
            _layout = _state.Layout;
        }

        // ── 断言 03：出生点落 EntryPoint_D ────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言03_过门后玩家落在对面区域的EntryPoint_D02()
        {
            var door = RequireDoor("D02");
            EnsureRoom(door.roomA.roomId);
            yield return null;

            var hotspot = RequireHotspot(door.doorId);
            hotspot.Interact();
            yield return null;

            Assert.AreEqual(door.roomB.roomId, _state.State.currentRoomId,
                "过 D02 后应到 " + door.roomB.roomId);

            var view = RequireRoomView(door.roomB.roomId);
            var entry = view.GetEntryPoint(door.doorId);
            Assert.IsNotNull(entry, door.roomB.roomId + " 缺少 EntryPoint_" + door.doorId);

            var marker = GameObject.Find(PlayerMarkerName);
            Assert.IsNotNull(marker, "场景里没有 " + PlayerMarkerName);

            // 玩家是在「黑屏中」才被落位的（RoomPresenter 先淡出 0.25s），所以这里要等，
            // 不能只看一帧 —— 一帧时标记还停在上一个区域的中心。
            var deadline = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < deadline &&
                   Vector3.Distance(marker.transform.position, entry.position) > 0.01f)
            {
                yield return null;
            }

            var distance = Vector3.Distance(marker.transform.position, entry.position);
            Assert.Less(distance, 0.01f,
                "玩家没落在 EntryPoint_" + door.doorId + " 上，偏差 " + distance.ToString("F3"));
        }

        // ── 断言 04：无钥匙拒 D06 ─────────────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言04_无中堂钥匙时D06拒绝通行()
        {
            var door = RequireDoor("D06");
            Assert.AreEqual(LockKind.Key, door.lockKind, "D06 必须是钥匙锁");

            EnsureRoom(door.roomA.roomId);
            yield return null;

            Assert.IsFalse(_state.HasKey(door.requiredItemId), "刚进场景不该已经有 " + door.requiredItemId);

            var hotspot = RequireHotspot(door.doorId);
            hotspot.Interact();
            yield return null;

            Assert.AreEqual(door.roomA.roomId, _state.State.currentRoomId, "没钥匙却被放行了");
            Assert.IsFalse(_state.IsDoorOpen(door.doorId), "被拒绝时不该把门标记为已开");
        }

        // ── 断言 05：有钥匙放行 D06 ───────────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言05_拿到中堂钥匙后D06放行()
        {
            var door = RequireDoor("D06");
            EnsureRoom(door.roomA.roomId);
            yield return null;

            Assert.IsTrue(_state.TryAcquire(door.requiredItemId), "拿不到 " + door.requiredItemId);

            RequireHotspot(door.doorId).Interact();
            ConfirmHallIfNeeded();
            yield return null;

            Assert.AreEqual(door.roomB.roomId, _state.State.currentRoomId, "有钥匙却没放行");
            Assert.IsTrue(_state.IsDoorOpen(door.doorId), "通行后门应标记为已开");
        }

        /// <summary>
        /// D06 禁忌之门（MMVP 新增）：点门后弹出开启确认框，这里模拟玩家点「开启」。
        /// 非 confirmOpen 的门不弹框，本方法为空操作，可在任意点门后调用。
        /// </summary>
        private static void ConfirmHallIfNeeded()
        {
            var panel = Object.FindAnyObjectByType<ConfirmPanel>(FindObjectsInactive.Include);
            if (panel == null || !panel.IsOpen)
            {
                return;
            }

            foreach (var button in panel.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                if (button.name == "Confirm")
                {
                    button.onClick.Invoke();
                    return;
                }
            }
        }

        // ── 断言 06：D14 全钥匙仍拒 ───────────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言06_集齐所有钥匙D14仍然封死()
        {
            var door = RequireDoor("D14");
            Assert.AreEqual(LockKind.Sealed, door.lockKind, "D14 必须是封死");

            foreach (var item in _layout.items)
            {
                if (item != null && item.isKey)
                {
                    _state.TryAcquire(item.itemId);
                }
            }

            var side = door.roomA != null && door.roomA.roomId != "gate" ? door.roomA.roomId : door.roomB.roomId;
            EnsureRoom(side);
            yield return null;

            var hotspot = RequireHotspot(door.doorId);
            hotspot.Interact();
            yield return null;

            Assert.AreEqual(side, _state.State.currentRoomId, "D14 是封死的，任何钥匙都不该放行");
            Assert.IsFalse(_state.IsDoorOpen(door.doorId), "封死的门不该被标记为已开");
        }

        // ── 断言 16：解开机关盒 → 钥匙入包 → D06 放行 ─────────────────────────

        [UnityTest]
        public IEnumerator 断言16_解开机关盒得到中堂钥匙并放行D06()
        {
            var puzzle = _layout.puzzles[0];
            Assert.IsNotNull(puzzle, "布局里没有谜题");

            _state.NotifyPuzzleSolved(puzzle.puzzleId);
            Assert.IsTrue(_state.State.IsPuzzleSolved(puzzle.puzzleId), "谜题没被记录为已解");

            Assert.IsTrue(_state.TryAcquire(puzzle.rewardItemId), "机关盒奖励没进背包");
            Assert.IsTrue(_state.HasKey("key_hall"), "拿到奖励后应持有 key_hall");

            var door = RequireDoor("D06");
            EnsureRoom(door.roomA.roomId);
            yield return null;

            RequireHotspot(door.doorId).Interact();
            ConfirmHallIfNeeded();
            yield return null;

            Assert.AreEqual(door.roomB.roomId, _state.State.currentRoomId,
                "解开机关盒拿到钥匙后，D06 仍不放行");
            Assert.IsTrue(_state.IsDoorOpen(door.doorId), "放行后门应标记为已开");
        }

        // ── 断言 23：天井 → 中央走廊（D03）必须可通行 ─────────────────────────

        [UnityTest]
        public IEnumerator 断言23_天井到中央走廊的D03可通行()
        {
            var door = RequireDoor("D03");
            Assert.AreEqual(LockKind.None, door.lockKind,
                "D03 不该上锁 —— 走查要求「天井能进中央走廊」，唯一该锁的是走廊→中堂的 D06");
            Assert.AreEqual("skywell", door.roomA.roomId, "D03 的 roomA 应是天井");
            Assert.AreEqual("central_corridor", door.roomB.roomId, "D03 的 roomB 应是中央走廊");

            EnsureRoom(door.roomA.roomId);
            yield return null;

            RequireHotspot(door.doorId).Interact();
            yield return null;

            Assert.AreEqual(door.roomB.roomId, _state.State.currentRoomId,
                "站在天井点 D03 没有进到中央走廊");
        }

        // ── 断言 24：点书页本体不算「点暗背景」 ──────────────────────────────

        [UnityTest]
        public IEnumerator 断言24_点书页本体不会关闭阅读面板()
        {
            yield return null;

            var panel = Object.FindAnyObjectByType<ReadablePanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "场景里找不到 ReadablePanel");

            var content = panel.Content;
            Assert.IsNotNull(content, "ReadablePanel.content 未接线 —— 「点下一页变关闭」的老 bug 会回来");

            var center = RectTransformUtility.WorldToScreenPoint(null,
                content.TransformPoint(content.rect.center));

            Assert.IsFalse(panel.ClosesOnLeftClickAt(center),
                "点在书页正中被判成「点面板外」，书一翻就关");
        }

        // ── 断言 25：第一人称相机 ─────────────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言25_相机是第一人称且挂在玩家标记下()
        {
            yield return null;

            var marker = GameObject.Find(PlayerMarkerName);
            Assert.IsNotNull(marker, "场景里没有 " + PlayerMarkerName);

            var camera = Camera.main;
            Assert.IsNotNull(camera, "场景里没有 MainCamera");
            Assert.IsFalse(camera.orthographic, "视角必须是第一人称透视，不能还是正交俯视");
            Assert.Greater(camera.fieldOfView, 40f, "第一人称视野过窄");
            Assert.AreSame(marker.transform, camera.transform.parent,
                "相机必须挂在 PlayerMarker 下，换房时才跟得过去");
            Assert.AreEqual(1.55f, camera.transform.localPosition.y, 0.01f, "眼高应为 1.55 米");
        }

        // ── 断言 26：全 14 门 × 两侧，热区摆好且第一人称能点中 ─────────────────

        [UnityTest]
        public IEnumerator 断言26_每扇门两侧热区都在且能被第一人称射线命中()
        {
            yield return null;

            var hotspots = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);
            Assert.AreEqual(_layout.doors.Length * 2, hotspots.Length,
                "门热区数量应等于门数 × 2（每扇门两侧各一个）");

            foreach (var door in _layout.doors)
            {
                var sides = new List<string>();

                foreach (var hotspot in hotspots)
                {
                    if (hotspot == null || hotspot.InteractionId != door.doorId)
                    {
                        continue;
                    }

                    var view = hotspot.GetComponentInParent<RoomView>(true);
                    Assert.IsNotNull(view, door.doorId + " 的热区不在任何 RoomView 下");
                    sides.Add(view.RoomId);

                    var where = door.doorId + "@" + view.RoomId;
                    var box = hotspot.GetComponent<BoxCollider>();
                    Assert.IsNotNull(box, where + " 没有 3D BoxCollider，第一人称射线打不到");
                    Assert.IsTrue(box.isTrigger, where + " 的碰撞体应是 trigger");
                    Assert.IsNull(hotspot.GetComponent<Collider2D>(), where + " 还留着 2D 碰撞体");

                    var forward = hotspot.transform.forward;
                    var origin = hotspot.transform.position + forward * 2f;

                    // 未激活区域里的碰撞体不参与物理查询，临时点亮这一间再打射线。
                    var roomGo = view.gameObject;
                    var wasActive = roomGo.activeSelf;
                    if (!wasActive)
                    {
                        roomGo.SetActive(true);
                    }

                    var hitDoor = false;
                    try
                    {
                        Physics.SyncTransforms();
                        var hits = Physics.RaycastAll(origin, -forward, 6f, ~0,
                            QueryTriggerInteraction.Collide);

                        foreach (var hit in hits)
                        {
                            if (hit.collider != null &&
                                hit.collider.GetComponentInParent<DoorInteractable>() == hotspot)
                            {
                                hitDoor = true;
                                break;
                            }
                        }
                    }
                    finally
                    {
                        if (!wasActive)
                        {
                            roomGo.SetActive(false);
                        }
                    }

                    Assert.IsTrue(hitDoor, where + " 正面 2 米处的射线打不中门板");
                }

                CollectionAssert.AreEquivalent(
                    new[] { door.roomA.roomId, door.roomB.roomId }, sides,
                    door.doorId + " 两侧热区没有分别落在 " + door.roomA.roomId + " / " + door.roomB.roomId);
            }
        }

        // ── 断言 27：北向门链 主厅 → 南走廊 → 天井 → 中央走廊 → 中堂 ──────────

        [UnityTest]
        public IEnumerator 断言27_北向门链是主厅到南走廊到天井到中央走廊到中堂()
        {
            _state.TryAcquire("key_hall");

            var chain = new[] { "main_hall", "south_corridor", "skywell", "central_corridor", "central_hall" };
            var doors = new[] { "D17", "D02", "D03", "D06" };

            EnsureRoom(chain[0]);
            yield return null;

            for (var i = 0; i < doors.Length; i++)
            {
                RequireHotspot(doors[i]).Interact();
                ConfirmHallIfNeeded();
                yield return null;

                Assert.AreEqual(chain[i + 1], _state.State.currentRoomId,
                    "走 " + doors[i] + " 之后应该在 " + chain[i + 1] + "，实际在 " + _state.State.currentRoomId
                    + " —— 走查报的「天井直达中堂、跳掉中央走廊」就是这里");
            }
        }

        // ── 断言 28：没有 EventSystem，所有 uGUI 按钮都是死图 ─────────────────

        [UnityTest]
        public IEnumerator 断言28_场景里有EventSystem否则按钮全是死图()
        {
            yield return null;

            var eventSystem = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
            Assert.IsNotNull(eventSystem,
                "场景里没有 EventSystem —— 书的翻页、机关盒、结束画面的按钮点了全都没反应");

            var module = eventSystem.GetComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            Assert.IsNotNull(module, "EventSystem 没有输入模块，uGUI 收不到点击");
        }

        // ── 断言 29：结束画面黑幕必须排在文案之前 ─────────────────────────────

        [UnityTest]
        public IEnumerator 断言29_结束画面黑幕排在文案之前()
        {
            yield return null;

            var canvas = GameObject.Find("EndScreenCanvas");
            Assert.IsNotNull(canvas, "场景里找不到 EndScreenCanvas");

            var black = canvas.transform.Find("Black");
            var content = canvas.transform.Find("Content");
            Assert.IsNotNull(black, "结束画面没有黑幕");
            Assert.IsNotNull(content, "结束画面没有文案容器");

            Assert.Less(black.GetSiblingIndex(), content.GetSiblingIndex(),
                "黑幕排在文案之后 —— 淡黑结束时会连文案和按钮一起盖住，F2 之后就只剩一片黑");
        }

        // ── 断言 30：书真的能翻到第 2 页 ─────────────────────────────────────

        [UnityTest]
        public IEnumerator 断言30_书的两页能真的翻过去()
        {
            // MMVP 起场景里有多套读物（纸条 / 册子 / 残书 / 物灵考 / 主卧室书）。
            // 本断言专验「两页书能翻页」，必须按 id 选主卧室那本，不能捡第一个（单页读物翻页即关闭）。
            var allReadables = Object.FindObjectsByType<ReadableInteractable>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            ReadableInteractable readable = null;
            foreach (var candidate in allReadables)
            {
                if (candidate.InteractionId == "book_dressing_room")
                {
                    readable = candidate;
                    break;
                }
            }

            Assert.IsNotNull(readable, "场景里找不到主卧室书（book_dressing_room）的 ReadableInteractable");

            readable.Interact();
            yield return null;

            var panel = Object.FindAnyObjectByType<ReadablePanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "场景里找不到 ReadablePanel");
            Assert.AreEqual(0, panel.PageIndex, "刚打开时应该在书的第 1 页");

            var next = panel.transform.Find("Panel/Next");
            Assert.IsNotNull(next, "书面板里找不到「下一页」按钮");

            var button = next.GetComponent<UnityEngine.UI.Button>();
            Assert.IsNotNull(button, "「下一页」上没有 Button 组件");

            // 监听是 Awake 里 AddListener 挂的（不是 Inspector 上的持久事件），所以这里只看点击结果。
            button.onClick.Invoke();
            yield return null;

            Assert.AreEqual(1, panel.PageIndex, "点了「下一页」页索引没动 —— 按钮是死图");
        }

        // ── 断言 31：F2 之后文案真的淡进来（不是一片黑） ─────────────────────

        [UnityTest]
        public IEnumerator 断言31_按F2走完淡黑之后文案真的出现()
        {
            yield return null;

            _state.SetPhase(Phase.Playing);

            var overlay = Object.FindAnyObjectByType<DebugOverlay>(FindObjectsInactive.Include);
            Assert.IsNotNull(overlay, "场景里找不到 DebugOverlay —— F2 没人接");

            overlay.ForceEndSession();

            var canvas = GameObject.Find("EndScreenCanvas");
            Assert.IsNotNull(canvas, "场景里找不到 EndScreenCanvas");

            var content = canvas.transform.Find("Content");
            Assert.IsNotNull(content, "结束画面没有文案容器");

            var group = content.GetComponent<CanvasGroup>();
            Assert.IsNotNull(group, "结束画面文案容器上没有 CanvasGroup");

            var deadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < deadline && group.alpha < 0.99f)
            {
                yield return null;
            }

            Assert.Greater(group.alpha, 0.9f, "F2 之后文案一直没淡进来 —— 玩家看到的就是一片黑");
            Assert.IsNotEmpty(content.Find("Title").GetComponent<TMPro.TMP_Text>().text,
                "结束画面标题是空的");
        }

        // ── 断言 32：天井北墙并排三门（祠堂 / 中央走廊 / 书房），南墙通南走廊 ────

        [UnityTest]
        public IEnumerator 断言32_天井北墙并排三门_南墙通南走廊()
        {
            var south = RequireDoor("D02");
            Assert.AreEqual("skywell", south.roomA.roomId, "D02 的 roomA 应是天井");
            Assert.AreEqual(0.5f, south.anchorA.x, 0.01f);
            Assert.AreEqual(0f, south.anchorA.y, 0.01f, "往南出的门必须开在天井南墙");
            Assert.AreEqual("south_corridor", south.roomB.roomId, "天井南墙的门应通向新增的南走廊");

            var toHall = RequireDoor("D17");
            Assert.AreEqual("south_corridor", toHall.roomA.roomId, "D17 的 roomA 应是南走廊");
            Assert.AreEqual("main_hall", toHall.roomB.roomId, "D17 的 roomB 应是主厅");
            Assert.AreEqual(0f, toHall.anchorA.y, 0.01f, "D17 要开在南走廊南墙");
            Assert.AreEqual(1f, toHall.anchorB.y, 0.01f, "D17 要开在主厅北墙");
            Assert.AreEqual(2, CountDoors("south_corridor"), "南走廊应正好两扇门：接天井 / 接主厅");

            var northDoors = new[] { "D04", "D03", "D05" };
            var xs = new float[northDoors.Length];
            for (var i = 0; i < northDoors.Length; i++)
            {
                var door = RequireDoor(northDoors[i]);
                Assert.AreEqual("skywell", door.roomA.roomId, northDoors[i] + " 的 roomA 应是天井");
                Assert.AreEqual(1f, door.anchorA.y, 0.01f,
                    northDoors[i] + " 必须开在天井北墙（和回主厅那扇门正对面）");
                xs[i] = door.anchorA.x;
            }

            Assert.Less(xs[0], xs[1], "祠堂门应排在中央走廊门左边");
            Assert.Less(xs[1], xs[2], "书房门应排在中央走廊门右边");
            Assert.AreEqual("ancestral_hall", RequireDoor("D04").roomB.roomId, "D04 应通向祠堂");
            Assert.AreEqual("central_corridor", RequireDoor("D03").roomB.roomId, "D03 应通向中央走廊");
            Assert.AreEqual("study", RequireDoor("D05").roomB.roomId, "D05 应通向书房");

            EnsureRoom("skywell");
            yield return null;

            RequireHotspot("D04").Interact();
            yield return null;
            Assert.AreEqual("ancestral_hall", _state.State.currentRoomId, "点北墙左边的门没有进祠堂");
        }

        // ── 断言 33：书房/祠堂各三门，且镜象已去掉 ────────────────────────────

        [UnityTest]
        public IEnumerator 断言33_书房和祠堂各有三扇门且镜象已去掉()
        {
            yield return null;

            Assert.AreEqual(3, CountDoors("study"), "书房应有三扇门：天井 / 中央走廊 / 东廊·下");
            Assert.AreEqual(3, CountDoors("ancestral_hall"), "祠堂应有三扇门：天井 / 中央走廊 / 西廊·下");

            Assert.IsNotNull(FindDoorBetween("study", "skywell"), "书房缺「通天井」的门");
            Assert.IsNotNull(FindDoorBetween("study", "central_corridor"), "书房缺「通中央走廊」的门");
            Assert.IsNotNull(FindDoorBetween("study", "east_corridor_lower"), "书房缺「通东廊·下」的门");
            Assert.IsNotNull(FindDoorBetween("ancestral_hall", "skywell"), "祠堂缺「通天井」的门");
            Assert.IsNotNull(FindDoorBetween("ancestral_hall", "central_corridor"), "祠堂缺「通中央走廊」的门");
            Assert.IsNotNull(FindDoorBetween("ancestral_hall", "west_corridor_lower"), "祠堂缺「通西廊·下」的门");

            // 镜象：平面 +x=东 → 世界 -x，所以东侧的书房必须在世界 -x。
            var study = RequireRoomView("study").transform;
            var ancestral = RequireRoomView("ancestral_hall").transform;
            Assert.Less(study.position.x, ancestral.position.x,
                "镜象没去掉：东侧的书房在世界 +x，玩家面朝北时会看到它在左手边");

            // 天井北墙三门：祠堂门在视觉左（局部 +x）、书房门在视觉右（局部 -x）、中央走廊门居中。
            var skywell = RequireRoomView("skywell").transform;
            var left = skywell.Find("Door_D04");
            var middle = skywell.Find("Door_D03");
            var right = skywell.Find("Door_D05");
            Assert.IsNotNull(left, "天井里没有 D04 的热区");
            Assert.IsNotNull(middle, "天井里没有 D03 的热区");
            Assert.IsNotNull(right, "天井里没有 D05 的热区");
            Assert.Greater(left.localPosition.x, 0f, "祠堂门应落在视觉左侧");
            Assert.Less(right.localPosition.x, 0f, "书房门应落在视觉右侧");
            Assert.AreEqual(left.localPosition.z, right.localPosition.z, 0.01f, "两扇门必须在同一面墙上");
            Assert.AreEqual(left.localPosition.z, middle.localPosition.z, 0.01f, "中央走廊门也要和它们同墙");
            Assert.Less(Mathf.Abs(middle.localPosition.x), Mathf.Abs(left.localPosition.x),
                "中央走廊门应在正中，两侧是祠堂和书房");
        }

        // ── 断言 34：美术草图定稿的偏心门锚点 ────────────────────────────────

        [UnityTest]
        public IEnumerator 断言34_偏心门锚点符合美术草图定稿()
        {
            yield return null;

            // 侧廊那扇门落在走廊「接近下边缘」，祠堂/书房那端偏南 —— 这两处是草图故意设计的。
            var d07 = RequireDoor("D07");
            Assert.AreEqual(0f, d07.anchorA.x, 0.01f);
            Assert.AreEqual(0.3f, d07.anchorA.y, 0.01f, "祠堂西墙的门应偏南（0.3），不要在正中");
            Assert.AreEqual(1f, d07.anchorB.x, 0.01f);
            Assert.AreEqual(0.12f, d07.anchorB.y, 0.01f, "西廊·下那端的门应落在走廊接近下边缘（0.12）");

            var d09 = RequireDoor("D09");
            Assert.AreEqual(1f, d09.anchorA.x, 0.01f);
            Assert.AreEqual(0.3f, d09.anchorA.y, 0.01f, "书房东墙的门应偏南（0.3）");
            Assert.AreEqual(0f, d09.anchorB.x, 0.01f);
            Assert.AreEqual(0.12f, d09.anchorB.y, 0.01f, "东廊·下那端的门应落在走廊接近下边缘（0.12）");

            // 主卧室：南墙的门偏西（面向加长后的西廊·下），东墙的门偏北（面向北走廊）。
            var d08 = RequireDoor("D08");
            Assert.AreEqual(0.3f, d08.anchorB.x, 0.01f, "主卧室南墙的门应偏西（0.3）");
            Assert.AreEqual(0f, d08.anchorB.y, 0.01f);
            var d11 = RequireDoor("D11");
            Assert.AreEqual(1f, d11.anchorA.x, 0.01f);
            Assert.AreEqual(0.65f, d11.anchorA.y, 0.01f, "主卧室东墙的门应偏北（0.65）");

            // 厨房南墙、祠堂南墙的门偏西；书房南墙居中。
            Assert.AreEqual(0.4f, RequireDoor("D10").anchorB.x, 0.01f, "厨房南墙的门应偏西（0.4）");
            Assert.AreEqual(0.4f, RequireDoor("D04").anchorB.x, 0.01f, "祠堂南墙的门应偏西（0.4）");
            Assert.AreEqual(0.5f, RequireDoor("D05").anchorB.x, 0.01f, "书房南墙的门居中");

            // 加长后的侧廊：与祠堂/书房相连的那端必须落在走廊下半段。
            Assert.AreEqual(20f, _layout.FindRoom("west_corridor_lower").size.y, 0.01f,
                "西廊·下应已加长到 20m，门才可能落在接近下边缘");
            Assert.AreEqual(20f, _layout.FindRoom("east_corridor_lower").size.y, 0.01f,
                "东廊·下应已加长到 20m");
        }

        // ── 断言 35：进门朝向 = 入口墙的对立面 + 斜角（斜向构图）──────────────

        [UnityTest]
        public IEnumerator 断言35_进门朝向是入口墙的对立面加斜角()
        {
            EnsureRoom("main_hall");
            yield return null;

            var look = Object.FindAnyObjectByType<PaperCoffin.Game.World.PlayerLook>();
            Assert.IsNotNull(look, "场景里应该有 PlayerLook");

            // D17 在南走廊那端开在南墙（anchor.y = 0）→ 进门要面朝北（yaw 180），
            // 再加斜角 25° → 基准 205°。
            RequireHotspot("D17").Interact();
            // 换房是协程演出（淡出 0.25s → 搬家定朝向 → 淡入 0.25s），等它走完再看。
            yield return new WaitForSeconds(0.7f);

            Assert.AreEqual("south_corridor", _state.State.currentRoomId, "应该已经进了南走廊");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(205f, look.BaseYaw)), 0.5f,
                "进门基准朝向应是「入口墙的对立面 180° + 斜角 25° = 205°」，实际 " + look.BaseYaw.ToString("F0"));
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(205f, look.Yaw)), 0.5f,
                "进门瞬间朝向应落在基准上，实际 " + look.Yaw.ToString("F0"));
        }

        // ── 断言 36：转头限位 —— 走廊 / 天井放宽，普通房间收窄 ─────────────────

        [UnityTest]
        public IEnumerator 断言36_转头限位走廊放宽房间收窄()
        {
            EnsureRoom("south_corridor");
            yield return null;

            var look = Object.FindAnyObjectByType<PaperCoffin.Game.World.PlayerLook>();
            Assert.IsNotNull(look, "场景里应该有 PlayerLook");

            RequireHotspot("D17").Interact();
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual("main_hall", _state.State.currentRoomId, "应该回到主厅");
            var roomLimit = look.YawLimit;

            // 天井是枢纽，按走廊幅度放宽（wideLookRoomIds）。
            EnsureRoom("skywell");
            yield return null;
            RequireHotspot("D02").Interact();
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual("south_corridor", _state.State.currentRoomId, "应该进入南走廊");
            var corridorLimit = look.YawLimit;

            Assert.AreEqual(15f, roomLimit, 0.01f, "普通房间的转头限位应是 15°");
            Assert.AreEqual(30f, corridorLimit, 0.01f, "走廊 / 天井的转头限位应是 30°");
            Assert.Greater(corridorLimit, roomLimit, "走廊的转头幅度应该比普通房间大");
        }

        // ── 断言 37：多视向切页（替代旧的「下边缘退回热区」）──────────────────

        [UnityTest]
        public IEnumerator 断言37_多视向房间可以切页看到另一面墙的门()
        {
            EnsureRoom("main_hall");
            yield return new WaitForSeconds(0.8f);

            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            Assert.IsNotNull(screen, "场景里应该有 ScreenRoomPresenter");
            Assert.Greater(screen.PageCount, 1, "主厅应该有北 / 南两个视向页");

            var first = CollectHotspotIds();
            Assert.IsTrue(first.Contains("D17") || first.Contains("D14"),
                "主厅第一页应该能看到北墙的走廊门或大门");

            screen.Turn(1);
            yield return new WaitForSeconds(0.35f);

            var second = CollectHotspotIds();
            Assert.IsTrue(second.Contains("D01"), "切到另一页后应该看到回起始卧室的门 D01");
            Assert.IsFalse(ReferenceEquals(first, second), "切页后热点集合没有变化");
        }

        private static HashSet<string> CollectHotspotIds()
        {
            var ids = new HashSet<string>();
            var all = Object.FindObjectsByType<ScreenHotspotButton>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var hotspot in all)
            {
                if (hotspot.Target != null)
                {
                    ids.Add(hotspot.Target.InteractionId);
                }
            }

            return ids;
        }

        // ── 断言 38：美术终稿已接入（7 个区域 / 11 条映射）──────────────────────

        [UnityTest]
        public IEnumerator 断言38_美术终稿已接入且七个区域都能解析出插画()
        {
            yield return null;

            var backdrop = Object.FindAnyObjectByType<PaperCoffin.Game.World.RoomArtBackdrop>();
            Assert.IsNotNull(backdrop, "场景里应该有 RoomArtBackdrop（美术背景层）");

            var library = Resources.FindObjectsOfTypeAll<PaperCoffin.Game.World.SceneArtLibrary>()
                .Where(l => l != null && l.HasAny())
                .OrderByDescending(l => l.Entries.Length)
                .FirstOrDefault();
            Assert.IsNotNull(library, "找不到非空的 SceneArtLibrary —— 先执行 PaperCoffin/Art/Import Scene Art");

            var singleView = new[] { "starting_bedroom", "main_hall", "skywell", "central_hall", "north_corridor", "study", "ancestral_hall" };
            foreach (var roomId in singleView)
            {
                Assert.IsNotNull(library.Resolve(roomId, true, null), roomId + " 没有解析到 _n 插画");
            }

            var dualView = new[] { "main_hall", "skywell", "central_hall", "study", "ancestral_hall" };
            foreach (var roomId in dualView)
            {
                Assert.IsNotNull(library.Resolve(roomId, false, null), roomId + " 没有解析到 _s 插画");
            }

            Assert.IsNotNull(library.Resolve("skywell", true, "blood"), "天井缺 _blood 变体");
            Assert.IsNotNull(library.Resolve("north_corridor", true, "tension"), "走廊缺 _tension 变体");
        }

        private int CountDoors(string roomId)
        {
            var count = 0;
            foreach (var door in _layout.doors)
            {
                if (door.roomA.roomId == roomId || door.roomB.roomId == roomId)
                {
                    count++;
                }
            }

            return count;
        }

        private DoorDefinition FindDoorBetween(string roomAId, string roomBId)
        {
            foreach (var door in _layout.doors)
            {
                var a = door.roomA.roomId;
                var b = door.roomB.roomId;
                if ((a == roomAId && b == roomBId) || (a == roomBId && b == roomAId))
                {
                    return door;
                }
            }

            return null;
        }

        // ── 仲裁 C-8：祠堂墙眼 → 残缺的祖籍（剧情读物 + 3s 锁定 + 跳脸链路）─────

        [UnityTest]
        public IEnumerator 仲裁C8_祠堂墙眼点击后掉出祖籍书并锁定阅读()
        {
            EnsureRoom("ancestral_hall");
            yield return null;

            var eyes = Object.FindObjectsByType<WallEyeInteractable>(FindObjectsInactive.Include);
            Assert.AreEqual(1, eyes.Length, "祠堂墙上应恰有一只可交互的无睛眼眶（Eye_blank）");
            var eye = eyes[0];
            Assert.AreEqual("eye_blank", eye.InteractionId);
            Assert.IsTrue(eye.IsAvailable, "wall_eye_taken 未置位前墙眼应可交互");

            eye.Interact();
            yield return null;

            Assert.IsTrue(_state.HasFlag("wall_eye_taken"), "点击墙眼应置 wall_eye_taken");
            Assert.AreEqual(1, _state.ItemCount("book_ancestral"), "祖籍书应自动入包");
            Assert.IsFalse(eye.IsAvailable, "拾取过一次后墙眼热点应消失");

            var panel = Object.FindAnyObjectByType<ReadablePanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel, "点击墙眼应打开阅读面板");
            Assert.IsTrue(panel.IsOpen, "祖籍书应处于打开状态");
            Assert.Greater(panel.CloseLockSeconds, 0f, "C-8：祖籍书打开后 3 秒内不可合上");

            // 剧情链（3s 读完 + 跳脸 + 收尾）走完后应解除锁定。
            var deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline && panel.CloseLockSeconds > 0f)
            {
                yield return null;
            }

            Assert.AreEqual(0f, panel.CloseLockSeconds, 0.001f, "剧情走完后应解除合上锁定");
            Assert.IsTrue(panel.IsOpen, "剧情走完面板仍开着（等玩家自己合上）");
        }

        // ── 仲裁 C-7 / F-2：闭睛结局 → 大门钥匙 → D14 放行 → 撕开封印出宅 ──────

        [UnityTest]
        public IEnumerator 仲裁C7_闭睛结局拿到大门钥匙后可出大门()
        {
            // 直接走「闭睛」结局结算（撞门分镜协程留给人工走查）。
            var ritualSites = Object.FindObjectsByType<RitualInteractable>(FindObjectsInactive.Include);
            Assert.AreEqual(1, ritualSites.Length, "中堂应恰有一处仪式台");
            ritualSites[0].CompleteRitual("closed");
            Assert.AreEqual(1, _state.ItemCount("key_gate"), "闭睛结局应发放大门钥匙");

            // 大门钥匙在手 → 封死的 D14 放行进大门。
            EnsureRoom("main_hall");
            yield return null;

            RequireHotspot("D14").Interact();
            yield return null;

            Assert.AreEqual("gate", _state.State.currentRoomId, "拿到大门钥匙后 D14 应放行出宅");
            Assert.IsTrue(_state.IsDoorOpen("D14"), "通行后 D14 应标记为已开");

            // 点击红纸封印 → 结局·灰。
            var seals = Object.FindObjectsByType<GateSealInteractable>(FindObjectsInactive.Include);
            Assert.AreEqual(1, seals.Length, "大门上应恰有一处红纸封印");
            Assert.IsTrue(seals[0].IsAvailable, "未撕开前封印应可交互");
            seals[0].Interact();
            yield return null;

            Assert.IsTrue(_state.HasFlag("gate_opened"), "点击封印应置 gate_opened");
            var end = Object.FindAnyObjectByType<EndScreen>(FindObjectsInactive.Include);
            Assert.IsNotNull(end, "撕开封印应弹出结束画面");
            Assert.AreEqual("closed", end.EndingId, "出大门应进闭睛结局（结局·灰）");
        }

        // ── 辅助 ──────────────────────────────────────────────────────────────
        private DoorDefinition RequireDoor(string doorId)
        {
            var door = _layout.FindDoor(doorId);
            Assert.IsNotNull(door, "布局里找不到门 " + doorId);
            return door;
        }

        /// <summary>把玩家直接挪到指定区域（不走门，仅用于把用例摆到正确的一侧）。</summary>
        private void EnsureRoom(string roomId)
        {
            if (_state.State.currentRoomId == roomId)
            {
                return;
            }

            Assert.IsTrue(_state.MoveTo(roomId, string.Empty), "无法把玩家移动到 " + roomId);
        }

        private RoomView RequireRoomView(string roomId)
        {
            var views = Object.FindObjectsByType<RoomView>(FindObjectsInactive.Include);
            foreach (var view in views)
            {
                if (view != null && view.RoomId == roomId)
                {
                    return view;
                }
            }

            Assert.Fail("场景里找不到区域 " + roomId + " 的 RoomView");
            return null;
        }

        /// <summary>找到该门「玩家这一侧」的可用热区。</summary>
        private DoorInteractable RequireHotspot(string doorId)
        {
            var hotspots = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);
            var matched = 0;

            foreach (var hotspot in hotspots)
            {
                if (hotspot == null || hotspot.InteractionId != doorId)
                {
                    continue;
                }

                matched++;
                if (hotspot.IsAvailable)
                {
                    return hotspot;
                }
            }

            Assert.Fail("找不到 " + doorId + " 在「" + _state.State.currentRoomId + "」这一侧的可用热区（同名热区共 " + matched + " 个）");
            return null;
        }

        // ── 断言 38：主厅盒子 → 蜡烛 ×1（C-5 仲裁：原 ×2 调为 ×1，主线物品链）──

        [UnityTest]
        public IEnumerator 断言38_主厅盒子给一支蜡烛()
        {
            var chests = Object.FindObjectsByType<ChestInteractable>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            ChestInteractable main = null;
            for (var i = 0; i < chests.Length; i++)
            {
                if (chests[i] != null && chests[i].InteractionId == "chest_main_hall")
                {
                    main = chests[i];
                    break;
                }
            }

            Assert.IsNotNull(main, "场景里没有 chest_main_hall；主厅盒子没生成");
            Assert.AreEqual("主厅盒子", main.DisplayName);

            _state.AddItem("key_chest", 1);
            var before = _state.ItemCount("candle");
            main.Interact();
            yield return null;

            Assert.AreEqual(before + 1, _state.ItemCount("candle"), "主厅盒子应给蜡烛 ×1（C-5 仲裁）");
        }

        // ── 断言 39：常驻 HUD 显示心气 / 积温心火 / 香火 ─────────────────────

        [UnityTest]
        public IEnumerator 断言39_常驻HUD显示心气积温心火香火()
        {
            yield return null;
            var vitals = Object.FindAnyObjectByType<VitalsHud>();
            Assert.IsNotNull(vitals, "场景里没有 VitalsHud");

            var text = vitals.GetComponent<TMP_Text>();
            Assert.IsNotNull(text, "Vitals 上没有 TMP 文本");
            Assert.IsTrue(text.text.Contains("心气"), "HUD 未显示心气：" + text.text);
            Assert.IsTrue(text.text.Contains("香火"), "HUD 未显示香火：" + text.text);

            // 积温改为 ui_heart_flame 心火图：Filled/Vertical/Bottom，
            // fillAmount = warmth/100，满格全显、每降 1% 裁掉上端 1%、归零全隐。
            var flame = vitals.transform.Find("WarmFlame");
            Assert.IsNotNull(flame, "Vitals 下没有运行时创建的心火 WarmFlame");
            var image = flame.GetComponent<UnityEngine.UI.Image>();
            Assert.IsNotNull(image, "WarmFlame 上没有 Image");
            Assert.AreEqual(UnityEngine.UI.Image.Type.Filled, image.type, "心火应为 Filled 裁切");
            Assert.AreEqual(UnityEngine.UI.Image.FillMethod.Vertical, image.fillMethod, "心火应竖向裁切上端");
            Assert.AreEqual((int)UnityEngine.UI.Image.OriginVertical.Bottom, image.fillOrigin,
                "心火应从底部填充、上端被裁");
            Assert.Greater(image.fillAmount, 0f, "心火素材缺失时应有填充值");
        }

        [UnityTest]
        public IEnumerator 断言42_背包面板显示已持有物品并可打开关闭()
        {
            yield return null;

            var ui = Object.FindAnyObjectByType<UIManager>();
            var panel = Object.FindAnyObjectByType<InventoryPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(ui, "场景里没有 UIManager");
            Assert.IsNotNull(panel, "场景里没有 InventoryPanel");
            Assert.AreEqual(Phase.Playing, _state.CurrentPhase, "背包测试必须在 Playing 阶段");
            Assert.IsFalse(panel.IsOpen, "刚进入场景背包不应默认打开");
            Assert.IsFalse(panel.IsItemVisible("key_bedroom"), "未拾取时不应显示钥匙行");

            Assert.IsTrue(_state.TryAcquire("key_bedroom"), "测试用钥匙拾取失败");
            yield return null;

            ui.OpenInventory();
            yield return null;

            Assert.IsTrue(panel.IsOpen, "背包没有打开");
            Assert.IsTrue(ui.IsModalOpen, "背包打开后 UIManager 应报告模态");
            Assert.IsTrue(panel.IsItemVisible("key_bedroom"), "背包没有显示已持有的钥匙");
            Assert.IsTrue(panel.ItemLabelText("key_bedroom").Contains("卧室开门钥匙"),
                "背包物品行文字不对：" + panel.ItemLabelText("key_bedroom"));
            Assert.IsFalse(panel.EmptyHintVisible, "有物品时不应显示空背包提示");

            panel.SelectItem("key_bedroom");
            Assert.IsTrue(panel.DetailText.Contains("卧室开门钥匙"),
                "背包说明没有显示物品名：" + panel.DetailText);

            ui.CloseAllPanels();
            yield return new WaitForSeconds(0.2f);

            Assert.IsFalse(panel.IsOpen, "CloseAllPanels 没有关闭背包");
            Assert.IsFalse(ui.IsModalOpen, "关闭背包后 UIManager 仍报告模态");
        }
    }
}
