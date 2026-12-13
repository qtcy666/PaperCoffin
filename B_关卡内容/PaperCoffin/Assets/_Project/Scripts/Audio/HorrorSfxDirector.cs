using System.Collections;
using PaperCoffin.Game.Core;
using UnityEngine;

namespace PaperCoffin.Game.Audio
{
    /// <summary>
    /// 恐怖氛围音效指挥（自举单例）。
    ///
    /// 职责（对应 Docs/音效实现计划.md 的接线中枢）：
    /// ① 订阅既有 <c>GameEvents</c>（不新增事件类型）驱动一次性反馈（B/C/D/E/F）；
    /// ② 自驱环境层：A1 房间底噪、A2 风声、A3 木梁、A5 远处异响、A6 耳语（按压力浮现）；
    /// ③ A4 突然寂静：随机触发、≤4 次/周目，临时压低环境层并把 BGM 也压掉；
    /// ④ 暂停 / 天平置换锁门控：<c>GamePauseContext.IsPaused</c> 期间环境层降 12dB 并暂停随机调度；
    /// ⑤ 提供一组 <c>static PlayXxx()</c> 门面方法，供游戏触发点直接调用（沿用 ProceduralSfx 约定）；
    /// ⑥ 全部 2D（spatialBlend=0），方向感靠声像 + 低通 + 房间混响预设假装；batchmode / 静音自动静默。
    /// </summary>
    [AddComponentMenu("PaperCoffin/HorrorSfxDirector")]
    public sealed class HorrorSfxDirector : MonoBehaviour, ISceneEventReattachable
    {
        private static HorrorSfxDirector s_instance;
        private static bool s_spawned;

        // ── 增益基线（用户反馈：整体音量显著提高，缩小与 BGM 的听感差距） ──
        private const float AmbBase = 0.28f;      // A1 房间底噪
        private const float WhisperBase = 0.28f;  // A6 耳语（高恐惧要听得出来，已从 0.12 抬到 0.28）
        private const float GhostBase = 0.34f;    // E1 邻近嗡
        private const float PhoneBase = 0.48f;    // D1 电话铃（真实铃声音色更亮，需更大声）
        /// <summary>一次性音效统一增益：在 Play() 里乘上，抬到接近满刻度。</summary>
        private const float SfxGain = 1.9f;
        /// <summary>门音效冷却（秒）：频繁进出门时避免音效叠加吵闹。</summary>
        private const float DoorSfxCooldown = 2f;

        // ── 调度参数 ──
        private const float SilenceMinInterval = 45f;   // 两次突然寂静最小间隔
        private const float SilenceMaxInterval = 120f;
        private const int SilenceMaxCount = 4;          // ≤4 次/周目
        private const float SilenceDuration = 0.6f;
        private const float PauseMulLow = 0.25f;        // 暂停时 ×0.25（约 -12dB）

        private AudioSource roomToneSrc;
        private AudioSource whisperSrc;
        private AudioSource ghostSrc;
        private AudioSource phoneSrc;
        private AudioSource[] pool;
        private int poolIndex;
        private bool sourcesReady;

        private AdaptiveAudioDirector adaptive;
        private bool phasePlaying;

        // 平滑状态
        private float pauseMul = 1f;
        private float silenceMul = 1f;
        private float ghostLevel;
        private float adaptiveDuck = 1f;

        // 随机调度计时器
        private float windTimer;
        private float beamTimer;
        private float distantTimer;
        private float silenceTimer;
        private float nextSilenceInterval = SilenceMinInterval;
        private int silenceCount;
        private bool silenceActive;
        private float silenceRemain;

        // 邻近调度
        private bool ghostNear;
        private float stepTimer;
        private float breathTimer;

        // 节流
        private float lastNotice;
        private float lastClick;

        // 门音效上次播放时间（静态：跨实例节流，冷却期内的重复开门不再发声、不再吸引纸灵）。
        private static float lastDoorSfxTime = -999f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (s_spawned)
            {
                return;
            }

            s_spawned = true;
            var go = new GameObject("HorrorSfxDirector", typeof(HorrorSfxDirector));
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            s_instance = this;
            SceneUiRebinder.RegisterEvents(this);
            ReattachSceneEvents();
        }

        /// <summary>GameEvents.Clear() 之后重挂订阅，避免换场景后音效集体静默。</summary>
        public void ReattachSceneEvents()
        {
            Unsubscribe();
            Subscribe();
        }

