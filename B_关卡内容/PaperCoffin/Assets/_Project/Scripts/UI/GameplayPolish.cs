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
    public sealed class GameplayPolish : MonoBehaviour
    {
        private static bool spawned;

        private GameStateManager stateManager;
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
            stateManager = FindObjectOfType<GameStateManager>();
            rootCanvas = FindObjectOfType<Canvas>();
            if (rootCanvas == null)
            {
                enabled = false;
                return;
            }

            BuildOverlays();
            Subscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            spawned = false;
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
            MakeText(helpGO.transform,
                "操作：A/D 或 ← → 转头 · 鼠标移向画面边缘可探头 · 左键互动 · B 背包 · Esc 关面板\n" +
                "机制：插香 = 存档点 + 聚气 + 防御（≥1 支纸灵不敢进，≥3 支驱走）。\n" +
                "凝视对峙：把视线停在闪烁处别移开；按住 C 或点蜡烛按钮可驱散（限一次）。\n" +
                "Tab 打开/关闭快速返回 · H 开关本帮助 · F9 减少闪烁（无障碍）。",
                18, TextAlignmentOptions.TopLeft);

            HideAllTransient();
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
            txt.text = content;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            return txt;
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
        }

        // ───────────────────────────── 每帧驱动 ─────────────────────────────

        private void Update()
        {
            if (!enabled || stateManager == null)
            {
                return;
            }

            // 按键：Tab 快速返回面板、H 帮助、F9 无障碍。
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                ToggleMap();
            }

            if (Input.GetKeyDown(KeyCode.H))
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

            // 引导 1：起始卧室常驻操作提示。
            if (hintText != null)
            {
                var start = layout != null ? layout.startRoomId : null;
                hintText.text = string.Equals(toRoomId, start, System.StringComparison.Ordinal)
                    ? "A/D（← →）转头 · 左下角退回 · 点发光处互动"
                    : string.Empty;
            }
        }

        private void HandleItemAcquired(string itemId)
        {
            // 其他 B：剧情弱提示。拿到残缺的书时，点出「还缺一只眼、去书房」。
            if (string.Equals(itemId, "book_broken", System.StringComparison.Ordinal)
                || string.Equals(itemId, "book_broken_ancestral", System.StringComparison.Ordinal))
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
                tt.text = "先在房间里插一支香，这里就会出现快速返回点。";
                tt.fontSize = 16;
                tt.alignment = TextAlignmentOptions.Center;
                tt.color = new Color(0.8f, 0.8f, 0.8f, 1f);
            }
        }
    }
}
