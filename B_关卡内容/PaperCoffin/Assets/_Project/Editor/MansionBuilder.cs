using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PaperCoffin.EEG;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// T6.1｜府邸骨架的幂等场景生成器。
    ///
    /// 设计口径（来自 spec §5）：
    /// ① **一切从数据来**：房间/门/道具/谜题的位置与归属全部读 <c>MansionLayout</c>，
    ///    这个脚本不硬编码任何一条拓扑关系——数据改了，重跑即可；
    /// ② **幂等**：生成物统一挂在名为 <c>###GEN###</c> 的根下，重建时**只删这一根**，
    ///    场景里任何人工对象都会被保留；
    /// ③ **零人工拖拽**：所有 <c>[SerializeField]</c> 引用都由本脚本用
    ///    <see cref="SerializedObject"/> 写入，一次 batchmode 就能得到可玩场景。
    ///
    /// 为什么不用 <c>FindObjectOfType</c> 串起来：铁律禁止。这里的连线是**编辑器期**的
    /// 序列化赋值，运行时读的是已保存的引用，与运行时查找是两件事。
    ///
    /// 与计划书的偏离（已记录）：入口返回 <c>void</c> 而非 <c>int</c>，
    /// 与既有的 <c>MansionDataSeeder.Run()</c> / <c>PlaceholderArtFactory.Run()</c> 保持一致；
    /// 判定成败靠报告文件首行的 <c>MANSIONBUILD_RESULT=OK|FAIL</c>。
    /// </summary>
    public static class MansionBuilder
    {
        // ───────────────────────────── 路径 ─────────────────────────────

        private const string SceneRoot = "Assets/_Project/Scenes";
        private const string MansionScenePath = SceneRoot + "/Mansion.unity";
        private const string CalibrationScenePath = SceneRoot + "/Calibration.unity";
        private const string CorridorScenePath = SceneRoot + "/Corridor.unity";
        private const string LayoutAssetPath = "Assets/_Project/Data/MansionLayout.asset";
        private const string FontAssetPath = "Assets/_Project/Art/Fonts/PaperCoffinSC SDF.asset";
        private static readonly string ResultPath =
            Path.Combine(Application.dataPath, "../.reports/build_mansion_result.txt");

        // ───────────────────────────── 命名约定 ─────────────────────────────

        private const string GenRootName = "###GEN###";
        private const string ManagersName = "[Managers]";
        private const string WorldName = "World";
        private const string RoomsName = "Rooms";
        private const string HintAnchorName = "HintAnchor";
        private const string EegName = "EEG";
        private const string WebSocketSourceName = "StressSource_WebSocket";
        private const string PlayerMarkerName = "PlayerMarker";

        private const string BackHotspotName = "BackHotspot";
        private const string HintLabelName = "HintLabel";
        private const string ArtBackdropName = "ArtBackdrop";
        private const string SceneArtLibraryPath = "Assets/_Project/Art/SceneArt/SceneArtLibrary.asset";
        private const string ItemArtLibraryPath = "Assets/_Project/Art/ItemArtLibrary.asset";
        private const string HudCanvasName = "HudCanvas";
        private const string EndCanvasName = "EndScreenCanvas";
        private const string EntryPointPrefix = "EntryPoint_";
        private const string RoomRootPrefix = "Room_";
        private const string DoorRootPrefix = "Door_";
        private const string PickupRootPrefix = "Pickup_";

        // ───────────────────────────── 排序层 ─────────────────────────────

        private const int OrderBackground = -100;
        private const int OrderProp = 5;
        private const int OrderLabel = 60;

        /// <summary>美术插画背景：压在所有房间内容之下。</summary>
        private const int OrderArtBackdrop = -1000;

        // ───────────────────────────── 几何常量 ─────────────────────────────

        /// <summary>入口点从墙面向房中心内缩的距离（世界单位）。</summary>
        private const float EntryInsetUnits = 1.6f;

        /// <summary>门/拾取物上方提示锚点的高度（相对门板中心）。</summary>
        private const float HintAnchorOffsetY = 1.6f;

        /// <summary>拾取物提示锚点的高度（物件矮，用不着那么高）。</summary>
        private const float ItemHintAnchorOffsetY = 1.2f;

        /// <summary>普通道具标签相对色块顶边的额外抬升（别太大，否则会和门标签在画面上打架）。</summary>
        private const float PropLabelGap = 0.4f;

        /// <summary>区域名标签距墙顶的距离。</summary>
        private const float RoomLabelTopGap = 0.25f;

        /// <summary>区域名标签离左墙的距离（避开北墙正中的门）。</summary>
        private const float RoomLabelSideMargin = 2.2f;

        /// <summary>场景里那个唯一的 EventSystem 的名字。</summary>
        private const string EventSystemName = "EventSystem";

        /// <summary>第一人称垂直视野。太广会露出墙外，太窄转身容易晕。</summary>
        private const float FirstPersonFov = 62f;

        /// <summary>机关盒 4 个格位在面板内的相对坐标（左上/右上/左下/右下）。</summary>
        private const float SlotOffset = 130f;

        /// <summary>瞳眼色块在面板内的直径（像素）。</summary>
        private const float PieceDiameter = 180f;

        private const float EyePieceBoxSize = 200f;

        // ───────────────────────────── 数据里的魔法 propId ─────────────────────────────

        private const string OrganBoxPropId = "organbox";
        private const string ReadablePropId = "readable_book";

        // ───────────────────────────── 位置表 ─────────────────────────────

        /// <summary>
        /// 道具在所属区域内的局部摆放（相对区域中心）。
        /// 表里没有的 propId 会落到水平兜底排布并记进 <c>unhandled_prop_ids</c>。
        /// </summary>
        private static readonly Dictionary<string, Vector2> PropPlacements =
            new Dictionary<string, Vector2>(StringComparer.Ordinal)
            {
                // 后院
                { "dry_well", new Vector2(0f, 0f) },

                // 主厅
                { "corpse", new Vector2(0f, 0.6f) },
                { "incense_burner", new Vector2(-2.4f, -2.6f) },
                { "candle", new Vector2(2.4f, -2.6f) },
                { "note", new Vector2(3.6f, -1.0f) },

                // 大门
                { "red_paper_seal", new Vector2(0f, 0f) },

                // 四处墙上眼睛
                { "eye_vertical", new Vector2(0f, 2.6f) },
                { "eye_round", new Vector2(0f, 2.6f) },
                { "eye_blank", new Vector2(0f, 2.6f) },
                { "eye_closed", new Vector2(0f, 2.6f) },

                // 祠堂机关盒 / 主卧室书 / 起始卧室钥匙
                { "organbox", new Vector2(0f, -1.6f) },
                { "readable_book", new Vector2(-2.8f, -1.6f) },
                { "key_bedroom_pickup", new Vector2(2.6f, -1.6f) },

                // MMVP 读物：主厅纸条 / 卧室口诀册子 / 书房物灵考
                // 祠堂残书已与 pickup_book_broken 合并成同一本（阅读入口移到背包），不再单独摆放。
                { "readable_note", new Vector2(3.6f, -1.0f) },
                { "readable_booklet", new Vector2(-2.8f, -1.6f) },
                { "readable_wuling", new Vector2(-2.6f, -1.6f) },

                // MMVP 玩法道具：天平 / 盒子 / 拾取
                { "scale", new Vector2(0f, -1.6f) },
                { "phone", new Vector2(3f, -1f) },
                { "skull_visual", new Vector2(3f, -2.2f) },
                { "ritual_site", new Vector2(0f, -2.6f) },
                { "chest_bedroom", new Vector2(2.6f, -1.6f) },
                { "chest_main_hall", new Vector2(-3.6f, -1.6f) },
                { "pickup_key_broken", new Vector2(-3.5f, -2.5f) },
                { "pickup_eye_spirit", new Vector2(3.5f, -2.5f) },
                { "pickup_incense2", new Vector2(-3.5f, -2.2f) },
                { "pickup_key_chest", new Vector2(-2.0f, -2.2f) },
                { "pickup_book_broken", new Vector2(3.5f, -2.2f) },
                { "pickup_incense", new Vector2(2.0f, -2.0f) },
                { "pickup_brush", new Vector2(2.5f, -1.6f) },
            };

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

        // ───────────────────────────── 入口 ─────────────────────────────

        [MenuItem("PaperCoffin/重建宅院场景")]
        public static void RebuildMenu()
        {
            Rebuild();
        }

        /// <summary>
        /// 幂等重建 <c>Mansion.unity</c> / <c>Calibration.unity</c> / <c>Corridor.unity</c>，
        /// 并把三者写进 Build Settings。batch 入口：<c>-executeMethod PaperCoffin.Editor.MansionBuilder.Rebuild</c>。
        /// </summary>
        public static void Rebuild()
        {
            var ctx = new BuildContext();

            try
            {
                // 只做「存在性」预检；真正使用的实例必须在各自 OpenScene 之后再取。
                // 原因：EditorSceneManager.OpenScene 会触发一次资源卸载，OpenScene 之前
                // LoadAssetAtPath 拿到的 ScriptableObject 引用在之后会变成「已销毁」（fake null）。
                if (AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutAssetPath) == null)
                {
                    WriteReport(false, ctx, "fail_reason=找不到 MansionLayout：" + LayoutAssetPath + "\n");
                    return;
                }

                if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) == null)
                {
                    WriteReport(false, ctx, "fail_reason=找不到中文字体资产：" + FontAssetPath + "\n");
                    return;
                }

                EnsureFolder(SceneRoot);

                var summary = new StringBuilder();
                BuildMansion(ctx, summary);
                BuildCalibration(ctx, summary);
                BuildCorridor(ctx, summary);
                ApplyBuildSettings();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                var ok = ctx.MissingPrefabs.Count == 0
                         && ctx.UnhandledProps.Count == 0
                         && ctx.WireFails.Count == 0
                         && ctx.Mismatches.Count == 0;

                summary.AppendLine("font=" + (string.IsNullOrEmpty(ctx.FontName) ? "?" : ctx.FontName));
                WriteReport(ok, ctx, summary.ToString());

                Debug.Log("[PaperCoffin] 宅院场景重建完成：" + (ok ? "OK" : "FAIL") + "，报告见 " + ResultPath);
            }
            catch (Exception ex)
            {
                ctx.Log.AppendLine("EXCEPTION: " + ex);
                WriteReport(false, ctx, "fail_reason=异常，详见 log\n");
                Debug.LogError("[PaperCoffin] MansionBuilder 异常：" + ex);
            }
        }

        // ───────────────────────────── Mansion.unity ─────────────────────────────

        /// <summary>
        /// 取 MansionLayout。**必须在 OpenScene 之后调用**：打开场景会触发一次资源卸载，
        /// 之前 LoadAssetAtPath 得到的 ScriptableObject 会变成已销毁（fake null）。
        /// </summary>
        private static MansionLayout LoadLayout(BuildContext ctx)
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(LayoutAssetPath);
            if (layout == null)
            {
                ctx.Mismatches.Add("layout=null（" + LayoutAssetPath + "）");
            }

            ctx.Layout = layout;
            return layout;
        }

        /// <summary>取中文字体资产，调用时机同 <see cref="LoadLayout"/>。</summary>
        private static TMP_FontAsset LoadFont(BuildContext ctx)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (font == null)
            {
                ctx.Mismatches.Add("font=null（" + FontAssetPath + "）");
            }

            ctx.Font = font;
            if (font != null)
            {
                ctx.FontName = font.name;
            }

            return font;
        }

        private static void BuildMansion(BuildContext ctx, StringBuilder summary)
        {
            var scene = OpenOrCreateScene(MansionScenePath, ctx);
            ClearGenerated(scene);

            // 场景打开之后再取资产（见 LoadLayout 注释）。
            var layout = LoadLayout(ctx);
            LoadFont(ctx);
            if (layout == null)
            {
                ctx.Mismatches.Add("mansion=aborted（layout 为空）");
                return;
            }

            // 正式道具 / UI 素材库：存在才注入，缺失时不报错（美术未导入时场景依旧可重建）。
            var itemArtLibrary = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(ItemArtLibraryPath);

            var genRoot = new GameObject(GenRootName);
            var gen = genRoot.transform;

            // ① 管理器先建出来（引用后填），这样后面的门/道具能立刻连线。
            var managers = NewChild(gen, ManagersName);
            var stateManager = managers.AddComponent<GameStateManager>();
            var sessionRecorder = managers.AddComponent<SessionRecorder>();
            var sessionLogWriter = managers.AddComponent<SessionLogWriter>();
            var uiManager = managers.AddComponent<UIManager>();
            if (itemArtLibrary != null)
            {
                SetRef(uiManager, "artLibrary", itemArtLibrary, ctx);
            }

            var ambientController = managers.AddComponent<AmbientController>();
            var cursorFeedback = managers.AddComponent<CursorFeedback>();
            var interactionManager = managers.AddComponent<InteractionManager>();
            var roomPresenter = managers.AddComponent<RoomPresenter>();
            var pointerSource = managers.AddComponent<LegacyPointerSource>();
            var debugOverlay = managers.AddComponent<DebugOverlay>();
            ctx.Composure = managers.AddComponent<ComposureManager>();
            ctx.Incense = managers.AddComponent<IncenseManager>();
            ctx.Scale = managers.AddComponent<ScaleManager>();
            ctx.BookHotkey = managers.AddComponent<BookHotkey>();
            ctx.Standoff = managers.AddComponent<StandoffController>();
            ctx.Ghost = managers.AddComponent<GhostDirector>();
            ctx.PhoneEvent = managers.AddComponent<PhoneEventController>();
            ctx.Save = managers.AddComponent<SaveManager>();
            ctx.SessionRecorder = sessionRecorder;
            ctx.Ui = uiManager;

            // ② 世界层：提示标签与玩家标记都必须在任何区域根之外（否则会被 RoomView 一起关掉）。
            var world = NewChild(gen, WorldName);
            var hintLabel = BuildHintLabel(world.transform, ctx);
            var playerLook = BuildPlayerMarker(world.transform);
            var playerMarker = playerLook.transform;

            // ③ 相机：全场唯一，第一人称，挂在玩家标记下纯跟随。
            var roomCamera = BuildCamera(playerMarker);

            // ③b 美术背景：铺满视野的插画层（终稿覆盖 6 个区域，其余房间自动隐藏）。
            var artBackdrop = BuildArtBackdrop(gen, ctx);

            // ④ 区域 / 入口点 / 门热区 / 道具。
            var refs = BuildRooms(gen, layout, stateManager, uiManager, hintLabel, ctx);

            // ⑤ EEG 先建：HUD 里的 StatusLabel / AudioStatusLabel / EcgGraph 都要立刻连上 stressDirector，
            //    否则会在 ctx.Stress 还是 null 时连线，产生假的 wire_fail。
            var stressDirector = BuildEeg(managers.transform, ctx);

            // ⑥ HUD 与结算层（需要区域里的机关盒，所以放在区域之后）。
            var hud = BuildHud(gen, stateManager, uiManager, pointerSource, hintLabel, refs.PuzzleBoxTransform, ctx);
            var endScreen = BuildEndCanvas(gen, stateManager, ctx);

            // ⑦ 连线。
            WireManagers(ctx, layout, stateManager, sessionRecorder, uiManager, ambientController,
                cursorFeedback, interactionManager, roomPresenter, pointerSource, debugOverlay,
                roomCamera, playerMarker, playerLook, hintLabel, artBackdrop, hud, endScreen, refs, stressDirector);

            // CSV 会话记录（实验数据落盘）：独立于界面流程，只依赖压力源与状态。
            SetRef(sessionLogWriter, "stressDirector", stressDirector, ctx);
            SetRef(sessionLogWriter, "stateManager", stateManager, ctx);

            // 自适应音频（压力驱动 BGM 低通/音量/音高 + 心跳 + 对峙换曲）：同样只依赖压力源与界面态。
            var adaptiveAudio = managers.AddComponent<AdaptiveAudioDirector>();
            SetRef(adaptiveAudio, "stressDirector", stressDirector, ctx);
            SetRef(adaptiveAudio, "uiManager", uiManager, ctx);
            SetRef(adaptiveAudio, "bgmClipMain", LoadBgmClip("BGM_Ghost_Story"), ctx);
            SetRef(adaptiveAudio, "bgmClipDread", LoadBgmClip("BGM_The_Dread"), ctx);


            SaveScene(scene, MansionScenePath);

            var genObjects = genRoot.GetComponentsInChildren<Transform>(true).Length;
            summary.AppendLine("scene_mansion=" + MansionScenePath);
            summary.AppendLine("rooms=" + refs.RoomViews.Count);
            summary.AppendLine("entry_points=" + refs.EntryPoints);
            summary.AppendLine("door_hotspots=" + refs.DoorHotspots);
            summary.AppendLine("eyes=" + refs.Eyes);
            summary.AppendLine("puzzle_boxes=" + refs.PuzzleBoxes);
            summary.AppendLine("readables=" + refs.Readables);
            summary.AppendLine("pickups=" + refs.Pickups);
            summary.AppendLine("gen_objects=" + genObjects);

            Expect(ctx, "rooms", refs.RoomViews.Count, layout.rooms.Length);
            Expect(ctx, "entry_points", refs.EntryPoints, layout.doors.Length * 2);
            Expect(ctx, "door_hotspots", refs.DoorHotspots, layout.doors.Length * 2);
            Expect(ctx, "eyes", refs.Eyes, 4);
            Expect(ctx, "puzzle_boxes", refs.PuzzleBoxes, layout.puzzles.Length);
            // 房间读物 = hostRoomId 非空的读物；book_complete 等物品携带读物不摆进场景。
            var expectedReadables = 0;
            for (var i = 0; i < layout.readables.Length; i++)
            {
                if (layout.readables[i] != null && !string.IsNullOrEmpty(layout.readables[i].hostRoomId))
                {
                    expectedReadables++;
                }
            }

            Expect(ctx, "readables", refs.Readables, expectedReadables);
            var expectedPickups = 0;
            foreach (var room in layout.rooms)
            {
                if (room == null || room.propIds == null)
                {
                    continue;
                }

                foreach (var propId in room.propIds)
                {
                    if (propId != null && (propId.StartsWith("pickup_", StringComparison.Ordinal)
                        || propId == "key_bedroom_pickup"))
                    {
                        expectedPickups++;
                    }
                }
            }

            Expect(ctx, "pickups", refs.Pickups, expectedPickups);

            // 关键引用「真的赋上值」自检。SetRef 只在字段名不存在时报错，
            // 忘了写一行 SetRef 是查不出来的 —— 这里把会 LogError 的注入点逐个盯死。
            ExpectWired(hud.StressBar, "stressDirector", ctx);
            ExpectWired(hud.StressBar, "barImage", ctx);
            ExpectWired(hud.Degraded, "stressDirector", ctx);
            ExpectWired(hud.Degraded, "group", ctx);
            ExpectWired(hud.Status, "stressDirector", ctx);
            ExpectWired(hud.Status, "label", ctx);
            ExpectWired(hud.AudioStatus, "stressDirector", ctx);
            ExpectWired(hud.AudioStatus, "label", ctx);
            ExpectWired(hud.Ecg, "stressDirector", ctx);
            ExpectWired(hud.Cursor, "pointerSourceBehaviour", ctx);
            ExpectWired(hud.Readable, "bodyText", ctx);
            ExpectWired(hud.Readable, "content", ctx);
            ExpectWired(hud.PuzzleBox, "stateManager", ctx);
            ExpectWired(hud.Inventory, "stateManager", ctx);
            ExpectWired(hud.Inventory, "uiManager", ctx);
            ExpectWired(hud.Inventory, "group", ctx);
            ExpectWired(hud.Intro, "stateManager", ctx);
            ExpectWired(hud.Intro, "saveManager", ctx);
            ExpectWired(hud.Intro, "group", ctx);
            ExpectWired(playerLook, "stateManager", ctx);
            ExpectWired(roomPresenter, "playerLook", ctx);
            ExpectWired(roomPresenter, "layout", ctx);
            ExpectWired(roomPresenter, "stateManager", ctx);
        }

        /// <summary>
        /// 校验某个序列化引用**确实不为空**。<see cref="SetRef"/> 只验证字段名存在，
        /// 完全忘记调用 SetRef 的字段在报告里是隐形的（Phase 7 就因此在场景里留下两个空引用，
        /// 直到 PlayMode 加载场景时才以 LogError 炸出来）。
        /// </summary>
        private static void ExpectWired(UnityEngine.Object target, string fieldName, BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("ExpectWired: target 为空 -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            if (property.propertyType != SerializedPropertyType.ObjectReference)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 不是对象引用");
                return;
            }

            if (property.objectReferenceValue == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 未赋值");
            }
        }

        /// <summary>
        /// 第一人称相机：透视、眼高 1.55 米，挂在玩家标记下，只做纯跟随。
        /// 换房时由 <see cref="RoomPresenter"/> 搬标记，相机自己跟过去。
        /// </summary>
        private static Camera BuildCamera(Transform marker)
        {
            var go = NewChild(marker, "MainCamera");
            go.tag = "MainCamera";

            var camera = go.AddComponent<Camera>();
            camera.orthographic = false;
            camera.fieldOfView = FirstPersonFov;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.02f, 0.03f, 1f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 60f;

            go.transform.localPosition = new Vector3(0f, PlaceholderSpec.EyeHeight, 0f);
            go.transform.localRotation = Quaternion.identity;

            go.AddComponent<AudioListener>();
            return camera;
        }

        /// <summary>
        /// 房间插画背景：一块铺满视野的 Sprite，由美术终稿驱动（见 <c>SceneArtLibrary</c>）。
        /// 终稿只覆盖 5 个区域，其余房间会自动隐藏这一层、回落到占位外壳。
        /// </summary>
        private static RoomArtBackdrop BuildArtBackdrop(Transform parent, BuildContext ctx)
        {
            var root = NewChild(parent, ArtBackdropName);

            var spriteRenderer = root.AddComponent<SpriteRenderer>();
            spriteRenderer.enabled = false;
            spriteRenderer.color = new Color(1f, 1f, 1f, 0f);
            spriteRenderer.sortingOrder = OrderArtBackdrop;
            // ★ 必须用 URP/Unlit：本项目是 URP 3D（UniversalRenderer），
            // 2D 的 Sprite-Unlit / Sprite-Lit / Sprites/Default 在这个管线里**完全不渲染**。
            var backdropMat = GetOrCreateBackdropMaterial(ctx);
            if (backdropMat != null)
            {
                spriteRenderer.sharedMaterial = backdropMat;
            }

            var library = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneArtLibrary>(SceneArtLibraryPath);
            if (library == null || !library.HasAny())
            {
                ctx.WireFails.Add("SceneArtLibrary 缺失或为空：" + SceneArtLibraryPath + "（先执行 PaperCoffin/Art/Import Scene Art）");
            }

            var backdrop = root.AddComponent<RoomArtBackdrop>();
            // 平面固定在房间基准朝向前方；这两组值保证 ±30° 转头不露边。
            SetFloat(backdrop, "distance", 2.5f, ctx);
            SetFloat(backdrop, "overscan", 1.35f, ctx);

            // 门热区对位：把门从「贴在房间墙上」挪到插画画面对应的 UV 位置。
            // 没有终稿插画的房间会自动跳过，回落到原来的贴墙逻辑。
            root.AddComponent<ArtHotspotBinder>();
            root.AddComponent<HotspotCalibrator>();

            return backdrop;
        }

        private const string ArtBackdropMaterialPath = "Assets/_Project/Art/SceneArt/BackdropMat.mat";

        /// <summary>
        /// 插画层专用材质。
        /// ① 必须用 URP/Unlit：URP 3D（UniversalRenderer）不渲染 2D 的 Sprite-Unlit / Sprites/Default；
        /// ② 必须 ZTest Always：平面在 8 米处、房间墙在 3 米，走默认 LEqual 会被墙整块挡掉。
        /// </summary>
        private static Material GetOrCreateBackdropMaterial(BuildContext ctx)
        {
            // 专用 shader：ZTest Always，保证不被 3 米处的房间墙裁掉。
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                ctx.WireFails.Add("找不到 URP/Unlit —— 插画层无法渲染");
                return null;
            }

            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(ArtBackdropMaterialPath);
            if (mat == null)
            {
                var dir = System.IO.Path.GetDirectoryName(ArtBackdropMaterialPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }

                mat = new Material(shader) { name = "BackdropMat" };
                UnityEditor.AssetDatabase.CreateAsset(mat, ArtBackdropMaterialPath);
            }

            mat.shader = shader;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", null);
            mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            mat.renderQueue = 3000;
            UnityEditor.EditorUtility.SetDirty(mat);
            return mat;
        }

        private static WorldHintLabel BuildHintLabel(Transform parent, BuildContext ctx)
        {
            var root = NewChild(parent, HintLabelName);

            var labelGo = new GameObject(PlaceholderArtFactory.LabelChildName,
                typeof(RectTransform), typeof(MeshFilter), typeof(MeshRenderer));
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.SetParent(root.transform, false);
            labelRt.localPosition = Vector3.zero;
            labelRt.sizeDelta = new Vector2(14f, 2f);

            var tmp = labelGo.AddComponent<TextMeshPro>();
            ApplyText(tmp, ctx.Font, string.Empty, PlaceholderSpec.LabelFontSize,
                new Color(1f, 1f, 1f, 0f), TextAlignmentOptions.Center, OrderLabel);

            var hint = root.AddComponent<WorldHintLabel>();
            SetRef(hint, "label", tmp, ctx);
            return hint;
        }

        /// <summary>
        /// 玩家标记 = 第一人称站立点。第一人称下它**不可见**，
        /// 只作为「相机挂点 + 朝向载体 + 测试断言基准」存在。
        /// </summary>
        private static PlayerLook BuildPlayerMarker(Transform parent)
        {
            var go = NewChild(parent, PlayerMarkerName);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.AddComponent<PlayerLook>();
        }

        // ───────────────────────────── 区域 ─────────────────────────────

        private static MansionRefs BuildRooms(Transform gen, MansionLayout layout,
            GameStateManager stateManager, UIManager uiManager, WorldHintLabel hintLabel, BuildContext ctx)
        {
            var refs = new MansionRefs();
            var roomsRoot = NewChild(gen, RoomsName);

            var doorPrefab = LoadPrefab(PlaceholderSpec.PrefabNames.DoorHotspot, ctx);
            var whiteSprite = LoadPlaceholderSprite(PlaceholderArtFactory.SpriteWhite, ctx);

            for (var r = 0; r < layout.rooms.Length; r++)
            {
                var room = layout.rooms[r];
                if (room == null)
                {
                    ctx.Mismatches.Add("rooms[" + r + "]=null");
                    continue;
                }

                var roomGo = NewChild(roomsRoot.transform, RoomRootPrefix + room.roomId);

                // 平面坐标 → 世界：平面 +y（北）→ 世界 -z，平面 +x（东）→ 世界 -x。
                // x 取反是必须的：面朝北（-z）时相机的右手边是 -x，
                // 只有这样「东」才会出现在玩家右手边，宅院平面才不会被镜像（走查第二轮第 2 条）。
                roomGo.transform.localPosition = new Vector3(-room.gridPos.x, 0f, -room.gridPos.y);

                BuildRoomShell(roomGo.transform, room, whiteSprite, ctx);
                BuildRoomLabel(roomGo.transform, room, ctx);

                var entryPoints = new List<UnityEngine.Object>();

                for (var d = 0; d < layout.doors.Length; d++)
                {
                    var door = layout.doors[d];
                    if (door == null)
                    {
                        continue;
                    }

                    Vector2 anchor;
                    if (!TryGetAnchor(door, room, out anchor))
                    {
                        continue;
                    }

                    // 入口点：玩家「从这扇门进来」时站的位置。
                    var entry = NewChild(roomGo.transform, EntryPointPrefix + door.doorId);
                    entry.transform.localPosition = ToLocal(room, anchor, EntryInsetUnits);
                    entryPoints.Add(entry.transform);
                    refs.EntryPoints++;

                    // 门热区：每扇门两端各一个实例，共 2 × doors。
                    if (doorPrefab == null)
                    {
                        continue;
                    }

                    BuildDoorHotspot(roomGo.transform, room, door, anchor, doorPrefab,
                        stateManager, hintLabel, ctx);
                    refs.DoorHotspots++;
                }

                BuildProps(roomGo.transform, room, layout, stateManager, uiManager, hintLabel, ctx, refs);

                var view = roomGo.AddComponent<RoomView>();
                SetString(view, "roomId", room.roomId, ctx);
                SetRefList(view, "entryPoints", entryPoints, ctx);
                refs.RoomViews.Add(view);
            }

            return refs;
        }

        /// <summary>
        /// 第一人称房间外壳：地板 + 四壁 + 天花板，共 6 个 sprite 面（法线一律朝外，保证贴图从房内看是正的）。
        /// 北墙直接用区域的 <c>backgroundPrefab</c>（替换美术时只换这一张图），
        /// 其余五面用同一张白色 sprite 染色铺出来。
        /// 外壳**不挂碰撞体**，交互射线不会被墙挡住。
        /// </summary>
        private static void BuildRoomShell(Transform parent, RoomDefinition room, Sprite white, BuildContext ctx)
        {
            var width = Mathf.Max(0.5f, room.size.x);
            var depth = Mathf.Max(0.5f, room.size.y);
            var height = PlaceholderSpec.WallHeight;

            BuildQuad(parent, "Floor", new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f),
                new Vector3(width, depth, 1f), PlaceholderSpec.FloorColorFor(room), white);

            // 北墙 = 正对入口的主视觉（backgroundPrefab）
            BuildBackgroundWall(parent, room, new Vector3(0f, height * 0.5f, -depth * 0.5f),
                new Vector2(width, height), ctx);

            var wallColor = PlaceholderSpec.BackgroundColorFor(room);
            BuildQuad(parent, "Wall_East", new Vector3(width * 0.5f, height * 0.5f, 0f),
                new Vector3(0f, 90f, 0f), new Vector3(depth, height, 1f), wallColor, white);
            BuildQuad(parent, "Wall_West", new Vector3(-width * 0.5f, height * 0.5f, 0f),
                new Vector3(0f, -90f, 0f), new Vector3(depth, height, 1f), wallColor, white);
            BuildQuad(parent, "Wall_South", new Vector3(0f, height * 0.5f, depth * 0.5f),
                new Vector3(0f, 0f, 0f), new Vector3(width, height, 1f), wallColor, white);
            BuildQuad(parent, "Ceiling", new Vector3(0f, height, 0f), new Vector3(-90f, 0f, 0f),
                new Vector3(width, depth, 1f), PlaceholderSpec.CeilingColor, white);
        }

        /// <summary>用一个 1×1 的占位 sprite 铺一个面（sprite 是双面渲染的，背面也看得见）。</summary>
        private static void BuildQuad(Transform parent, string name, Vector3 localPosition, Vector3 euler,
            Vector3 scale, Color color, Sprite sprite)
        {
            var go = NewChild(parent, name);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = OrderBackground;
        }

        /// <summary>北墙：沿用区域的 backgroundPrefab，尺寸按墙宽 × 层高铺满。</summary>
        private static void BuildBackgroundWall(Transform parent, RoomDefinition room, Vector3 localPosition,
            Vector2 size, BuildContext ctx)
        {
            var prefab = room.backgroundPrefab;
            if (prefab == null)
            {
                prefab = LoadPrefab(PlaceholderSpec.BackgroundPrefabNameFor(room), ctx);
            }

            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "Background");
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // 占位背景是 1×1 世界单位的 Quad，尺寸一律靠 localScale 表达。
            instance.transform.localScale = new Vector3(
                Mathf.Max(0.01f, size.x),
                Mathf.Max(0.01f, size.y),
                1f);

            var quad = instance.transform.Find(PlaceholderArtFactory.QuadChildName);
            if (quad == null)
            {
                return;
            }

            var quadRenderer = quad.GetComponent<SpriteRenderer>();
            if (quadRenderer == null)
            {
                return;
            }

            quadRenderer.color = PlaceholderSpec.BackgroundColorFor(room);
            quadRenderer.sortingOrder = OrderBackground;
        }

        private static void BuildRoomLabel(Transform parent, RoomDefinition room, BuildContext ctx)
        {
            var prefab = LoadPrefab(PlaceholderSpec.PrefabNames.RoomLabel, ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "RoomLabel");

            // 挂在北墙内侧上方靠左，**刻意避开墙面正中**：北墙正中几乎总有门，
            // 区域名压着门牌会让人把「下一间房」误读成「我现在在的房」。
            // 抬到墙顶附近后整体高于门板（2.6），即使角落有侧墙门也不会和门牌重叠。
            // TMP/sprite 的可读面在自身 -Z 侧，所以绕 Y 转 180° 才是「从房内看是正的」。
            var width = Mathf.Max(0.5f, room.size.x);
            var depth = Mathf.Max(0.5f, room.size.y);
            var sideX = -width * 0.5f + Mathf.Min(RoomLabelSideMargin, width * 0.25f);

            instance.transform.localPosition = new Vector3(
                sideX,
                PlaceholderSpec.WallHeight - RoomLabelTopGap,
                -depth * 0.5f + 0.06f);
            instance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, room.displayName, PlaceholderSpec.LabelFontSize,
                PlaceholderSpec.LabelColor, TextAlignmentOptions.Center, OrderLabel);
        }

        /// <summary>
        /// 门板：贴在锚点所在的那面墙上，底部落地，可读面朝房内（yaw 已含 180° 修正）。
        /// 门板比真门略宽（1.7 × 2.6），方便第一人称下点中。
        /// </summary>
        private static void BuildDoorHotspot(Transform parent, RoomDefinition room, DoorDefinition door,
            Vector2 anchor, GameObject doorPrefab, GameStateManager stateManager, WorldHintLabel hintLabel,
            BuildContext ctx)
        {
            var hotspot = InstantiatePrefab(doorPrefab, parent, DoorRootPrefix + door.doorId);

            var width = Mathf.Max(0.5f, room.size.x);
            var depth = Mathf.Max(0.5f, room.size.y);
            var halfWidth = width * 0.5f;
            var halfDepth = depth * 0.5f;
            var inset = PlaceholderSpec.DoorWallInset;

            // 平面 +x（东）→ 区域局部 -x，见房间根节点的注释。
            var alongX = -(anchor.x - 0.5f) * width;
            var alongZ = -(anchor.y - 0.5f) * depth;

            Vector3 position;
            float yaw;

            if (anchor.y >= 0.99f)
            {
                position = new Vector3(alongX, PlaceholderSpec.DoorHeight * 0.5f, -halfDepth + inset);
                yaw = 180f;
            }
            else if (anchor.y <= 0.01f)
            {
                position = new Vector3(alongX, PlaceholderSpec.DoorHeight * 0.5f, halfDepth - inset);
                yaw = 0f;
            }
            else if (anchor.x <= 0.01f)
            {
                // 平面西墙 → 局部 +x 一侧；门面法线朝 -x（房内）→ yaw 90。
                position = new Vector3(halfWidth - inset, PlaceholderSpec.DoorHeight * 0.5f, alongZ);
                yaw = 90f;
            }
            else
            {
                // 平面东墙 → 局部 -x 一侧；门面法线朝 +x（房内）→ yaw 270。
                position = new Vector3(-halfWidth + inset, PlaceholderSpec.DoorHeight * 0.5f, alongZ);
                yaw = 270f;
            }

            hotspot.transform.localPosition = position;
            hotspot.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            // prefab 里门板是 2×3 的 Block，直接改成目标尺寸（不缩放根，免得把标签一起压扁）。
            var block = hotspot.transform.Find(PlaceholderArtFactory.BlockChildName);
            if (block != null)
            {
                block.localScale = new Vector3(PlaceholderSpec.DoorWidth, PlaceholderSpec.DoorHeight, 1f);
            }

            EnsureInteractableCollider(hotspot, new Vector2(PlaceholderSpec.DoorWidth, PlaceholderSpec.DoorHeight));

            var hintAnchor = NewChild(hotspot.transform, HintAnchorName);
            hintAnchor.transform.localPosition = new Vector3(0f, HintAnchorOffsetY, 0f);

            var interactable = hotspot.GetComponent<DoorInteractable>();
            if (interactable == null)
            {
                ctx.WireFails.Add("DoorHotspot 缺少 DoorInteractable");
            }
            else
            {
                SetRef(interactable, "stateManager", stateManager, ctx);
                SetRef(interactable, "door", door, ctx);
                SetRef(interactable, "uiManager", ctx.Ui, ctx);
                SetRef(interactable, "hintLabel", hintLabel, ctx);
                SetRef(interactable, "hintAnchor", hintAnchor.transform, ctx);
            }

            var label = FindChildText(hotspot.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, PlaceholderSpec.DoorLabel(door, ctx.Layout),
                PlaceholderSpec.LabelFontSize, PlaceholderSpec.LabelColor, TextAlignmentOptions.Center, OrderLabel);
            SetLocalY(label == null ? null : label.rectTransform, PlaceholderSpec.DoorLabelOffsetY);
        }

        // ───────────────────────────── 道具 ─────────────────────────────

        private static void BuildProps(Transform parent, RoomDefinition room, MansionLayout layout,
            GameStateManager stateManager, UIManager uiManager, WorldHintLabel hintLabel,
            BuildContext ctx, MansionRefs refs)
        {
            for (var p = 0; p < room.propIds.Length; p++)
            {
                var propId = room.propIds[p];
                if (string.IsNullOrEmpty(propId))
                {
                    continue;
                }

                var position = PropLocalPosition(room, propId, p);

                // ①.0c C-8：祠堂墙上的「无睛」眼眶——除视觉外还挂交互
                //（点击掉出《残缺的祖籍》并触发剧情跳脸，见 WallEyeInteractable）。
                if (string.Equals(propId, "eye_blank", StringComparison.Ordinal))
                {
                    BuildEye(parent, EyeKind.Blank, position, ctx);
                    var eyeInstance = parent.Find("Eye_blank");
                    if (eyeInstance != null)
                    {
                        EnsureInteractableCollider(eyeInstance.gameObject, BlockSize(eyeInstance.gameObject));
                        var wallEye = eyeInstance.gameObject.AddComponent<WallEyeInteractable>();
                        SetRef(wallEye, "stateManager", stateManager, ctx);
                        SetRef(wallEye, "uiManager", uiManager, ctx);
                    }

                    refs.Eyes++;
                    continue;
                }

                // ① 墙上的眼睛
                EyeKind eyeKind;
                if (PlaceholderSpec.TryParseEyePropId(propId, out eyeKind))
                {
                    BuildEye(parent, eyeKind, position, ctx);
                    refs.Eyes++;
                    continue;
                }

                // ② 机关盒
                if (string.Equals(propId, OrganBoxPropId, StringComparison.Ordinal))
                {
                    BuildPuzzleBox(parent, room, position, layout, stateManager, uiManager, ctx, refs);
                    continue;
                }

                // ③ 可阅读物（readable_book / readable_note / readable_booklet / readable_broken / readable_wuling。
                //    每个有读物的房间在 propIds 里放一个 readable_* 标记，ResolveReadable 按 hostRoomId 取本房间那本）
                if (propId.StartsWith("readable_", StringComparison.Ordinal))
                {
                    BuildReadable(parent, room, position, layout, uiManager, ctx, refs);
                    continue;
                }

                // ③.0c 中堂仪式台（四件材料 → 结局二选一）
                if (propId == "ritual_site")
                {
                    var ritualInstance = BuildLabeledProp(parent, propId, "仪式台", new Color(0.55f, 0.42f, 0.30f, 1f),
                        new Vector2(1.0f, 0.7f), position, ctx);
                    if (ritualInstance != null)
                    {
                        var ritual = ritualInstance.gameObject.AddComponent<RitualInteractable>();
                        SetRef(ritual, "stateManager", stateManager, ctx);
                        SetRef(ritual, "uiManager", uiManager, ctx);
                        SetRef(ritual, "sessionRecorder", ctx.SessionRecorder, ctx);
                    }

                    continue;
                }

                // ③.0a 中央走廊电话（响铃接听 → 教学对峙）
                if (propId == "phone")
                {
                    var phoneInstance = BuildLabeledProp(parent, propId, "电话", new Color(0.30f, 0.32f, 0.38f, 1f),
                        new Vector2(0.6f, 0.8f), position, ctx);
                    if (phoneInstance != null)
                    {
                        var phone = phoneInstance.gameObject.AddComponent<PhoneInteractable>();
                        SetRef(phone, "phoneEvent", ctx.PhoneEvent, ctx);
                    }

                    continue;
                }

                // ③.0b 骷髅头（电话事件后出现）：仅视觉，初始隐藏，由 PhoneEventController 激活
                if (propId == "skull_visual")
                {
                    var skullInstance = BuildLabeledProp(parent, propId, "骷髅头", new Color(0.80f, 0.78f, 0.70f, 1f),
                        new Vector2(0.5f, 0.5f), position, ctx);
                    if (skullInstance != null)
                    {
                        skullInstance.gameObject.SetActive(false);
                        ctx.SkullVisual = skullInstance.gameObject;
                    }

                    continue;
                }

                // ③.1 天平（特写置换面板）
                if (propId == "scale")
                {
                    var scaleInstance = BuildLabeledProp(parent, propId, "天平", new Color(0.75f, 0.65f, 0.30f, 1f),
                        new Vector2(1.0f, 0.6f), position, ctx);
                    if (scaleInstance != null)
                    {
                        var scaleInteractable = scaleInstance.gameObject.AddComponent<ScaleInteractable>();
                        SetRef(scaleInteractable, "uiManager", uiManager, ctx);
                    }

                    continue;
                }

                // ③.2 上锁盒子（配置见 ChestConfig 数据表）
                if (propId.StartsWith("chest_", StringComparison.Ordinal))
                {
                    string required;
                    string rewards;
                    string chestName;
                    if (!ChestConfig(propId, out required, out rewards, out chestName))
                    {
                        ctx.UnhandledProps.Add(room.roomId + ":" + propId);
                        continue;
                    }

                    var chestInstance = BuildLabeledProp(parent, propId, chestName, new Color(0.50f, 0.35f, 0.20f, 1f),
                        new Vector2(0.8f, 0.6f), position, ctx);
                    if (chestInstance != null)
                    {
                        var chest = chestInstance.gameObject.AddComponent<ChestInteractable>();
                        SetStr(chest, "chestId", propId.Substring("chest_".Length), ctx);
                        SetStr(chest, "requiredItemId", required, ctx);
                        SetStr(chest, "rewards", rewards, ctx);
                        SetStr(chest, "displayName", chestName, ctx);
                        SetRef(chest, "stateManager", stateManager, ctx);
                        SetRef(chest, "uiManager", uiManager, ctx);
                    }

                    continue;
                }

                // ③.3 通用拾取：pickup_<itemId>（末尾数字为数量，如 pickup_incense2 = 香×2）
                if (propId.StartsWith("pickup_", StringComparison.Ordinal))
                {
                    string pickupItemId;
                    int count;
                    if (!TryParsePickupProp(propId, out pickupItemId, out count))
                    {
                        ctx.UnhandledProps.Add(room.roomId + ":" + propId);
                        continue;
                    }

                    var item = layout.FindItem(pickupItemId);
                    var pickupName = item != null ? item.displayName : pickupItemId;
                    var pickupInstance = BuildLabeledProp(parent, propId, pickupName,
                        new Color(0.87f, 0.82f, 0.36f, 1f), new Vector2(0.5f, 0.5f), position, ctx);
                    if (pickupInstance != null)
                    {
                        var pickup = pickupInstance.gameObject.AddComponent<PickupInteractable>();
                        SetStr(pickup, "itemId", pickupItemId, ctx);
                        SetInt(pickup, "count", count, ctx);
                        SetStr(pickup, "pickupId", room.roomId + ":" + propId, ctx);
                        SetRef(pickup, "stateManager", stateManager, ctx);
                        SetRef(pickup, "uiManager", uiManager, ctx);
                        refs.Pickups++;
                    }

                    continue;
                }

                // ③.5 香炉：视觉仍为占位道具，另挂插香交互（规则全在 IncenseManager）
                if (propId == "incense_burner")
                {
                    PlaceholderSpec.PropSpec burnerSpec;
                    if (PlaceholderSpec.TryGetProp(propId, out burnerSpec))
                    {
                        BuildSimpleProp(parent, propId, burnerSpec, position, ctx);
                        var burnerInstance = parent.Find("Prop_" + propId);
                        if (burnerInstance != null)
                        {
                            EnsureInteractableCollider(burnerInstance.gameObject, BlockSize(burnerInstance.gameObject));
                            var burner = burnerInstance.gameObject.AddComponent<IncenseBurnerInteractable>();
                            SetStr(burner, "roomId", room.roomId, ctx);
                            SetRef(burner, "incenseManager", ctx.Incense, ctx);
                            SetRef(burner, "uiManager", uiManager, ctx);
                        }
                    }

                    continue;
                }

                // ③.5b C-7：大门红纸封印——结局链交互（闭睛结局拿大门钥匙后撕封出宅）。
                if (propId == "red_paper_seal")
                {
                    PlaceholderSpec.PropSpec sealSpec;
                    if (PlaceholderSpec.TryGetProp(propId, out sealSpec))
                    {
                        BuildSimpleProp(parent, propId, sealSpec, position, ctx);
                        var sealInstance = parent.Find("Prop_" + propId);
                        if (sealInstance != null)
                        {
                            EnsureInteractableCollider(sealInstance.gameObject, BlockSize(sealInstance.gameObject));
                            var seal = sealInstance.gameObject.AddComponent<GateSealInteractable>();
                            SetRef(seal, "stateManager", stateManager, ctx);
                            SetRef(seal, "uiManager", uiManager, ctx);
                            SetRef(seal, "sessionRecorder", ctx.SessionRecorder, ctx);
                        }
                    }

                    continue;
                }

                // ④ 可拾取物（钥匙）
                string itemId;
                if (PlaceholderSpec.TryGetItemIdForProp(propId, out itemId))
                {
                    BuildPickup(parent, itemId, position, layout, stateManager, hintLabel, ctx, refs);
                    continue;
                }

                // ⑤ 普通色块道具
                PlaceholderSpec.PropSpec propSpec;
                if (PlaceholderSpec.TryGetProp(propId, out propSpec))
                {
                    BuildSimpleProp(parent, propId, propSpec, position, ctx);
                    continue;
                }

                // ⑥ 数据里有、两边都不认识的 propId：兜底摆出来并记账，不静默丢。
                ctx.UnhandledProps.Add(room.roomId + ":" + propId);
                BuildSimpleProp(parent, propId,
                    new PlaceholderSpec.PropSpec(propId, propId, new Color(0.6f, 0.2f, 0.2f, 1f),
                        new Vector2(0.6f, 0.6f), true),
                    position, ctx);
            }
        }

        private static void BuildEye(Transform parent, EyeKind kind, Vector3 position, BuildContext ctx)
        {
            var prefab = LoadPrefab(PlaceholderSpec.EyePrefabName(kind), ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "Eye_" + kind.ToString().ToLowerInvariant());
            instance.transform.localPosition = position;
            FaceRoomCenter(instance.transform, position);
            AttachBillboard(instance.transform);

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, EyeKindText.Describe(kind), PlaceholderSpec.LabelFontSize,
                PlaceholderSpec.LabelColor, TextAlignmentOptions.Center, OrderLabel,
                PlaceholderSpec.PropLabelScale);
            SetLocalY(label == null ? null : label.rectTransform, PlaceholderSpec.EyeLabelOffsetY);
        }

        private static void BuildPuzzleBox(Transform parent, RoomDefinition room, Vector3 position,
            MansionLayout layout, GameStateManager stateManager, UIManager uiManager,
            BuildContext ctx, MansionRefs refs)
        {
            var puzzle = ResolvePuzzle(layout, room);

            var prefab = puzzle != null && puzzle.boxPrefab != null
                ? puzzle.boxPrefab
                : LoadPrefab(PlaceholderSpec.PrefabNames.PuzzleBox, ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "PuzzleBox");
            instance.transform.localPosition = position;
            FaceRoomCenter(instance.transform, position);
            AttachBillboard(instance.transform);
            EnsureInteractableCollider(instance, BlockSize(instance));

            var interactable = instance.GetComponent<PuzzleBoxInteractable>();
            if (interactable == null)
            {
                ctx.WireFails.Add("PuzzleBox 缺少 PuzzleBoxInteractable");
            }
            else
            {
                SetRef(interactable, "stateManager", stateManager, ctx);
                SetRef(interactable, "uiManager", uiManager, ctx);
                SetRef(interactable, "puzzle", puzzle, ctx);
            }

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font,
                puzzle != null ? PlaceholderSpec.PuzzleBoxLabel : "机关盒",
                PlaceholderSpec.LabelFontSize, PlaceholderSpec.LabelColor,
                TextAlignmentOptions.Center, OrderLabel, PlaceholderSpec.PropLabelScale);
            SetLocalY(label == null ? null : label.rectTransform, PlaceholderSpec.PuzzleBoxLabelOffsetY);

            refs.PuzzleBoxTransform = instance.transform;
            refs.PuzzleBoxes++;
        }

        private static void BuildReadable(Transform parent, RoomDefinition room, Vector3 position,
            MansionLayout layout, UIManager uiManager, BuildContext ctx, MansionRefs refs)
        {
            var readable = ResolveReadable(layout, room);

            var prefab = readable != null && readable.bookPrefab != null
                ? readable.bookPrefab
                : LoadPrefab(PlaceholderSpec.PrefabNames.BookReadable, ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "Readable_" + room.roomId);
            instance.transform.localPosition = position;
            FaceRoomCenter(instance.transform, position);
            AttachBillboard(instance.transform);
            EnsureInteractableCollider(instance, BlockSize(instance));

            var interactable = instance.GetComponent<ReadableInteractable>();
            if (interactable == null)
            {
                ctx.WireFails.Add("BookReadable 缺少 ReadableInteractable");
            }
            else
            {
                SetRef(interactable, "uiManager", uiManager, ctx);
                SetRef(interactable, "readable", readable, ctx);
            }

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, PlaceholderSpec.ReadableLabel, PlaceholderSpec.LabelFontSize,
                PlaceholderSpec.LabelColor, TextAlignmentOptions.Center, OrderLabel,
                PlaceholderSpec.PropLabelScale);
            SetLocalY(label == null ? null : label.rectTransform, PlaceholderSpec.ReadableLabelOffsetY);

            refs.Readables++;
        }

        private static void BuildPickup(Transform parent, string itemId, Vector3 position,
            MansionLayout layout, GameStateManager stateManager, WorldHintLabel hintLabel,
            BuildContext ctx, MansionRefs refs)
        {
            var item = layout.FindItem(itemId);

            var prefab = item != null && item.pickupPrefab != null
                ? item.pickupPrefab
                : LoadPrefab(PlaceholderSpec.PrefabNames.KeyPickup, ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, PickupRootPrefix + itemId);
            instance.transform.localPosition = position;
            FaceRoomCenter(instance.transform, position);
            AttachBillboard(instance.transform);
            EnsureInteractableCollider(instance, BlockSize(instance));

            // prefab 里刻意没烘 HintAnchor（每实例高度不同），这里补。
            var hintAnchor = NewChild(instance.transform, HintAnchorName);
            hintAnchor.transform.localPosition = new Vector3(0f, ItemHintAnchorOffsetY, 0f);

            var interactable = instance.GetComponent<KeyPickupInteractable>();
            if (interactable == null)
            {
                ctx.WireFails.Add("KeyPickup 缺少 KeyPickupInteractable");
            }
            else
            {
                SetRef(interactable, "stateManager", stateManager, ctx);
                SetRef(interactable, "item", item, ctx);
                SetRef(interactable, "hintLabel", hintLabel, ctx);
                SetRef(interactable, "hintAnchor", hintAnchor.transform, ctx);
            }

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, item != null ? item.displayName : "钥匙",
                PlaceholderSpec.LabelFontSize, PlaceholderSpec.LabelColor,
                TextAlignmentOptions.Center, OrderLabel, PlaceholderSpec.PropLabelScale);
            SetLocalY(label == null ? null : label.rectTransform, PlaceholderSpec.ItemLabelOffsetY);

            refs.Pickups++;
        }

        private static void BuildSimpleProp(Transform parent, string propId, PlaceholderSpec.PropSpec propSpec,
            Vector3 position, BuildContext ctx)
        {
            var prefabName = propSpec.IsRound
                ? PlaceholderSpec.PrefabNames.PropRound
                : PlaceholderSpec.PrefabNames.PropLabeled;

            var prefab = LoadPrefab(prefabName, ctx);
            if (prefab == null)
            {
                return;
            }

            var instance = InstantiatePrefab(prefab, parent, "Prop_" + propId);
            instance.transform.localPosition = position;
            FaceRoomCenter(instance.transform, position);
            AttachBillboard(instance.transform);

            var block = instance.transform.Find(PlaceholderArtFactory.BlockChildName);
            if (block != null)
            {
                block.localScale = new Vector3(
                    Mathf.Max(0.01f, propSpec.Size.x),
                    Mathf.Max(0.01f, propSpec.Size.y),
                    1f);

                var renderer = block.GetComponent<SpriteRenderer>();
                if (renderer != null)
                {
                    renderer.color = propSpec.Color;
                    renderer.sortingOrder = OrderProp;
                }
            }

            var label = FindChildText(instance.transform, PlaceholderArtFactory.LabelChildName);
            ApplyText(label, ctx.Font, propSpec.DisplayName, PlaceholderSpec.LabelFontSize,
                PlaceholderSpec.LabelColor, TextAlignmentOptions.Center, OrderLabel,
                PlaceholderSpec.PropLabelScale);
            SetLocalY(label == null ? null : label.rectTransform, propSpec.Size.y * 0.5f + PropLabelGap);
        }

        // ───────────────────────────── MMVP 玩法道具 ─────────────────────────────

        /// <summary>玩法道具统一视觉：占位色块 + 中文标签 + 交互碰撞体（终稿由美术替换）。</summary>
        private static Transform BuildLabeledProp(Transform parent, string propId, string displayName, Color color,
            Vector2 size, Vector3 position, BuildContext ctx)
        {
            BuildSimpleProp(parent, propId, new PlaceholderSpec.PropSpec(propId, displayName, color, size, false),
                position, ctx);
            var instance = parent.Find("Prop_" + propId);
            if (instance != null)
            {
                EnsureInteractableCollider(instance.gameObject, BlockSize(instance.gameObject));
            }

            return instance;
        }

        /// <summary>上锁容器配置表（MMVP 起始卧室盒子 / 主厅盒子）。</summary>
        private static bool ChestConfig(string propId, out string requiredItemId, out string rewards,
            out string displayName)
        {
            switch (propId)
            {
                case "chest_bedroom":
                    requiredItemId = "key_complete";
                    rewards = "key_bedroom:1;incense:1";
                    displayName = "卧室盒子";
                    return true;
                case "chest_main_hall":
                    requiredItemId = "key_chest";
                    rewards = "candle:1";
                    displayName = "主厅盒子";
                    return true;
                default:
                    requiredItemId = null;
                    rewards = null;
                    displayName = null;
                    return false;
            }
        }

        /// <summary>解析 pickup_&lt;itemId&gt;（末尾数字为数量）。</summary>
        private static bool TryParsePickupProp(string propId, out string itemId, out int count)
        {
            itemId = null;
            count = 1;
            if (string.IsNullOrEmpty(propId) || !propId.StartsWith("pickup_", StringComparison.Ordinal))
            {
                return false;
            }

            var body = propId.Substring("pickup_".Length);
            var tail = 0;
            while (tail < body.Length && char.IsDigit(body[body.Length - 1 - tail]))
            {
                tail++;
            }

            if (tail > 0)
            {
                int parsed;
                if (!int.TryParse(body.Substring(body.Length - tail), out parsed) || parsed <= 0)
                {
                    return false;
                }

                count = parsed;
                body = body.Substring(0, body.Length - tail);
            }

            if (string.IsNullOrEmpty(body))
            {
                return false;
            }

            itemId = body;
            return true;
        }

        private static void SetRefArray(UnityEngine.Object target, string fieldName, UnityEngine.Object[] values,
            BuildContext ctx)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null || !property.isArray)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 数组字段不存在");
                return;
            }

            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetStrArray(UnityEngine.Object target, string fieldName, string[] values,
            BuildContext ctx)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null || !property.isArray)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 数组字段不存在");
                return;
            }

            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).stringValue = values[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────────── HUD ─────────────────────────────

        private static HudRefs BuildHud(Transform gen, GameStateManager stateManager, UIManager uiManager,
            MonoBehaviour pointerSource, WorldHintLabel hintLabel, Transform puzzleBoxAnchor, BuildContext ctx)
        {
            var refs = new HudRefs();

            var canvasGo = new GameObject(HudCanvasName, typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.SetParent(gen, false);
            Stretch(canvasRt);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            refs.Canvas = canvas;
            refs.CanvasRect = canvasRt;

            // ⓪ 全屏画面层（固定机位插画 + 屏幕热点）。
            //    必须是 Canvas 的第一个子物体：它压在所有 HUD 与面板之下，
            //    但又盖住 3D 相机的黑屏，玩家看到的就是这一层。
            var stageRt = NewUi(canvasRt, "ScreenStage");
            Stretch(stageRt);

            var pageRt = NewUi(stageRt, "Page");
            Stretch(pageRt);
            refs.PageGroup = pageRt.gameObject.AddComponent<CanvasGroup>();
            refs.PageGroup.alpha = 1f;
            var fitter = pageRt.gameObject.AddComponent<AspectRatioFitter>();
            // FitInParent：16:9 画面完整显示，非 16:9 屏幕用暗色补边。
            // 不能用 EnvelopeParent——那会在 4:3/21:9 屏幕上裁掉画面左右/上下，
            // 画在边缘的门和道具热点会跑到屏幕外，玩家看着门点不到。
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 16f / 9f;

            var bgRt = NewUi(pageRt, "Background");
            Stretch(bgRt);
            refs.Background = AddImage(bgRt, new Color(0.03f, 0.03f, 0.04f, 1f), false);

            var hotspotsRt = NewUi(pageRt, "Hotspots");
            Stretch(hotspotsRt);
            refs.HotspotLayer = hotspotsRt;

            var leftArrow = MakeButton(stageRt, "TurnLeft", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(18f, 0f), new Vector2(64f, 160f), "\u2190", ctx);
            leftArrow.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.28f);
            refs.LeftArrow = leftArrow;

            var rightArrow = MakeButton(stageRt, "TurnRight", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-18f, 0f), new Vector2(64f, 160f), "\u2192", ctx);
            rightArrow.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.28f);
            refs.RightArrow = rightArrow;

            var roomNameRt = NewFixedUi(stageRt, "RoomName", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -26f), new Vector2(760f, 52f));
            refs.RoomName = AddUiText(roomNameRt, ctx.Font, string.Empty, 30f,
                new Color(0.86f, 0.80f, 0.66f, 0.95f), TextAlignmentOptions.Center);

            var pageLabelRt = NewFixedUi(stageRt, "PageLabel", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-28f, -30f), new Vector2(320f, 40f));
            refs.PageLabel = AddUiText(pageLabelRt, ctx.Font, string.Empty, 22f,
                new Color(0.70f, 0.66f, 0.58f, 0.85f), TextAlignmentOptions.Right);

            var hoverRt = NewFixedUi(stageRt, "HoverLabel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 86f), new Vector2(900f, 34f));
            refs.HoverLabel = AddUiText(hoverRt, ctx.Font, string.Empty, 25f,
                new Color(0.95f, 0.90f, 0.75f, 0.95f), TextAlignmentOptions.Center);

            // 常驻状态条：心气 / 积温 / 当前房间香火。放在左下角，避开底部提示条。
            var vitalsRt = NewFixedUi(canvasRt, "Vitals", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 136f), new Vector2(560f, 44f));
            refs.VitalsText = AddUiText(vitalsRt, ctx.Font, string.Empty, 24f,
                new Color(0.92f, 0.84f, 0.66f, 0.95f), TextAlignmentOptions.Left);
            refs.Vitals = vitalsRt.gameObject.AddComponent<VitalsHud>();

            // 背包按钮：放在状态条上方，避开底部提示条与左右切页箭头。
            // 面板本身在最后构建，确保打开时盖住按钮和背景热点。
            var backpackButton = MakeButton(canvasRt, "BackpackButton", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 190f), new Vector2(190f, 46f), "背包 [B]", ctx);
            var backpackLabel = backpackButton.GetComponentInChildren<TMP_Text>();
            if (backpackLabel != null)
            {
                backpackLabel.fontSize = 22f;
            }

            refs.BackpackButton = backpackButton;

            // uGUI 按钮（书翻页、机关盒、结束画面）必须先有 EventSystem + 输入模块才收得到点击。
            // 缺了它按钮就是死图：点「下一页」既不翻页也不关书，看起来像卡住。
            // 本工程输入层是旧 Input Manager 与 Input System 双开，所以用 StandaloneInputModule。
            if (UnityEngine.Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var eventSystemGo = new GameObject(EventSystemName,
                    typeof(UnityEngine.EventSystems.EventSystem),
                    typeof(UnityEngine.EventSystems.StandaloneInputModule));
                eventSystemGo.transform.SetParent(gen, false);
            }

            // ① 环境层：子物体顺序即绘制顺序 —— 雾 → 暗角 → 血天 → 烛光。
            var ambient = NewUi(canvasRt, "Ambient");
            refs.FogImage = AddImage(NewUi(ambient, "Fog"), new Color(0.55f, 0.56f, 0.60f, 0.01f), false);
            refs.VignetteImage = AddImage(NewUi(ambient, "Vignette"), new Color(0f, 0f, 0f, 0.2f), false);
            refs.SkyImage = AddImage(NewUi(ambient, "Sky"), new Color(0.45f, 0.05f, 0.05f, 0f), false);
            refs.CandleImage = AddImage(NewUi(ambient, "Candle"), new Color(0.75f, 0.24f, 0.10f, 0f), false);

            // ①b 过渡期的「原路退回」热区：贴在画面下边缘。
            //     进门朝向改成斜向构图 + 相机限位后，玩家看不到身后的真实几何门，
            //     这个热区顶替退回功能；美术把门画在下边缘后与画面里的门对齐。
            //     必须建在淡黑层之前，否则黑屏期间它还浮在黑幕上面。
            var backButton = MakeButton(canvasRt, BackHotspotName, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 26f), new Vector2(460f, 84f), "\u2190  \u9000\u56de\u4e0a\u4e00\u5904", ctx);
            refs.BackHotspot = backButton.gameObject.AddComponent<BackHotspot>();

            // ② 房间切换用的淡黑层。
            refs.FadeImage = AddImage(NewUi(canvasRt, "Fade"), new Color(0f, 0f, 0f, 0f), false);

            // ③ 顶部压力氛围灯（贴图由脚本运行时生成）。
            var barRt = NewUi(canvasRt, "StressBar");
            TopStretch(barRt, 40f);
            refs.StressBarImage = AddImage(barRt, new Color(1f, 1f, 1f, 0.85f), false);
            refs.StressBar = barRt.gameObject.AddComponent<StressAmbientBar>();
            barRt.gameObject.SetActive(false);

            // ④ 状态标签 + 心电图 + 音频状态标签。
            var statusRt = NewFixedUi(canvasRt, "StatusLabel", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 96f), new Vector2(360f, 40f));
            refs.StatusText = AddUiText(statusRt, ctx.Font, "[ Status: Calm ]", 28f,
                new Color(0.78f, 0.78f, 0.78f, 1f), TextAlignmentOptions.Right);
            refs.Status = statusRt.gameObject.AddComponent<StatusLabel>();
            // 屏幕插画架构下，EEG 状态标签 / 音频状态标签属于骨架期调试读数，默认收起；
            // 右下角心电图是产品承诺的常驻 HUD，保持显示。
            statusRt.gameObject.SetActive(false);

            var ecgRt = NewFixedUi(canvasRt, "EcgGraph", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 20f), new Vector2(300f, 70f));
            refs.Ecg = ecgRt.gameObject.AddComponent<EcgGraph>();
            refs.Ecg.color = new Color(0.72f, 1f, 0.76f, 0.98f);
            ecgRt.gameObject.SetActive(true); // 产品承诺的右下角心电图，必须真正可见

            var audioRt = NewFixedUi(canvasRt, "AudioStatusLabel", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 20f), new Vector2(460f, 40f));
            refs.AudioText = AddUiText(audioRt, ctx.Font, "[ Audio: Whispers (Idle) ]", 26f,
                new Color(0.55f, 0.55f, 0.55f, 1f), TextAlignmentOptions.Left);
            refs.AudioStatus = audioRt.gameObject.AddComponent<AudioStatusLabel>();
            audioRt.gameObject.SetActive(false);

            // ⑤ F1 调试层（默认隐藏）。
            var debugLayer = NewUi(canvasRt, "DebugLayer");
            var debugTextRt = NewFixedUi(debugLayer, "DebugText", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -20f), new Vector2(900f, 420f));
            refs.DebugText = AddUiText(debugTextRt, ctx.Font, string.Empty, 20f,
                new Color(0.85f, 0.95f, 0.85f, 0.95f), TextAlignmentOptions.TopLeft);
            refs.DebugLayer = debugLayer.gameObject;
            refs.DebugLayer.SetActive(false);

            // ⑥ 降级横幅（顶部细条，默认透明）。
            var degradedRt = NewUi(canvasRt, "Degraded");
            TopStretch(degradedRt, 40f);
            AddImage(degradedRt, new Color(0f, 0f, 0f, 0.8f), false);
            var degradedGroup = degradedRt.gameObject.AddComponent<CanvasGroup>();
            degradedGroup.alpha = 0f;
            degradedGroup.interactable = false;
            degradedGroup.blocksRaycasts = false;

            var degradedLabel = NewUi(degradedRt, "Label");
            AddUiText(degradedLabel, ctx.Font, "EEG 信号中断 · 已切换模拟模式", 24f,
                new Color(0.92f, 0.92f, 0.92f, 1f), TextAlignmentOptions.Center);
            refs.Degraded = degradedRt.gameObject.AddComponent<DegradedBanner>();

            // ⑦ 可阅读物面板。
            refs.Readable = BuildReadablePanel(canvasRt, pointerSource, ctx);

            // ⑧ 机关盒面板。
            refs.PuzzleBox = BuildPuzzleBoxPanel(canvasRt, stateManager, pointerSource, hintLabel,
                puzzleBoxAnchor, ctx);

            // ⑧b 天平面板（起始卧室置换）。
            refs.Scale = BuildScalePanel(canvasRt, stateManager, pointerSource, uiManager, ctx);

            // ⑧c 凝视对峙面板（StandoffController 驱动）。
            refs.Standoff = BuildStandoffPanel(canvasRt, stateManager, pointerSource, ctx);

            // ⑧d 通用确认框、结局二选一与模式选择。
            refs.Confirm = BuildConfirmPanel(canvasRt, ctx);
            refs.EndingChoice = BuildEndingChoicePanel(canvasRt, ctx);
            refs.ModeSelect = BuildModeSelectPanel(canvasRt, ctx);

            // ⑧.5 非模态提示条（插香 / 拾取 / 教学）：底部居中，默认透明，不挡点击。
            var noticeRt = NewFixedUi(canvasRt, "NoticeBoard", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 130f), new Vector2(1100f, 96f));
            var noticeGroup = noticeRt.gameObject.AddComponent<CanvasGroup>();
            noticeGroup.alpha = 0f;
            noticeGroup.interactable = false;
            noticeGroup.blocksRaycasts = false;
            var noticeLabel = NewUi(noticeRt, "Label");
            var noticeText = AddUiText(noticeLabel, ctx.Font, string.Empty, 28f,
                new Color(0.92f, 0.88f, 0.78f, 1f), TextAlignmentOptions.Center);
            refs.NoticeBoard = noticeRt.gameObject.AddComponent<NoticeBoard>();
            SetRef(refs.NoticeBoard, "label", noticeText, ctx);
            SetRef(refs.NoticeBoard, "group", noticeGroup, ctx);

            // ⑧.6 独立背包：放在提示条之后、光标之前，打开时盖住所有 HUD。
            refs.Inventory = BuildInventoryPanel(canvasRt, stateManager, pointerSource, uiManager,
                backpackButton, ctx);
            SetRef(uiManager, "inventoryPanelBehaviour", refs.Inventory, ctx);

            // ⑧.7 主菜单（新游戏 / 继续 / 退出）：盖住所有 HUD 与面板，
            //      但必须建在自绘指针之前——否则指针会被它压住看不见。
            refs.Intro = BuildIntroScreen(canvasRt, stateManager, ctx.Save, uiManager, ctx);
            SetRef(uiManager, "introScreenBehaviour", refs.Intro, ctx);

            // ⑨ 自绘指针必须最后建，才能压在面板之上。
            var cursorRt = NewFixedUi(canvasRt, "Cursor", new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, new Vector2(18f, 18f));
            refs.CursorImage = AddImage(cursorRt, new Color(1f, 1f, 1f, 0.9f), false);
            refs.CursorRect = cursorRt;
            refs.Cursor = canvasRt.gameObject.AddComponent<CursorFeedback>();

            SetRef(refs.Status, "stressDirector", ctx.Stress, ctx);
            SetRef(refs.AudioStatus, "stressDirector", ctx.Stress, ctx);
            SetRef(refs.Status, "label", refs.StatusText, ctx);
            SetRef(refs.AudioStatus, "label", refs.AudioText, ctx);
            SetRef(refs.StressBar, "stressDirector", ctx.Stress, ctx);
            SetRef(refs.StressBar, "barImage", refs.StressBarImage, ctx);
            SetRef(refs.StressBar, "canvasRect", canvasRt, ctx);
            SetRef(refs.Degraded, "stressDirector", ctx.Stress, ctx);
            SetRef(refs.Degraded, "bar", degradedRt, ctx);
            SetRef(refs.Degraded, "group", degradedGroup, ctx);
            SetRef(refs.Ecg, "stressDirector", ctx.Stress, ctx);

            SetRef(refs.Cursor, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(refs.Cursor, "cursorVisual", cursorRt, ctx);
            SetRef(refs.Cursor, "cursorGraphic", refs.CursorImage, ctx);

            return refs;
        }

        private static InventoryPanel BuildInventoryPanel(RectTransform parent, GameStateManager stateManager,
            MonoBehaviour pointerSource, UIManager uiManager, Button toggleButton, BuildContext ctx)
        {
            var root = NewUi(parent, "InventoryPanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.82f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(980f, 620f));
            AddImage(panel, new Color(0.115f, 0.105f, 0.095f, 0.985f), true);

            var titleRt = NewFixedUi(panel, "Title", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -22f), new Vector2(400f, 48f));
            AddUiText(titleRt, ctx.Font, "背包", 34f, new Color(0.95f, 0.88f, 0.70f, 1f),
                TextAlignmentOptions.Center);

            var hintRt = NewFixedUi(panel, "Hint", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -22f), new Vector2(250f, 34f));
            AddUiText(hintRt, ctx.Font, "B / Esc 关闭", 20f, new Color(0.64f, 0.60f, 0.52f, 0.95f),
                TextAlignmentOptions.Right);

            var emptyRt = NewFixedUi(panel, "Empty", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(42f, 40f), new Vector2(420f, 120f));
            var emptyText = AddUiText(emptyRt, ctx.Font, "背包是空的。", 24f,
                new Color(0.62f, 0.58f, 0.50f, 1f), TextAlignmentOptions.Left);

            var detailRt = NewFixedUi(panel, "Detail", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-38f, 18f), new Vector2(400f, 420f));
            var detailText = AddUiText(detailRt, ctx.Font, "选择一件物品查看说明。", 22f,
                new Color(0.86f, 0.82f, 0.72f, 1f), TextAlignmentOptions.TopLeft);

            var ids = new List<string>();
            var itemButtons = new List<Button>();
            var itemLabels = new List<TMP_Text>();
            if (ctx.Layout != null && ctx.Layout.items != null)
            {
                for (var i = 0; i < ctx.Layout.items.Length; i++)
                {
                    var item = ctx.Layout.items[i];
                    if (item == null || string.IsNullOrEmpty(item.itemId))
                    {
                        continue;
                    }

                    var button = MakeButton(panel, "Item_" + item.itemId, new Vector2(0f, 0.5f),
                        new Vector2(0f, 0.5f), new Vector2(42f, 164f - itemButtons.Count * 52f),
                        new Vector2(420f, 44f), string.Empty, ctx);
                    var label = button.GetComponentInChildren<TMP_Text>();
                    if (label != null)
                    {
                        label.fontSize = 21f;
                        label.alignment = TextAlignmentOptions.MidlineLeft;
                        label.margin = new Vector4(14f, 0f, 8f, 0f);
                    }

                    ids.Add(item.itemId);
                    itemButtons.Add(button);
                    itemLabels.Add(label);
                }
            }

            var closeButton = MakeButton(panel, "Close", Center, Center, new Vector2(0f, -264f),
                new Vector2(220f, 54f), "关闭", ctx);

            // 合并后的祠堂残书：拾取进背包后在这里打开阅读（不再有「只读不拿」的第二本）。
            var readButton = MakeButton(panel, "Read", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-38f, -215f), new Vector2(180f, 44f), "阅读", ctx);

            var inventory = root.gameObject.AddComponent<InventoryPanel>();
            SetRef(inventory, "stateManager", stateManager, ctx);
            SetRef(inventory, "uiManager", uiManager, ctx);
            SetRef(inventory, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(inventory, "group", group, ctx);
            SetRef(inventory, "toggleButton", toggleButton, ctx);
            SetRef(inventory, "closeButton", closeButton, ctx);
            SetRef(inventory, "readButton", readButton, ctx);
            SetRef(inventory, "emptyText", emptyText, ctx);
            SetRef(inventory, "detailText", detailText, ctx);
            SetRefArray(inventory, "itemButtons", itemButtons.ToArray(), ctx);
            SetRefArray(inventory, "itemLabels", itemLabels.ToArray(), ctx);
            SetStrArray(inventory, "itemIds", ids.ToArray(), ctx);
            return inventory;
        }

        private static ConfirmPanel BuildConfirmPanel(RectTransform parent, BuildContext ctx)
        {
            var root = NewUi(parent, "ConfirmPanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.80f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(720f, 360f));
            AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var bodyRt = NewFixedUi(panel, "Body", Center, Center, new Vector2(0f, 40f), new Vector2(620f, 180f));
            var bodyText = AddUiText(bodyRt, ctx.Font, string.Empty, 30f,
                new Color(0.90f, 0.88f, 0.84f, 1f), TextAlignmentOptions.Center);

            var confirmButton = MakeButton(panel, "Confirm", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-130f, 40f), new Vector2(220f, 64f), "开启", ctx);
            var cancelButton = MakeButton(panel, "Cancel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(130f, 40f), new Vector2(220f, 64f), "再想想", ctx);

            var confirmPanel = root.gameObject.AddComponent<ConfirmPanel>();
            SetRef(confirmPanel, "group", group, ctx);
            SetRef(confirmPanel, "bodyText", bodyText, ctx);
            SetRef(confirmPanel, "confirmButton", confirmButton, ctx);
            SetRef(confirmPanel, "cancelButton", cancelButton, ctx);
            return confirmPanel;
        }

        private static EndingChoicePanel BuildEndingChoicePanel(RectTransform parent, BuildContext ctx)
        {
            var root = NewUi(parent, "EndingChoicePanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.85f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(760f, 380f));
            AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var bodyRt = NewFixedUi(panel, "Body", Center, Center, new Vector2(0f, 50f), new Vector2(660f, 180f));
            AddUiText(bodyRt, ctx.Font, "为纸人点睛。你想画怎样的眼睛？", 32f,
                new Color(0.90f, 0.88f, 0.84f, 1f), TextAlignmentOptions.Center);

            var circularButton = MakeButton(panel, "Circular", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-140f, 44f), new Vector2(240f, 68f), "画圆睛", ctx);
            var closedButton = MakeButton(panel, "Closed", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(140f, 44f), new Vector2(240f, 68f), "画闭睛", ctx);

            var endingPanel = root.gameObject.AddComponent<EndingChoicePanel>();
            SetRef(endingPanel, "group", group, ctx);
            SetRef(endingPanel, "circularButton", circularButton, ctx);
            SetRef(endingPanel, "closedButton", closedButton, ctx);
            return endingPanel;
        }

        /// <summary>
        /// 模式选择面板（G-1）：新游戏 / 继续游戏后弹出，剧本三模式。
        /// </summary>
        private static ModeSelectPanel BuildModeSelectPanel(RectTransform parent, BuildContext ctx)
        {
            var root = NewUi(parent, "ModeSelectPanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.85f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(860f, 460f));
            AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var bodyRt = NewFixedUi(panel, "Body", Center, Center, new Vector2(0f, 150f), new Vector2(760f, 60f));
            AddUiText(bodyRt, ctx.Font, "选择操作方式", 34f,
                new Color(0.90f, 0.88f, 0.84f, 1f), TextAlignmentOptions.Center);

            var descRt = NewFixedUi(panel, "Desc", Center, Center, new Vector2(0f, 88f), new Vector2(760f, 76f));
            AddUiText(descRt, ctx.Font,
                "纯鼠标：鼠标凝视 + 键盘转头，无需任何设备\n两者辅助（二者混合）：脑机压力联动氛围，鼠标点击交互",
                18f, new Color(0.66f, 0.62f, 0.55f, 1f), TextAlignmentOptions.Center);

            var mouseButton = MakeButton(panel, "Mouse", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(560f, 74f), "纯鼠标", ctx);
            var assistButton = MakeButton(panel, "Assist", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, -74f), new Vector2(560f, 74f), "两者辅助", ctx);
            // 已删除第三模式「纯脑机 / 纯脑电（空格扫描确认）」，面板只保留两档。
            var modePanel = root.gameObject.AddComponent<ModeSelectPanel>();
            SetRef(modePanel, "group", group, ctx);
            SetRef(modePanel, "mouseButton", mouseButton, ctx);
            SetRef(modePanel, "assistButton", assistButton, ctx);
            return modePanel;
        }

        /// <summary>
        /// 主菜单：标题 + 新游戏 / 继续 / 退出 + 存档摘要。
        /// 放在 HUD 画布里而不是单独场景——本工程的状态全在 Mansion 场景，独立场景反而要做状态迁移。
        /// </summary>
        private static IntroScreen BuildIntroScreen(RectTransform parent, GameStateManager stateManager,
            SaveManager saveManager, UIManager uiManager, BuildContext ctx)
        {
            var root = NewUi(parent, "IntroScreen");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0.012f, 0.012f, 0.014f, 0.985f), true);

            var titleRt = NewFixedUi(root, "Title", Center, Center, new Vector2(0f, 196f),
                new Vector2(1200f, 150f));
            var title = AddUiText(titleRt, ctx.Font, "纸  灵", 112f,
                new Color(0.90f, 0.86f, 0.76f, 1f), TextAlignmentOptions.Center);
            title.characterSpacing = 6f;

            // G-2：副标题按剧本（中文说明）+ 保留英文名一行。
            var subtitleRt = NewFixedUi(root, "Subtitle", Center, Center, new Vector2(0f, 106f),
                new Vector2(1200f, 40f));
            var subtitle = AddUiText(subtitleRt, ctx.Font, "脑机接口 · 恐怖解谜小游戏", 22f,
                new Color(0.58f, 0.54f, 0.47f, 0.95f), TextAlignmentOptions.Center);
            subtitle.characterSpacing = 8f;

            var subtitleEnRt = NewFixedUi(root, "SubtitleEn", Center, Center, new Vector2(0f, 70f),
                new Vector2(1200f, 32f));
            var subtitleEn = AddUiText(subtitleEnRt, ctx.Font, "PAPER  COFFIN", 17f,
                new Color(0.46f, 0.43f, 0.38f, 0.9f), TextAlignmentOptions.Center);
            subtitleEn.characterSpacing = 12f;

            var dividerRt = NewFixedUi(root, "Divider", Center, Center, new Vector2(0f, 34f),
                new Vector2(520f, 2f));
            AddImage(dividerRt, new Color(0.56f, 0.34f, 0.22f, 0.55f), false);

            var summaryRt = NewFixedUi(root, "SaveSummary", Center, Center, new Vector2(0f, -16f),
                new Vector2(980f, 72f));
            var saveSummary = AddUiText(summaryRt, ctx.Font, string.Empty, 21f,
                new Color(0.70f, 0.66f, 0.58f, 1f), TextAlignmentOptions.Center);

            var newGameButton = MakeButton(root, "NewGame", Center, Center, new Vector2(0f, -100f),
                new Vector2(340f, 60f), "新游戏", ctx);
            var continueButton = MakeButton(root, "Continue", Center, Center, new Vector2(0f, -172f),
                new Vector2(340f, 60f), "继续游戏", ctx);
            var quitButton = MakeButton(root, "Quit", Center, Center, new Vector2(0f, -244f),
                new Vector2(340f, 60f), "退出", ctx);

            // 继续按钮的置灰由 IntroScreen.RefreshSummary 按存档是否存在决定。
            var footerRt = NewFixedUi(root, "Footer", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 42f), new Vector2(1200f, 30f));
            AddUiText(footerRt, ctx.Font,
                "A/D 或 ← → 转头　·　左键互动　·　B 背包　·　H 帮助　·　F11 全屏",
                18f, new Color(0.46f, 0.44f, 0.40f, 0.9f), TextAlignmentOptions.Center);

            // 主音量：音频层接入后必须给玩家一个静音手段（无独立设置面板，先放主菜单底部一行）。
            var volumeLabelRt = NewFixedUi(root, "VolumeLabel", Center, Center,
                new Vector2(-320f, -298f), new Vector2(140f, 36f));
            AddUiText(volumeLabelRt, ctx.Font, "音量", 24f,
                new Color(0.70f, 0.66f, 0.58f, 1f), TextAlignmentOptions.Center);

            var volumeSlider = MakeSlider(root, "VolumeSlider", Center, Center,
                new Vector2(80f, -298f), new Vector2(460f, 30f), ctx);

            var intro = root.gameObject.AddComponent<IntroScreen>();
            SetRef(intro, "stateManager", stateManager, ctx);
            SetRef(intro, "saveManager", saveManager, ctx);
            SetRef(intro, "uiManager", uiManager, ctx);
            SetRef(intro, "group", group, ctx);
            SetRef(intro, "titleText", title, ctx);
            SetRef(intro, "subtitleText", subtitle, ctx);
            SetRef(intro, "saveSummaryText", saveSummary, ctx);
            SetRef(intro, "newGameButton", newGameButton, ctx);
            SetRef(intro, "continueButton", continueButton, ctx);
            SetRef(intro, "quitButton", quitButton, ctx);
            SetRef(intro, "volumeSlider", volumeSlider, ctx);
            return intro;
        }

        /// <summary>
        /// 横向音量滑条（工程里第一处 Slider，手工搭 UGUI 结构）：
        /// 背景 14px 深槽 + 填充条 + 圆形手柄，左到右 0~1。
        /// </summary>
        private static Slider MakeSlider(RectTransform parent, string name, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, BuildContext ctx)
        {
            var rt = NewFixedUi(parent, name, anchor, pivot, position, size);

            var bgRt = NewFixedUi(rt, "Background", Center, Center, Vector2.zero,
                new Vector2(size.x, 14f));
            AddImage(bgRt, new Color(0.24f, 0.22f, 0.20f, 1f), true);

            var fillAreaRt = NewFixedUi(rt, "FillArea", new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(0f, 14f));
            fillAreaRt.anchorMin = new Vector2(0f, 0.5f);
            fillAreaRt.anchorMax = new Vector2(1f, 0.5f);
            fillAreaRt.offsetMin = new Vector2(7f, -7f);
            fillAreaRt.offsetMax = new Vector2(-7f, 7f);

            var fillRt = NewFixedUi(fillAreaRt, "Fill", new Vector2(0f, 0f), new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImage = AddImage(fillRt, new Color(0.72f, 0.56f, 0.32f, 1f), false);

            var handleAreaRt = NewFixedUi(rt, "HandleArea", new Vector2(0f, 0f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(0f, 0f));
            handleAreaRt.anchorMin = new Vector2(0f, 0f);
            handleAreaRt.anchorMax = new Vector2(1f, 1f);
            handleAreaRt.offsetMin = new Vector2(7f, 0f);
            handleAreaRt.offsetMax = new Vector2(-7f, 0f);

            var handleRt = NewFixedUi(handleAreaRt, "Handle", new Vector2(0.8f, 0f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(22f, 30f));
            handleRt.anchorMin = new Vector2(0.8f, 0f);
            handleRt.anchorMax = new Vector2(0.8f, 1f);
            handleRt.offsetMin = new Vector2(-11f, 0f);
            handleRt.offsetMax = new Vector2(11f, 0f);
            var handleImage = AddImage(handleRt, new Color(0.90f, 0.86f, 0.76f, 1f), true);

            var slider = rt.gameObject.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = IntroScreen.DefaultVolume;
            return slider;
        }

        private static StandoffPanel BuildStandoffPanel(RectTransform parent, GameStateManager stateManager,
            MonoBehaviour pointerSource, BuildContext ctx)
        {
            var root = NewUi(parent, "StandoffPanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.94f), true);

            // 纸灵脸：在分区之下、背景之上。对峙中缝线崩开由 StandoffPanel 换图。
            var faceRt = NewUi(root, "Face");
            var faceImage = AddImage(faceRt, new Color(1f, 1f, 1f, 0.85f), false);
            faceImage.preserveAspect = true;

            // 分区：0 中央（教学单区也在中央）、1 左、2 右。频率由面板默认 12/13/15Hz。
            var zoneRects = new RectTransform[3];
            var zoneImages = new Image[3];
            var zoneBars = new Image[3];
            var zoneNames = new[] { "Zone_Center", "Zone_Left", "Zone_Right" };
            var zoneX = new[] { 0f, -420f, 420f };
            for (var i = 0; i < 3; i++)
            {
                var zr = NewFixedUi(root, zoneNames[i], Center, Center, new Vector2(zoneX[i], 40f),
                    new Vector2(300f, 300f));
                zoneRects[i] = zr;
                zoneImages[i] = AddImage(zr, new Color(0.82f, 0.78f, 0.72f, 1f), true);
                var eyeText = NewUi(zr, "Eye");
                AddUiText(eyeText, ctx.Font, "瞳", 72f, new Color(0.10f, 0.08f, 0.08f, 1f), TextAlignmentOptions.Center);
                var barRt = NewFixedUi(zr, "Progress", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, -28f), new Vector2(300f, 16f));
                zoneBars[i] = AddImage(barRt, new Color(0.75f, 0.30f, 0.20f, 1f), false);
                zoneBars[i].type = Image.Type.Filled;
                zoneBars[i].fillMethod = Image.FillMethod.Horizontal;
                zoneBars[i].fillAmount = 0f;
            }

            var timerRt = NewFixedUi(root, "Timer", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(300f, 60f));
            var timerText = AddUiText(timerRt, ctx.Font, "30 s", 40f,
                new Color(0.90f, 0.86f, 0.80f, 1f), TextAlignmentOptions.Center);

            var messageRt = NewFixedUi(root, "Message", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 170f), new Vector2(1000f, 80f));
            var messageText = AddUiText(messageRt, ctx.Font, string.Empty, 32f,
                new Color(0.90f, 0.86f, 0.80f, 1f), TextAlignmentOptions.Center);

            var candleButton = MakeButton(root, "Candle", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-60f, 60f), new Vector2(240f, 72f), "举起蜡烛", ctx);

            var jumpscare = NewUi(root, "Jumpscare");
            AddImage(jumpscare, new Color(0f, 0f, 0f, 0.97f), true);
            // 纸人跳脸终稿素材（组员 v3.1）：铺在黑幕与文字之间。
            var scareFaceSprite = LoadSpiritSprite("paper_men_jumpscare");
            if (scareFaceSprite != null)
            {
                var scareFaceRt = NewFixedUi(jumpscare, "ScareFace", Center, Center, Vector2.zero,
                    new Vector2(1100f, 620f));
                var scareFaceImage = AddImage(scareFaceRt, Color.white, false);
                scareFaceImage.sprite = scareFaceSprite;
                scareFaceImage.preserveAspect = true;
            }

            var scareText = NewFixedUi(jumpscare, "Face", Center, Center, Vector2.zero, new Vector2(900f, 300f));
            AddUiText(scareText, ctx.Font, "它扑了上来", 56f, new Color(0.85f, 0.80f, 0.75f, 1f), TextAlignmentOptions.Center);

            // 8 种缝线组合脸（索引与 StandoffPanel.FaceIndex 一致）。
            var faceSprites = new Sprite[8];
            faceSprites[0] = LoadSpiritSprite("paper_spirit_face_0_base");
            faceSprites[1] = LoadSpiritSprite("paper_spirit_face_0_open_1");
            faceSprites[2] = LoadSpiritSprite("paper_spirit_face_0_open_2");
            faceSprites[3] = LoadSpiritSprite("paper_spirit_face_0_open_12");
            faceSprites[4] = LoadSpiritSprite("paper_spirit_face_0_open_3");
            faceSprites[5] = LoadSpiritSprite("paper_spirit_face_0_open_13");
            faceSprites[6] = LoadSpiritSprite("paper_spirit_face_0_open_23");
            faceSprites[7] = LoadSpiritSprite("paper_spirit_face_0_open_123");

            var panel = root.gameObject.AddComponent<StandoffPanel>();
            SetRef(panel, "controller", ctx.Standoff, ctx);
            SetRef(panel, "stateManager", stateManager, ctx);
            SetRef(panel, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(panel, "group", group, ctx);
            SetRefArray(panel, "zoneRects", zoneRects, ctx);
            SetRefArray(panel, "zoneImages", zoneImages, ctx);
            SetRefArray(panel, "zoneProgressBars", zoneBars, ctx);
            SetRef(panel, "timerText", timerText, ctx);
            SetRef(panel, "faceImage", faceImage, ctx);
            SetRefArray(panel, "faceSprites", faceSprites, ctx);
            SetRef(panel, "messageText", messageText, ctx);
            SetRef(panel, "candleButton", candleButton, ctx);
            SetRef(panel, "jumpscareOverlay", jumpscare.gameObject, ctx);
            return panel;
        }

        private static ScalePanel BuildScalePanel(RectTransform parent, GameStateManager stateManager,
            MonoBehaviour pointerSource, UIManager uiManager, BuildContext ctx)
        {
            var root = NewUi(parent, "ScalePanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.80f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(780f, 560f));
            AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var titleRt = NewFixedUi(panel, "Title", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), new Vector2(360f, 44f));
            AddUiText(titleRt, ctx.Font, "天平", 32f, new Color(0.90f, 0.88f, 0.84f, 1f), TextAlignmentOptions.Center);

            var slotAButton = MakeButton(panel, "SlotA", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, -90f), new Vector2(250f, 70f), "左盘", ctx);
            var slotBButton = MakeButton(panel, "SlotB", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-50f, -90f), new Vector2(250f, 70f), "右盘", ctx);

            var ids = new[] { "eye_spirit", "key_broken", "book_broken" };
            var names = new[] { "灵眼", "残缺的钥匙", "残缺的书" };
            var itemButtons = new Button[ids.Length];
            var itemLabels = new TMP_Text[ids.Length];
            for (var i = 0; i < ids.Length; i++)
            {
                var x = -240f + i * 240f;
                itemButtons[i] = MakeButton(panel, "Item_" + ids[i], new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(x, -200f), new Vector2(220f, 64f), names[i], ctx);
                itemLabels[i] = itemButtons[i].GetComponentInChildren<TMP_Text>();
            }

            var hintRt = NewFixedUi(panel, "Hint", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 150f), new Vector2(700f, 96f));
            var hintText = AddUiText(hintRt, ctx.Font, string.Empty, 24f,
                new Color(0.82f, 0.80f, 0.74f, 1f), TextAlignmentOptions.Center);

            var transmuteButton = MakeButton(panel, "Transmute", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-120f, 56f), new Vector2(200f, 64f), "置换", ctx);
            var closeButton = MakeButton(panel, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(120f, 56f), new Vector2(200f, 64f), "关闭", ctx);

            // 跳脸遮屏：全屏黑 + 纸人跳脸终稿。默认隐藏，由 ScalePanel.Awake 接管。
            var jumpscare = NewUi(root, "Jumpscare");
            AddImage(jumpscare, new Color(0f, 0f, 0f, 0.97f), true);
            var scaleScareSprite = LoadSpiritSprite("paper_men_jumpscare");
            if (scaleScareSprite != null)
            {
                var scaleScareRt = NewFixedUi(jumpscare, "ScareFace", Center, Center, Vector2.zero,
                    new Vector2(1100f, 620f));
                var scaleScareImage = AddImage(scaleScareRt, Color.white, false);
                scaleScareImage.sprite = scaleScareSprite;
                scaleScareImage.preserveAspect = true;
            }
            var scareTextRt = NewFixedUi(jumpscare, "Face", Center, Center, new Vector2(0f, -300f), new Vector2(900f, 120f));
            AddUiText(scareTextRt, ctx.Font, "一张白纸糊住了你的视线", 40f,
                new Color(0.86f, 0.82f, 0.78f, 1f), TextAlignmentOptions.Center);

            var scalePanel = root.gameObject.AddComponent<ScalePanel>();
            SetRef(scalePanel, "scaleManager", ctx.Scale, ctx);
            SetRef(scalePanel, "stateManager", stateManager, ctx);
            SetRef(scalePanel, "uiManager", uiManager, ctx);
            SetRef(scalePanel, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(scalePanel, "group", group, ctx);
            SetRef(scalePanel, "slotAText", slotAButton.GetComponentInChildren<TMP_Text>(), ctx);
            SetRef(scalePanel, "slotBText", slotBButton.GetComponentInChildren<TMP_Text>(), ctx);
            SetRef(scalePanel, "hintText", hintText, ctx);
            SetRefArray(scalePanel, "itemButtons", itemButtons, ctx);
            SetRefArray(scalePanel, "itemLabels", itemLabels, ctx);
            SetStrArray(scalePanel, "itemIds", ids, ctx);
            SetRef(scalePanel, "slotAButton", slotAButton, ctx);
            SetRef(scalePanel, "slotBButton", slotBButton, ctx);
            SetRef(scalePanel, "transmuteButton", transmuteButton, ctx);
            SetRef(scalePanel, "closeButton", closeButton, ctx);
            SetRef(scalePanel, "jumpscareOverlay", jumpscare.gameObject, ctx);
            return scalePanel;
        }

        private static ReadablePanel BuildReadablePanel(RectTransform parent, MonoBehaviour pointerSource,
            BuildContext ctx)
        {
            var root = NewUi(parent, "ReadablePanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.78f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(760f, 520f));
            AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var body = NewUi(panel, "Body");
            body.offsetMin = new Vector2(40f, 100f);
            body.offsetMax = new Vector2(-40f, -40f);
            var bodyText = AddUiText(body, ctx.Font, string.Empty, 30f,
                new Color(0.90f, 0.88f, 0.84f, 1f), TextAlignmentOptions.TopLeft);

            var pageRt = NewFixedUi(panel, "Page", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -24f), new Vector2(200f, 40f));
            var pageText = AddUiText(pageRt, ctx.Font, string.Empty, 24f,
                new Color(0.62f, 0.62f, 0.62f, 1f), TextAlignmentOptions.Right);

            var prevButton = MakeButton(panel, "Prev", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(40f, 30f), new Vector2(130f, 52f), "上一页", ctx);
            var nextButton = MakeButton(panel, "Next", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-40f, 30f), new Vector2(130f, 52f), "下一页", ctx);
            var closeButton = MakeButton(panel, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 30f), new Vector2(160f, 52f), "合上", ctx);

            var readablePanel = root.gameObject.AddComponent<ReadablePanel>();
            SetRef(readablePanel, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(readablePanel, "group", group, ctx);
            SetRef(readablePanel, "backdrop", backdrop, ctx);
            SetRef(readablePanel, "content", panel, ctx);
            SetRef(readablePanel, "bodyText", bodyText, ctx);
            SetRef(readablePanel, "pageIndicator", pageText, ctx);
            SetRef(readablePanel, "prevButton", prevButton, ctx);
            SetRef(readablePanel, "nextButton", nextButton, ctx);
            SetRef(readablePanel, "closeButton", closeButton, ctx);
            return readablePanel;
        }

        private static PuzzleBoxPanel BuildPuzzleBoxPanel(RectTransform parent, GameStateManager stateManager,
            MonoBehaviour pointerSource, WorldHintLabel hintLabel, Transform puzzleBoxAnchor, BuildContext ctx)
        {
            var root = NewUi(parent, "PuzzleBoxPanel");
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backdrop = NewUi(root, "Backdrop");
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.78f), true);

            var panel = NewFixedUi(root, "Panel", Center, Center, Vector2.zero, new Vector2(620f, 660f));
            var panelImage = AddImage(panel, new Color(0.09f, 0.089f, 0.095f, 0.98f), true);

            var hintRt = NewFixedUi(panel, "Hint", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -28f), new Vector2(560f, 60f));
            var hintText = AddUiText(hintRt, ctx.Font, string.Empty, 26f,
                new Color(0.70f, 0.68f, 0.64f, 1f), TextAlignmentOptions.Center);

            var frame = NewFixedUi(panel, "Frame", Center, Center, new Vector2(0f, -20f),
                new Vector2(EyePieceBoxSize * 2f, EyePieceBoxSize * 2f));

            // 4 个格位锚点：顺序必须与 spec 的 [左上, 右上, 左下, 右下] 一致，
            // 且与 pieces[].root 同父级 —— 交换动画直接比 anchoredPosition。
            var slotAnchors = new[]
            {
                new Vector2(-SlotOffset, SlotOffset),
                new Vector2(SlotOffset, SlotOffset),
                new Vector2(-SlotOffset, -SlotOffset),
                new Vector2(SlotOffset, -SlotOffset),
            };

            var frameAnchors = new UnityEngine.Object[4];
            var anchorNames = new[] { "AnchorLU", "AnchorRU", "AnchorLL", "AnchorRL" };
            for (var i = 0; i < 4; i++)
            {
                var slot = NewFixedUi(frame, anchorNames[i], Center, Center, slotAnchors[i],
                    new Vector2(EyePieceBoxSize, EyePieceBoxSize));
                frameAnchors[i] = slot;
            }

            // 4 块瞳眼的身份固定（竖/圆/闭/无各一），初始位置来自 initialLayout。
            var kinds = new[] { EyeKind.Vertical, EyeKind.Round, EyeKind.Closed, EyeKind.Blank };
            var initial = ResolveInitialLayout(ctx.Layout);

            var slotOfKind = new Dictionary<EyeKind, Vector2>();
            for (var i = 0; i < initial.Length && i < 4; i++)
            {
                slotOfKind[initial[i]] = slotAnchors[i];
            }

            var pieceRoots = new UnityEngine.Object[4];
            var shapes = new UnityEngine.Object[4];
            var pupils = new UnityEngine.Object[4];
            var names = new UnityEngine.Object[4];

            var circleSprite = LoadPlaceholderSprite(PlaceholderArtFactory.SpriteCircle, ctx);

            // 机关盒美术：背景用破旧木板纹理；四颗瞳眼按 EyeKind 各自取正式机关眼素材
            // （无瞳 / 圆瞳 / 闭瞳 / 竖瞳）。都从 ItemArtLibrary 取，缺失时沿用骨架期占位。
            var woodSprite = LoadUiSprite("ui_puzzle_wood_bg");
            if (woodSprite != null)
            {
                panelImage.sprite = woodSprite;
                panelImage.type = Image.Type.Simple;
                panelImage.preserveAspect = false;
                panelImage.color = new Color(0.92f, 0.90f, 0.88f, 0.98f);
            }

            for (var i = 0; i < kinds.Length; i++)
            {
                var kind = kinds[i];
                var slot = slotOfKind.ContainsKey(kind) ? slotOfKind[kind] : slotAnchors[i];

                var piece = NewFixedUi(frame, "Piece_" + kind, Center, Center, slot,
                    new Vector2(EyePieceBoxSize, EyePieceBoxSize));

                var shapeRt = NewUi(piece, "Shape");
                shapeRt.offsetMin = new Vector2(10f, 10f);
                shapeRt.offsetMax = new Vector2(-10f, -10f);
                var shape = AddImage(shapeRt, Color.white, true);
                // #2 对号入座：竖瞳 slit / 圆瞳 round / 闭瞳 shut / 无瞳 blank。
                // 旧实现四颗共用 item_eye_wet（灵眼道具图），与机关盒的四瞳设定完全不符。
                var eyeSprite = LoadUiSprite(PuzzleBoxPanel.EyeArtIdFor(kind));
                shape.sprite = eyeSprite != null ? eyeSprite : circleSprite;
                shape.preserveAspect = true;

                // 程序绘制的「瞳孔色块」会盖住正式眼睛素材，不再生成；
                // pupilShape 允许为空，机关的选中/交换逻辑只依赖 eyeShape 与 nameLabel。
                Image pupil = null;

                var nameRt = NewFixedUi(piece, "Name", new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -6f), new Vector2(EyePieceBoxSize, 34f));
                var nameText = AddUiText(nameRt, ctx.Font, EyeKindText.Describe(kind), 20f,
                    new Color(0.72f, 0.70f, 0.66f, 1f), TextAlignmentOptions.Center);

                pieceRoots[i] = piece;
                shapes[i] = shape;
                pupils[i] = pupil;
                names[i] = nameText;
            }

            var lid = NewFixedUi(frame, "Lid", new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -10f), new Vector2(EyePieceBoxSize * 2f, 40f));
            AddImage(lid, new Color(0.35f, 0.28f, 0.20f, 1f), true);

            var puzzlePanel = root.gameObject.AddComponent<PuzzleBoxPanel>();
            SetRef(puzzlePanel, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(puzzlePanel, "stateManager", stateManager, ctx);
            SetRef(puzzlePanel, "group", group, ctx);
            SetRef(puzzlePanel, "panelRect", panel, ctx);
            SetRef(puzzlePanel, "usageHintText", hintText, ctx);
            SetRef(puzzlePanel, "worldHintLabel", hintLabel, ctx);
            if (puzzleBoxAnchor != null)
            {
                SetRef(puzzlePanel, "hintAnchor", puzzleBoxAnchor, ctx);
            }

            SetRef(puzzlePanel, "lidVisual", lid, ctx);
            SetRefList(puzzlePanel, "frameAnchors", frameAnchors, ctx);
            SetEyePieces(puzzlePanel, kinds, pieceRoots, shapes, pupils, names, ctx);

            return puzzlePanel;
        }

        private static EndScreen BuildEndCanvas(Transform gen, GameStateManager stateManager, BuildContext ctx)
        {
            var canvasGo = new GameObject(EndCanvasName, typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.SetParent(gen, false);
            Stretch(canvasRt);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 黑幕先建 = 排在 Content 之后绘制之前 → 淡黑时把世界压黑，但文案与按钮仍在黑幕之上。
            // （反过来的话黑幕会盖住文案，F2 之后只剩一片黑，看起来像卡死。）
            var black = NewUi(canvasRt, "Black");
            var blackImage = AddImage(black, new Color(0f, 0f, 0f, 0f), false);

            // 点睛瞬间的闪白：夹在黑幕与文案之间，闪的时候盖住世界，但不挡住随后淡入的文案。
            var flash = NewUi(canvasRt, "Flash");
            var flashImage = AddImage(flash, new Color(1f, 0.97f, 0.92f, 0f), false);

            var content = NewUi(canvasRt, "Content");
            var group = content.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var titleRt = NewFixedUi(content, "Title", Center, Center, new Vector2(0f, 130f),
                new Vector2(1200f, 200f));
            var title = AddUiText(titleRt, ctx.Font, string.Empty, 42f,
                new Color(0.88f, 0.86f, 0.82f, 1f), TextAlignmentOptions.Center);

            var summaryRt = NewFixedUi(content, "Summary", Center, Center, new Vector2(0f, -70f),
                new Vector2(1200f, 220f));
            var summary = AddUiText(summaryRt, ctx.Font, string.Empty, 26f,
                new Color(0.74f, 0.72f, 0.68f, 1f), TextAlignmentOptions.Center);

            var restartButton = MakeButton(content, "Restart", Center, Center, new Vector2(-150f, -280f),
                new Vector2(240f, 64f), "重新开始", ctx);
            var quitButton = MakeButton(content, "Quit", Center, Center, new Vector2(150f, -280f),
                new Vector2(240f, 64f), "退出", ctx);

            var endScreen = canvasGo.AddComponent<EndScreen>();
            SetRef(endScreen, "stateManager", stateManager, ctx);
            SetRef(endScreen, "blackOverlay", blackImage, ctx);
            SetRef(endScreen, "flashOverlay", flashImage, ctx);
            SetRef(endScreen, "contentGroup", group, ctx);
            SetRef(endScreen, "titleText", title, ctx);
            SetRef(endScreen, "summaryText", summary, ctx);
            SetRef(endScreen, "restartButton", restartButton, ctx);
            SetRef(endScreen, "quitButton", quitButton, ctx);
            return endScreen;
        }

        // ───────────────────────────── 连线 ─────────────────────────────

        private static void WireManagers(BuildContext ctx, MansionLayout layout,
            GameStateManager stateManager, SessionRecorder sessionRecorder, UIManager uiManager,
            AmbientController ambientController, CursorFeedback cursorFeedback,
            InteractionManager interactionManager, RoomPresenter roomPresenter,
            LegacyPointerSource pointerSource, DebugOverlay debugOverlay,
            Camera roomCamera, Transform playerMarker, PlayerLook playerLook, WorldHintLabel hintLabel,
            RoomArtBackdrop artBackdrop,
            HudRefs hud, EndScreen endScreen, MansionRefs refs, StressDirector stressDirector)
        {
            SetRef(stateManager, "layout", layout, ctx);

            SetRef(sessionRecorder, "stressDirector", stressDirector, ctx);
            SetRef(sessionRecorder, "stateManager", stateManager, ctx);

            SetRef(uiManager, "stateManager", stateManager, ctx);
            SetRef(uiManager, "readablePanelBehaviour", hud.Readable, ctx);
            SetRef(uiManager, "puzzleBoxPanelBehaviour", hud.PuzzleBox, ctx);
            SetRef(uiManager, "degradedBannerBehaviour", hud.Degraded, ctx);
            SetRef(uiManager, "endScreenBehaviour", endScreen, ctx);
            SetRef(uiManager, "noticeBoard", hud.NoticeBoard, ctx);
            SetRef(uiManager, "scalePanelBehaviour", hud.Scale, ctx);
            SetRef(uiManager, "standoffPanelBehaviour", hud.Standoff, ctx);
            SetRef(uiManager, "confirmPanelBehaviour", hud.Confirm, ctx);
            SetRef(uiManager, "endingChoicePanelBehaviour", hud.EndingChoice, ctx);
            SetRef(uiManager, "modeSelectPanelBehaviour", hud.ModeSelect, ctx);
            SetRef(uiManager, "introScreenBehaviour", hud.Intro, ctx);
            if (hud.Vitals != null)
            {
                SetRef(hud.Vitals, "stateManager", stateManager, ctx);
                SetRef(hud.Vitals, "incenseManager", ctx.Incense, ctx);
                SetRef(hud.Vitals, "label", hud.VitalsText, ctx);
                // 积温心火素材：运行时由 VitalsHud 建 Filled Image，编辑器/发布版同一份代码。
                var warmFlame = LoadUiSprite("ui_heart_flame");
                if (warmFlame != null)
                {
                    SetRef(hud.Vitals, "warmFlameSprite", warmFlame, ctx);
                }
                else
                {
                    ctx.MissingPrefabs.Add("sprite:ui_heart_flame");
                }
            }
            if (ctx.Save != null)
            {
                SetRef(ctx.Save, "stateManager", stateManager, ctx);
                SetRef(ctx.Save, "uiManager", uiManager, ctx);
            }
            if (ctx.Standoff != null)
            {
                SetRef(ctx.Standoff, "stateManager", stateManager, ctx);
            }

            if (ctx.Ghost != null)
            {
                SetRef(ctx.Ghost, "stateManager", stateManager, ctx);
                SetRef(ctx.Ghost, "incenseManager", ctx.Incense, ctx);
                SetRef(ctx.Ghost, "standoffController", ctx.Standoff, ctx);
                SetRef(ctx.Ghost, "composureManager", ctx.Composure, ctx);
                SetRef(ctx.Ghost, "uiManager", uiManager, ctx);
            }

            if (ctx.PhoneEvent != null)
            {
                SetRef(ctx.PhoneEvent, "stateManager", stateManager, ctx);
                SetRef(ctx.PhoneEvent, "standoffController", ctx.Standoff, ctx);
                SetRef(ctx.PhoneEvent, "ghostDirector", ctx.Ghost, ctx);
                SetRef(ctx.PhoneEvent, "uiManager", uiManager, ctx);
                SetRef(ctx.PhoneEvent, "skullVisual", ctx.SkullVisual, ctx);
            }
            if (ctx.Scale != null)
            {
                SetRef(ctx.Scale, "stateManager", stateManager, ctx);
            }

            if (ctx.BookHotkey != null)
            {
                SetRef(ctx.BookHotkey, "stateManager", stateManager, ctx);
                SetRef(ctx.BookHotkey, "uiManager", uiManager, ctx);
            }
            if (ctx.Composure != null)
            {
                SetRef(ctx.Composure, "stateManager", stateManager, ctx);
                // 高恐惧扣温：读压力源，与 GhostDirector 的吼叫阈值对齐。
                SetRef(ctx.Composure, "stressDirector", stressDirector, ctx);
            }

            if (ctx.Incense != null)
            {
                SetRef(ctx.Incense, "stateManager", stateManager, ctx);
            }

            SetRef(ambientController, "stressDirector", stressDirector, ctx);
            SetRef(ambientController, "stateManager", stateManager, ctx);
            SetRef(ambientController, "sessionRecorder", sessionRecorder, ctx);
            SetRef(ambientController, "vignetteLayer", hud.VignetteImage, ctx);
            SetRef(ambientController, "fogLayer", hud.FogImage, ctx);
            SetRef(ambientController, "skyLayer", hud.SkyImage, ctx);
            SetRef(ambientController, "candleLayer", hud.CandleImage, ctx);

            SetRef(cursorFeedback, "pointerSourceBehaviour", pointerSource, ctx);

            SetRef(interactionManager, "stateManager", stateManager, ctx);
            SetRef(interactionManager, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(interactionManager, "interactionCamera", roomCamera, ctx);

            // 美术背景：只覆盖有终稿插画的区域，其余房间自动隐藏。
            if (artBackdrop != null)
            {
                var artLibrary = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneArtLibrary>(SceneArtLibraryPath);
                artBackdrop.Bind(artLibrary, roomPresenter, playerLook, ambientController, roomCamera,
                    artBackdrop.GetComponent<SpriteRenderer>());

                // 门位对位：必须排在插画层之后注入，它要读 backdrop 的 distance / 平面姿态。
                var hotspotBinder = artBackdrop.GetComponent<ArtHotspotBinder>();
                if (hotspotBinder != null)
                {
                    hotspotBinder.Bind(roomPresenter, artBackdrop, playerLook, roomCamera);
                }
                else
                {
                    ctx.WireFails.Add("ArtBackdrop 上缺少 ArtHotspotBinder");
                }
            }
            SetRef(interactionManager, "cursorFeedback", cursorFeedback, ctx);
            SetRef(interactionManager, "uiManager", uiManager, ctx);

            var interactableLayer = LayerMask.NameToLayer(PlaceholderArtFactory.InteractableLayerName);
            if (interactableLayer < 0)
            {
                ctx.Mismatches.Add("layer:" + PlaceholderArtFactory.InteractableLayerName + " 不存在");
                interactableLayer = 8;
            }

            SetInt(interactionManager, "interactableLayerMask", 1 << interactableLayer, ctx);

            SetRefList(roomPresenter, "rooms", refs.RoomViews, ctx);
            SetRef(roomPresenter, "fadeOverlay", hud.FadeImage, ctx);
            SetRef(roomPresenter, "playerMarker", playerMarker, ctx);
            SetRef(roomPresenter, "playerLook", playerLook, ctx);
            SetRef(roomPresenter, "hintLabel", hintLabel, ctx);

            // 进门朝向（斜向构图）要靠门表推算，退回要靠状态管理器再走一次那扇门。
            SetRef(roomPresenter, "layout", layout, ctx);
            SetRef(roomPresenter, "stateManager", stateManager, ctx);
            SetRef(hud.BackHotspot, "presenter", roomPresenter, ctx);

            SetRef(playerLook, "stateManager", stateManager, ctx);

            SetRef(debugOverlay, "pointerSourceBehaviour", pointerSource, ctx);
            SetRef(debugOverlay, "stressDirector", stressDirector, ctx);
            SetRef(debugOverlay, "stateManager", stateManager, ctx);
            SetRef(debugOverlay, "sessionRecorder", sessionRecorder, ctx);
            SetRef(debugOverlay, "ambientController", ambientController, ctx);
            SetRef(debugOverlay, "uiManager", uiManager, ctx);
            SetRef(debugOverlay, "ecgGraph", hud.Ecg, ctx);
            SetRef(debugOverlay, "debugLayer", hud.DebugLayer, ctx);
            SetRef(debugOverlay, "debugText", hud.DebugText, ctx);

            // ── 画面层：固定机位插画 + 屏幕空间热点 ───────────────────────────
            // 旧的 3D 房间外壳 / 门板 / 占位色块 / 世界标签全部退场，只保留逻辑物体：
            // 玩家看到的是终稿插画（或程序化占位图），点到的是画面上的 UV 热点。
            var screenArt = UnityEditor.AssetDatabase.LoadAssetAtPath<RoomViewArt>(RoomViewArtFactory.AssetPath);
            if (screenArt == null)
            {
                ctx.WireFails.Add("RoomViewArt 缺失：" + RoomViewArtFactory.AssetPath);
            }

            var screen = roomPresenter.gameObject.AddComponent<ScreenRoomPresenter>();
            SetRef(screen, "art", screenArt, ctx);
            SetRef(screen, "layout", layout, ctx);
            SetRef(screen, "stateManager", stateManager, ctx);
            SetRef(screen, "uiManager", uiManager, ctx);
            SetRef(screen, "roomPresenter", roomPresenter, ctx);
            SetRef(screen, "background", hud.Background, ctx);
            SetRef(screen, "hotspotLayer", hud.HotspotLayer, ctx);
            SetRef(screen, "pageGroup", hud.PageGroup, ctx);
            SetRef(screen, "leftArrow", hud.LeftArrow, ctx);
            SetRef(screen, "rightArrow", hud.RightArrow, ctx);
            SetRef(screen, "roomLabel", hud.RoomName, ctx);
            SetRef(screen, "pageLabel", hud.PageLabel, ctx);
            SetRef(screen, "hoverLabel", hud.HoverLabel, ctx);

            // 扫描控制器（原纯脑机模式）：模式删除后 ScanEnabled 恒 false，此组件保持关闭态。
            var scanController = screen.gameObject.AddComponent<ScanInteractionController>();
            SetRef(scanController, "presenter", screen, ctx);
            SetRef(scanController, "uiManager", uiManager, ctx);
            SetRef(scanController, "stateManager", stateManager, ctx);

            // 3D 表现整层关闭（只关渲染，不关逻辑组件）。
            var genRoot = roomPresenter.transform.parent;
            if (genRoot != null)
            {
                foreach (var renderer in genRoot.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.enabled = false;
                }
            }

            roomCamera.cullingMask = 0;
            roomCamera.clearFlags = CameraClearFlags.SolidColor;
            roomCamera.backgroundColor = Color.black;
            playerLook.enabled = false;
            interactionManager.enabled = false;

            if (artBackdrop != null)
            {
                artBackdrop.enabled = false;
                var binder = artBackdrop.GetComponent<ArtHotspotBinder>();
                if (binder != null)
                {
                    binder.enabled = false;
                }

                var calibrator = artBackdrop.GetComponent<HotspotCalibrator>();
                if (calibrator != null)
                {
                    calibrator.enabled = false;
                }
            }

            if (hud.BackHotspot != null)
            {
                hud.BackHotspot.enabled = false;
                hud.BackHotspot.gameObject.SetActive(false);
            }
        }

        private static StressDirector BuildEeg(Transform managers, BuildContext ctx)
        {
            var eeg = NewChild(managers, EegName);

            var director = eeg.AddComponent<StressDirector>();
            ctx.Stress = director;
            var mock = eeg.AddComponent<MockStressSource>();
            SetRef(director, "source", mock, ctx);

            // 真机接入入口：默认禁用，走查第 ⑦ 步时手动换上并启用。
            var webSocket = NewChild(managers, WebSocketSourceName);
            webSocket.AddComponent<WebSocketStressSource>();
            webSocket.SetActive(false);

            return director;
        }

        // ───────────────────────────── Calibration.unity ─────────────────────────────

        private static void BuildCalibration(BuildContext ctx, StringBuilder summary)
        {
            var scene = OpenOrCreateScene(CalibrationScenePath, ctx);
            ClearGenerated(scene);

            // 场景打开之后再取资产（见 LoadLayout 注释）。
            LoadFont(ctx);
            LoadLayout(ctx);

            var genRoot = new GameObject(GenRootName);
            var gen = genRoot.transform;

            var cameraGo = NewChild(gen, "MainCamera");
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
            cameraGo.AddComponent<AudioListener>();

            var managers = NewChild(gen, ManagersName);
            var pointerSource = managers.AddComponent<LegacyPointerSource>();
            var stressDirector = BuildEeg(managers.transform, ctx);
            var overlay = managers.AddComponent<CalibrationOverlay>();

            var canvasGo = new GameObject("CalibrationCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.SetParent(gen, false);
            Stretch(canvasRt);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 祭坛剪影：屏高下 45%，比纯黑略亮一档，只提供「有个台子」的轮廓。
            var altar = NewUi(canvasRt, "Altar");
            altar.anchorMin = new Vector2(0.15f, 0f);
            altar.anchorMax = new Vector2(0.85f, 0.45f);
            altar.offsetMin = Vector2.zero;
            altar.offsetMax = Vector2.zero;
            AddImage(altar, new Color(0.078f, 0.078f, 0.078f, 1f), false);

            var ringRt = NewFixedUi(canvasRt, "BreathRing", Center, Center, Vector2.zero,
                new Vector2(320f, 320f));
            var ringImage = AddImage(ringRt, new Color(0.86f, 0.84f, 0.78f, 0.9f), false);
            ringImage.sprite = LoadPlaceholderSprite(PlaceholderArtFactory.SpriteRing, ctx);
            ringImage.preserveAspect = true;

            var statusRt = NewFixedUi(canvasRt, "StatusText", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 120f), new Vector2(1400f, 200f));
            var statusText = AddUiText(statusRt, ctx.Font, string.Empty, 30f,
                new Color(0.54f, 0.54f, 0.54f, 1f), TextAlignmentOptions.Center);

            SetRef(overlay, "stressDirector", stressDirector, ctx);
            SetRef(overlay, "breathRing", ringRt, ctx);
            SetRef(overlay, "statusText", statusText, ctx);
            SetRef(overlay, "pointerSourceBehaviour", pointerSource, ctx);
            SetString(overlay, "nextSceneName", "Mansion", ctx);

            SaveScene(scene, CalibrationScenePath);
            summary.AppendLine("scene_calibration=" + CalibrationScenePath);
        }

        // ───────────────────────────── Corridor.unity ─────────────────────────────

        private static void BuildCorridor(BuildContext ctx, StringBuilder summary)
        {
            var scene = OpenOrCreateScene(CorridorScenePath, ctx);
            ClearGenerated(scene);

            var genRoot = new GameObject(GenRootName);
            var gen = genRoot.transform;

            var cameraGo = NewChild(gen, "MainCamera");
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
            cameraGo.AddComponent<AudioListener>();

            var entry = NewChild(gen, "SliceEntrypoint");
            entry.AddComponent<SliceEntrypoint>();

            SaveScene(scene, CorridorScenePath);
            summary.AppendLine("scene_corridor=" + CorridorScenePath);
        }

        private static void ApplyBuildSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(CalibrationScenePath, true),
                new EditorBuildSettingsScene(MansionScenePath, true),
                new EditorBuildSettingsScene(CorridorScenePath, true),
            };

            // 分辨率与全屏策略（只影响下一次构建；运行期由 DisplayBootstrap 兜住）。
            // 旧值 1024×768 是 4:3，和 16:9 的插画完全不合，窗口一开就是黑边 + 拉伸。
            PlayerSettings.defaultScreenWidth = DisplayBootstrap.WindowedWidth;
            PlayerSettings.defaultScreenHeight = DisplayBootstrap.WindowedHeight;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
        }

        // ───────────────────────────── 解析 ─────────────────────────────

        private static bool TryGetAnchor(DoorDefinition door, RoomDefinition room, out Vector2 anchor)
        {
            if (door.roomA != null && string.Equals(door.roomA.roomId, room.roomId, StringComparison.Ordinal))
            {
                anchor = door.anchorA;
                return true;
            }

            if (door.roomB != null && string.Equals(door.roomB.roomId, room.roomId, StringComparison.Ordinal))
            {
                anchor = door.anchorB;
                return true;
            }

            anchor = Vector2.zero;
            return false;
        }

        /// <summary>
        /// 把 0..1 的墙面锚点转成区域局部坐标（平面 +y = 世界 -z、平面 +x = 世界 -x），
        /// 并沿「指向房中心」的方向内缩。内缩后至少离中心 0.5 单位，
        /// 避免小房间把站位压到房间正中。
        /// </summary>
        private static Vector3 ToLocal(RoomDefinition room, Vector2 anchor, float inset)
        {
            var local = new Vector3(
                -(anchor.x - 0.5f) * room.size.x,
                0f,
                -(anchor.y - 0.5f) * room.size.y);

            var length = local.magnitude;
            if (length < 0.0001f)
            {
                return Vector3.zero;
            }

            var allowed = Mathf.Max(0.5f, length - 0.5f);
            var actual = Mathf.Min(inset, allowed);
            return local * ((length - actual) / length);
        }

        /// <summary>
        /// 道具在房内的落点。平面坐标照旧，但换成 3D 局部坐标并抬到对应高度：
        /// 道具不再是「地上的色块」，而是站在房间里、大约人眼高度的占位体。
        /// </summary>
        private static Vector3 PropLocalPosition(RoomDefinition room, string propId, int index)
        {
            Vector2 placement;
            if (!PropPlacements.TryGetValue(propId, out placement))
            {
                // 兜底：从左到右排开，别叠在一起。
                placement = new Vector2(-3f + index * 1.6f, -3.2f);
            }

            // 与房间根节点同一套镜像：平面 +x（东）→ 局部 -x。
            return new Vector3(-placement.x, PropHeight(propId), -placement.y);
        }

        /// <summary>道具的摆放高度（米）。眼睛最高，香炉最矮。</summary>
        private static float PropHeight(string propId)
        {
            EyeKind eye;
            if (PlaceholderSpec.TryParseEyePropId(propId, out eye))
            {
                return 1.7f;
            }

            // 读物统一高度（纸条 / 册子 / 残书 / 物灵考同书的高度）。
            if (propId.StartsWith("readable_", StringComparison.Ordinal))
            {
                return 1.05f;
            }

            switch (propId)
            {
                case "corpse": return 1.0f;
                case "incense_burner": return 0.55f;
                case "candle": return 0.9f;
                case "note": return 1.15f;
                case "red_paper_seal": return 1.15f;
                case OrganBoxPropId: return 1.0f;
                case ReadablePropId: return 1.05f;
                case "key_bedroom_pickup": return 0.95f;
                case "dry_well": return 0.7f;
                default: return 1.0f;
            }
        }

        /// <summary>
        /// 让物体的<b>可读面</b>水平朝向房间中心：TMP / sprite 的可读面在自身 -Z 侧，
        /// 因此朝外（背离房心）的才是 +Z 法线。
        ///
        /// 运行时 <see cref="BillboardToCamera"/> 会把这个朝向覆盖成「正对镜头」，
        /// 这里保留是为了编辑态（未进 Play）也能看到合理的初始朝向。
        /// </summary>
        private static void FaceRoomCenter(Transform instance, Vector3 localPosition)
        {
            var direction = new Vector3(localPosition.x, 0f, localPosition.z);
            if (direction.sqrMagnitude < 0.0001f)
            {
                instance.localRotation = Quaternion.identity;
                return;
            }

            var yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            instance.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>
        /// 给房间里的纸片（道具色块 / 眼睛 / 书 / 机关盒 / 钥匙）挂上「正对镜头」的朝向修正。
        /// 墙、门板、房间外壳一律不挂 —— 它们必须跟着墙走。
        /// </summary>
        private static void AttachBillboard(Transform target)
        {
            if (target != null && target.GetComponent<BillboardToCamera>() == null)
            {
                target.gameObject.AddComponent<BillboardToCamera>();
            }
        }

        /// <summary>
        /// 把占位 prefab 自带的 2D 碰撞体换成 3D <see cref="BoxCollider"/>，
        /// 让第一人称射线能命中（2D 碰撞体在 3D 射线里完全不存在）。
        /// </summary>
        private static void EnsureInteractableCollider(GameObject instance, Vector2 size)
        {
            var colliders2D = instance.GetComponentsInChildren<Collider2D>(true);
            for (var i = 0; i < colliders2D.Length; i++)
            {
                UnityEngine.Object.DestroyImmediate(colliders2D[i]);
            }

            var box = instance.GetComponent<BoxCollider>();
            if (box == null)
            {
                box = instance.AddComponent<BoxCollider>();
            }

            box.isTrigger = true;
            box.center = Vector3.zero;
            box.size = new Vector3(Mathf.Max(0.1f, size.x), Mathf.Max(0.1f, size.y), 0.3f);
        }

        /// <summary>从 prefab 的 Block 子物体读占位体的宽高（prefab 都是 1×1 sprite + localScale）。</summary>
        private static Vector2 BlockSize(GameObject instance)
        {
            var block = instance.transform.Find(PlaceholderArtFactory.BlockChildName);
            if (block == null)
            {
                return Vector2.one;
            }

            var scale = block.localScale;
            return new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }

        private static PuzzleDefinition ResolvePuzzle(MansionLayout layout, RoomDefinition room)
        {
            if (layout == null || layout.puzzles == null)
            {
                return null;
            }

            for (var i = 0; i < layout.puzzles.Length; i++)
            {
                var puzzle = layout.puzzles[i];
                if (puzzle == null)
                {
                    continue;
                }

                if (string.Equals(puzzle.hostRoomId, room.roomId, StringComparison.Ordinal))
                {
                    return puzzle;
                }
            }

            for (var i = 0; i < layout.puzzles.Length; i++)
            {
                if (layout.puzzles[i] != null)
                {
                    return layout.puzzles[i];
                }
            }

            return null;
        }

        private static ReadableDefinition ResolveReadable(MansionLayout layout, RoomDefinition room)
        {
            if (layout == null || layout.readables == null)
            {
                return null;
            }

            for (var i = 0; i < layout.readables.Length; i++)
            {
                var readable = layout.readables[i];
                if (readable == null)
                {
                    continue;
                }

                if (string.Equals(readable.hostRoomId, room.roomId, StringComparison.Ordinal))
                {
                    return readable;
                }
            }

            for (var i = 0; i < layout.readables.Length; i++)
            {
                if (layout.readables[i] != null)
                {
                    return layout.readables[i];
                }
            }

            return null;
        }

        private static EyeKind[] ResolveInitialLayout(MansionLayout layout)
        {
            if (layout != null && layout.puzzles != null)
            {
                for (var i = 0; i < layout.puzzles.Length; i++)
                {
                    var puzzle = layout.puzzles[i];
                    if (puzzle != null && puzzle.initialLayout != null && puzzle.initialLayout.Length >= 4)
                    {
                        return puzzle.initialLayout;
                    }
                }
            }

            return new[] { EyeKind.Vertical, EyeKind.Round, EyeKind.Closed, EyeKind.Blank };
        }

        // ───────────────────────────── 场景/资源 ─────────────────────────────

        private static Scene OpenOrCreateScene(string assetPath, BuildContext ctx)
        {
            var absolute = ToAbsolutePath(assetPath);
            if (File.Exists(absolute))
            {
                try
                {
                    return EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Single);
                }
                catch (Exception ex)
                {
                    ctx.Log.AppendLine("WARN: OpenScene 失败，回落 NewScene：" + ex.Message);
                }
            }

            return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static void ClearGenerated(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            for (var i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                {
                    continue;
                }

                if (!string.Equals(roots[i].name, GenRootName, StringComparison.Ordinal))
                {
                    continue;
                }

                UnityEngine.Object.DestroyImmediate(roots[i]);
            }
        }

        private static void SaveScene(Scene scene, string assetPath)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, assetPath);
        }

        private static string ToAbsolutePath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return assetPath;
            }

            // Application.dataPath 形如 D:/GameDev/06_Projects/PaperCoffin/Assets（正斜杠、无尾随斜杠）。
            if (assetPath.StartsWith("Assets", StringComparison.Ordinal))
            {
                return Application.dataPath + assetPath.Substring("Assets".Length);
            }

            return assetPath;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder) || AssetDatabase.IsValidFolder(assetFolder))
            {
                return;
            }

            var index = assetFolder.LastIndexOf('/');
            if (index <= 0)
            {
                return;
            }

            var parent = assetFolder.Substring(0, index);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, assetFolder.Substring(index + 1));
        }

        private static GameObject LoadPrefab(string prefabName, BuildContext ctx)
        {
            if (string.IsNullOrEmpty(prefabName))
            {
                return null;
            }

            var path = PlaceholderArtFactory.ArtRoot + "/" + prefabName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                ctx.MissingPrefabs.Add(prefabName);
            }

            return prefab;
        }

        /// <summary>
        /// 从正式素材库按文件名 id 取 Sprite。素材库缺失或 id 不存在时返回 null，
        /// 调用方一律有占位兜底，绝不因美术缺失阻断场景重建。
        /// </summary>
        private static Sprite LoadUiSprite(string artId)
        {
            var library = AssetDatabase.LoadAssetAtPath<ItemArtLibrary>(ItemArtLibraryPath);
            return library != null ? library.Find(artId) : null;
        }

        /// <summary>按文件名（不含扩展名）取 BGM 曲目。缺失返回 null，音频组件对 null 曲目自动跳过。</summary>
        private static AudioClip LoadBgmClip(string clipName)
        {
            return AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/BGM/" + clipName + ".mp3");
        }

        /// <summary>按文件名（不含扩展名）取纸灵素材。缺失返回 null，调用方自行兜底。</summary>
        private static Sprite LoadSpiritSprite(string fileName)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Spirit/" + fileName + ".png");
        }

        private static Sprite LoadPlaceholderSprite(string spriteName, BuildContext ctx)
        {
            var path = PlaceholderArtFactory.SpriteRoot + "/" + spriteName + ".asset";
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            for (var i = 0; i < assets.Length; i++)
            {
                var sprite = assets[i] as Sprite;
                if (sprite != null)
                {
                    return sprite;
                }
            }

            ctx.MissingPrefabs.Add("sprite:" + spriteName);
            return null;
        }

        private static GameObject InstantiatePrefab(GameObject prefab, Transform parent, string name)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            return instance;
        }

        // ───────────────────────────── 节点构造 ─────────────────────────────

        private static GameObject NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static RectTransform NewUi(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Stretch(rt);
            return rt;
        }

        private static RectTransform NewFixedUi(Transform parent, string name, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size)
        {
            var rt = NewUi(parent, name);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
            return rt;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = Center;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
        }

        private static void TopStretch(RectTransform rt, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, -height);
            rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(0f, height);
        }

        private static Image AddImage(RectTransform rt, Color color, bool raycastTarget)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private static TextMeshProUGUI AddUiText(RectTransform rt, TMP_FontAsset font, string content,
            float size, Color color, TextAlignmentOptions alignment)
        {
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        private static void ApplyText(TMP_Text text, TMP_FontAsset font, string content, float size,
            Color color, TextAlignmentOptions alignment, int sortingOrder, float labelScale = 0f)
        {
            if (text == null)
            {
                return;
            }

            text.font = font;
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;

            // 世界标签一律不换行：prefab 里的 Label 矩形是按短标签预留的，
            // 「卧室开门钥匙」这种长名字会被逐字折行，而行距小于字高 → 糊成一个方块。
            text.textWrappingMode = TextWrappingModes.NoWrap;

            // 世界空间 TMP（TextMeshPro）的层序在 MeshRenderer 上；UGUI 版（TextMeshProUGUI）
            // 没有 Renderer，用 Canvas 排序即可，这里跳过。
            var textRenderer = text.GetComponent<Renderer>();
            if (textRenderer != null)
            {
                textRenderer.sortingOrder = sortingOrder;
            }

            text.raycastTarget = false;

            if (text.rectTransform != null)
            {
                text.rectTransform.localScale = Vector3.one * (labelScale > 0f ? labelScale : PlaceholderSpec.WorldLabelScale);
            }

            // 世界标签永远正对成像平面：单面 quad 上的字一旦斜看就被压成一条线
            // （侧墙上的区域名、站在墙角看道具名都会这样）。
            if (textRenderer != null && text.GetComponent<BillboardToCamera>() == null)
            {
                text.gameObject.AddComponent<BillboardToCamera>();
            }
        }

        private static Button MakeButton(RectTransform parent, string name, Vector2 anchor, Vector2 pivot,
            Vector2 position, Vector2 size, string label, BuildContext ctx)
        {
            var rt = NewFixedUi(parent, name, anchor, pivot, position, size);
            var image = AddImage(rt, new Color(0.17f, 0.16f, 0.16f, 1f), true);

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            var labelRt = NewUi(rt, "Text");
            AddUiText(labelRt, ctx.Font, label, 26f, new Color(0.92f, 0.90f, 0.86f, 1f),
                TextAlignmentOptions.Center);
            return button;
        }

        private static TMP_Text FindChildText(Transform parent, string childName)
        {
            var child = parent.Find(childName);
            return child == null ? null : child.GetComponent<TMP_Text>();
        }

        private static void SetLocalY(RectTransform rt, float y)
        {
            if (rt == null)
            {
                return;
            }

            var current = rt.localPosition;
            rt.localPosition = new Vector3(current.x, y, current.z);
        }

        // ───────────────────────────── 序列化连线 ─────────────────────────────

        private static void SetRef(UnityEngine.Object target, string fieldName, UnityEngine.Object value,
            BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            if (value == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 值为空");
                return;
            }

            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRefList(UnityEngine.Object target, string fieldName, IList values,
            BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            property.arraySize = values.Count;
            for (var i = 0; i < values.Count; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i] as UnityEngine.Object;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(UnityEngine.Object target, string fieldName, int value, BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetStr(UnityEngine.Object target, string fieldName, string value, BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            property.stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(UnityEngine.Object target, string fieldName, float value,
            BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            if (property.propertyType != SerializedPropertyType.Float)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 不是 float");
                return;
            }

            property.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(UnityEngine.Object target, string fieldName, string value,
            BuildContext ctx)
        {
            if (target == null)
            {
                ctx.WireFails.Add("target=null -> " + fieldName);
                return;
            }

            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                ctx.WireFails.Add(target.GetType().Name + "." + fieldName + " 字段不存在");
                return;
            }

            property.stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEyePieces(PuzzleBoxPanel panel, EyeKind[] kinds, UnityEngine.Object[] roots,
            UnityEngine.Object[] shapes, UnityEngine.Object[] pupils, UnityEngine.Object[] names,
            BuildContext ctx)
        {
            if (panel == null)
            {
                ctx.WireFails.Add("PuzzleBoxPanel=null");
                return;
            }

            var serialized = new SerializedObject(panel);
            var property = serialized.FindProperty("pieces");
            if (property == null)
            {
                ctx.WireFails.Add("PuzzleBoxPanel.pieces 字段不存在");
                return;
            }

            property.arraySize = kinds.Length;
            for (var i = 0; i < kinds.Length; i++)
            {
                var element = property.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("kind").intValue = (int)kinds[i];
                element.FindPropertyRelative("root").objectReferenceValue = roots[i];
                element.FindPropertyRelative("eyeShape").objectReferenceValue = shapes[i];
                element.FindPropertyRelative("pupilShape").objectReferenceValue = pupils[i];
                element.FindPropertyRelative("nameLabel").objectReferenceValue = names[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────────── 报告 ─────────────────────────────

        private static void Expect(BuildContext ctx, string label, int actual, int expected)
        {
            if (actual != expected)
            {
                ctx.Mismatches.Add(label + "=" + actual + " 期望 " + expected);
            }
        }

        private static void WriteReport(bool ok, BuildContext ctx, string summary)
        {
            var builder = new StringBuilder();
            builder.AppendLine("MANSIONBUILD_RESULT=" + (ok ? "OK" : "FAIL"));
            builder.Append(summary);
            builder.AppendLine("prefab_missing=" + ctx.MissingPrefabs.Count + " " + Join(ctx.MissingPrefabs));
            builder.AppendLine("unhandled_prop_ids=" + ctx.UnhandledProps.Count + " " + Join(ctx.UnhandledProps));
            builder.AppendLine("wire_fail=" + ctx.WireFails.Count);
            for (var i = 0; i < ctx.WireFails.Count; i++)
            {
                builder.AppendLine("  WIRE_FAIL=" + ctx.WireFails[i]);
            }

            builder.AppendLine("mismatch=" + ctx.Mismatches.Count);
            for (var i = 0; i < ctx.Mismatches.Count; i++)
            {
                builder.AppendLine("  MISMATCH=" + ctx.Mismatches[i]);
            }

            builder.AppendLine("--- log ---");
            builder.Append(ctx.Log);

            try
            {
                var directory = Path.GetDirectoryName(ResultPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(ResultPath, builder.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Debug.LogError("[PaperCoffin] 写报告失败：" + ex.Message);
            }
        }

        private static string Join(List<string> values)
        {
            if (values == null || values.Count == 0)
            {
                return "[]";
            }

            return "[" + string.Join(", ", values.ToArray()) + "]";
        }

        // ───────────────────────────── 上下文 ─────────────────────────────

        private sealed class BuildContext
        {
            public readonly StringBuilder Log = new StringBuilder();
            public readonly List<string> MissingPrefabs = new List<string>();
            public readonly List<string> UnhandledProps = new List<string>();
            public readonly List<string> WireFails = new List<string>();
            public readonly List<string> Mismatches = new List<string>();

            public MansionLayout Layout;
            public TMP_FontAsset Font;
            public string FontName;
            public StressDirector Stress;
            public ComposureManager Composure;
            public IncenseManager Incense;
            public ScaleManager Scale;
            public BookHotkey BookHotkey;
            public StandoffController Standoff;
            public GhostDirector Ghost;
            public PhoneEventController PhoneEvent;
            public GameObject SkullVisual;
            public SaveManager Save;
            public SessionRecorder SessionRecorder;
            public UIManager Ui;
        }

        private sealed class MansionRefs
        {
            public readonly List<RoomView> RoomViews = new List<RoomView>();
            public Transform PuzzleBoxTransform;
            public int EntryPoints;
            public int DoorHotspots;
            public int Eyes;
            public int PuzzleBoxes;
            public int Readables;
            public int Pickups;
        }

        private sealed class HudRefs
        {
            public Canvas Canvas;
            public RectTransform CanvasRect;
            public Image Background;
            public RectTransform HotspotLayer;
            public CanvasGroup PageGroup;
            public Button LeftArrow;
            public Button RightArrow;
            public TMP_Text RoomName;
            public TMP_Text PageLabel;
            public TMP_Text HoverLabel;
            public TMP_Text VitalsText;
            public VitalsHud Vitals;
            public Button BackpackButton;
            public Image FadeImage;
            public Image VignetteImage;
            public Image FogImage;
            public Image SkyImage;
            public Image CandleImage;
            public Image StressBarImage;
            public StressAmbientBar StressBar;
            public StatusLabel Status;
            public TMP_Text StatusText;
            public EcgGraph Ecg;
            public AudioStatusLabel AudioStatus;
            public TMP_Text AudioText;
            public DegradedBanner Degraded;
            public ReadablePanel Readable;
            public PuzzleBoxPanel PuzzleBox;
            public CursorFeedback Cursor;
            public RectTransform CursorRect;
            public Image CursorImage;
            public GameObject DebugLayer;
            public TMP_Text DebugText;
            public BackHotspot BackHotspot;
            public NoticeBoard NoticeBoard;
            public ScalePanel Scale;
            public StandoffPanel Standoff;
            public ConfirmPanel Confirm;
            public EndingChoicePanel EndingChoice;
            public ModeSelectPanel ModeSelect;
            public InventoryPanel Inventory;
            public IntroScreen Intro;
        }
    }
}
