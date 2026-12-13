using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 体验打磨的运行期聚合层（走查报告里其余维度的实现入口）。
    ///
    /// 设计取舍：为了不改动既有 Mansion.unity 预制体（避免脆弱的手工接线），
    /// 本组件在场景加载后以 <see cref="RuntimeInitializeOnLoadMethod"/> 自举，
    /// 在 Canvas 下动态创建所有叠加层与面板，并订阅 <see cref="GameEvents"/>。
    /// 全部为可空保护，缺 Canvas / 缺引用时静默退场，绝不拖累核心玩法。
    ///
    /// 覆盖：美术 2 环境提示、音效 2 受伤血闪 + 插香暖色、玩法 5 死亡叙事卡、
    /// UI 3 方位锚点、UI 4 已访问房间快速跳转、UI 6 暂停/帮助说明、
    /// 引导 1 起始卧室常驻操作提示、其他 B 剧情弱提示、其他 D 无障碍（减少闪烁）。
    /// </summary>
    [AddComponentMenu("PaperCoffin/GameplayPolish")]
    public sealed class GameplayPolish : MonoBehaviour, ISceneUiRebindable, ISceneEventReattachable
    {
        private static bool spawned;

        private GameStateManager stateManager;
        private UIManager uiManager;
        private Canvas rootCanvas;

        private Image telegraphImage;
        private Image damageImage;
        private Image incenseImage;
        private CanvasGroup deathGroup;
        private TMP_Text deathText;
        private TMP_Text orientationText;
        private TMP_Text hintText;
        private CanvasGroup mapGroup;
        private Transform mapListRoot;
        private CanvasGroup helpGroup;
        private CanvasGroup pauseGroup;

        private float telegraphTarget;
        private float damageRemain;
        private float incenseRemain;
        private float deathRemain;
        private bool ghostNear;
        private bool reduceMotion;

        private readonly List<string> builtMapRooms = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            // 每个场景加载只自举一次；旧实例随场景卸载走 OnDestroy 退订。
            if (spawned)
            {
                return;
            }

            spawned = true;
            var go = new GameObject("GameplayPolish", typeof(GameplayPolish));
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            RebindToScene();
            SceneUiRebinder.Register(this);
            SceneUiRebinder.RegisterEvents(this);
            ReattachSceneEvents();
        }

        private void OnDestroy()
        {
            SceneUiRebinder.Unregister(this);
            SceneUiRebinder.UnregisterEvents(this);
            Unsubscribe();
            spawned = false;
        }

        /// <summary>GameEvents.Clear() 之后重挂订阅，保证换场景后演出仍生效。</summary>
        public void ReattachSceneEvents()
        {
            Unsubscribe();
            Subscribe();
        }

        /// <summary>
        /// 随场景重新取管理器与 HudCanvas 并重建叠加层。
        /// 旧实现只在首发场景（发布版 = Calibration）取一次，那里根本没有
        /// GameStateManager / UIManager，于是 Update 第一行就 return，
        /// 帮助面板、受伤血闪、死亡卡、暗角预警在 exe 里全都不生效。
        /// </summary>
        public void RebindToScene()
        {
            var sm = FindFirstObjectByType<GameStateManager>();
            var ui = FindFirstObjectByType<UIManager>();
            var canvas = RuntimeUiCanvas.Resolve();

            if (canvas == null)
            {
                rootCanvas = null;
                stateManager = sm;
                uiManager = ui;
                enabled = false;
                return;
            }

            bool same = sm == stateManager && ui == uiManager && canvas == rootCanvas
                        && telegraphImage != null && helpGroup != null && pauseGroup != null;
            if (same) return;

            stateManager = sm;
            uiManager = ui;
            rootCanvas = canvas;
            enabled = true;
            DestroyOverlays();
            BuildOverlays();
        }

        private void DestroyOverlays()
        {
            if (telegraphImage != null) Destroy(telegraphImage.gameObject);
            if (damageImage != null) Destroy(damageImage.gameObject);
            if (incenseImage != null) Destroy(incenseImage.gameObject);
            if (deathGroup != null) Destroy(deathGroup.gameObject);
            if (mapGroup != null) Destroy(mapGroup.gameObject);
            if (helpGroup != null) Destroy(helpGroup.gameObject);
            if (pauseGroup != null) Destroy(pauseGroup.gameObject);
            if (orientationText != null) Destroy(orientationText.gameObject);
            if (hintText != null) Destroy(hintText.gameObject);
            telegraphImage = damageImage = incenseImage = null;
            deathGroup = mapGroup = helpGroup = pauseGroup = null;
            deathText = orientationText = hintText = null;
            mapListRoot = null;
            builtMapRooms.Clear();
        }

        private void Subscribe()
        {
            GameEvents.GhostNearby += HandleGhostNearby;
            GameEvents.DamageFlash += HandleDamageFlash;
            GameEvents.IncensePlaced += HandleIncensePlaced;
            GameEvents.PlayerDied += HandlePlayerDied;
            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.ItemAcquired += HandleItemAcquired;
            GameEvents.SaveLoaded += HandleSaveLoaded;
            GameEvents.PhaseChanged += HandlePhaseChanged;
            GameEvents.ComposureChanged += HandleComposureChanged;
        }

        private void Unsubscribe()
        {
            GameEvents.GhostNearby -= HandleGhostNearby;
            GameEvents.DamageFlash -= HandleDamageFlash;
            GameEvents.IncensePlaced -= HandleIncensePlaced;
            GameEvents.PlayerDied -= HandlePlayerDied;
            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.ItemAcquired -= HandleItemAcquired;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
            GameEvents.PhaseChanged -= HandlePhaseChanged;
            GameEvents.ComposureChanged -= HandleComposureChanged;
        }

        // ───────────────────────────── 叠加层构建 ─────────────────────────────

        private void BuildOverlays()
        {
            telegraphImage = MakeFullScreenImage("Telegraph", new Color(0.02f, 0.0f, 0.0f, 0f), 5);
            damageImage = MakeFullScreenImage("DamageFlash", new Color(0.55f, 0.02f, 0.02f, 0f), 30);
            incenseImage = MakeFullScreenImage("IncenseWarm", new Color(0.95f, 0.55f, 0.18f, 0f), 25);

            deathGroup = MakePanel("DeathCard", 40, out var deathGO);
            deathText = MakeText(deathGO.transform, "你的意识被撕开了一道缝……", 28, TextAlignmentOptions.Center);

            orientationText = MakeText(rootCanvas.transform, string.Empty, 20, TextAlignmentOptions.Center);
            var ortRT = (RectTransform)orientationText.transform;
            ortRT.anchorMin = new Vector2(0.5f, 0.96f);
            ortRT.anchorMax = new Vector2(0.5f, 0.96f);
            ortRT.anchoredPosition = Vector2.zero;

            hintText = MakeText(rootCanvas.transform, string.Empty, 18, TextAlignmentOptions.Left);
            var hintRT = (RectTransform)hintText.transform;
            hintRT.anchorMin = new Vector2(0.02f, 0.06f);
            hintRT.anchorMax = new Vector2(0.02f, 0.06f);
            hintRT.anchoredPosition = Vector2.zero;

            mapGroup = MakePanel("RoomJump", 45, out var mapGO);
            MakeText(mapGO.transform, "已访问的安全处（点按快速返回）", 20, TextAlignmentOptions.Center);
            var list = new GameObject("List", typeof(RectTransform));
            list.transform.SetParent(mapGO.transform, false);
            mapListRoot = list.transform;

            helpGroup = MakePanel("Help", 46, out var helpGO);
            // G-4：帮助页按剧本说明书全文重写（本土化），面板放大容纳正文。
            var helpRt = (RectTransform)helpGO.transform;
            helpRt.sizeDelta = new Vector2(980f, 640f);
            var helpBody = MakeText(helpGO.transform, BuildHelpText(), 17, TextAlignmentOptions.TopLeft);
            var helpBodyRt = (RectTransform)helpBody.transform;
            helpBodyRt.anchoredPosition = new Vector2(0f, -52f);
            helpBodyRt.sizeDelta = new Vector2(900f, 560f);

            // Esc 暂停菜单：以前工程里根本没有「Esc 呼出菜单」，Esc 只被各面板用来关闭自己。
            // 发布版叠加层又整体失效，于是玩家按 Esc 什么都不出现。这里与帮助页同层自建，
            // 编辑器与正式构建走同一套 Canvas + TMP，换场景由 RebindToScene 重建。
            pauseGroup = MakePanel("PauseMenu", 47, out var pauseGO);
            ((RectTransform)pauseGO.transform).sizeDelta = new Vector2(520f, 420f);
            var pauseTitle = MakeText(pauseGO.transform, "暂  停", 32, TextAlignmentOptions.Center);
            var pauseTitleRt = (RectTransform)pauseTitle.transform;
            pauseTitleRt.anchoredPosition = new Vector2(0f, 150f);
            pauseTitleRt.sizeDelta = new Vector2(480f, 60f);
            MakeMenuButton(pauseGO.transform, "继续游戏", 70f, TogglePause);
            MakeMenuButton(pauseGO.transform, "操作帮助", 4f, delegate { TogglePause(); ToggleHelp(); });
            MakeMenuButton(pauseGO.transform, "快速返回", -62f, delegate { TogglePause(); ToggleMap(); });
            MakeMenuButton(pauseGO.transform, "退出游戏", -128f, Application.Quit);
            var pauseHint = MakeText(pauseGO.transform, "Esc 打开 / 关闭此菜单", 17, TextAlignmentOptions.Center);
            var pauseHintRt = (RectTransform)pauseHint.transform;
            pauseHintRt.anchoredPosition = new Vector2(0f, -180f);
            pauseHintRt.sizeDelta = new Vector2(480f, 34f);

            HideAllTransient();
        }

        /// <summary>
        /// G-4 说明书（剧本 HelpUI 全文 → 本土化：术语=心气/积温/插香，按键=本作实际，
        /// 蜡烛=单支一次驱灵；两模式口径，已删除纯脑机）。
        /// </summary>
        private static string BuildHelpText()
        {
            return "【玩法目标】收集 红纸、蜡烛、骨粉、毛笔 四件祭物，在中堂完成仪式，把「它」送回锁灵阵。集齐前会有「它」出没，注意保持心气。\n" +
                   "【心气与积温】心气＝命。心气掉光即死，回到最近一次插香的房间重来，心气上限还会永久下降一格。积温＝心气条右侧的火苗：火苗越满积温越高，每降一点就从火苗顶端削去一分。香炉燃香时积温缓缓上升，涨满心气 +1。电话响铃必须去接，久不接听会流失积温。\n" +
                   "【操作方式】A/D 或 ← → 转头 · 屏幕左右箭头切换视向 · 点击门扉移动 · 左键点击可疑物品交互 · B 背包 · Esc 暂停菜单（面板内 Esc 关闭）。可交互物中心有缓慢呼吸的暖色亮点；Tab 打开/关闭快速返回。\n" +
                   "【香炉 = 存档点】插香会保存当前进度并持续聚气。但香是消耗品，省着用。一香：灵不敢进于此室；二香：出室一时辰内，遇灵之机大减；三香：香火护及四邻，灵不敢贸然靠近。心气越低，香炉聚气越快——它怕你死在这里，帮你续命。\n" +
                   "【仪式与压力】顶部「压力」条实时反映你的紧张程度（脑环连接时为真实脑波，未连接时为游戏内模拟；开场校准先测静息、再引导深呼吸，呼吸起伏不会被当成害怕）。压力超过 70%，宅子会回应你的恐惧——暗角加深、血色晕染、心跳声起。遭遇纸灵、被袭击都会让压力骤升。\n" +
                   "【关于「它」】对峙时：把光标停在缝合口上别移开，直到缝线崩开。蜡烛只此一次：按住 C 或点蜡烛按钮可驱散它（或被袭击时自动护你一次），驱散后蜡烛留包但失效，并掉落红纸——剩下的，靠你的心气撑到仪式完成。\n" +
                   "【重要物品】残缺的钥匙 / 残缺的书：去起始卧室天平『以物易物』（各需一颗灵眼）。灵眼：骷髅与书房书架深处各一颗。主厅箱子钥匙：祠堂供桌。中堂钥匙：祠堂机关盒（解法在完整日记末页）。骷髅头：中央走廊电话事件后出现。毛笔：中堂。\n" +
                   "【按键速查】Tab 快速返回 · H 本帮助 · F9 减少闪烁（无障碍）· F11 全屏。";
        }

        private Image MakeFullScreenImage(string name, Color color, int siblingIndex)
        {
            var go = new GameObject(name, typeof(Image));
            go.transform.SetParent(rootCanvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.SetSiblingIndex(siblingIndex);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private CanvasGroup MakePanel(string name, int siblingIndex, out GameObject panelGO)
        {
            panelGO = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            panelGO.transform.SetParent(rootCanvas.transform, false);
            var rt = (RectTransform)panelGO.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(720f, 420f);
            rt.SetSiblingIndex(siblingIndex);
            var grp = panelGO.GetComponent<CanvasGroup>();
            grp.alpha = 0f;
            grp.blocksRaycasts = false;
            grp.interactable = false;
            var bg = panelGO.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.04f, 0.06f, 0.92f);
            bg.raycastTarget = true;
            return grp;
        }

        private static TMP_Text MakeText(Transform parent, string content, int size, TextAlignmentOptions align)
        {
            var go = new GameObject("Txt", typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -120f);
            rt.sizeDelta = new Vector2(640f, 360f);
            var txt = go.GetComponent<TextMeshProUGUI>();
            // 运行时新建的 TMP 文本默认取 LiberationSans（无中文字形）→ 方框/乱码。
            // 显式挂中文字体；ChineseFontBootstrap 也已把它设为全局默认，这里是双保险。
            var chineseFont = ChineseFontBootstrap.ChineseFont;
            if (chineseFont != null)
            {
                txt.font = chineseFont;
            }

            txt.text = content;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            // 关键：运行时新建的 TMP 文本默认 raycastTarget=true。
            // orientationText 是 640×360、锚在 (0.5, 0.96)，正好盖住画面顶部中央
            // —— 书房灵眼热点（UV y=0.80~0.96）被它整块吞掉，表现为「四芒星看得见、
            // 却点不到、拿不到灵眼」（用户反馈 #5）。所有叠加文字一律不吃射线。
            txt.raycastTarget = false;
            return txt;
        }

        private static void MakeMenuButton(Transform parent, string label, float y, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(360f, 56f);
            var image = go.GetComponent<Image>();
            image.color = new Color(0.16f, 0.15f, 0.16f, 0.96f);
            image.raycastTarget = true;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            var text = MakeText(go.transform, label, 22, TextAlignmentOptions.Center);
            var trt = (RectTransform)text.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            trt.anchoredPosition = Vector2.zero;
        }

        /// <summary>ESC 暂停菜单开关；打开时收起帮助 / 快速返回，避免面板叠在一起。</summary>
        private void TogglePause()
        {
            if (pauseGroup == null) return;
            var open = pauseGroup.alpha < 0.5f;
            pauseGroup.alpha = open ? 1f : 0f;
            pauseGroup.blocksRaycasts = open;
            pauseGroup.interactable = open;
            if (!open) return;
            if (helpGroup != null)
            {
                helpGroup.alpha = 0f;
                helpGroup.blocksRaycasts = false;
            }
            if (mapGroup != null)
            {
                mapGroup.alpha = 0f;
                mapGroup.blocksRaycasts = false;
            }
        }

        private void HideAllTransient()
        {
            if (deathGroup != null)
            {
                deathGroup.alpha = 0f;
                deathGroup.blocksRaycasts = false;
            }

            if (mapGroup != null)
            {
                mapGroup.alpha = 0f;
                mapGroup.blocksRaycasts = false;
            }

            if (helpGroup != null)
            {
                helpGroup.alpha = 0f;
                helpGroup.blocksRaycasts = false;
            }

            if (pauseGroup != null)
            {
                pauseGroup.alpha = 0f;
                pauseGroup.blocksRaycasts = false;
            }
        }

        // ───────────────────────────── 每帧驱动 ─────────────────────────────

        private void Update()
        {
            if (!enabled || stateManager == null)
            {
                return;
            }

            // 按键：Tab 快速返回面板、H 帮助、F9 无障碍。
            // 主菜单/阅读/背包等模态开着时不响应，免得在标题界面上叠出帮助面板。
            var modalOpen = uiManager != null && uiManager.IsModalOpen;
            // #1：剧情文字显示期间不响应 Tab / H，避免在世界静止时叠出面板。
            var paused = GamePauseContext.IsPaused;

            // ESC 呼出暂停菜单：模态面板（背包/看书/主菜单等）优先自己消费 ESC，
            // 这里只在没有模态面板时接管；再按一次或点「继续游戏」关闭。
            // 校准场景没有游戏状态/UI 入口，不该在这里弹出游戏菜单。
            if (!modalOpen && stateManager != null && uiManager != null
                && Input.GetKeyDown(KeyCode.Escape))
            {
                TogglePause();
            }

            if (!modalOpen && !paused && Input.GetKeyDown(KeyCode.Tab))
            {
                ToggleMap();
            }

            if (!modalOpen && !paused && Input.GetKeyDown(KeyCode.H))
            {
                ToggleHelp();
            }

            if (Input.GetKeyDown(KeyCode.F9))
            {
                reduceMotion = !reduceMotion;
                HotspotGlint.ReduceMotion = reduceMotion;
                if (stateManager != null)
                {
                    var ui = FindObjectOfType<UIManager>();
                    if (ui != null)
                    {
                        ui.ShowNotice(reduceMotion ? "已开启：减少闪烁（无障碍）。" : "已关闭：减少闪烁。");
                    }
                }
            }

            // 环境提示（美术 2）：纸灵邻近时暗角变红变重；否则回到极轻的常驻暗角。
            var targetTelegraph = ghostNear ? 0.42f : 0.12f;
            // 蜡烛 / 火光般的轻微呼吸（减少闪烁时关闭，避免频闪）。
            if (ghostNear && !reduceMotion && telegraphImage != null)
            {
                targetTelegraph += 0.06f * Mathf.Sin(Time.unscaledTime * 3.1f);
            }

            telegraphTarget = targetTelegraph;
            if (telegraphImage != null)
            {
                var c = telegraphImage.color;
                c.a = Mathf.MoveTowards(c.a, telegraphTarget, Time.unscaledDeltaTime / 0.4f);
                telegraphImage.color = c;
            }

            // 受伤血闪（音效 2）。
            if (damageRemain > 0f && damageImage != null)
            {
                damageRemain -= Time.unscaledDeltaTime;
                var c = damageImage.color;
                c.a = Mathf.Clamp01(damageRemain / 0.25f) * 0.55f;
                damageImage.color = c;
            }

            // 插香暖色覆盖（音效 2）。
            if (incenseRemain > 0f && incenseImage != null)
            {
                incenseRemain -= Time.unscaledDeltaTime;
                var c = incenseImage.color;
                c.a = Mathf.Clamp01(incenseRemain / 0.8f) * 0.30f;
                incenseImage.color = c;
            }

            // 死亡叙事卡（玩法 5）。
            if (deathRemain > 0f && deathGroup != null)
            {
                deathRemain -= Time.unscaledDeltaTime;
                deathGroup.alpha = Mathf.Clamp01(deathRemain / 0.4f);
                if (deathRemain <= 0f)
                {
                    deathGroup.blocksRaycasts = false;
                }
            }
        }

        // ───────────────────────────── 事件处理 ─────────────────────────────

        private void HandleGhostNearby(bool near)
        {
            ghostNear = near;
        }

        private void HandleDamageFlash()
        {
            damageRemain = 0.25f;
        }

        private void HandleIncensePlaced(string roomId)
        {
            incenseRemain = 0.8f;
        }

        private void HandlePlayerDied()
        {
            if (deathGroup == null || deathText == null || stateManager == null || stateManager.State == null)
            {
                return;
            }

            var cap = stateManager.State.composureCap;
            deathText.text = "你的意识被撕开了一道缝……\n\n心气上限如今最多 " + cap + " 格。";
            deathRemain = 2.2f;
            deathGroup.alpha = 1f;
            deathGroup.blocksRaycasts = true;
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            var layout = stateManager != null ? stateManager.Layout : null;
            var room = layout != null ? layout.FindRoom(toRoomId) : null;
            var name = room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : toRoomId;

            if (orientationText != null)
            {
                orientationText.text = name + "　（Tab 快速返回 · H 帮助）";
            }

            PlayRoomFirstVisitLine(toRoomId);

            // 引导 1：起始卧室常驻操作提示。
            if (hintText != null)
            {
                var start = layout != null ? layout.startRoomId : null;
                hintText.text = string.Equals(toRoomId, start, System.StringComparison.Ordinal)
                    ? "A/D（← →）转头 · 左下角退回 · 点发光处互动"
                    : string.Empty;
            }
        }

        // ───────────────────── G-7 房间初见旁白 ─────────────────────

        private static readonly System.Collections.Generic.Dictionary<string, string> FirstVisitLines =
            new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal)
            {
                {
                    "main_hall",
                    "这是房子的厅堂。迎面，一具尸体被双手横着吊在厅堂中央——整个人都用红纸贴着，脸的位置盖着一只纸人的面，针线沿着脸的轮廓密密缝死。它是谁？这里发生过什么？"
                },
                {
                    "study",
                    "满架的书，落着灰。书桌上摊着一卷没写完的字，墨早已干透。这里像是有人常常读书写字的地方——只是很久没人来过了。"
                },
                {
                    "ancestral_hall",
                    "供桌上一排排牌位，香灰积了厚厚一层。这里是祠堂——这家人把祖宗和亡魂，都供在同一个屋檐下。"
                },
                {
                    // 剧本原句写的是「天井枯井」；本作天井插画是月下空院，按画面本土化改写。
                    "skywell",
                    "天井里落着月光。四面的门洞黑洞洞的，像一张张张开的口。这里安静得能听见自己的心跳。"
                },
                {
                    "central_hall",
                    "房间中央，地面画着一个血色的符号——纹路繁复，像一只摊开的手，又像一只合拢的眼。这是仪式的准备。有人在等我把它做完。"
                },
            };

        private static readonly System.Collections.Generic.HashSet<string> FirstVisitPlayed =
            new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);

        private static void PlayRoomFirstVisitLine(string roomId)
        {
            if (string.IsNullOrEmpty(roomId) || FirstVisitPlayed.Contains(roomId))
            {
                return;
            }

            string line;
            if (!FirstVisitLines.TryGetValue(roomId, out line))
            {
                return;
            }

            FirstVisitPlayed.Add(roomId);
            StoryNarrator.Enqueue(line);
        }

        // ───────────────────── E-2 心气系统旁白 ─────────────────────

        private int lastComposure = -1;
        private bool spokenFearLine;
        private bool spokenRecoverLine;

        private void HandleComposureChanged(int composure)
        {
            var cap = 0;
            if (stateManager != null && stateManager.State != null)
            {
                cap = Mathf.Max(1, stateManager.State.composureCap);
            }

            var fell = lastComposure >= 0 && composure < lastComposure;
            var rose = lastComposure >= 0 && composure > lastComposure;
            lastComposure = composure;

            // 第一档（心气 ≤ 上限的 2/3）：主角台词（仲裁改词）。
            var fearThreshold = Mathf.Max(1, Mathf.RoundToInt(cap * 2f / 3f));
            if (composure <= fearThreshold && composure > 0)
            {
                if (fell && !spokenFearLine)
                {
                    spokenFearLine = true;
                    spokenRecoverLine = false;
                    StoryNarrator.Enqueue("到底什么时候才能逃出这里？", "我");

                    // 第二档（心气只剩 1 格）：一声怪物的吼叫（仲裁：无台词，纯音效）。
                    if (composure <= 1)
                    {
                        Audio.ProceduralSfx.PlayGrowl();
                    }
                }

                return;
            }

            // 第三句：香火聚气回稳（仲裁改词）——从低心气回升时播一次。
            if (rose && spokenFearLine && !spokenRecoverLine)
            {
                spokenRecoverLine = true;
                spokenFearLine = false;
                StoryNarrator.Enqueue("在氤氲香火中，你安心了一些。");
            }
        }

        private void HandleItemAcquired(string itemId)
        {
            // 其他 B：剧情弱提示。拿到残缺的书时，点出「还缺一只眼、去书房」。
            if (string.Equals(itemId, "book_broken", System.StringComparison.Ordinal))
            {
                var ui = FindObjectOfType<UIManager>();
                if (ui != null)
                {
                    ui.ShowNotice("书是残的——还缺一只「眼」。天平要的另一件东西，或许在书房。");
                }
            }
        }

        private void HandleSaveLoaded()
        {
            RebuildMapList();
        }

        private void HandlePhaseChanged(Phase phase)
        {
            if (phase != Phase.Playing)
            {
                if (mapGroup != null)
                {
                    mapGroup.alpha = 0f;
                    mapGroup.blocksRaycasts = false;
                }

                if (helpGroup != null)
                {
                    helpGroup.alpha = 0f;
                    helpGroup.blocksRaycasts = false;
                }
            }
        }

        // ───────────────────────────── 面板开关 ─────────────────────────────

        private void ToggleMap()
        {
            if (mapGroup == null)
            {
                return;
            }

            var open = mapGroup.alpha < 0.5f;
            if (open)
            {
                RebuildMapList();
            }

            mapGroup.alpha = open ? 1f : 0f;
            mapGroup.blocksRaycasts = open;
            mapGroup.interactable = open;
            if (helpGroup != null && open)
            {
                helpGroup.alpha = 0f;
                helpGroup.blocksRaycasts = false;
            }
        }

        private void ToggleHelp()
        {
            if (helpGroup == null)
            {
                return;
            }

            var open = helpGroup.alpha < 0.5f;
            helpGroup.alpha = open ? 1f : 0f;
            helpGroup.blocksRaycasts = open;
            helpGroup.interactable = open;
            if (mapGroup != null && open)
            {
                mapGroup.alpha = 0f;
                mapGroup.blocksRaycasts = false;
            }
        }

        /// <summary>UI 4：列出已访问的「安全处」（插过香 / 绝对安全），点按快速返回。</summary>
        private void RebuildMapList()
        {
            if (mapListRoot == null || stateManager == null || stateManager.State == null)
            {
                return;
            }

            for (var i = mapListRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(mapListRoot.GetChild(i).gameObject);
            }

            var state = stateManager.State;
            var layout = stateManager.Layout;
            var roomIds = new List<string>();
            foreach (var roomId in state.visitedRooms)
            {
                var room = layout != null ? layout.FindRoom(roomId) : null;
                if (room == null)
                {
                    continue;
                }

                var safe = room.ghostNeverEnter || room.everBurningIncense > 0 || state.incenseCount.ContainsKey(roomId);
                if (!safe)
                {
                    continue;
                }

                roomIds.Add(roomId);
            }

            builtMapRooms.Clear();
            builtMapRooms.AddRange(roomIds);

            var y = -40f;
            foreach (var roomId in roomIds)
            {
                var room = layout.FindRoom(roomId);
                var label = room != null && !string.IsNullOrEmpty(room.displayName) ? room.displayName : roomId;
                var btn = new GameObject("Jump_" + roomId, typeof(Button), typeof(Image));
                btn.transform.SetParent(mapListRoot, false);
                var rt = (RectTransform)btn.transform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(0f, y);
                rt.sizeDelta = new Vector2(420f, 40f);
                var img = btn.GetComponent<Image>();
                img.color = new Color(0.18f, 0.18f, 0.24f, 1f);
                var txt = MakeText(btn.transform, label, 18, TextAlignmentOptions.Center);
                var brt = (RectTransform)txt.transform;
                brt.anchoredPosition = Vector2.zero;
                brt.sizeDelta = new Vector2(420f, 40f);
                var captured = roomId;
                btn.GetComponent<Button>().onClick.AddListener(delegate
                {
                    if (stateManager != null)
                    {
                        stateManager.MoveTo(captured, null);
                    }

                    if (mapGroup != null)
                    {
                        mapGroup.alpha = 0f;
                        mapGroup.blocksRaycasts = false;
                    }
                });
                y -= 48f;
            }

            if (roomIds.Count == 0 && hintText != null)
            {
                // 还没插过香：给一句说明，避免空面板。
                var tip = new GameObject("Tip", typeof(TextMeshProUGUI));
                tip.transform.SetParent(mapListRoot, false);
                var trt = (RectTransform)tip.transform;
                trt.anchoredPosition = new Vector2(0f, -40f);
                trt.sizeDelta = new Vector2(640f, 60f);
                var tt = tip.GetComponent<TextMeshProUGUI>();
                var tipFont = ChineseFontBootstrap.ChineseFont;
                if (tipFont != null)
                {
                    tt.font = tipFont;
                }

                tt.text = "先在房间里插一支香，这里就会出现快速返回点。";
                tt.fontSize = 16;
                tt.alignment = TextAlignmentOptions.Center;
                tt.color = new Color(0.8f, 0.8f, 0.8f, 1f);
                tt.raycastTarget = false;
            }
        }
    }
}