        private void OnDestroy()
        {
            SceneUiRebinder.UnregisterEvents(this);
            if (s_instance == this)
            {
                s_instance = null;
            }

            Unsubscribe();
        }

        private void Subscribe()
        {
            GameEvents.RoomChanged += HandleRoomChanged;
            GameEvents.PhaseChanged += HandlePhaseChanged;
            GameEvents.InteractionPerformed += HandleInteractionPerformed;
            GameEvents.ItemAcquired += HandleItemAcquired;
            GameEvents.PuzzleSolved += HandlePuzzleSolved;
            GameEvents.IncensePlaced += HandleIncensePlaced;
            GameEvents.HallConfirmed += HandleHallConfirmed;
            GameEvents.GhostNearby += HandleGhostNearby;
            GameEvents.GhostAttacked += HandleGhostAttacked;
            GameEvents.PhoneRingStarted += HandlePhoneRingStarted;
            GameEvents.PhoneRingStopped += HandlePhoneRingStopped;
            GameEvents.PlayerDied += HandlePlayerDied;
            GameEvents.EndingChosen += HandleEndingChosen;
            GameEvents.SaveLoaded += HandleSaveLoaded;
        }

        private void Unsubscribe()
        {
            GameEvents.RoomChanged -= HandleRoomChanged;
            GameEvents.PhaseChanged -= HandlePhaseChanged;
            GameEvents.InteractionPerformed -= HandleInteractionPerformed;
            GameEvents.ItemAcquired -= HandleItemAcquired;
            GameEvents.PuzzleSolved -= HandlePuzzleSolved;
            GameEvents.IncensePlaced -= HandleIncensePlaced;
            GameEvents.HallConfirmed -= HandleHallConfirmed;
            GameEvents.GhostNearby -= HandleGhostNearby;
            GameEvents.GhostAttacked -= HandleGhostAttacked;
            GameEvents.PhoneRingStarted -= HandlePhoneRingStarted;
            GameEvents.PhoneRingStopped -= HandlePhoneRingStopped;
            GameEvents.PlayerDied -= HandlePlayerDied;
            GameEvents.EndingChosen -= HandleEndingChosen;
            GameEvents.SaveLoaded -= HandleSaveLoaded;
        }

        private void Update()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            var dt = Time.unscaledDeltaTime;
            var paused = GamePauseContext.IsPaused;

            // 暂停/置换锁：环境层降 12dB，并暂停随机调度与邻近调度。
            var pauseTarget = paused ? PauseMulLow : 1f;
            pauseMul = Mathf.MoveTowards(pauseMul, pauseTarget, dt * 4f);

            // 突然寂静窗口：临时压低环境层 + BGM。
            if (silenceActive)
            {
                silenceRemain -= dt;
                if (silenceRemain <= 0f)
                {
                    silenceActive = false;
                }
            }

            var silenceTarget = silenceActive ? 0.03f : 1f;
            silenceMul = Mathf.MoveTowards(silenceMul, silenceTarget, dt * 12f);
            var duckTarget = silenceActive ? 0f : 1f;
            adaptiveDuck = Mathf.MoveTowards(adaptiveDuck, duckTarget, dt * 10f);
            if (adaptive != null)
            {
                adaptive.ExtraDuck = adaptiveDuck;
            }

            // 邻近层平滑
            var ghostTarget = ghostNear ? 1f : 0f;
            ghostLevel = Mathf.MoveTowards(ghostLevel, ghostTarget, dt * 2f);

            // 压力耦合（耳语在高压时更明显）
            var stress = adaptive != null ? adaptive.Intensity : 0f;
            // 冷静时 0.12、满压时 1.00 的动态范围：差距要能一口听出来。
            var whisperStress = 0.12f + 0.88f * Mathf.Clamp01(stress);

            // 环境层音量施加
            if (sourcesReady)
            {
                roomToneSrc.volume = AmbBase * pauseMul * silenceMul;
                whisperSrc.volume = WhisperBase * whisperStress * pauseMul * silenceMul;
                ghostSrc.volume = GhostBase * ghostLevel * pauseMul * silenceMul;
            }

