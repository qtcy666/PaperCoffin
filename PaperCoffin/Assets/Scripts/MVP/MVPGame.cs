using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ========== 主控制器：房间视图 / 交互 / 事件线 / 香火心气 / 纸灵 / 仪式 ==========
    /// <summary>输入模式：纯鼠标 / 两者辅助。</summary>
    public enum InputMode { MouseOnly, Assistive, BciOnly }

    public class MVPGame : MonoBehaviour
    {
        public static MVPGame I;

        public GameState state = new GameState();
        Dictionary<RoomId, RoomDef> defs => MapData.Rooms;

        Canvas bgCanvas, hotCanvas, hudCanvas;
        Image bgImage;
        List<Button> hotButtons = new List<Button>();
        Canvas propCanvas;
        List<Image> propImages = new List<Image>();
        PropConfig propConfig; bool propConfigLoaded;
        HeartMeterUI meter;
        InventoryUI inv;
        Text viewHint;
        AudioSource bgm;
        AudioSource sfx;

        float phoneDelayRemain = -1f;
        float ghostFreeTimer = 0f;
        float lastViewSwitch = -9f;   // 转头防抖（A/D 与鼠标贴边共用）
        float ambientTimer = 0f;
        float warmthAccum = 0f;
        string spawnRoom = "StartingBedroom";

        /// <summary>当前输入模式（开场介绍界面选择）。</summary>
        public static InputMode Mode = InputMode.Assistive;
        public static bool SuppressEncounters = false; // 自动化测试期间压制随机遭遇
        public static bool AutoTestMode = false;       // 自动化测试：关闭鼠标贴边转头等真实输入依赖
        /// <summary>BCI 设备当前是否参与输入（辅助模式）。</summary>
        public static bool BciActive => Mode != InputMode.MouseOnly && BCIClient.Connected;

        // ========== 入口 ==========
        void Awake()
        {
            I = this;
            MapData.Build();
            state.Reset();
            state.Add(ItemId.Incense); state.Add(ItemId.Incense); // 出生 2 支香（卧室1+随身1，简化）
        }

        void Start()
        {
            BuildUI();
            HelpUI.Create(transform); // 说明书按钮常驻右上角，开场前也能看
            // 先连一次脑机：纯脑机用户可以在开场页用眨眼选择模式；
            // 鼠标用户如果没有桥接器，后台重连不会影响界面。
            BCIClient.Connect();
            // 开场介绍：新游戏走校准；有存档时可直接「继续游戏」。
            IntroUI.Show(this, OnNewGame, OnContinueGame);
            BCIScanUI.Create(transform);
        }

        void OnNewGame()
        {
            MVPSave.Delete(); // 新游戏覆盖旧存档，避免继续到上一局
            if (Mode == InputMode.MouseOnly)
            {
                BCIClient.Disconnect();
                BeginPlay(false);
                return;
            }
            BCIClient.Connect();
            CalibUI.Show(() => BeginPlay(false));   // FR-02：30s 基线仪式
        }

        void OnContinueGame()
        {
            string spawn; RoomId room; Direction facing;
            if (!MVPSave.Load(state, out spawn, out room, out facing))
            {
                Toast.Show("没有找到可用的插香存档，将开始新游戏。");
                OnNewGame();
                return;
            }
            spawnRoom = spawn;
            state.currentRoom = room;
            state.facing = facing;
            if (Mode == InputMode.MouseOnly) BCIClient.Disconnect();
            else BCIClient.Connect();
            BeginPlay(true);
        }

        void BeginPlay(bool loaded)
        {
            EnterRoom(state.currentRoom, state.facing);
            SetupAudio();
            AmbientLoop();
            MVPSession.Begin(Mode);
            if (loaded) Toast.Show("已读取最近一次插香的存档。");
            else StartCoroutine(PlayIntro());
        }

        void OnApplicationQuit()
        {
            BCIBridgeLauncher.Stop();   // 退出时一并结束游戏启动的脑机桥
            MVPSession.Abort();
            BCIClient.Disconnect(); // BR-08：退出释放设备句柄
        }

        IEnumerator PlayIntro()
        {
            yield return new WaitForSeconds(0.8f);
            Story.Play(this, "intro_bedroom");
        }

        void SetupAudio()
        {
            var go = new GameObject("Audio", typeof(AudioSource));
            go.transform.SetParent(transform);
            bgm = go.GetComponent<AudioSource>();
            bgm.loop = true;
            bgm.volume = 0.55f;
            var sfxGo = new GameObject("Sfx", typeof(AudioSource));
            sfxGo.transform.SetParent(transform);
            sfx = sfxGo.GetComponent<AudioSource>();
            sfx.volume = 0.8f;
            AdaptiveAudio.Bind(bgm);   // v3：压力驱动 BGM 低通 + 心跳（融合郑瑞航音频分层）
            PlayBgm("Audio/BGM/BGM_Ghost_Story");
        }

        public void PlayBgm(string res)
        {
            var clip = Resources.Load<AudioClip>(res);
            if (clip != null) { bgm.clip = clip; bgm.Play(); }
        }

        void BuildUI()
        {
            bgCanvas = UIFactory.CreateCanvas("BG", 0, transform);
            bgImage = UIFactory.CreateImage(bgCanvas.transform, "bg", Vector2.zero, new Vector2(1920, 1080));

            // 道具叠图层：常驻画布（层序夹在背景与热点之间），RefreshRoom 只清子物体。
            // 注意：与热点画布同理，严禁 Destroy 整画布后同帧重建（GraphicRegistry 射线失灵）。
            propCanvas = UIFactory.CreateCanvas("Props", 5, transform);

            hotCanvas = UIFactory.CreateCanvas("Hotspots", 10, transform);
            VignetteFX.Create(UIFactory.CreateCanvas("Vignette", 15, transform).transform); // 反应式暗角（FR-03）

            hudCanvas = UIFactory.CreateCanvas("HUD", 20, transform);
            meter = HeartMeterUI.Create(hudCanvas.transform, state);
            inv = InventoryUI.Create(hudCanvas.transform, state);
            BackpackUI.Create(transform);               // 独立背包详情面板（融合郑瑞航版）
            StressHudUI.Create(hudCanvas.transform);   // 压力 HUD（FR-01）
            // 面向指示：右下角小字（左下角是心气面板，不占用）
            viewHint = UIFactory.CreateText(hudCanvas.transform, "viewHint", "北", 18, TextAnchor.MiddleCenter, new Vector2(910, -518), new Vector2(60, 30));
            viewHint.color = new Color(0.85f, 0.8f, 0.7f, 0.6f);

            // 离散转身：现有 MVP 只有南北两张视向，按钮等价于 A/D 换视向。
            // 纯脑机模式会把「转身」当作普通可扫描按钮，不需要连续转头。
            var turnBtn = UIFactory.CreateButton(hudCanvas.transform, "turnBtn",
                new Vector2(790, -500), new Vector2(150, 54), new Color(0.12f, 0.09f, 0.07f, 0.86f));
            var turnLabel = UIFactory.CreateText(turnBtn.transform, "Label", "转身", 24, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(150, 54));
            turnLabel.color = new Color(0.94f, 0.84f, 0.66f, 1f);
            turnLabel.raycastTarget = false;
            turnBtn.onClick.AddListener(ToggleView);

            // 背包：常驻按钮 + B 键；纯脑机模式会把它纳入扫描环。
            var bagBtn = UIFactory.CreateButton(hudCanvas.transform, "BackpackBtn",
                new Vector2(620, -500), new Vector2(150, 54), new Color(0.12f, 0.09f, 0.07f, 0.86f));
            var bagLabel = UIFactory.CreateText(bagBtn.transform, "Label", "背包 [B]", 22, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(150, 54));
            bagLabel.color = new Color(0.94f, 0.84f, 0.66f, 1f);
            bagLabel.raycastTarget = false;
            bagBtn.onClick.AddListener(() => BackpackUI.Toggle(state));
        }

        // ========== 房间视图 ==========
        public void EnterRoom(RoomId room, Direction entryFacing = Direction.North)
        {
            state.currentRoom = room;
            state.facing = entryFacing;
            MVPSession.Event("enter", room + "/" + entryFacing);
            if (room == RoomId.AncestralHall) OnEnterAncestralHallFirst();
            if (room == RoomId.Gate && !state.HasFlag("gate_seen"))
            {
                state.SetFlag("gate_seen");
                Story.Play(this, "s2_5");
            }
            if (room == RoomId.Skywell && !state.HasFlag("sw_seen"))
            { state.SetFlag("sw_seen"); Story.Say(this, "v_s6_1_01"); }
            if (room == RoomId.CentralHall && !state.HasFlag("ch_seen"))
            { state.SetFlag("ch_seen"); Story.Play(this, "s8_2"); }
            if (room == RoomId.Study && !state.HasFlag("st_seen"))
            { state.SetFlag("st_seen"); Story.Say(this, "v_s3_1_01"); }
            RefreshRoom();
        }

        void RefreshRoom()
        {
            var def = defs[state.currentRoom];
            // 背景（含状态变体：走廊高压 / 天井血红；南北/东西视向按后缀取图）
            string bgName = def.bgName;
            if (bgName.EndsWith("_n"))
            {
                if (state.facing == Direction.South) bgName = bgName.Substring(0, bgName.Length - 2) + "_s";
                else if (state.facing == Direction.East) bgName = bgName.Substring(0, bgName.Length - 2) + "_e";
                else if (state.facing == Direction.West) bgName = bgName.Substring(0, bgName.Length - 2) + "_w";
            }
            // 走廊高压/天井血红变体只做北向原图；其他视向保持对应视角，避免串图。
            if (state.facing == Direction.North)
            {
                if (bgName.Contains("corridor") && (state.phoneRinging || state.ghostReleased && !state.phonePicked))
                    bgName = "scene_corridor_main_n_tension";
                else if (bgName.Contains("skywell") && state.heart <= 1)
                    bgName = "scene_skywell_n_blood";
            }
            var tex = Resources.Load<Texture2D>($"Art/Scenes/{bgName}");
            if (tex == null && bgName != def.bgName) tex = Resources.Load<Texture2D>($"Art/Scenes/{def.bgName}");
            bgImage.sprite = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f)) : null;
            bgImage.color = tex != null ? Color.white : new Color(0.05f, 0.04f, 0.03f, 1f);
            Debug.Log($"[BG] {state.currentRoom}/{state.facing}: {bgName} {(tex != null ? "OK" : "MISS!!")}");
            RefreshProps(def, bgName);
            // 热点：只重建按钮；画布常驻。
            // 注意：整画布 Destroy+同帧重建会让 GraphicRegistry 射线注册错乱（按钮存在却点不中），严禁回退。
            foreach (var b in hotButtons) if (b != null) Destroy(b.gameObject);
            hotButtons.Clear();
            var created = new System.Text.StringBuilder();
            foreach (var hp in def.hotspots)
                if (hp.view == state.facing && (hp.isEnabled == null || hp.isEnabled(state)))
                    created.Append(hp.key).Append(' ');
            Debug.Log($"[ROOM] {state.currentRoom}/{state.facing}: {created}");
            // 大面积物品先建、小物品后建：重叠时小物品在上层，避免大热区吞掉钥匙/纸条等小目标。
            var visibleHotspots = new List<Hotspot>();
            foreach (var hp in def.hotspots)
            {
                if (hp.view != state.facing) continue;
                if (hp.isEnabled != null && !hp.isEnabled(state)) continue;
                visibleHotspots.Add(hp);
            }
            visibleHotspots.Sort((a, b) => (b.size.x * b.size.y).CompareTo(a.size.x * a.size.y));
            foreach (var hp in visibleHotspots)
            {
                Vector2 pxSize = hp.size * new Vector2(1920, 1080);
                var btn = UIFactory.CreateButton(hotCanvas.transform, hp.key,
                    new Vector2(hp.pos.x * 1920 - 960, hp.pos.y * 1080 - 540), pxSize,
                    new Color(0, 0, 0, 0.01f));
                btn.transform.SetAsLastSibling();
                // 名字标签（悬停显示）：放在整件物品上方；贴顶/贴底的物品自动翻到另一侧。
                float halfH = pxSize.y * 0.5f;
                bool above = hp.pos.y + hp.size.y * 0.5f < 0.88f;
                float tipY = above ? halfH + 28f : -halfH - 28f;
                float worldX = hp.pos.x * 1920f;
                float tipX = worldX < 200f ? 200f - worldX : (worldX > 1720f ? 1720f - worldX : 0f);
                var tip = UIFactory.CreateText(btn.transform, "tip", hp.label, 26, TextAnchor.MiddleCenter, new Vector2(tipX, tipY), new Vector2(360, 32));
                tip.color = new Color(1f, 0.85f, 0.6f, 0.65f);
                tip.raycastTarget = false;
                var tipOut = tip.gameObject.AddComponent<Outline>();
                tipOut.effectColor = new Color(0f, 0f, 0f, 0.85f);
                tipOut.effectDistance = new Vector2(2, -2);
                tip.gameObject.SetActive(false); // 悬停才显示名字标签

                tip.transform.SetAsLastSibling();

                // v3.1：热点中心呼吸亮点，提示“这里能点”，不显示名称。
                HotspotGlint.Create(btn.transform);

                var key = hp.key;
                btn.onClick.AddListener(() => HandleHotspot(key));
                var btnImg = btn.GetComponent<Image>();
                btnImg.color = new Color(0, 0, 0, 0.01f);
                hotButtons.Add(btn);
            }
            meter.Refresh(state);
            inv.Refresh(state);
            viewHint.text = state.facing switch
            {
                Direction.North => "北",
                Direction.East => "东",
                Direction.South => "南",
                Direction.West => "西",
                _ => ""
            };
            // 大厅安全区提示
            if (state.currentRoom == RoomId.MainHall && !state.HasFlag("mh_intro"))
            {
                state.SetFlag("mh_intro");
                Story.Play(this, "s2_1");
            }
        }

        // ========== 道具叠图层（配置驱动：StreamingAssets/Props/props.json）==========
        // 配置由美术侧锚点表（道具锚点表-v1.md）导出，格式：
        // {"props":[{"room":"skywell","view":"n","item_id":"incense","bbox":[x,y,w,h],"mode":"overlay","hide_when":"item:Incense"}]}
        // bbox 为 1920×1080 像素、左上原点；mode: overlay=直接叠加 / replace=压暗0.20替换原画。
        // hide_when 可选："item:<ItemId>"（持有该物品后隐藏）或 "flag:<flagKey>"（标记置位后隐藏）。
        // image 可选：覆盖默认贴图名（默认 item_<item_id>），用于状态变体如 item_scale_2。
        [System.Serializable] class PropEntry
        {
            public string room; public string view = "any"; public string item_id;
            public string image; public float[] bbox; public string mode = "overlay"; public string hide_when;
        }
        [System.Serializable] class PropConfig { public List<PropEntry> props = new List<PropEntry>(); }

        void LoadPropConfig()
        {
            propConfigLoaded = true;
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "Props", "props.json");
            if (!System.IO.File.Exists(path)) { Debug.Log("[PROP] 无 props.json —— 道具叠图未配置（跳过）"); return; }
            try { propConfig = JsonUtility.FromJson<PropConfig>(System.IO.File.ReadAllText(path)); }
            catch (System.Exception e) { Debug.LogWarning($"[PROP] props.json 解析失败: {e.Message}"); }
            if (propConfig?.props != null) Debug.Log($"[PROP] 载入 {propConfig.props.Count} 条道具叠图配置");
        }

        void RefreshProps(RoomDef def, string bgName)
        {
            if (!propConfigLoaded) LoadPropConfig();
            foreach (var img in propImages) if (img != null) Destroy(img.gameObject);
            propImages.Clear();
            if (propConfig?.props == null || propConfig.props.Count == 0) return;
            string viewChar = state.facing switch
            {
                Direction.South => "s",
                Direction.East => "e",
                Direction.West => "w",
                _ => "n"
            };
            foreach (var p in propConfig.props)
            {
                if (p == null || string.IsNullOrEmpty(p.room) || ParseRoomId(p.room) != state.currentRoom) continue;
                if (p.view != "any" && p.view != viewChar) continue;
                if (!string.IsNullOrEmpty(p.hide_when) && HideWhenMet(p.hide_when)) continue;
                if (p.bbox == null || p.bbox.Length < 4) { Debug.LogWarning($"[PROP] {p.item_id} bbox 缺失"); continue; }
                string texName = !string.IsNullOrEmpty(p.image) ? p.image : $"item_{p.item_id}";
                var tex = Resources.Load<Texture2D>($"Art/Items/{texName}");
                if (tex == null) { Debug.Log($"[PROP] MISS Art/Items/{texName}"); continue; }
                var img = UIFactory.CreateImage(propCanvas.transform, $"prop_{p.item_id}", Vector2.zero,
                    new Vector2(p.bbox[2], p.bbox[3]));
                var rt = (RectTransform)img.transform;
                // bbox 左上原点 → 画布中心原点：cx=(x+w/2)-960，cy=540-(y+h/2)
                rt.anchoredPosition = new Vector2(p.bbox[0] + p.bbox[2] / 2f - 960f, 540f - (p.bbox[1] + p.bbox[3] / 2f));
                img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                // replace=按美术约定压暗至 0.20 融入原画；overlay=原样叠加
                img.color = p.mode == "replace" ? new Color(0.2f, 0.2f, 0.2f, 1f) : Color.white;
                img.raycastTarget = false; // 叠图绝不挡热点点击
                propImages.Add(img);
            }
        }

        bool HideWhenMet(string cond)
        {
            var i = cond.IndexOf(':');
            if (i <= 0) return false;
            var kind = cond.Substring(0, i); var arg = cond.Substring(i + 1);
            if (kind == "item") return System.Enum.TryParse(arg, out ItemId it) && state.Has(it);
            if (kind == "flag") return state.HasFlag(arg);
            return false;
        }

        RoomId ParseRoomId(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var part in s.Split('_'))
            {
                if (part.Length == 0) continue;
                sb.Append(char.ToUpper(part[0])).Append(part.Substring(1).ToLower());
            }
            return System.Enum.TryParse(sb.ToString(), out RoomId r) ? r : (RoomId)(-1);
        }

        public void ToggleView()
        {
            var def = defs[state.currentRoom];
            bool fourView = def.hasEastView && def.hasWestView;
            if (!def.hasSouthView && !fourView) { Toast.Show("这里只有一面视向。"); return; }
            lastViewSwitch = Time.time;
            if (fourView)
            {
                state.facing = state.facing switch
                {
                    Direction.North => Direction.East,
                    Direction.East => Direction.South,
                    Direction.South => Direction.West,
                    _ => Direction.North
                };
            }
            else
            {
                state.facing = state.facing == Direction.North ? Direction.South : Direction.North;
            }
            RefreshRoom();
        }

        // ========== 热点处理 ==========
        public void HandleHotspot(string key)
        {
            var def = defs[state.currentRoom];
            Hotspot hp = null;
            foreach (var h in def.hotspots) if (h.key == key) hp = h;
            if (hp == null) return;

            if (hp.isEnabled != null && !hp.isEnabled(state))
            {
                Debug.Log($"[HOT] {key} 被禁用拦截 (hasEye={state.Has(ItemId.SpiritEye)} taken={state.HasFlag("bd_skull_taken")} items=[{string.Join(",", state.items.Keys)}])");
                Toast.Show(hp.lockedMessage.Length > 0 ? hp.lockedMessage : "现在还不行。");
                return;
            }
            switch (hp.action)
            {
                case HotspotAction.Door: TryDoor(hp); break;
                case HotspotAction.Pickup: DoPickup(hp); break;
                case HotspotAction.Note:
                    if (hp.key == "st_book" && !state.HasFlag("st_book_read"))
                    { state.SetFlag("st_book_read"); Story.Play(this, "s3_2"); }
                    else if (hp.key == "st_book") Story.Play(this, "s7_3"); // 再读书案：阵法书页
                    else if (hp.key == "bd_diary" && !state.HasFlag("bd_diary_read"))
                    { state.SetFlag("bd_diary_read"); Story.Play(this, "s7_2"); }
                    else if (hp.key == "bd_eye" && !state.HasFlag("bd_eye_seen"))
                    { state.SetFlag("bd_eye_seen"); Story.Play(this, "s7_4"); }
                    else if (hp.key == "sw_well")
                    {
                        // 枯井：投入骷髅头 → 骨粉（仪式必需）
                        if (state.Has(ItemId.Skull))
                        {
                            state.Remove(ItemId.Skull);
                            state.Add(ItemId.BoneAsh);
                            state.SetFlag("sw_well_done");
                            Story.Play(this, "s6_2");
                        }
                        else Toast.Show(hp.message + "（提示：骷髅头或许能砸开井底的东西……）");
                    }
                    else OpenReadable(hp);   // v3：纸条 / 日记等改为全屏阅读（融合郑瑞航可读物面板）
                    break;
                case HotspotAction.GateSeal:
                    if (hp.key == "mh_gate14" && !state.HasFlag("gate14_talk")) { state.SetFlag("gate14_talk"); Story.Say(this, "v_s2_5_01"); }
                    else Toast.Show(hp.message);
                    break;
                case HotspotAction.Incense:
                    // 首次点击带 giveItem 的香炉 = 拾取香（如祠堂香炉旁的一炷香）
                    if (hp.giveItem != ItemId.None && !state.HasFlag(hp.key + "_taken"))
                    {
                        state.SetFlag(hp.key + "_taken");
                        state.Add(hp.giveItem);
                        Toast.Show(hp.message.Length > 0 ? hp.message : "拾取：一炷香。");
                    }
                    else TryIncense();
                    break;
                case HotspotAction.Chest:
                    // 盒子解锁/锁定提示由 onUse 处理（主厅盒需要祠堂神龛钥匙；开盒给蜡烛）
                    if (hp.onUse != null) hp.onUse(state); else Toast.Show(hp.lockedMessage);
                    break;
                case HotspotAction.ScaleSwap: ScalePuzzleUI.Open(this); break;
                case HotspotAction.EyePuzzle: EyePuzzleUI.Open(this); break;
                case HotspotAction.Phone: OnPhone(); break;
                case HotspotAction.Ritual: TryRitual(); break;
                case HotspotAction.UnopenableDoor: Toast.Show("这里过不去。"); break;
            }
            meter.Refresh(state); inv.Refresh(state);
        }

        void TryDoor(Hotspot hp)
        {
            MVPSession.Event("door", hp.doorId + "->" + hp.targetRoom);
            if (hp.doorId.Length > 0 && !state.DoorOpen(hp.doorId) && hp.requiredItem != ItemId.None)
            {
                if (state.Has(hp.requiredItem))
                {
                    state.OpenDoor(hp.doorId);
                    if (hp.consumeItem) state.Remove(hp.requiredItem);
                    Toast.Show($"门开了。（{hp.doorId}）");
                    if (hp.doorId == "D06") Story.Play(this, "s8_1");
                    EnterRoom(hp.targetRoom, hp.entryFacing);
                }
                else
                {
                    if (hp.doorId == "D01" && state.currentRoom == RoomId.StartingBedroom && !state.HasFlag("d01_lock_talk"))
                    { state.SetFlag("d01_lock_talk"); Story.Play(this, "s1_2"); }
                    else Toast.Show(hp.lockedMessage.Length > 0 ? hp.lockedMessage : "门锁着。");
                }
                return;
            }
            EnterRoom(hp.targetRoom, hp.entryFacing);
        }

        void DoPickup(Hotspot hp)
        {
            Debug.Log($"[HOT] DoPickup key={hp.key} give={hp.giveItem}");
            if (hp.giveItem != ItemId.None)
            {
                if (state.HasFlag(hp.key + "_taken")) { Toast.Show("这里已经拿过了。"); RefreshRoom(); return; }
                state.Add(hp.giveItem);
                state.SetFlag(hp.key + "_taken");
                if (hp.message.Length > 0 && !state.HasFlag(hp.key + "_talk")) Toast.Show(hp.message); // 通用拾取即时反馈
            }
            else if (hp.onUse != null) hp.onUse(state);
            if (hp.key == "st_eye" && !state.HasFlag("st_eye_talk")) { state.SetFlag("st_eye_talk"); Story.Say(this, "v_s3_2_05"); }
            if (hp.key == "ah_book" && !state.HasFlag("ah_book_talk")) { state.SetFlag("ah_book_talk"); Story.Play(this, "s4_2"); }
            if (hp.key == "ah_hallkey" && !state.HasFlag("ah_hallkey_talk")) { state.SetFlag("ah_hallkey_talk"); Story.Say(this, "v_s5_2_02"); }
            if (hp.key == "ch_brush" && !state.HasFlag("ch_brush_talk")) { state.SetFlag("ch_brush_talk"); Story.Say(this, "v_s8_2_02"); }
            if (hp.key == "bd_skull" && !state.HasFlag("bd_skull_talk")) { state.SetFlag("bd_skull_talk"); state.SetFlag("bd_skull_taken"); }
            MVPSession.Event("pickup", hp.key + "/" + hp.giveItem);
            RefreshRoom();
        }

        // ========== 阅读面板（v3，融合郑瑞航可读物交互） ==========
        void OpenReadable(Hotspot hp)
        {
            // 无头自动通关不弹模态面板，保持测试确定性；真机与纯脑机模式正常打开。
            if (AutoTestMode) { Toast.Show(hp.message); return; }

            string title = string.IsNullOrEmpty(hp.label) ? "纸页" : hp.label;
            List<string> pages;
            switch (hp.key)
            {
                case "bd_drawer":
                    pages = new List<string>
                    {
                        "抽屉里压着一张对折的纸条，纸边发脆。\n\n正面写着：\n\n『以物易物，各得其所。\n灵物置左，凡物置右。』",
                        "背面是一行更小的字：\n\n『天平不认价钱，只认来历。\n从死人身上取下的，算灵；\n活人手里用旧的，算凡。』\n\n落款处按着一枚暗红的指印。"
                    };
                    break;
                case "mh_note":
                    pages = new List<string>
                    {
                        "一张被烛火熏黄的纸条。\n\n正面：\n\n『它来了。』\n\n纸角有被指甲掐出的月牙痕。",
                        "翻到背面，字迹更急：\n\n『香火不能断。灵不会去燃着香火的地方。\n听见电话响，务必去接——那是它在学人说话。\n别让它学会你的声音。』"
                    };
                    break;
                case "st_s_ghost":
                    pages = new List<string>
                    {
                        "书案上伏着一只没画完的纸人——脸是空白的，旁边压着一本翻开的花名册。\n\n纸人的手指很细，指尖沾着干墨，像是曾握着笔。",
                        "花名册上，同一个名字被反复写下，又被反复划掉。\n\n最后一页只剩一行：\n\n『第七夜，她回来了。别点她的眼睛。』"
                    };
                    break;
                case "ch_s_candle":
                    pages = new List<string>
                    {
                        "烛泪积了厚厚一层——很久以前有人点上了它，就再也没回来吹灭。\n\n烛身上刻着一行小字：\n\n『长明不熄，照的是活人的路，也是死人的。』"
                    };
                    break;
                default:
                    pages = ReadableUI.Paginate(hp.message);
                    break;
            }
            ReadableUI.Show(title, pages);
        }

        // ========== 香火 ==========
        void TryIncense()
        {
            var def = defs[state.currentRoom];
            if (!def.canIncense) { Toast.Show("这里没有香炉。"); return; }
            if (!state.Has(ItemId.Incense)) { Toast.Show("没有香了。"); return; }
            if (state.currentRoom == RoomId.CentralHall && state.incenseTimers.ContainsKey(state.currentRoom.ToString()))
            { Toast.Show("中堂只能插 1 支香。"); return; }
            state.Remove(ItemId.Incense);
            var key = state.currentRoom.ToString();
            float baseDur = 120f;
            float add = state.incenseTimers.ContainsKey(key) ? state.incenseTimers[key] : 0f;
            state.incenseTimers[key] = Mathf.Min(baseDur + add, 600f);
            spawnRoom = key;
            Save();
            MVPSession.Event("incense", key);
            if (!state.HasFlag("incense_first"))
            { state.SetFlag("incense_first"); Story.Play(this, "s2_3"); }
            else Story.Say(this, "v_s11_2_01");
            meter.Refresh(state); inv.Refresh(state);
        }

        // ========== 心气 / 积温 tick ==========
        void Update()
        {
            float bdt = Time.deltaTime;

            // 开场页：刷新脑机连接提示（先双击「启动脑机」的内置引导）
            if (IntroUI.IsVisible) IntroUI.Tick();
            BCIBridgeLauncher.Tick();
            if (Input.GetKeyDown(KeyCode.F1)) BCISettingsUI.Toggle();
            if (BCISettingsUI.IsVisible) { BCISettingsUI.Tick(); return; }

            // H：显示 / 隐藏交互点亮点（默认开）
            if (Input.GetKeyDown(KeyCode.H)) HotspotGlint.ToggleHints();

            // 阅读面板：Esc / 右键合上；打开期间冻结背后输入，避免误点热点。
            ReadableUI.Tick();
            AdaptiveAudio.Tick(bdt);
            if (ReadableUI.IsOpen) return;

            // 背包：B 打开/关闭；开场与对峙期间不响应，避免盖住模态界面。
            if (!IntroUI.IsVisible && !ConfrontationUI.IsActive && Input.GetKeyDown(KeyCode.B))
                BackpackUI.Toggle(state);
            if (BackpackUI.IsOpen && Input.GetKeyDown(KeyCode.Escape)) BackpackUI.Close();

            if (state.ritualDone) return;
            // BCI 闭环推进（暂停/结局时 dt=0 自然冻结，BR-08）
            MVPStress.Tick(bdt);
            MVPSession.Tick(bdt);
            VignetteFX.Tick(bdt);
            StressHudUI.Tick();
            CalibUI.Tick(bdt);
            TickIncense();
            TickWarmth();
            TickPhone();
            TickGhost();
            // 转头：A/D 键 或 鼠标贴到屏幕左右边缘（0.6s 防抖，交互更跟手）
            // 纯脑机模式完全由扫描器接管输入，不响应鼠标/键盘。
            if (Mode != InputMode.BciOnly)
            {
                if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow) ||
                    Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow))
                    ToggleView();
                else if (!AutoTestMode && Time.time - lastViewSwitch > 0.6f &&
                         (Input.mousePosition.x < 48f || Input.mousePosition.x > Screen.width - 48f))
                {
                    lastViewSwitch = Time.time;
                    ToggleView();
                }
            }
            meter.Refresh(state);
        }

        void TickIncense()
        {
            var dead = new List<string>();
            foreach (var kv in state.incenseTimers)
            {
                state.incenseTimers[kv.Key] = kv.Value - Time.deltaTime;
                if (state.incenseTimers[kv.Key] <= 0f) dead.Add(kv.Key);
            }
            foreach (var k in dead)
            {
                state.incenseTimers.Remove(k);
                if (k == state.currentRoom.ToString()) Toast.Show("香燃尽了……");
            }
        }

        void TickWarmth()
        {
            float delta;
            if (state.phoneRinging && !state.phonePicked && state.currentRoom != RoomId.StartingBedroom)
                delta = -1.0f * Time.deltaTime;                 // 响铃时积温下降
            else if (state.RoomHasIncense(state.currentRoom))
                delta = 0.5f * Time.deltaTime;                  // 有香聚气
            else delta = 0f;
            warmthAccum += delta;
            if (Mathf.Abs(warmthAccum) >= 0.05f)
            {
                state.warmth = Mathf.Clamp(state.warmth + warmthAccum, 0f, 100f);
                warmthAccum = 0f;
                if (state.warmth >= 100f)
                {
                    state.warmth = 0f;
                    if (state.heart < state.heartMax) { state.heart++; Story.Say(this, "v_s11_1_03"); }
                }
                else if (state.warmth <= 0f && state.heart > 0)
                {
                    state.warmth = 50f; state.heart--;
                    Toast.Show("积温耗尽，心气下降一格。");
                    if (state.heart <= 0) Die();
                }
            }
        }

        void Die()
        {
            MVPSession.Event("death", state.currentRoom.ToString());
            Story.Say(this, "v_s11_2_02");
            // 融合郑瑞航版：死亡回到最近一次「主动插香」的完整存档，而不是只换房间。
            string spawn; RoomId room; Direction facing;
            if (MVPSave.Load(state, out spawn, out room, out facing))
            {
                spawnRoom = spawn;
                EnterRoom(room, facing);
                Toast.Show("你回到了最近一次插香的地方。");
            }
            else
            {
                state.Reset();
                state.Add(ItemId.Incense);
                state.Add(ItemId.Incense);
                spawnRoom = RoomId.StartingBedroom.ToString();
                EnterRoom(RoomId.StartingBedroom);
                Toast.Show("没有可用的插香存档，你在起始卧室醒来。");
            }
        }

        // ========== 电话事件 ==========
        void TickPhone()
        {
            if (phoneDelayRemain > 0f)
            {
                phoneDelayRemain -= Time.deltaTime;
                if (phoneDelayRemain <= 0f)
                {
                    state.phoneRinging = true;
                    Toast.Show("中央走廊的电话响了……远处传来一声极轻的低吼。");
                    PlayBgm("Audio/BGM/BGM_The_Dread");
                }
            }
        }

        void OnPhone()
        {
            if (!state.phoneRinging)
            {
                Toast.Show("电话静静地挂着，没有声音。");
                return;
            }
            state.phoneRinging = false;
            state.phonePicked = true;
            MVPSession.Event("phone", "picked");
            Toast.Show("你接起电话……那头没有声音。身后，D16 的方向，纸灵缓缓走进来。");
            StartCoroutine(PhoneConfront());
        }

        IEnumerator PhoneConfront()
        {
            yield return new WaitForSeconds(1.2f);
            // 纸灵从画面深处缓缓立起（融合郑瑞航演出方案），再进入教学对峙。
            yield return SpiritStage.Emerge(transform, 4.2f);
            // 教学对峙（只要求 1 区）
            ConfrontationUI.StartConfront(this, teachingMode: true, end: OnPhoneConfrontEnd);
        }

        void OnPhoneConfrontEnd(bool victory)
        {
            MVPSession.Event("confront", "phone/" + (victory ? "win" : "lose"));
            // 骨粉 + 解锁纸灵
            if (!state.Has(ItemId.BoneAsh))
            {
                state.Add(ItemId.BoneAsh);
                Toast.Show("电话下方出现一颗骷髅头——突然扑到你脸上！……再看时，只剩一捧骨粉。（获得骨粉）");
            }
            state.ghostReleased = true;
            state.confrontTeaching = 2;
            // 解锁书房
            Toast.Show("从此，纸灵可以在这宅子里自由出没……祠堂的机关线索出现了。");
            RefreshRoom(); // 电话结束后立即刷新热点，否则 D16 书房门要等下次转向才出现
            PlayBgm("Audio/BGM/BGM_Ghost_Story");
        }

        // ========== 纸灵（自由遭遇） ==========
        void TickGhost()
        {
            if (!state.ghostReleased || state.currentRoom is RoomId.StartingBedroom or RoomId.Gate) return;
            if (SuppressEncounters) return; // 自动化测试：不触发随机遭遇
            if (state.currentRoom == RoomId.MainHall && defs[RoomId.MainHall].alwaysSafe) return;
            ghostFreeTimer -= Time.deltaTime;
            if (ghostFreeTimer <= 0f)
            {
                ghostFreeTimer = 55f + Random.value * 40f;
                // 环境提示 + 概率触发对峙
                if (Random.value < 0.7f)
                {
                    Story.Say(this, "v_s2_2_01"); // 配音：它来了。
                    StartCoroutine(DelayedEncounter());
                }
            }
        }

        IEnumerator DelayedEncounter()
        {
            yield return new WaitForSeconds(0.6f);
            // 自由遭遇同样先给一个短剪影出场，避免"突然弹界面"。
            yield return SpiritStage.Emerge(transform, 2.4f);
            ConfrontationUI.StartConfront(this, teachingMode: false, end: OnFreeEncounterEnd);
        }

        void OnFreeEncounterEnd(bool victory)
        {
            MVPSession.Event("confront", "free/" + (victory ? "win" : "lose"));
            // 胜利无事；失败已扣心气（在 Confront 内处理）
        }

        // ========== 仪式 / 结局 ==========
        void TryRitual()
        {
            bool hasAll = state.Has(ItemId.RedPaper) && state.Has(ItemId.Candle) &&
                          state.Has(ItemId.BoneAsh) && state.Has(ItemId.Brush);
            if (!hasAll)
            {
                Toast.Show("好像还少了点东西……（需要：红纸、蜡烛、骨粉、毛笔）");
                return;
            }
            // 仪式高潮对白（材料齐→撞门→锁灵→选择提示）播完再进结局
            state.ritualDone = true;
            MVPSession.Event("ritual", "materials_complete");
            Story.Play(this, "s8_3", () => Story.Play(this, "s8_4", () => EndingUI.Show(this)));
        }

        // ========== 其他 ==========
        void AmbientLoop()
        {
            // 环境提示循环（第一阶段预热）
            StartCoroutine(AmbientRoutine());
        }

        IEnumerator AmbientRoutine()
        {
            while (!state.ghostReleased)
            {
                yield return new WaitForSeconds(35f + Random.value * 25f);
                if (!state.phoneRinging && !state.phonePicked)
                {
                    string[] tips = { "远处的窗纸上，血红色一闪而过。", "红烛轻轻晃了一下。", "深宅深处，传来极轻的纸响。" };
                    Toast.Show(tips[Random.Range(0, tips.Length)]);
                }
            }
        }

        public void OnEnterAncestralHallFirst()
        {
            if (!state.HasFlag("ah_visited") && phoneDelayRemain < 0f)
            {
                state.SetFlag("ah_visited");
                phoneDelayRemain = 10f;
                Story.Play(this, "s4_1");
            }
        }

        // ========== 存档（插香 = 完整存档） ==========
        public void Save()
        {
            MVPSave.Save(state, spawnRoom);
        }

        public static void CreateScene()
        {
            var go = new GameObject("MVPGame");
            go.AddComponent<MVPGame>();
        }
    }

    // ========== 场景入口 ==========
    public class MVPBoot : MonoBehaviour
    {
        void Awake()
        {
            if (MVPGame.I != null) return;
            gameObject.AddComponent<MVPGame>();
        }
    }

    // ========== 结局 UI ==========
    public static class EndingUI
    {
        public static void Show(MVPGame game)
        {
            var canvas = UIFactory.CreateCanvas("Ending", 100, game.transform);
            var bg = UIFactory.CreateImage(canvas.transform, "bg", Vector2.zero, new Vector2(1920, 1080));
            bg.color = new Color(0.02f, 0.01f, 0.01f, 1f);
            var title = UIFactory.CreateText(canvas.transform, "title", "—— 仪式完成 ——", 60, TextAnchor.MiddleCenter, new Vector2(0, 300), new Vector2(1400, 80));
            var desc = UIFactory.CreateText(canvas.transform, "desc", "红纸、蜡烛、骨粉、毛笔——纸人活了。\n灵是弟弟的，这副身体却是你的。\n你只能选一个活下去。", 40, TextAnchor.MiddleCenter, new Vector2(0, 180), new Vector2(1500, 220));

            var b1 = UIFactory.CreateButton(canvas.transform, "end1", new Vector2(-300, -120), new Vector2(480, 110), new Color(0.18f, 0.1f, 0.08f, 0.95f));
            UIFactory.CreateText(b1.transform, "t", "把灵还给他，你留下", 34, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(470, 100));
            b1.onClick.AddListener(() => Ending(canvas, "你撕下纸人，把灵还进弟弟的身体。\n他醒了，喊你『姐姐』。\n你笑了笑，把那颗干枯的灵眼放进自己的眼眶里。", "结局·替身", "ending_substitute"));

            var b2 = UIFactory.CreateButton(canvas.transform, "end2", new Vector2(300, -120), new Vector2(480, 110), new Color(0.16f, 0.12f, 0.08f, 0.95f));
            UIFactory.CreateText(b2.transform, "t", "烧掉纸人，你活下去", 34, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(470, 100));
            b2.onClick.AddListener(() => Ending(canvas, "纸人燃起。火焰里，弟弟最后喊了一声你的名字。\n你活着。只是从此，纸灰的味道再也散不去。", "结局·灰", "ending_ashes"));
        }

        static void Ending(Canvas canvas, string text, string title, string endingId)
        {
            // 结局即通关：清掉插香存档，避免「继续游戏」回到已结束的一局。
            MVPSave.Delete();
            string summary = MVPSession.End(endingId);
            foreach (Transform c in canvas.transform) if (c.name != "bg" && c.name != "title" && c.name != "desc") Destroy(c.gameObject);
            var t = canvas.transform.Find("title");
            if (t != null) t.GetComponent<Text>().text = title;
            var d = canvas.transform.Find("desc");
            if (d != null) d.GetComponent<Text>().text = text;

            if (!string.IsNullOrEmpty(summary))
            {
                var s = UIFactory.CreateText(canvas.transform, "sessionSummary", summary, 20,
                    TextAnchor.MiddleCenter, new Vector2(0, -350), new Vector2(1600, 110));
                s.color = new Color(0.72f, 0.66f, 0.56f, 0.95f);
                s.horizontalOverflow = HorizontalWrapMode.Wrap;
                s.verticalOverflow = VerticalWrapMode.Overflow;
                s.raycastTarget = false;
            }
        }

        static void Destroy(Object o) => Object.Destroy(o);
    }
}