            // 随机环境调度（仅游玩中、未暂停、未在突然寂静里）
            if (phasePlaying && !paused && !silenceActive)
            {
                ScheduleAmbience(dt);
                ScheduleProximity(dt);
                ScheduleSilence(dt);
            }
        }

        // ── 事件处理 ────────────────────────────────────────────────────────

        private void HandlePhaseChanged(Phase phase)
        {
            var playing = phase == Phase.Playing;
            if (playing && !phasePlaying)
            {
                // 进入游玩：起环境层、复位突然寂静计数。
                phasePlaying = true;
                silenceCount = 0;
                silenceTimer = 0f;
                nextSilenceInterval = SilenceMinInterval;
                EnsureSources();
                StartAmbience();
                ReapplyRoom(CurrentRoomId());
            }
            else if (!playing)
            {
                phasePlaying = false;
                StopAmbience();
            }
        }

        private void HandleRoomChanged(string fromRoomId, string toRoomId, string viaDoorId)
        {
            // 房间切换只发生在游玩阶段；即使错过了最初的 PhaseChanged(Playing)，
            // 也据此把环境层拉起，保证底噪一定启动。
            if (!phasePlaying)
            {
                phasePlaying = true;
                EnsureSources();
                StartAmbience();
            }

            ReapplyRoom(toRoomId);
        }

        private void HandleInteractionPerformed(string interactionId)
        {
            // C1 通用点击轻响（节流，避免高频交互堆叠）。
            if (Time.unscaledTime - lastClick < 0.22f)
            {
                return;
            }

            lastClick = Time.unscaledTime;
            Play(SfxClipFactory.Click(), 0.12f, 0f, 4200f);
        }

        private void HandleItemAcquired(string itemId)
        {
            Play(SfxClipFactory.Pickup(), 0.5f, 0f, 5200f);
        }

        private void HandlePuzzleSolved(string puzzleId)
        {
            Play(SfxClipFactory.PuzzleSolve(), 0.5f, 0f, 3200f);
        }

        private void HandleIncensePlaced(string roomId)
        {
            Play(SfxClipFactory.Incense(), 0.45f, 0f, 3600f);
        }

        private void HandleHallConfirmed()
        {
            Play(SfxClipFactory.HallConfirm(), 0.6f, 0f, 2200f);
        }

        private void HandleGhostNearby(bool near)
        {
            ghostNear = near;
            if (near)
            {
                stepTimer = 0.3f;
                breathTimer = 1.5f;
                Play(SfxClipFactory.GhostFootstep(), 0.4f, RandomPan(), 1800f);
            }
        }

        private void HandleGhostAttacked(int remaining)
        {
            Play(SfxClipFactory.GhostAttack(), 0.7f, RandomPan(), 1600f);
        }

        private void HandlePhoneRingStarted()
        {
            EnsureSources();
            if (phoneSrc == null || phoneSrc.clip != null)
            {
                return;
            }

            phoneSrc.clip = SfxClipFactory.PhoneRing();
            phoneSrc.loop = true;
            phoneSrc.volume = PhoneBase;
            phoneSrc.Play();
        }

        private void HandlePhoneRingStopped()
        {
            if (phoneSrc != null && phoneSrc.isPlaying)
            {
                phoneSrc.Stop();
                phoneSrc.clip = null;
            }
        }

        private void HandlePlayerDied()
        {
            Play(SfxClipFactory.Death(), 0.7f, 0f, 1400f);
            Play(SfxClipFactory.Tinnitus(), 0.5f, 0f, 6000f);
        }

        private void HandleEndingChosen(string endingId)
        {
            StopAmbience();
            Play(SfxClipFactory.Ending(), 0.6f, 0f, 2600f);
        }

        private void HandleSaveLoaded()
        {
            // 读档/回档：复位突然寂静计数与房间混响。
            silenceCount = 0;
            silenceTimer = 0f;
            silenceActive = false;
            ReapplyRoom(CurrentRoomId());
        }

        // ── 环境调度 ────────────────────────────────────────────────────────

        private void ScheduleAmbience(float dt)
        {
            windTimer -= dt;
            if (windTimer <= 0f)
            {
                windTimer = Random.Range(18f, 40f);
                Play(SfxClipFactory.WindGust(), 0.14f, RandomPan() * 0.4f, 1400f);
            }

            beamTimer -= dt;
            if (beamTimer <= 0f)
            {
                beamTimer = Random.Range(25f, 60f);
                Play(SfxClipFactory.WoodBeam(), 0.16f, 0f, 900f);
            }

            distantTimer -= dt;
            if (distantTimer <= 0f)
            {
                distantTimer = Random.Range(30f, 70f);
                Play(SfxClipFactory.DistantThud(), 0.18f, RandomPan(), 700f);
            }
        }

        private void ScheduleProximity(float dt)
        {
            if (!ghostNear)
            {
                return;
            }

            stepTimer -= dt;
            if (stepTimer <= 0f)
            {
                stepTimer = Random.Range(0.4f, 0.85f);
                Play(SfxClipFactory.GhostFootstep(), 0.45f, RandomPan(), 1800f);
            }

            breathTimer -= dt;
            if (breathTimer <= 0f)
            {
                breathTimer = Random.Range(2.5f, 4.5f);
                Play(SfxClipFactory.GhostBreath(), 0.3f, RandomPan() * 0.5f, 1500f);
            }
        }

        private void ScheduleSilence(float dt)
        {
            silenceTimer += dt;
            if (silenceCount >= SilenceMaxCount)
            {
                return;
            }

            if (silenceTimer >= nextSilenceInterval && Random.value < 0.012f)
            {
                silenceActive = true;
                silenceRemain = SilenceDuration;
                silenceCount++;
                silenceTimer = 0f;
                nextSilenceInterval = Random.Range(SilenceMinInterval, SilenceMaxInterval);
            }
        }

        // ── 资源与播放 ──────────────────────────────────────────────────────

        private void EnsureSources()
        {
            if (sourcesReady || Application.isBatchMode)
            {
                return;
            }

            roomToneSrc = MakeSource("Sfx_RoomTone", true);
            roomToneSrc.clip = SfxClipFactory.RoomTone();
            roomToneSrc.loop = true;
            roomToneSrc.volume = 0f;
            roomToneSrc.Play();

            whisperSrc = MakeSource("Sfx_Whisper", true);
            whisperSrc.clip = SfxClipFactory.Whisper();
            whisperSrc.loop = true;
            whisperSrc.volume = 0f;
            whisperSrc.Play();

            ghostSrc = MakeSource("Sfx_Ghost", true);
            ghostSrc.clip = SfxClipFactory.GhostDrone();
            ghostSrc.loop = true;
            ghostSrc.volume = 0f;
            ghostSrc.Play();

            phoneSrc = MakeSource("Sfx_Phone", true);
            phoneSrc.loop = false;
            phoneSrc.volume = PhoneBase;

            pool = new AudioSource[8];
            for (var i = 0; i < pool.Length; i++)
            {
                pool[i] = MakeSource("Sfx_Pool" + i, false);
            }

            if (adaptive == null)
            {
                adaptive = FindAnyObjectByType<AdaptiveAudioDirector>();
            }

            sourcesReady = true;
        }

        private AudioSource MakeSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.loop = loop;
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 4000f;
            lp.lowpassResonanceQ = 1f;
            return src;
        }

        private void StartAmbience()
        {
            EnsureSources();
            if (!sourcesReady)
            {
                return;
            }

            if (!roomToneSrc.isPlaying) roomToneSrc.Play();
            if (!whisperSrc.isPlaying) whisperSrc.Play();
            if (!ghostSrc.isPlaying) ghostSrc.Play();
        }

        private void StopAmbience()
        {
            if (!sourcesReady)
            {
                return;
            }

            roomToneSrc.Stop();
            whisperSrc.Stop();
            ghostSrc.Stop();
            if (phoneSrc.isPlaying)
            {
                phoneSrc.Stop();
                phoneSrc.clip = null;
            }
        }

        private void ReapplyRoom(string roomId)
        {
            EnsureSources();
            if (!sourcesReady)
            {
                return;
            }

            var cutoff = RoomCutoff(roomId);
            SetCutoff(roomToneSrc, cutoff);
            SetCutoff(whisperSrc, cutoff * 1.4f);
        }

        private static void SetCutoff(AudioSource src, float hz)
        {
            if (src == null)
            {
                return;
            }

            var lp = src.GetComponent<AudioLowPassFilter>();
            if (lp != null)
            {
                lp.cutoffFrequency = hz;
            }
        }

        /// <summary>按房间拓扑给当前房间一个混响（低通）预设，越大越空旷越低沉。</summary>
        private static float RoomCutoff(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return 3600f;
            }

            if (id == "central_hall" || id == "main_hall" || id == "ancestral_hall"
                || id == "east_corridor_lower" || id == "north_corridor")
            {
                return 2400f;
            }

            if (id == "skywell" || id == "study")
            {
                return 3000f;
            }

            return 3600f;
        }

        private void Play(AudioClip clip, float vol, float pan, float cutoff)
        {
            if (Application.isBatchMode || AudioListener.volume <= 0f || clip == null)
            {
                return;
            }

            EnsureSources();
            if (!sourcesReady || pool == null)
            {
                return;
            }

            var src = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            src.panStereo = Mathf.Clamp(pan, -1f, 1f);
            SetCutoff(src, cutoff);
            src.PlayOneShot(clip, Mathf.Clamp01(vol * SfxGain) * pauseMul);
        }

        /// <summary>
        /// 跳脸专用：满音量、全频、不吃 pauseMul（天平置换等对峙演出会在冻结期触发跳脸，
        /// 若沿用暂停衰减会把它压得听不见，故绕过）。
        /// </summary>
        private void PlayJumpscareFull()
        {
            if (Application.isBatchMode || AudioListener.volume <= 0f)
            {
                return;
            }

            EnsureSources();
            if (!sourcesReady || pool == null)
            {
                return;
            }

            var src = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            src.panStereo = 0f;
            SetCutoff(src, 20000f); // 放开低通，让「噔」的低频冲击完整通过
            src.PlayOneShot(SfxClipFactory.Jumpscare(), 1f);
        }

        /// <summary>
        /// 高恐惧逼近专用：满音量咆哮 + 3 声越来越急、越来越响的近距离脚步。
        /// 绕过 pauseMul 与低通，保证演示时听得清；不改任何一次性音效的原有增益。
        /// </summary>
        private IEnumerator RoarThenApproachSteps()
        {
            PlayFull(SfxClipFactory.GhostRoar(), 1f, 20000f);
            // 叠一层低频喉音，让咆哮比普通「一声叫」明显更厚更响。
            PlayFull(SfxClipFactory.ChargeLunge(2), 0.55f, 20000f);

            var delays = new[] { 0.32f, 0.32f, 0.26f };
            var volumes = new[] { 0.82f, 0.94f, 1f };
            for (var i = 0; i < delays.Length; i++)
            {
                yield return new WaitForSecondsRealtime(delays[i]);
                PlayFull(SfxClipFactory.GhostFootstep(), volumes[i], 12000f, RandomPan() * 0.5f);
            }
        }

        /// <summary>全频、满刻度一次性播放：用于演示里必须听清的咆哮与脚步。</summary>
        private void PlayFull(AudioClip clip, float volume, float cutoff, float pan = 0f)
        {
            if (Application.isBatchMode || AudioListener.volume <= 0f || clip == null)
            {
                return;
            }

            EnsureSources();
            if (!sourcesReady || pool == null)
            {
                return;
            }

            var src = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            src.panStereo = Mathf.Clamp(pan, -1f, 1f);
            SetCutoff(src, cutoff);
            src.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private static float RandomPan()
        {
            return Random.Range(-0.6f, 0.6f);
        }

        private static string CurrentRoomId()
        {
            var gsm = FindAnyObjectByType<GameStateManager>();
            var state = gsm != null ? gsm.State : null;
            return state != null ? state.currentRoomId : null;
        }

        // ── 静态门面（游戏触发点直接调用；全部可空保护） ───────────────────

        /// <summary>门音效是否过了冷却（2s 内的重复进出门直接跳过，避免音效叠加吵闹）。</summary>
        private static bool DoorSfxReady()
        {
            if (Application.isBatchMode)
            {
                return false;
            }
            var now = Time.unscaledTime;
            if (now - lastDoorSfxTime < DoorSfxCooldown)
            {
                return false;
            }
            lastDoorSfxTime = now;
            return true;
        }

        public static void PlayDoorCreak()
        {
            if (s_instance == null || !DoorSfxReady()) return;
            s_instance.Play(SfxClipFactory.DoorCreak(), 0.9f, 0f, 2600f);
            RegisterLoudNoise();
        }

        public static void PlayDoorBlocked()
        {
            if (s_instance == null || !DoorSfxReady()) return;
            s_instance.Play(SfxClipFactory.DoorBlocked(), 0.9f, 0f, 3200f);
            RegisterLoudNoise();
        }

        /// <summary>
        /// 用户反馈：发出一次开门声，纸灵就朝玩家方向走一格（不再累计 3 次）。
        /// 只有真正发声（通过 2s 冷却）的那一次才吸引，避免冷却期内反复触发。
        /// 走 <see cref="GhostDirector.LureByLoudNoise"/> 复用遭遇判定，不会凭空贴脸。
        /// </summary>
        private static void RegisterLoudNoise()
        {
            var ghost = FindAnyObjectByType<GhostDirector>();
            if (ghost != null)
            {
                ghost.LureByLoudNoise();
                Debug.Log("[PaperCoffin] 开门声 —— 纸灵被吸引，朝玩家移动一步。");
            }
        }

        public static void PlayPuzzleSwap() { s_instance?.Play(SfxClipFactory.PuzzleSwap(), 0.6f, 0f, 4000f); }
        public static void PlayScalePlace() { s_instance?.Play(SfxClipFactory.ScalePlace(), 0.65f, 0f, 2600f); }
        public static void PlayScaleTake() { s_instance?.Play(SfxClipFactory.ScaleTake(), 0.55f, 0f, 3000f); }
        public static void PlayIncense() { s_instance?.Play(SfxClipFactory.Incense(), 0.6f, 0f, 3600f); }
        public static void PlayPageTurn() { s_instance?.Play(SfxClipFactory.PageTurn(), 0.6f, 0f, 7000f); }
        public static void PlayJumpscare() { s_instance?.PlayJumpscareFull(); }
        public static void PlayCandleRepel(bool dropRedPaper) { s_instance?.Play(SfxClipFactory.CandleRepel(dropRedPaper), 0.65f, 0f, 2200f); }
        public static void PlayPhoneApproach() { s_instance?.Play(SfxClipFactory.PhoneApproach(), 0.9f, RandomPan() * 0.4f, 3600f); }
        public static void PlayRitualBeat() { s_instance?.Play(SfxClipFactory.RitualBeat(), 0.9f, 0f, 1400f); }

        // ── 3D 对峙专用（黑空间，放开低通，声像居中保证「贴脸」感） ──────────
        /// <summary>每次强化冲锋的低吼：chargeIndex 0/1/2 逐次更凶。</summary>
        public static void PlayChargeLunge(int chargeIndex)
        {
            s_instance?.Play(SfxClipFactory.ChargeLunge(chargeIndex), 0.8f + chargeIndex * 0.1f, 0f, 18000f);
        }

        /// <summary>击退后纸灵藏在最远处时的湿软脚步声；随机间隔由导演层控制。</summary>
        public static void PlayGhostFootstep()
        {
            s_instance?.Play(SfxClipFactory.GhostFootstep(), 0.5f, RandomPan(), 1800f);
        }

        /// <summary>第三次击退后纸灵的终极尖叫。</summary>
        public static void PlayScream() { s_instance?.Play(SfxClipFactory.Scream(), 1f, 0f, 20000f); }

        /// <summary>纸灵切入血盆大口形态时的怪物咆哮（对峙黑空间，满音量）。</summary>
        public static void PlayGhostRoar() { s_instance?.Play(SfxClipFactory.GhostRoar(), 1f, 0f, 20000f); }

        /// <summary>高恐惧逼近：放大的咆哮 + 急促渐进脚步。由 GhostDirector 在两次逼近前调用。</summary>
        public static void PlayGhostRoarWithSteps()
        {
            if (s_instance == null || Application.isBatchMode) return;
            s_instance.StartCoroutine(s_instance.RoarThenApproachSteps());
        }

        /// <summary>纸灵被击退时的怪物惨叫：两种随机播放一种。</summary>
        public static void PlayGhostShriek()
        {
            s_instance?.Play(SfxClipFactory.GhostShriek(Random.Range(0, 2)), 1f, 0f, 20000f);
        }
        public static void PlayNotice()
        {
            if (s_instance == null)
            {
                return;
            }

            if (Time.unscaledTime - s_instance.lastNotice < 0.18f)
            {
                return;
            }

            s_instance.lastNotice = Time.unscaledTime;
            s_instance.Play(SfxClipFactory.Notice(), 0.2f, 0f, 5200f);
        }
    }
}
