using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 3D 纸灵对峙导演（第八轮：完整人形 + 口腔贴图 + 六段式流程 + 光影景深）。
    ///
    /// 流程（用户定稿）：
    ///   ① 遭遇：纸灵以完整 3D 人形出现在玩家当前画面的偏中心随机位置，盯着玩家一动不动。
    ///      做法：把当前房间插画当作 3D 背景板（视觉与 2D 完全一致 → 无缝），纸灵站在背景板前。
    ///   ② 视野渐黑，但纸灵始终不被压暗（只暗背景板与灯光）。
    ///   ③ 全黑一瞬无缝传送到对峙黑空间（纸灵退到远处，背景板换成地面/后墙）。
    ///   ④ 纸灵每 0.75~1.25s 朝玩家瞬移一段，共三段冲到面前。
    ///   ⑤ 第三段瞬移同时切血盆大口 + 咆哮；随机「正面贴脸」或「视野背后」，
    ///      背后时 1.5s 内没回头就左右探头二次吓人。
    ///   ⑥ 击退成功：尖叫挣扎 → 传送到视野外 → 1s 后重新开始瞬移循环；第三次击退结束对峙。
    ///
    /// 衔接方式（关键）：不新增事件、不改 GhostDirector / PhoneEventController。
    /// 本导演每帧检测 <see cref="StandoffController.Active"/> 的上升/下降沿：
    ///   - 上升沿 → 接管表现层（StandoffPanel 已被 3D 模式隐藏，2D 判定停摆）；
    ///   - 结束 → 调 <see cref="StandoffController.ForceFinish"/>，走原结算路径。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Ghost3DConfrontationDirector : MonoBehaviour
    {
        // ── 自举单例 ─────────────────────────────────────────────────────────
        private static Ghost3DConfrontationDirector s_instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (s_instance != null) return;
            var go = new GameObject("Ghost3DConfrontationDirector");
            DontDestroyOnLoad(go);
            go.AddComponent<Ghost3DConfrontationDirector>();
        }

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }
            s_instance = this;
            ApplyTuning();
        }

        private void OnDisable()
        {
            RestoreCursor();
            RestoreWorldCanvases();
            RestoreHostCamera();
        }

        private void OnDestroy()
        {
            ReleaseWorld();
            if (s_instance == this) s_instance = null;
        }

        // ── 阶段机 ───────────────────────────────────────────────────────────
        private enum Stage
        {
            Idle,          // 未对峙
            Encounter,     // 纸灵出现在玩家当前画面里，静止凝视
            Darken,        // 视野渐黑（纸灵保持可见）
            Transfer,      // 全黑瞬间传送到对峙空间，随后淡入
            Hunt,          // 三段瞬移逼近
            Gaze,          // 贴脸对峙：注视纸灵累计击退进度
            Repelled,      // 击退演出：尖叫挣扎 → 传送到视野外 → 1s 后重新开始
            FinalRepel,    // 第三次：彻底溃散，结束对峙
            CandleFlash,   // 蜡烛耀光驱散
            Restore        // 平滑恢复 2D 画面
        }

        private Stage stage = Stage.Idle;
        private float stageTime;

        // ── 可调数值 ─────────────────────────────────────────────────────────
        // 原为 const，现改为 static 字段：默认值保持与最初设计完全一致，
        // 运行时由 confrontation_tuning.json 覆盖（组长改文本即可调参，无需 Unity / 编译）。
        private const int ConfrontLayer = 30;         // 专用层：只有对峙相机渲染（结构性，不开放）

        private static int ChargeCountToWin = 3;       // 三次击退后结束

        private static float EncounterSeconds = 2.6f;  // ① 静止凝视时长
        private static float EncounterDarkSeconds = 1.35f; // ② 渐黑时长
        private static float TransferBlackHold = 0.28f;    // ③ 全黑保持（切换瞬间）
        private static float TransferFadeIn = 0.80f;       // ③ 淡入对峙空间

        private static float HoldMin = 0.75f;          // ④ 两次瞬移之间的停留
        private static float HoldMax = 1.25f;
        private static float BlinkFlashSeconds = 0.10f; // 瞬移时的黑闪

        // 纸灵是完整人形（HeadShell = 身体，HeadShell.001 = 头），按真人比例略高一点更压迫。
        private static float SpiritHeight = 2.05f;
        private static float CameraEyeY = 1.55f;
        // 三段瞬移的落点（相对相机视线方向的水平偏角 / 距离 / 离地高度由 stands 计算）
        private static float FarZ = -13f;              // 对峙空间起点（远处）
        private static float Step2Dist = 7.6f;
        private static float Step3Dist = 3.5f;
        private static float NearDist = 0.56f;         // ⑤ 贴脸距离（快贴到鼻尖）
        private static float BehindDist = 0.85f;       // ⑤ 背后距离
        private static float PeekDist = 0.95f;         // 探头距离

        // 可见范围 = 纸灵初始站立的最远距离再收紧一点：它站在起点时只剩一层隐约的轮廓。
        private static float FogStart = 6.8f;
        private static float FogEnd = 14.2f;
        private static Color FogTint = new Color(0.007f, 0.006f, 0.008f);

        private static float BehindCheck = 1.5f;       // 背后多久没被看到就探头
        private static float FocusAngle = 20f;         // 「处于视野中央」判定角
        private static float GazeRequired = 1.45f;     // 一次击退需要累计注视秒数
        private static float DistractionLimit = 12f;   // 一直不看纸灵多久判负

        private static float RepelStruggle = 0.75f;    // ⑥ 尖叫挣扎时长
        private static float RepelAwayHold = 1.0f;     // ⑥ 传送到视野外后的静止
        private static float FinalRepelSeconds = 1.9f;
        private static float RestoreDarkSeconds = 0.55f;
        private static float RestoreLightSeconds = 0.80f;

        private static float CandleFocusAngle = 13f;
        private static float CandleGazeRequired = 1.6f;
        private const float MawOpenSign = 1f;           // 结构性：张口标记，不开放

        private static float LookSensitivity = 2.0f;

        // 灯光强度（可被配置覆盖）
        private static float KeyLightIntensity = 1.15f;
        private static float RimLightIntensity = 11f;
        private static float FaceLightIntensity = 7.5f;
        private static float MawLightIntensity = 1.2f;
        private static float MawLightRange = 2.2f;

        /// <summary>把包外 JSON 的参数镜像到上面的字段；缺失字段保留 C# 默认值。</summary>
        private static void ApplyTuning()
        {
            var t = ConfrontTuning.Data;
            ChargeCountToWin = t.chargeCountToWin;
            EncounterSeconds = t.encounterSeconds;
            EncounterDarkSeconds = t.encounterDarkSeconds;
            TransferBlackHold = t.transferBlackHold;
            TransferFadeIn = t.transferFadeIn;
            HoldMin = t.holdMin;
            HoldMax = t.holdMax;
            BlinkFlashSeconds = t.blinkFlashSeconds;
            SpiritHeight = t.spiritHeight;
            CameraEyeY = t.cameraEyeY;
            FarZ = t.farZ;
            Step2Dist = t.step2Dist;
            Step3Dist = t.step3Dist;
            NearDist = t.nearDist;
            BehindDist = t.behindDist;
            PeekDist = t.peekDist;
            FogStart = t.fogStart;
            FogEnd = t.fogEnd;
            FogTint = new Color(t.fogR, t.fogG, t.fogB, 1f);
            BehindCheck = t.behindCheck;
            FocusAngle = t.focusAngle;
            GazeRequired = t.gazeRequired;
            DistractionLimit = t.distractionLimit;
            RepelStruggle = t.repelStruggle;
            RepelAwayHold = t.repelAwayHold;
            FinalRepelSeconds = t.finalRepelSeconds;
            RestoreDarkSeconds = t.restoreDarkSeconds;
            RestoreLightSeconds = t.restoreLightSeconds;
            CandleFocusAngle = t.candleFocusAngle;
            CandleGazeRequired = t.candleGazeRequired;
            PeekSeconds = t.peekSeconds;
            LookSensitivity = t.lookSensitivity;
            KeyLightIntensity = t.keyIntensity;
            RimLightIntensity = t.rimIntensity;
            FaceLightIntensity = t.faceIntensity;
            MawLightIntensity = t.mawIntensity;
            MawLightRange = t.mawRange;
        }

        /// <summary>热重载后把颜色/强度类参数即时作用到已存在的灯光与雾。</summary>
        private void ReapplyLiveTuning()
        {
            if (fogCaptured)
            {
                RenderSettings.fogColor = FogTint;
                RenderSettings.fogStartDistance = FogStart;
                RenderSettings.fogEndDistance = FogEnd;
            }
            if (keyLight != null) keyLight.intensity = KeyLightIntensity;
            if (rimLight != null) rimLight.intensity = RimLightIntensity;
            if (faceLight != null) faceLight.intensity = FaceLightIntensity;
            if (mawLight != null) mawLight.range = MawLightRange;
        }

        // FBX 里整个人形是「躺着、脸朝 +Y」的（DonorRig/HeadShell 节点 X 旋转 -90°），
        // 不补这 90° 就永远只看得到后脑勺。
        private static readonly Quaternion ModelUpright = Quaternion.Euler(90f, 0f, 0f);

        // ── 运行时引用 ───────────────────────────────────────────────────────
        private StandoffController standoff;
        private bool wasActive;

        private GameObject worldRoot;
        private Camera confrontCamera;

        private Camera hostCamera;
        private bool hostCameraCaptured;
        private Transform hostCameraParent;
        private int hostCameraOriginalMask;
        private float hostCameraOriginalDepth;
        private Vector3 hostCameraOriginalPos;
        private Quaternion hostCameraOriginalRot;
        private Vector3 hostCameraOriginalLocalPos;
        private Quaternion hostCameraOriginalLocalRot;
        private float hostCameraOriginalFov;
        private float hostCameraOriginalNear;
        private float hostCameraOriginalFar;
        private CameraClearFlags hostCameraOriginalClearFlags;
        private Color hostCameraOriginalBg;
        private RenderTexture hostCameraOriginalTarget;
        private Rect hostCameraOriginalRect;
        private CameraType hostCameraOriginalType;
        private bool hostCameraOriginalHdr;
        private bool hostCameraOriginalMsaa;
        private bool hostCameraOriginalPostFx;

        private Canvas uiCanvas;
        private CanvasGroup uiGroup;
        private Image blackVeil;
        private Image reticle;
        private Image progressFill;
        private Image chargePips;
        private Image flashVeil;
        private TextMeshProUGUI lookHint;

        private readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        private bool worldCanvasesHidden;

        // 纸灵
        private GameObject spirit;        // 闭嘴版（完整人形）
        private GameObject spiritOpen;    // 张嘴版（血盆大口）
        private Transform spiritRoot;
        // 口腔深处的「喉咙」遮挡体：挡住张嘴版内腔里那块惨白的纸面，并靠球面受光做出纵深。
        private Transform throat;
        private Transform modelPivot;
        private float spiritScale = 1f;
        private float spiritStandY = 1.02f; // 站立时挂点高度（脚踩地）
        private float headOffsetY = 0.92f;  // 头中心相对挂点的本地高度（缩放前）
        private float modelHeight = 1f;
        private bool mouthOpenShown;
        private bool modelUsable;
        private GameObject spiritFace;
        private Light keyLight;
        private Light rimLight;
        private Light faceLight;
        private Light mawLight;

        // 距离雾（对峙空间的可视范围）
        private bool fogCaptured;
        private bool savedFog;
        private FogMode savedFogMode;
        private Color savedFogColor;
        private float savedFogStart;
        private float savedFogEnd;

        // 背景板（遭遇阶段用当前房间插画）
        private Renderer backdrop;
        private Material backdropMat;
        private Texture2D backdropTex;
        private GameObject floorGo;
        private GameObject wallGo;

        // 后处理
        private Volume postVolume;
        private VolumeProfile postProfile;
        private DepthOfField dof;

        private bool showDebug;
        private GUIStyle debugStyle;

        private Transform jaw;
        private Quaternion jawRest;
        private float mawOpenCur;
        private float mawOpenTarget;

        private GameObject candleRoot;
        private Transform candleFlame;
        private Light candleLight;
        private bool candleAvailable;
        private float candleGazeTime;

        private GameStateManager stateManager;

        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> boneRest = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Transform> bonesOpen = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> boneRestOpen = new Dictionary<string, Quaternion>();

        private float yaw;
        private float pitch;
        private Vector2 lastMouseDelta;

        private int repelDone;
        private float gazeTime;
        private float distractionTime;
        private bool worldReady;

        // 瞬移循环状态
        private int huntStep;           // 0=远处待机，1/2/3=已瞬移段数
        private float huntHold;         // 距离下一次瞬移的秒数
        private bool blinkFlash;
        private float blinkFlashTime;

        // ⑤ 背后情况
        private bool spiritBehind;
        private float behindTimer;
        private bool peeked;
        private Vector3 peekFrom;
        private Vector3 peekTo;
        private float peekTime;
        private static float PeekSeconds = 0.32f;

        // ⑥ 击退演出
        private Vector3 repelAwayPos;
        private Vector3 repelBasePos;
        private bool repelTeleported;

        private float restoreVeilStart;

        // ── 主循环 ───────────────────────────────────────────────────────────
        private void Update()
        {
            // 包外配置热重载：组长改完 JSON 保存，约 0.75 秒内生效，无需重启游戏/重新编译。
            if (ConfrontTuning.PollHotReload())
            {
                ApplyTuning();
                ReapplyLiveTuning();
            }

            if (standoff == null)
            {
                standoff = FindAnyObjectByType<StandoffController>();
                if (standoff == null) return;
            }
            if (stateManager == null) stateManager = FindAnyObjectByType<GameStateManager>();

            var active = standoff.Active && standoff.Use3DConfrontation;
            if (active && !wasActive)
            {
                BeginConfront();
            }
            else if (!active && wasActive && stage != Stage.Restore && stage != Stage.Idle)
            {
                BeginRestore();
            }
            wasActive = active;

            if (stage == Stage.Idle) return;
            if (Application.isBatchMode) return;

            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            stageTime += dt;

            // 遭遇与渐黑阶段锁视角：背景是一张铺满的插画板，玩家一转就会露出板边。
            // 这两段本来就是「被它钉在原地」的演出，等进入狩猎才放开鼠标。
            if (stage != Stage.Encounter && stage != Stage.Darken && stage != Stage.Transfer)
                ApplyLookInput(dt);

            switch (stage)
            {
                case Stage.Encounter: TickEncounter(dt); break;
                case Stage.Darken: TickDarken(dt); break;
                case Stage.Transfer: TickTransfer(dt); break;
                case Stage.Hunt: TickHunt(dt); break;
                case Stage.Gaze: TickGaze(dt); break;
                case Stage.Repelled: TickRepelled(dt); break;
                case Stage.FinalRepel: TickFinalRepel(dt); break;
                case Stage.CandleFlash: TickCandleFlash(); break;
                case Stage.Restore: TickRestore(); break;
            }

            AnimateSpirit(dt);
            AnimateSpiritFace();
            AnimateMaw(dt);
            AnimateCandle(dt);
            TickBlinkFlash(dt);
            UpdateLightsAndFocus();
        }

        /// <summary>灯光跟随纸灵 + 景深对焦到纸灵（景深把背景板/黑空间虚化，纸灵保持锐利）。</summary>
        private void UpdateLightsAndFocus()
        {
            if (spiritRoot == null || confrontCamera == null) return;
            var headPos = HeadPosition;

            if (faceLight != null)
            {
                // 面部补光贴着头前方一点，永远把脸照出来（不随纸灵跑远而失效）。
                var toCam = (confrontCamera.transform.position - headPos).normalized;
                faceLight.transform.position = headPos + toCam * 1.35f + Vector3.up * 0.25f;
                faceLight.intensity = Mathf.Lerp(faceLight.intensity, 7.5f, 0.12f);
            }
            if (rimLight != null)
            {
                // 轮廓光从纸灵背后打，勾出纸壳边缘与头发丝，避免整个人糊成黑影。
                var back = (headPos - confrontCamera.transform.position).normalized;
                rimLight.transform.position = headPos + back * 1.6f + Vector3.up * 0.55f;
            }
            if (keyLight != null)
            {
                keyLight.transform.rotation = Quaternion.LookRotation(
                    (headPos - keyLight.transform.position).normalized, Vector3.up);
            }

            var toCamera = (confrontCamera.transform.position - headPos).normalized;
            if (mawLight != null)
            {
                // 灯放在唇齿之间（比头心更靠相机一点、略低），射程只有 0.62m：
                // 门牙被照亮、越往喉咙越暗，嘴腔就有了纵深而不是一张平贴图。
                mawLight.transform.position = headPos + toCamera * 0.90f + Vector3.down * 0.02f;
                var wantIntensity = mouthOpenShown ? MawLightIntensity : 0f;
                mawLight.intensity = Mathf.Lerp(mawLight.intensity, wantIntensity, 0.16f);
            }

            if (throat != null)
            {
                // 贴在唇齿之后：比头心略低、略靠相机，正好堵住内腔那块纸面。
                throat.position = headPos + toCamera * 0.030f + Vector3.down * 0.072f;
                throat.rotation = Quaternion.LookRotation(toCamera, Vector3.up);
            }

            if (dof != null)
            {
                var d = Vector3.Distance(confrontCamera.transform.position, headPos);
                // 血盆大口贴脸时把焦点从「头部中心」压到「唇齿前一点」，光圈再收一档：
                // 牙关锐利、喉咙化开 —— 这就是用户要的「口腔内部的景深」。
                // 血盆大口贴脸时，焦点从「头心」前移到「唇齿面」：
                // 正面獠牙保持锐利，喉咙（在它后面 10cm 左右）自然化开 —— 口腔里就有了景深。
                var closeup = mouthOpenShown && d < 1.7f;
                dof.focusDistance.value = Mathf.Clamp(closeup ? d - 0.10f : d, 0.4f, 40f);
            }
        }

        // ── 实机诊断层（F3）─────────────────────────────────────────────────
        private void OnGUI()
        {
            if (Application.isBatchMode || !worldReady || stage == Stage.Idle) return;

            var e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.F3)
            {
                showDebug = !showDebug;
                e.Use();
            }
            if (!showDebug) return;

            if (debugStyle == null)
            {
                debugStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = false };
                debugStyle.normal.textColor = Color.white;
            }

            var cam = confrontCamera;
            var headPos = HeadPosition;
            var sp = cam != null ? cam.WorldToScreenPoint(headPos) : Vector3.zero;
            var angle = -1f;
            if (cam != null)
            {
                var to = headPos - cam.transform.position;
                angle = Vector3.Angle(cam.transform.forward, to.normalized);
            }

            var rendTotal = 0;
            var rendVisible = 0;
            if (spirit != null)
            {
                var rs = spirit.GetComponentsInChildren<Renderer>(true);
                rendTotal = rs.Length;
                for (var i = 0; i < rs.Length; i++)
                {
                    if (rs[i].enabled && rs[i].gameObject.activeInHierarchy) rendVisible++;
                }
            }

            var sb = new System.Text.StringBuilder(512);
            sb.AppendLine("3D 对峙诊断（F3 关闭）");
            sb.AppendLine("stage=" + stage + "  t=" + stageTime.ToString("F2") + "  repel=" + repelDone);
            if (cam != null)
            {
                sb.AppendLine("相机 " + cam.name + "  mask=" + cam.cullingMask + "  fov=" + cam.fieldOfView.ToString("F0"));
                sb.AppendLine("  位置 " + cam.transform.position.ToString("F2") + "  forward " + cam.transform.forward.ToString("F2"));
            }
            else sb.AppendLine("相机 <null>");
            sb.AppendLine("纸灵 挂点 " + (spiritRoot != null ? spiritRoot.position.ToString("F2") : "-") +
                          "  头 " + headPos.ToString("F2"));
            sb.AppendLine("  夹角 " + angle.ToString("F1") + "°（阈值 " + FocusAngle + "°）  屏幕 " + sp.ToString("F0"));
            sb.AppendLine("  渲染器 " + rendVisible + "/" + rendTotal + "  张嘴=" + mouthOpenShown +
                          "  背后=" + spiritBehind + "  探头=" + peeked);
            sb.AppendLine("  模型高 " + modelHeight.ToString("F2") + "m 缩放 " + spiritScale.ToString("F2") +
                          " → 人高 " + (modelHeight * spiritScale).ToString("F2") + "m");
            sb.AppendLine("hunt step=" + huntStep + "  hold=" + huntHold.ToString("F2") +
                          "  gaze=" + gazeTime.ToString("F2") + "/" + GazeRequired);
            sb.AppendLine("yaw=" + yaw.ToString("F1") + " pitch=" + pitch.ToString("F1") +
                          "  mouse=" + lastMouseDelta.ToString("F2"));
            sb.AppendLine("黑幕=" + (blackVeil != null ? blackVeil.color.a.ToString("F2") : "-") +
                          "  背景板=" + (backdrop != null && backdrop.gameObject.activeSelf) +
                          "  2D隐藏=" + worldCanvasesHidden);

            GUI.Box(new Rect(12f, 12f, 640f, 268f), GUIContent.none);
            GUI.Label(new Rect(22f, 16f, 625f, 262f), sb.ToString(), debugStyle);

            if (sp.z > 0f && sp.x >= 0f && sp.x <= Screen.width && sp.y >= 0f && sp.y <= Screen.height)
            {
                var gx = sp.x;
                var gy = Screen.height - sp.y;
                GUI.color = new Color(1f, 0.25f, 0.25f, 0.9f);
                GUI.DrawTexture(new Rect(gx - 1f, gy - 16f, 2f, 32f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(gx - 16f, gy - 1f, 32f, 2f), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        // ── 进入 / 退出 ──────────────────────────────────────────────────────
        private void BeginConfront()
        {
            if (!worldReady)
            {
                if (!BuildWorld())
                {
                    standoff.ForceFinish(StandoffOutcome.Lose, "对峙空间未能载入。");
                    return;
                }
            }

            repelDone = 0;
            gazeTime = 0f;
            distractionTime = 0f;
            candleGazeTime = 0f;
            mawOpenCur = 0f;
            mawOpenTarget = 0f;
            huntStep = 0;
            huntHold = 0f;
            spiritBehind = false;
            behindTimer = 0f;
            peeked = false;
            repelTeleported = false;
            blinkFlash = false;
            transferSwitched = false;
            if (jaw != null) jaw.localRotation = jawRest;
            stageTime = 0f;
            yaw = 0f;
            pitch = 0f;
            lastMouseDelta = Vector2.zero;

            // 蜡烛：仅当「持有 + 驱灵机会未用 + 非教学对峙」时出现
            candleAvailable = stateManager != null
                && stateManager.HasItem("candle")
                && !stateManager.HasFlag(StandoffController.CandleChargeFlag)
                && !standoff.Tutorial;
            if (candleRoot != null)
            {
                candleRoot.SetActive(candleAvailable);
                candleRoot.transform.position = new Vector3(1.55f, 1.0f, -3.0f);
            }
            if (candleLight != null) candleLight.intensity = 1.6f;

            if (blackVeil != null) { var c = blackVeil.color; c.a = 0f; blackVeil.color = c; }
            if (flashVeil != null) { var c = flashVeil.color; c.a = 0f; flashVeil.color = c; flashVeil.enabled = false; }
            if (uiGroup != null)
            {
                uiGroup.alpha = 1f;
                uiGroup.blocksRaycasts = false;
                uiGroup.interactable = false;
            }

            LockCursorForLook();
            if (lookHint != null) lookHint.text = string.Empty;
            SetHudVisible(false);

            PrepareHostCameraForConfront();
            HideWorldCanvases();

            // ① 遭遇：把当前房间插画搬进 3D 世界当背景板，再让纸灵站到它前面。
            //    因为整幅画面是同一张图、同一机位，切 Canvas 的瞬间玩家看不出区别。
            ShowBackdropFromCurrentRoom();
            // 遭遇阶段的世界 = 「房间插画背景板 + 纸灵」，地面/墙与蜡烛必须收起来，
            // 否则 60m 的灰地面会横在插画前面，一眼穿帮。
            if (floorGo != null) floorGo.SetActive(false);
            if (wallGo != null) wallGo.SetActive(false);
            if (candleRoot != null) candleRoot.SetActive(false);
            SetMouthForm(false);
            PlaceSpiritForEncounter();
            SetBackdropDarkness(0f);

            ResetPostProcessing(true);
            SetStage(Stage.Encounter);
        }

        private void BeginRestore()
        {
            restoreVeilStart = blackVeil != null ? blackVeil.color.a : 0f;
            stageTime = 0f;
            SetStage(Stage.Restore);
        }

        private void SetStage(Stage next)
        {
            stage = next;
            stageTime = 0f;
        }

        // ── ① 遭遇 ───────────────────────────────────────────────────────────
        /// <summary>纸灵站在背景板前「偏中心的随机位置」，面向玩家一动不动。</summary>
        private void PlaceSpiritForEncounter()
        {
            if (spiritRoot == null) return;
            var x = Random.Range(-1.05f, 1.05f);
            var z = Random.Range(-3.7f, -2.9f);
            spiritRoot.position = new Vector3(x, spiritStandY, z);
            spiritRoot.rotation = FacingCamera(Quaternion.identity);
            spiritRoot.localScale = Vector3.one * spiritScale;
            spiritLean = 0f;
            spiritRoot.rotation = FacingCamera(spiritRoot.rotation);
        }

        private void TickEncounter(float dt)
        {
            // 一动不动，只有极轻微的呼吸（模拟「它在憋着气看你」）。
            if (spiritRoot != null)
            {
                var breathe = Mathf.Sin(stageTime * 1.25f) * 0.012f;
                var p = spiritRoot.position;
                spiritRoot.position = new Vector3(p.x, spiritStandY + breathe, p.z);
            }
            if (stageTime >= EncounterSeconds)
            {
                SetStage(Stage.Darken);
            }
        }

        // ── ② 视野渐黑（纸灵始终可见）─────────────────────────────────────────
        private void TickDarken(float dt)
        {
            var k = Mathf.Clamp01(stageTime / EncounterDarkSeconds);
            var e = k * k * (3f - 2f * k);
            // 只压暗背景板与补光，纸灵本身几乎不变暗 —— 视觉上是「世界黑掉了，只有它还亮着」。
            SetBackdropDarkness(e);
            if (faceLight != null) faceLight.intensity = Mathf.Lerp(8f, 6.2f, e);
            if (rimLight != null) rimLight.intensity = Mathf.Lerp(9f, 14f, e); // 越黑轮廓越亮
            if (k >= 1f) SetStage(Stage.Transfer);
        }

        // ── ③ 无缝传送到对峙空间 ─────────────────────────────────────────────
        private bool transferSwitched;

        private void TickTransfer(float dt)
        {
            if (!transferSwitched)
            {
                transferSwitched = true;
                // 全黑一瞬：把纸灵退到远处、背景板换掉、黑幕拉满。
                HideBackdrop();
                if (floorGo != null) floorGo.SetActive(true);
                if (wallGo != null) wallGo.SetActive(true);
                if (spiritRoot != null)
                {
                    spiritRoot.position = new Vector3(0f, spiritStandY, FarZ);
                    spiritRoot.rotation = FacingCamera(Quaternion.identity);
                    spiritRoot.localScale = Vector3.one * spiritScale;
                }
                if (candleRoot != null && candleAvailable) candleRoot.SetActive(true);
                SetVeil(1f);
            }

            if (stageTime < TransferBlackHold) return;

            var k = Mathf.Clamp01((stageTime - TransferBlackHold) / TransferFadeIn);
            SetVeil(1f - k);
            if (k >= 1f)
            {
                SetVeil(0f);
                SetHudVisible(true);
                if (lookHint != null) lookHint.text = "移动鼠标转动视角 · 盯住纸灵";
                BeginHunt();
            }
        }

        // ── ④⑤ 三段瞬移 ─────────────────────────────────────────────────────
        private void BeginHunt()
        {
            huntStep = 0;
            huntHold = Random.Range(HoldMin, HoldMax);
            spiritBehind = false;
            behindTimer = 0f;
            peeked = false;
            gazeTime = 0f;
            distractionTime = 0f;

            if (spiritRoot != null)
            {
                var yawOff = Random.Range(-14f, 14f);
                spiritRoot.position = CameraSpacePoint(yawOff, Mathf.Abs(FarZ), spiritStandY);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            spiritLean = 0f;
            SetStage(Stage.Hunt);
        }

        private void TickHunt(float dt)
        {
            huntHold -= dt;
            if (huntHold > 0f) return;

            huntStep++;
            if (huntStep <= 2)
            {
                // 第 1、2 段：朝玩家方向瞬移一段。
                DoBlink(huntStep);
                huntHold = Random.Range(HoldMin, HoldMax);
            }
            else
            {
                // 第 3 段：贴脸 + 血盆大口 + 咆哮，随机「正面」或「背后」。
                DoFinalBlink();
                SetStage(Stage.Gaze);
            }
        }

        private void DoBlink(int step)
        {
            if (spiritRoot == null) return;
            var dist = step == 1 ? Step2Dist : Step3Dist;
            var yawOff = Random.Range(-11f, 11f);
            var y = Mathf.Lerp(spiritStandY, spiritStandY - 0.06f, step - 1);
            spiritRoot.position = CameraSpacePoint(yawOff, dist, y);
            spiritRoot.rotation = FacingCamera(Quaternion.identity);
            TriggerBlinkFlash();
            HorrorSfxDirector.PlayChargeLunge(step - 1);
        }

        private void DoFinalBlink()
        {
            if (spiritRoot == null) return;
            TriggerBlinkFlash();
            HorrorSfxDirector.PlayChargeLunge(2);

            var behind = Random.value < 0.5f;
            if (behind)
            {
                // ⑤ 第二种：瞬移到视野背后。
                spiritBehind = true;
                behindTimer = 0f;
                peeked = false;
                var yawOff = 180f + Random.Range(-12f, 12f);
                spiritRoot.position = CameraSpacePoint(yawOff, BehindDist, spiritStandY + 0.16f);
            }
            else
            {
                // ⑤ 第一种：正前方贴脸。
                spiritBehind = false;
                var yawOff = Random.Range(-7f, 7f);
                spiritRoot.position = CameraSpacePoint(yawOff, NearDist, 0.70f);
                spiritLean = 1f;
            }
            spiritRoot.rotation = FacingCamera(Quaternion.identity);
            SetMouthForm(true);   // 血盆大口
            HorrorSfxDirector.PlayGhostRoar();
        }

        /// <summary>⑤ 背后 1.5s 没被看到 → 从左右把脸探进视野，再吼一次。</summary>
        private bool CheckBehindPeek(float dt, bool looking)
        {
            if (!spiritBehind) return false;

            if (looking)
            {
                spiritBehind = false;
                return false;
            }

            behindTimer += dt;
            if (behindTimer < BehindCheck) return false;

            // 探头：从侧面 50° 移到 16°，像贴在耳边忽然伸过来。
            if (!peeked)
            {
                peeked = true;
                peekTime = 0f;
                var side = Random.value < 0.5f ? -1f : 1f;
                peekFrom = CameraSpacePoint(side * 52f, PeekDist, 0.72f);
                peekTo = CameraSpacePoint(side * 16f, PeekDist * 0.95f, 0.72f);
                spiritRoot.position = peekFrom;
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritLean = 1f;
                HorrorSfxDirector.PlayGhostRoar();
                TriggerBlinkFlash();
            }

            peekTime += dt;
            var k = Mathf.Clamp01(peekTime / PeekSeconds);
            var s = k * k * (3f - 2f * k);
            spiritRoot.position = Vector3.Lerp(peekFrom, peekTo, s);
            spiritRoot.rotation = FacingCamera(Quaternion.identity);
            return true;
        }

        // ── ⑥ 注视对峙 ───────────────────────────────────────────────────────
        private void TickGaze(float dt)
        {
            var looking = IsLookingAtSpirit();

            // 背后情况：1.5s 内回头即解除，否则探头二次惊吓。
            if (CheckBehindPeek(dt, looking))
            {
                looking = IsLookingAtSpirit();
            }

            if (looking)
            {
                gazeTime += dt;
                distractionTime = 0f;
            }
            else
            {
                gazeTime = Mathf.Max(0f, gazeTime - dt * 0.45f);
                distractionTime += dt;
            }

            // 蜡烛驱散：盯着蜡烛同样有效（且不算走神）。
            var lookingCandle = candleAvailable && candleRoot != null && IsLookingAt(candleRoot);
            if (lookingCandle)
            {
                candleGazeTime += dt;
                distractionTime = 0f;
                gazeTime = Mathf.Max(0f, gazeTime - dt * 0.3f);
            }
            else
            {
                candleGlowTimeDecay(dt);
            }

            UpdateGazeHud(looking, lookingCandle);
            UpdateReticle(looking || lookingCandle);

            if (candleGazeTime >= CandleGazeRequired)
            {
                TriggerCandleRepel();
                return;
            }
            if (gazeTime >= GazeRequired)
            {
                OnRepelled();
                return;
            }
            if (distractionTime >= DistractionLimit)
            {
                standoff.ForceFinish(StandoffOutcome.Lose, "你把视线移开了，纸灵扑了上来。");
                BeginRestore();
            }
        }

        private void OnRepelled()
        {
            repelDone++;
            stageTime = 0f;
            HorrorSfxDirector.PlayJumpscare();
            HorrorSfxDirector.PlayGhostShriek();
            repelTeleported = false;
            if (spiritRoot != null) repelBasePos = spiritRoot.position;
            if (repelDone >= ChargeCountToWin)
            {
                SetStage(Stage.FinalRepel);
                HorrorSfxDirector.PlayScream();
            }
            else
            {
                SetStage(Stage.Repelled);
            }
        }

        /// <summary>尖叫挣扎 → 传送到视野外 → 1s 后重新开始三段瞬移。</summary>
        private void TickRepelled(float dt)
        {
            if (!repelTeleported)
            {
                var k = Mathf.Clamp01(stageTime / RepelStruggle);
                if (spiritRoot != null)
                {
                    // 剧烈抽搐 + 后仰，像被无形的手按住。
                    var shake = Mathf.Sin(k * 42f) * (1f - k) * 0.16f;
                    spiritRoot.position = repelBasePos +
                                          new Vector3(shake, Mathf.Abs(shake) * 0.6f, -k * 1.4f);
                    spiritRoot.rotation = FacingCamera(Quaternion.identity) *
                                          Quaternion.Euler(Mathf.Sin(k * 33f) * 14f * (1f - k), 0f,
                                                           Mathf.Sin(k * 27f) * 20f * (1f - k));
                }
                if (k >= 1f)
                {
                    // 传送到「非当前视野范围内」：背后 110~165°、3m 外。
                    var away = (Random.value < 0.5f ? 1f : -1f) * Random.Range(110f, 165f);
                    repelAwayPos = CameraSpacePoint(away, 3.2f, spiritStandY);
                    if (spiritRoot != null)
                    {
                        spiritRoot.position = repelAwayPos;
                        spiritRoot.rotation = FacingCamera(Quaternion.identity);
                        spiritRoot.localScale = Vector3.one * spiritScale;
                    }
                    spiritLean = 0f;
                    SetMouthForm(false);
                    repelTeleported = true;
                    stageTime = 0f;
                }
                return;
            }

            // 在视野外静止 1s（只有若有若无的呼吸声），然后重新开始瞬移循环。
            if (stageTime >= RepelAwayHold)
            {
                BeginHunt();
            }
        }

        /// <summary>第三次：尖叫着彻底溃散，结束对峙。</summary>
        private void TickFinalRepel(float dt)
        {
            var k = Mathf.Clamp01(stageTime / FinalRepelSeconds);
            if (spiritRoot != null)
            {
                spiritRoot.position = new Vector3(Mathf.Sin(k * 9f) * 1.2f,
                    Mathf.Lerp(0.70f, spiritStandY + 0.9f, k), Mathf.Lerp(NearDist, FarZ - 20f, k));
                spiritRoot.rotation = FacingCamera(Quaternion.identity) *
                                      Quaternion.Euler(k * 150f, k * 260f, k * 180f);
                spiritRoot.localScale = Vector3.one * Mathf.Lerp(spiritScale, 0.05f, k * k);
            }
            SetVeil(k);

            if (k >= 1f)
            {
                standoff.ForceFinish(StandoffOutcome.Win, null);
                BeginRestore();
            }
        }

        // ── 蜡烛驱灵 ─────────────────────────────────────────────────────────
        private void TriggerCandleRepel()
        {
            stageTime = 0f;
            HorrorSfxDirector.PlayScream();
            SetStage(Stage.CandleFlash);
        }

        private void TickCandleFlash()
        {
            var k = Mathf.Clamp01(stageTime / 1.5f);

            if (candleLight != null)
            {
                candleLight.intensity = Mathf.Lerp(6f, 46f, Mathf.SmoothStep(0f, 1f, k));
                candleLight.color = Color.Lerp(new Color(1f, 0.72f, 0.32f), Color.white, k);
            }
            if (flashVeil != null)
            {
                var c = flashVeil.color;
                c.a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.55f)) * 0.96f;
                flashVeil.color = c;
                flashVeil.enabled = c.a > 0.001f;
            }

            if (spiritRoot != null)
            {
                spiritRoot.position = new Vector3(
                    Mathf.Sin(k * 16f) * (0.4f + k * 1.6f),
                    spiritStandY + k * 1.1f,
                    Mathf.Lerp(NearDist, FarZ - 12f, k));
                spiritRoot.rotation = FacingCamera(Quaternion.identity) *
                                      Quaternion.Euler(k * 150f, k * 240f, k * 200f);
                spiritRoot.localScale = Vector3.one * Mathf.Lerp(spiritScale, 0.04f, k * k);
            }

            if (k >= 1f)
            {
                if (standoff != null && standoff.Active && !standoff.UseCandle())
                {
                    standoff.ForceFinish(StandoffOutcome.Win, null);
                }
                BeginRestore();
            }
        }

        private void AnimateCandle(float dt)
        {
            if (candleRoot == null || !candleRoot.activeInHierarchy || candleLight == null) return;
            if (stage == Stage.CandleFlash) return;

            var t = Time.unscaledTime;
            var flicker = 1f + Mathf.Sin(t * 13f) * 0.09f + Mathf.Sin(t * 21f + 1.7f) * 0.05f;
            var gazeK = candleAvailable ? Mathf.Clamp01(candleGazeTime / CandleGazeRequired) : 0f;
            candleLight.intensity = Mathf.Lerp(1.6f, 22f, gazeK * gazeK) * flicker;
            candleLight.color = Color.Lerp(new Color(1f, 0.72f, 0.32f), new Color(1f, 0.95f, 0.78f), gazeK);
            if (candleFlame != null)
            {
                var s = 1f + gazeK * 1.5f;
                candleFlame.localScale = new Vector3(s * flicker, s * (1f + Mathf.Sin(t * 9f) * 0.12f), s * flicker);
            }
        }

        // ── 恢复 2D ──────────────────────────────────────────────────────────
        private void TickRestore()
        {
            if (stageTime <= RestoreDarkSeconds)
            {
                var kd = Mathf.Clamp01(stageTime / RestoreDarkSeconds);
                SetVeil(Mathf.Lerp(restoreVeilStart, 1f, kd));
                return;
            }

            RestoreHostCamera();
            if (uiGroup != null) uiGroup.alpha = 0f;
            if (spirit != null) spirit.SetActive(false);
            if (spiritOpen != null) spiritOpen.SetActive(false);
            if (candleRoot != null) candleRoot.SetActive(false);
            if (flashVeil != null) flashVeil.enabled = false;
            HideBackdrop();

            var k = Mathf.Clamp01((stageTime - RestoreDarkSeconds) / RestoreLightSeconds);
            SetVeil(1f - k);
            if (k >= 1f)
            {
                SetVeil(0f);
                RestoreCursor();
                RestoreWorldCanvases();
                RestorePostProcessing();
                if (lookHint != null) lookHint.text = string.Empty;
                stage = Stage.Idle;
                stageTime = 0f;
            }
        }

        private void SetVeil(float alpha)
        {
            if (blackVeil == null) return;
            var c = blackVeil.color;
            c.a = Mathf.Clamp01(alpha);
            blackVeil.color = c;
        }

        // ── 瞬移黑闪 ─────────────────────────────────────────────────────────
        private void TriggerBlinkFlash()
        {
            blinkFlash = true;
            blinkFlashTime = 0f;
            if (flashVeil != null)
            {
                var c = flashVeil.color;
                c = new Color(0f, 0f, 0f, 0.55f);
                flashVeil.color = c;
                flashVeil.enabled = true;
            }
        }

        private void TickBlinkFlash(float dt)
        {
            if (!blinkFlash) return;
            blinkFlashTime += dt;
            var k = Mathf.Clamp01(blinkFlashTime / BlinkFlashSeconds);
            if (flashVeil != null)
            {
                var c = flashVeil.color;
                c.a = Mathf.Lerp(0.55f, 0f, k);
                flashVeil.color = c;
                flashVeil.enabled = c.a > 0.002f;
            }
            if (k >= 1f) blinkFlash = false;
        }

        // ── 位置工具 ─────────────────────────────────────────────────────────
        /// <summary>以当前相机为基准取点：yawDeg=水平偏角（0=正前方），dist=水平距离。</summary>
        private Vector3 CameraSpacePoint(float yawDeg, float dist, float y)
        {
            var cam = confrontCamera != null ? confrontCamera.transform : transform;
            var dir = Quaternion.Euler(0f, yawDeg, 0f) * cam.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = cam.forward;
            dir.Normalize();
            var p = cam.position + dir * dist;
            p.y = y;
            return p;
        }

        /// <summary>让纸灵的正脸（模型 +Z）始终对着相机水平方向。</summary>
        private Quaternion FacingCamera(Quaternion fallback)
        {
            if (confrontCamera == null || spiritRoot == null) return fallback;
            var to = confrontCamera.transform.position - spiritRoot.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.0001f) return fallback;
            return Quaternion.LookRotation(to.normalized, Vector3.up);
        }

        private Vector3 HeadPosition
        {
            get
            {
                if (spiritRoot == null) return Vector3.zero;
                return spiritRoot.position +
                       spiritRoot.rotation * new Vector3(0f, headOffsetY * spiritScale, 0f);
            }
        }

        private float spiritLean;

        private void SetHudVisible(bool visible)
        {
            if (uiGroup == null) return;
            if (reticle != null) reticle.enabled = visible;
            if (progressFill != null) progressFill.transform.parent.gameObject.SetActive(visible);
            if (chargePips != null) chargePips.transform.parent.gameObject.SetActive(visible);
        }

        // ── 视角输入 ─────────────────────────────────────────────────────────
        private static void LockCursorForLook()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void RestoreCursor()
        {
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private static System.Type s_mouseType;
        private static System.Reflection.PropertyInfo s_mouseCurrent;
        private static System.Reflection.PropertyInfo s_mouseDelta;
        private static System.Reflection.MethodInfo s_deltaRead;
        private static System.Type s_keyboardType;
        private static System.Reflection.PropertyInfo s_keyboardCurrent;
        private static bool s_inputProbed;

        private static void ProbeInput()
        {
            if (s_inputProbed) return;
            s_inputProbed = true;
            try
            {
                s_mouseType = System.Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem");
                if (s_mouseType != null)
                {
                    s_mouseCurrent = s_mouseType.GetProperty("current",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    s_mouseDelta = s_mouseType.GetProperty("delta");
                    if (s_mouseDelta != null) s_deltaRead = FindReadValue(s_mouseDelta.PropertyType);
                }
                s_keyboardType = System.Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem");
                if (s_keyboardType != null)
                {
                    s_keyboardCurrent = s_keyboardType.GetProperty("current",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                }
            }
            catch { }
        }

        private static System.Reflection.MethodInfo FindReadValue(System.Type type)
        {
            var t = type;
            while (t != null)
            {
                var m = t.GetMethod("ReadValue", System.Type.EmptyTypes);
                if (m != null) return m;
                t = t.BaseType;
            }
            return null;
        }

        private static bool KeyHeld(string keyName)
        {
            if (s_keyboardType == null || s_keyboardCurrent == null) return false;
            try
            {
                var kb = s_keyboardCurrent.GetValue(null, null);
                if (kb == null) return false;
                var key = s_keyboardType.GetProperty(keyName,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                var ctrl = key != null ? key.GetValue(kb, null) : null;
                var isPressed = ctrl != null ? ctrl.GetType().GetProperty("isPressed") : null;
                return isPressed != null && (bool)isPressed.GetValue(ctrl, null);
            }
            catch { return false; }
        }

        private Vector2 ReadLookDelta(float dt)
        {
            ProbeInput();

            var kbX = (KeyHeld("dKey") ? 1f : 0f) - (KeyHeld("aKey") ? 1f : 0f);
            var kbY = (KeyHeld("wKey") ? 1f : 0f) - (KeyHeld("sKey") ? 1f : 0f);
#if ENABLE_LEGACY_INPUT_MANAGER
            kbX += Input.GetAxisRaw("Horizontal");
            kbY += Input.GetAxisRaw("Vertical");
#endif
            if (Mathf.Abs(kbX) > 0.0001f) yaw += kbX * 110f * dt;
            if (Mathf.Abs(kbY) > 0.0001f) pitch = Mathf.Clamp(pitch - kbY * 80f * dt, -85f, 85f);

#if ENABLE_LEGACY_INPUT_MANAGER
            var axisX = Input.GetAxisRaw("Mouse X");
            var axisY = Input.GetAxisRaw("Mouse Y");
            if (Mathf.Abs(axisX) > 0.0001f || Mathf.Abs(axisY) > 0.0001f)
                return new Vector2(axisX, axisY);
#endif

            object mouse = null;
            if (s_mouseCurrent != null)
            {
                try { mouse = s_mouseCurrent.GetValue(null, null); }
                catch { mouse = null; }
            }
            if (mouse != null && s_mouseDelta != null && s_deltaRead != null)
            {
                try
                {
                    var dObj = s_mouseDelta.GetValue(mouse, null);
                    var v = s_deltaRead.Invoke(dObj, null);
                    if (v is Vector2 v2) return v2 * 0.1f;
                }
                catch { }
            }
            return Vector2.zero;
        }

        private void ApplyLookInput(float dt)
        {
            var delta = ReadLookDelta(dt);
            var smooth = 1f - Mathf.Exp(-34f * Mathf.Max(dt, 0.0001f));
            lastMouseDelta = Vector2.Lerp(lastMouseDelta, delta, smooth);
            yaw += lastMouseDelta.x * LookSensitivity;
            pitch = Mathf.Clamp(pitch - lastMouseDelta.y * LookSensitivity, -85f, 85f);

            if (confrontCamera != null)
            {
                // 基准 180°：相机朝 -Z 才看得见 z 为负的纸灵；180 + yaw 才是「鼠标右移视角右转」。
                confrontCamera.transform.rotation = Quaternion.Euler(pitch, 180f + yaw, 0f);
            }
        }

        // ── 骨骼动画：现在有完整身体了，可以整体驱动 ─────────────────────────
        private void AnimateSpirit(float dt)
        {
            if (!worldReady || bones.Count == 0) return;
            var t = Time.unscaledTime;
            var fierce = 1f + repelDone * 0.35f;

            // 遭遇阶段：极轻微（它必须「一动不动」），只留发丝和呼吸。
            var amp = stage == Stage.Encounter ? 0.18f : 1f;

            SetBone("hips", Mathf.Sin(t * 1.1f) * 1.6f * amp, Mathf.Sin(t * 0.8f) * 2.2f * amp, 0f);
            SetBone("spine", Mathf.Sin(t * 1.5f + 0.7f) * 2.4f * amp, Mathf.Sin(t * 1.0f + 1f) * 2.6f * amp, 0f);
            SetBone("chest", Mathf.Sin(t * 1.8f + 1.2f) * 2.0f * amp, Mathf.Sin(t * 1.2f) * 3.2f * amp, 0f);
            SetBone("neck", Mathf.Sin(t * 2.2f) * 3.4f * amp, Mathf.Sin(t * 1.3f) * 5.5f * fierce, 0f);

            SetBone("head",
                Mathf.Sin(t * 3.0f + 0.5f) * 6f * amp + Mathf.Sin(t * 11f) * 1.3f,
                Mathf.Sin(t * 0.8f) * 9f * fierce + Mathf.Sin(t * 7.7f) * 1.0f,
                Mathf.Sin(t * 2.3f + 2f) * 7f * fierce + Mathf.Sin(t * 9.1f) * 1.1f);

            SetBone("hair_main_1", Mathf.Sin(t * 2.9f + 0.8f) * 7f * fierce, 0f, Mathf.Sin(t * 2.1f) * 5f);
            SetBone("hair_main_2", Mathf.Sin(t * 3.4f + 1.6f) * 10f * fierce, 0f, Mathf.Sin(t * 2.6f + 1f) * 8f);

            // 手臂：不对称微摆，破袖跟着晃，避免站桩塑料感。
            SetBone("shoulder.L", Mathf.Sin(t * 1.9f) * 3.5f * amp, 0f, Mathf.Sin(t * 1.5f) * 2.5f);
            SetBone("shoulder.R", Mathf.Sin(t * 1.9f + Mathf.PI) * 4f * amp, 0f, Mathf.Sin(t * 1.7f + 1f) * 3f);
            SetBone("upper_arm.L", Mathf.Sin(t * 1.6f + 0.6f) * 5f * amp, 0f, -14f + Mathf.Sin(t * 1.2f) * 5f);
            SetBone("upper_arm.R", Mathf.Sin(t * 1.7f + 3.4f) * 6f * amp, 0f, 14f + Mathf.Sin(t * 1.4f + 2f) * 6f);
            SetBone("lower_arm.L", Mathf.Sin(t * 2.3f + 1f) * 5f * amp, 0f, Mathf.Sin(t * 1.8f) * 4f);
            SetBone("lower_arm.R", Mathf.Sin(t * 2.5f + 4f) * 6f * amp, 0f, Mathf.Sin(t * 2.0f + 1.2f) * 5f);
            SetBone("sleeve_L_1", Mathf.Sin(t * 2.6f + 0.4f) * 9f * fierce, 0f, 0f);
            SetBone("sleeve_L_2", Mathf.Sin(t * 3.1f + 1.2f) * 12f * fierce, 0f, 0f);
            SetBone("sleeve_R_1", Mathf.Sin(t * 2.6f + 3.4f) * 9f * fierce, 0f, 0f);
            SetBone("sleeve_R_2", Mathf.Sin(t * 3.1f + 4.2f) * 12f * fierce, 0f, 0f);

            SetBone("skirt_main_1", Mathf.Sin(t * 1.4f) * 3f, 0f, Mathf.Sin(t * 1.2f) * 3f);
            SetBone("skirt_main_2", Mathf.Sin(t * 1.7f + 0.9f) * 4f, 0f, Mathf.Sin(t * 1.4f + 1f) * 4f);

            SetBone("eye.L", Mathf.Sin(t * 5.3f) * 2.4f, Mathf.Sin(t * 3.9f + 1f) * 4f, 0f);
            SetBone("eye.R", Mathf.Sin(t * 5.1f + 2f) * 2.4f, Mathf.Sin(t * 4.1f) * 4f, 0f);

            // 贴脸时身体前倾，把脸压到玩家眼前。
            if (spiritRoot != null && spiritLean > 0.001f)
            {
                var leanAngle = spiritLean * 8f;
                spiritRoot.rotation = FacingCamera(Quaternion.identity) * Quaternion.Euler(-leanAngle, 0f, 0f);
            }
        }

        private void SetBone(string name, float rx, float ry, float rz)
        {
            var delta = Quaternion.Euler(rx, ry, rz);
            Transform bone; Quaternion rest;
            if (bones.TryGetValue(name, out bone) && boneRest.TryGetValue(name, out rest))
                bone.localRotation = rest * delta;
            Transform bone2; Quaternion rest2;
            if (bonesOpen.TryGetValue(name, out bone2) && boneRestOpen.TryGetValue(name, out rest2))
                bone2.localRotation = rest2 * delta;
        }

        // ── 血盆大口 ─────────────────────────────────────────────────────────
        private void AnimateMaw(float dt)
        {
            if (!worldReady) return;

            switch (stage)
            {
                case Stage.Gaze:
                    mawOpenTarget = spiritBehind ? 40f : 52f;
                    break;
                case Stage.FinalRepel:
                    mawOpenTarget = 58f;
                    break;
                case Stage.CandleFlash:
                    mawOpenTarget = 46f;
                    break;
                case Stage.Repelled:
                    mawOpenTarget = 12f;
                    break;
                default:
                    mawOpenTarget = 0f;
                    break;
            }

            mawOpenCur = Mathf.MoveTowards(mawOpenCur, mawOpenTarget, 220f * dt);

            if (!mouthOpenShown && mawOpenCur >= 16f) SetMouthForm(true);
            else if (mouthOpenShown && mawOpenCur <= 8f) SetMouthForm(false);

            if (spiritOpen == null && jaw != null)
                jaw.localRotation = jawRest * Quaternion.AngleAxis(mawOpenCur * MawOpenSign, Vector3.right);
        }

        private void SetMouthForm(bool open)
        {
            var changed = mouthOpenShown != open;
            mouthOpenShown = open;
            if (spirit != null) spirit.SetActive(!open);
            if (spiritOpen != null) spiritOpen.SetActive(open);
            if (throat != null) throat.gameObject.SetActive(open);
            if (changed && open && stage != Stage.Restore)
                HorrorSfxDirector.PlayGhostRoar();
        }

        // ── HUD ──────────────────────────────────────────────────────────────
        private void UpdateGazeHud(bool lookingSpirit, bool lookingCandle)
        {
            if (progressFill != null)
            {
                var fill = lookingCandle
                    ? Mathf.Clamp01(candleGazeTime / CandleGazeRequired)
                    : Mathf.Clamp01(gazeTime / GazeRequired);
                progressFill.fillAmount = fill;
                progressFill.color = lookingCandle
                    ? new Color(1f, 0.78f, 0.28f, 0.95f)
                    : lookingSpirit
                        ? new Color(0.86f, 0.16f, 0.16f, 0.95f)
                        : new Color(0.42f, 0.42f, 0.46f, 0.85f);
            }
            if (chargePips != null)
            {
                var w = Mathf.Clamp01((float)repelDone / ChargeCountToWin);
                chargePips.rectTransform.anchorMax =
                    new Vector2(0.5f + w * 0.5f, chargePips.rectTransform.anchorMax.y);
            }
        }

        private void UpdateReticle(bool lookingSpirit)
        {
            if (reticle == null) return;
            reticle.color = lookingSpirit
                ? new Color(0.9f, 0.15f, 0.15f, 0.95f)
                : new Color(0.9f, 0.9f, 0.9f, 0.45f);
        }

        /// <summary>没盯蜡烛时，蜡烛聚光进度缓慢回落。</summary>
        private void candleGlowTimeDecay(float dt)
        {
            candleGazeTime = Mathf.Max(0f, candleGazeTime - dt * 1.5f);
        }

        private bool IsLookingAtSpirit()        {
            if (confrontCamera == null || spiritRoot == null) return false;
            var to = HeadPosition - confrontCamera.transform.position;
            if (to.sqrMagnitude < 0.01f) return true;
            return Vector3.Angle(confrontCamera.transform.forward, to.normalized) <= FocusAngle;
        }

        private bool IsLookingAt(GameObject target)
        {
            if (confrontCamera == null || target == null || !target.activeInHierarchy) return false;
            var to = target.transform.position - confrontCamera.transform.position;
            if (to.sqrMagnitude < 0.01f) return true;
            return Vector3.Angle(confrontCamera.transform.forward, to.normalized) <= CandleFocusAngle;
        }

        // ── 世界构建 ─────────────────────────────────────────────────────────
        private bool BuildWorld()
        {
            var prefabClosed = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-closed");
            var prefabOpen = Resources.Load<GameObject>("Art/Spirit3D/paper-spirit-maw-open");
            if (prefabClosed == null || prefabOpen == null)
            {
                var fallback = prefabClosed != null ? prefabClosed : prefabOpen;
                if (fallback == null)
                {
                    Debug.LogWarning("[Ghost3D] 找不到双形态 FBX，3D 对峙不可用，回退原玩法。");
                    return false;
                }
                prefabClosed = prefabOpen = fallback;
                Debug.LogWarning("[Ghost3D] 只找到单一形态 FBX，形态切换退化为单模型。");
            }

            worldRoot = new GameObject("Confront3DWorld");
            DontDestroyOnLoad(worldRoot);

            // 本工程画面全由 ScreenSpaceOverlay UI 绘制，主相机 cullingMask=0。
            // 运行时 new Camera 在 URP 下不可靠，所以直接接管场景主相机。
            hostCamera = Camera.main;
            if (hostCamera == null)
            {
                var cams = FindObjectsByType<Camera>();
                for (var i = 0; i < cams.Length; i++)
                    if (cams[i] != null && cams[i].enabled) { hostCamera = cams[i]; break; }
            }
            if (hostCamera == null)
            {
                Debug.LogError("[Ghost3D] 找不到可接管的场景主相机，3D 对峙不可用。");
                return false;
            }

            CaptureHostCamera();
            confrontCamera = hostCamera;
            ConfigureUrpCameraData(confrontCamera);

            // spiritRoot（位移/缩放/演出）→ modelPivot（+90° 扶正）→ 两个完整模型
            spiritRoot = new GameObject("PaperSpiritRoot").transform;
            spiritRoot.SetParent(worldRoot.transform, false);
            spiritRoot.position = new Vector3(0f, 1.02f, FarZ);
            spiritRoot.rotation = Quaternion.identity;

            var pivotGo = new GameObject("SpiritModelPivot");
            modelPivot = pivotGo.transform;
            modelPivot.SetParent(spiritRoot, false);
            modelPivot.localRotation = ModelUpright;

            spirit = Instantiate(prefabClosed, modelPivot);
            spirit.name = "PaperSpirit3D_Closed";
            SetLayerRecursive(spirit.transform, ConfrontLayer);
            spirit.transform.localPosition = Vector3.zero;
            spirit.transform.localRotation = Quaternion.identity;
            spirit.transform.localScale = Vector3.one;
            CacheBones(spirit.transform);
            ApplyMaterials(spirit.transform);

            if (prefabOpen != prefabClosed)
            {
                spiritOpen = Instantiate(prefabOpen, modelPivot);
                spiritOpen.name = "PaperSpirit3D_Open";
                SetLayerRecursive(spiritOpen.transform, ConfrontLayer);
                spiritOpen.transform.localPosition = Vector3.zero;
                spiritOpen.transform.localRotation = Quaternion.identity;
                spiritOpen.transform.localScale = Vector3.one;
                CacheBones(spiritOpen.transform, true);
                ApplyMaterials(spiritOpen.transform);
            }

            // 自动对焦：按「整个人形」的高度反推缩放，并把人形中心对齐到挂点。
            AutoFrameSpirit(modelPivot);

            if (spiritOpen != null) spiritOpen.SetActive(false);
            mouthOpenShown = false;

            BuildThroat();

            BuildSpiritFace(worldRoot.transform);

            jaw = FindBoneCached("jaw");
            if (jaw != null)
            {
                jawRest = jaw.localRotation;
                mawOpenCur = 0f;
                mawOpenTarget = 0f;
            }

            BuildLighting();
            BuildAtmosphere();
            BuildVoidRoom();
            BuildBackdrop();
            BuildCandle();
            BuildPostProcessing();
            BuildOverlay();
            worldReady = true;

            var renderers = spirit.GetComponentsInChildren<Renderer>(true);
            modelUsable = false;
            for (var i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].enabled) { modelUsable = true; break; }

            Debug.Log($"[Ghost3D] 世界就绪：网格 {renderers.Length} 个，人形高 " +
                      $"{(modelHeight * spiritScale):F2}m，缩放 {spiritScale:F2}。");
            return true;
        }

        /// <summary>
        /// 口腔深处的「喉咙」。
        /// 张嘴版头部是静态网格，内腔后壁用的是纸面材质（head-bake7 的内腔 UV 是空的），
        /// 所以从外面看进去是一整片惨白的纸 —— 这才是「嘴里面很出戏」的真因，不是贴图错。
        /// 这里在唇齿之后放一颗暗红、微湿的椭球把纸面挡住；
        /// 球面被 mawLight 从正面照亮，从牙关到喉咙自然形成明暗过渡，就是需要的「纵深」。
        /// </summary>
        private void BuildThroat()
        {
            if (spiritRoot == null) return;
            var lit = FindLitShader();
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "SpiritThroat";
            go.transform.SetParent(spiritRoot, false);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = MakeLitMat(
                lit, null, new Color(0.030f, 0.005f, 0.005f), 0.55f, true, 0.5f,
                new Color(0.16f, 0.02f, 0.015f));
            SetLayerRecursive(go.transform, ConfrontLayer);
            go.transform.localScale = new Vector3(0.155f, 0.120f, 0.082f);
            throat = go.transform;
            throat.gameObject.SetActive(false);
        }

        /// <summary>
        /// 自动对焦：按「整个人形」包围盒反推缩放并让人形中心对齐挂点。
        /// 注意：早期的 HideSpareHeadShell 把 HeadShell 当成「备用头壳」隐藏了 —— 那其实是
        /// 整个身体（2.06m 高的破袍纸人），隐藏后自然只剩一个头。现在不再隐藏任何网格。
        /// </summary>
        private void AutoFrameSpirit(Transform pivot)
        {
            if (spiritRoot == null || pivot == null) return;

            spiritRoot.position = Vector3.zero;
            spiritRoot.rotation = Quaternion.identity;
            spiritRoot.localScale = Vector3.one;
            pivot.localPosition = Vector3.zero;

            var bounds = new Bounds();
            var has = false;
            var rends = spiritRoot.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }

            if (!has || bounds.size.y < 0.001f)
            {
                spiritScale = 1f;
                modelHeight = 1f;
                spiritStandY = 1f;
                Debug.LogWarning("[Ghost3D] 模型没有可用网格，跳过自动对焦。");
                return;
            }

            modelHeight = bounds.size.y;
            spiritScale = Mathf.Clamp(SpiritHeight / modelHeight, 0.02f, 40f);
            pivot.localPosition = -bounds.center;

            spiritStandY = SpiritHeight * 0.5f;

            // 头中心相对挂点的高度：头部网格（HeadShell.001 / PaperSpiritHeadOpen）的包围盒中心。
            headOffsetY = 0f;
            var headFound = false;
            var headBounds = new Bounds();
            for (var i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var n = r.name;
                if (n != "HeadShell.001" && n != "PaperSpiritHeadOpen") continue;
                if (!headFound) { headBounds = r.bounds; headFound = true; }
                else headBounds.Encapsulate(r.bounds);
            }
            if (headFound)
            {
                // bounds 在 spiritRoot 空间（此时 root 在原点、无旋转、缩放 1），
                // 挂点已平移到 -bounds.center，故头中心相对挂点 = headCenter - bounds.center。
                headOffsetY = headBounds.center.y - bounds.center.y;
            }
            else headOffsetY = 0.42f * modelHeight;

            Debug.Log($"[Ghost3D] 自动对焦：人形高 {modelHeight:F3}m → 缩放 {spiritScale:F3}" +
                      $"（目标 {SpiritHeight}m），头中心相对挂点 {headOffsetY:F3}m，包围盒 " +
                      $"{bounds.size.ToString("F2")}。");
        }

        /// <summary>
        /// 材质绑定（第八轮修正）。
        /// 关键点：
        ///  1. PaperBaked / PaperBaked.001 在新 FBX 里 _BaseMap 全是 null（导出时用了绝对路径），
        ///     必须按「身体 / 头部」分别补 body-bake7、head-bake7 —— 早期按名字 contain("head")
        ///     判断会把身体 HeadShell 也贴上头部贴图。
        ///  2. 张嘴版 PaperSpiritHeadOpen 是一个 MeshRenderer 带 5 个 submesh 材质槽
        ///     （PaperBaked.001 / MawCavity / MawGum / MawTongue / MawTeeth），早期按 renderer
        ///     名字含 "maw" 才跳过，结果整个口腔被头部贴图覆盖 —— 这就是「嘴里的贴图没加上」。
        ///     现在按「每个材质槽的名字」逐个解析。
        /// </summary>
        private void ApplyMaterials(Transform root)
        {
            var lit = FindLitShader();
            var headTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/head-bake7");
            var bodyTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/body-bake7");
            var cavityTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-cavity-baked");
            var gumTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-gum-baked");
            var tongueTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-tongue-baked");
            var teethTex = Resources.Load<Texture2D>("Art/Spirit3D/textures/maw-teeth-baked");

            var headMat = MakeLitMat(lit, headTex, new Color(1f, 0.98f, 0.94f), 0.16f, false, 0.05f);
            var bodyMat = MakeLitMat(lit, bodyTex, new Color(1f, 1f, 1f), 0.12f, false, 0.05f);
            // 口腔四件套：底色一律白色 —— 贴图本身就是用户设计的「黑底血色」，
            // 再叠一层红 tint 只会把它压成一坨平色（上一版发粉就是 tint × 灰底造成的）。
            // 自发光给极暗的暗红，只为让喉咙深处不至于纯黑，不参与塑形；
            // 塑形交给 BuildLighting 里的 mawLight（一支贴在唇齿之间的短射程点光）。
            var cavityMat = MakeLitMat(lit, cavityTex, new Color(1f, 0.93f, 0.88f), 0.20f, true, 0.16f,
                new Color(0.30f, 0.045f, 0.035f));
            var gumMat = MakeLitMat(lit, gumTex, new Color(1f, 0.90f, 0.86f), 0.16f, true, 0.14f,
                new Color(0.28f, 0.040f, 0.040f));
            var tongueMat = MakeLitMat(lit, tongueTex, new Color(1f, 0.92f, 0.90f), 0.26f, true, 0.15f,
                new Color(0.34f, 0.055f, 0.055f));
            var teethMat = MakeLitMat(lit, teethTex, Color.white, 0.52f, false, 0.12f,
                new Color(0.26f, 0.20f, 0.15f));

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                var rn = r.name;
                var isBody = rn == "HeadShell";   // ★ 这是身体，不是「备用头壳」

                var mats = r.sharedMaterials;
                for (var m = 0; m < mats.Length; m++)
                {
                    var srcName = mats[m] != null ? mats[m].name : string.Empty;
                    Material resolved;
                    if (srcName.Contains("Teeth")) resolved = teethMat;
                    else if (srcName.Contains("Gum")) resolved = gumMat;
                    else if (srcName.Contains("Tongue")) resolved = tongueMat;
                    else if (srcName.Contains("Cavity")) resolved = cavityMat;
                    else resolved = isBody ? bodyMat : headMat;
                    mats[m] = resolved;
                }
                if (r is SkinnedMeshRenderer smr) smr.sharedMaterials = mats;
                else r.sharedMaterials = mats;
            }

            Debug.Log($"[Ghost3D] 材质绑定：head={headTex != null} body={bodyTex != null} " +
                      $"cavity={cavityTex != null} gum={gumTex != null} " +
                      $"tongue={tongueTex != null} teeth={teethTex != null}");
        }

        private static Shader FindLitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            if (s != null) return s;
            s = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (s != null) return s;
            return Shader.Find("Standard");
        }

        /// <summary>
        /// 受光材质：黑空间里必须靠 Lit + 三点布光才有立体感（全 Unlit 会像一张平贴图）。
        /// 同时给一点自发光兜底，保证任何角度都不会整块沉进纯黑。
        /// </summary>
        private static Material MakeLitMat(Shader shader, Texture2D tex, Color tint, float smoothness,
            bool doubleSided, float emission = 0.05f, Color? emissionColor = null)
        {
            var mat = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                // 自发光与底色分开：底色用白色让贴图原样呈现，自发光单独给一个很暗的血色，
                // 只起「肉壁没彻底死黑」的作用，不会把贴图糊成一片平色。
                mat.SetColor("_EmissionColor", (emissionColor ?? tint) * emission);
            }
            // 口腔内壁 / 牙龈 / 舌头必须是双面，否则从外面看进去是个空洞。
            if (doubleSided && mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            return mat;
        }

        // ── 背景板 ───────────────────────────────────────────────────────────
        private void BuildBackdrop()
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "ConfrontRoomBackdrop";
            quad.transform.SetParent(worldRoot.transform, false);
            var col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            backdropMat = new Material(unlit != null ? unlit : Shader.Find("Sprites/Default"));
            if (backdropMat.HasProperty("_BaseColor")) backdropMat.SetColor("_BaseColor", Color.white);
            if (backdropMat.HasProperty("_Color")) backdropMat.SetColor("_Color", Color.white);

            backdrop = quad.GetComponent<Renderer>();
            backdrop.sharedMaterial = backdropMat;
            backdrop.enabled = false;
            SetLayerRecursive(quad.transform, ConfrontLayer);
        }

        /// <summary>
        /// 把当前房间插画搬进 3D 世界当背景板。
        /// 视觉等价性：同一张图、同一机位、按「铺满」换算尺寸 → 玩家看不出 2D 已切成 3D。
        /// </summary>
        private void ShowBackdropFromCurrentRoom()
        {
            if (backdrop == null || backdropMat == null) return;

            var sprite = ResolveCurrentRoomSprite();
            var tex = sprite != null ? sprite.texture : null;

            if (tex != null)
            {
                backdropMat.SetTexture("_BaseMap", tex);
                backdropMat.SetTexture("_MainTex", tex);
                // sprite 若属于图集，需要按 sprite.rect 裁 UV。
                var r = sprite.rect;
                var sx = r.width / tex.width;
                var sy = r.height / tex.height;
                backdropMat.SetTextureScale("_BaseMap", new Vector2(sx, sy));
                backdropMat.SetTextureOffset("_BaseMap", new Vector2(r.x / tex.width, r.y / tex.height));
                backdropMat.SetTextureScale("_MainTex", new Vector2(sx, sy));
                backdropMat.SetTextureOffset("_MainTex", new Vector2(r.x / tex.width, r.y / tex.height));
                backdropTex = tex;
            }
            else
            {
                backdropTex = null;
                if (backdropMat.HasProperty("_BaseColor"))
                    backdropMat.SetColor("_BaseColor", new Color(0.04f, 0.04f, 0.05f, 1f));
            }

            // 铺满换算：距离 9m、垂直 FOV 72° → 可见高 13.1m，再按屏幕宽高比放宽。
            const float dist = 9f;
            var vfov = confrontCamera != null ? confrontCamera.fieldOfView : 72f;
            var cam = confrontCamera != null ? confrontCamera.transform : transform;
            var h = 2f * dist * Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);
            var aspect = Mathf.Max(Screen.width, 1) / (float)Mathf.Max(Screen.height, 1);
            var w = h * aspect;

            var t = backdrop.transform;
            t.SetParent(worldRoot.transform, false);
            t.rotation = cam.rotation * Quaternion.Euler(0f, 180f, 0f);
            t.position = cam.position + cam.forward * dist;
            t.localScale = new Vector3(w * 1.04f, h * 1.04f, 1f); // 留 4% 余量防边缘露出

            backdrop.enabled = true;
            SetBackdropDarkness(0f);
        }

        private Sprite ResolveCurrentRoomSprite()
        {
            var presenter = FindAnyObjectByType<ScreenRoomPresenter>();
            if (presenter != null && presenter.Background != null)
            {
                var s = presenter.Background.sprite;
                if (s != null) return s;
            }
            return null;
        }

        private void SetBackdropDarkness(float k)
        {
            if (backdropMat == null) return;
            var v = Mathf.Lerp(1f, 0f, Mathf.Clamp01(k));
            var c = new Color(v, v * 0.985f, v * 0.975f, 1f);
            if (backdropMat.HasProperty("_BaseColor")) backdropMat.SetColor("_BaseColor", c);
            if (backdropMat.HasProperty("_Color")) backdropMat.SetColor("_Color", c);
            if (backdropMat.HasProperty("_BaseMap") && backdropTex == null)
                backdropMat.SetTexture("_BaseMap", null);
        }

        private void HideBackdrop()
        {
            if (backdrop != null) backdrop.enabled = false;
        }

        // ── 灯光 ─────────────────────────────────────────────────────────────
        /// <summary>三点布光：主光（冷白侧前）+ 轮廓光（背后冷蓝）+ 面部补光（暖，跟随头部）。</summary>
        private void BuildLighting()
        {
            // 环境光压到极低：黑空间必须真的黑，纸灵靠灯光浮出来。
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.012f, 0.012f, 0.016f);

            var keyGo = new GameObject("ConfrontKeyLight");
            keyGo.transform.SetParent(worldRoot.transform, false);
            keyGo.transform.position = new Vector3(2.5f, 6.5f, 4.5f);
            keyGo.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
            keyLight = keyGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(0.78f, 0.84f, 1f);
            keyLight.intensity = KeyLightIntensity;
            keyLight.cullingMask = 1 << ConfrontLayer;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = 0.85f;

            var rimGo = new GameObject("ConfrontRimLight");
            rimGo.transform.SetParent(worldRoot.transform, false);
            rimLight = rimGo.AddComponent<Light>();
            rimLight.type = LightType.Point;
            rimLight.color = new Color(0.55f, 0.68f, 1f);
            rimLight.intensity = RimLightIntensity;
            rimLight.range = 9f;
            rimLight.shadows = LightShadows.None;
            rimLight.cullingMask = 1 << ConfrontLayer;

            var faceGo = new GameObject("ConfrontFaceLight");
            faceGo.transform.SetParent(worldRoot.transform, false);
            faceLight = faceGo.AddComponent<Light>();
            faceLight.type = LightType.Point;
            faceLight.color = new Color(1f, 0.72f, 0.52f);  // 暖得像烛光/血光
            faceLight.intensity = FaceLightIntensity;
            faceLight.range = 5.5f;
            faceLight.shadows = LightShadows.None;
            faceLight.cullingMask = 1 << ConfrontLayer;

            // 口腔内部的「灯」：贴在唇齿之间的一支极短射程点光。
            // 只有 0.6m 射程，于是牙关亮、喉咙暗，嘴腔里才有真实的光衰减；
            // 没有它，张开的大嘴只是一张贴图，怎么调材质都是平的一片。
            var mawGo = new GameObject("ConfrontMawLight");
            mawGo.transform.SetParent(worldRoot.transform, false);
            mawLight = mawGo.AddComponent<Light>();
            mawLight.type = LightType.Point;
            mawLight.color = new Color(1f, 0.23f, 0.11f);
            mawLight.intensity = 0f;               // 只在血盆大口显示时点亮
            mawLight.range = MawLightRange;
            mawLight.shadows = LightShadows.None;
            mawLight.cullingMask = 1 << ConfrontLayer;
        }

        /// <summary>
        /// 距离雾：玩家的可视范围就是「纸灵初始站立的最大距离」再收紧一点，
        /// 所以它站在最远处时只剩一层隐约的轮廓，往前挪一格才逐渐从黑雾里浮出来。
        /// </summary>
        private void BuildAtmosphere()
        {
            savedFog = RenderSettings.fog;
            savedFogMode = RenderSettings.fogMode;
            savedFogColor = RenderSettings.fogColor;
            savedFogStart = RenderSettings.fogStartDistance;
            savedFogEnd = RenderSettings.fogEndDistance;
            fogCaptured = true;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // 比纯黑高一点点：远处不是「消失」，而是「化进一层几乎看不见的黑雾」。
            RenderSettings.fogColor = FogTint;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
        }

        /// <summary>极暗地面 + 后墙：给黑空间纵深感，也让阴影有落点。</summary>
        private void BuildVoidRoom()
        {
            var lit = FindLitShader();
            if (lit == null) return;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ConfrontFloor";
            floorGo = floor;
            floor.transform.SetParent(worldRoot.transform, false);
            floor.transform.position = new Vector3(0f, 0f, -8f);
            floor.transform.localScale = new Vector3(6f, 1f, 6f); // 60m × 60m
            var floorCol = floor.GetComponent<Collider>();
            if (floorCol != null) Destroy(floorCol);
            var floorMat = MakeLitMat(lit, null, new Color(0.042f, 0.040f, 0.042f), 0.03f, false);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;
            SetLayerRecursive(floor.transform, ConfrontLayer);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.name = "ConfrontBackWall";
            wallGo = wall;
            wall.transform.SetParent(worldRoot.transform, false);
            wall.transform.position = new Vector3(0f, 7f, -26f);
            // Unity Quad 法线朝 -Z：相机在 +Z 朝 -Z 看，不转 180° 就是背面，单面直接不画。
            wall.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            wall.transform.localScale = new Vector3(70f, 26f, 1f);
            var wallCol = wall.GetComponent<Collider>();
            if (wallCol != null) Destroy(wallCol);
            var wallMat = MakeLitMat(lit, null, new Color(0.055f, 0.052f, 0.058f), 0.02f, false);
            wall.GetComponent<MeshRenderer>().sharedMaterial = wallMat;
            SetLayerRecursive(wall.transform, ConfrontLayer);
        }

        // ── 后处理（景深 / Bloom / 暗角 / 色调 / 颗粒）─────────────────────────
        private void BuildPostProcessing()
        {
            var go = new GameObject("ConfrontPostVolume");
            go.transform.SetParent(worldRoot.transform, false);
            go.layer = 0; // Default：相机的 volumeLayerMask 包含它

            postVolume = go.AddComponent<Volume>();
            postVolume.isGlobal = true;
            postVolume.priority = 100f;

            postProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            postVolume.profile = postProfile;

            dof = postProfile.Add<DepthOfField>(true);
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.value = 6f;
            dof.aperture.value = 2.4f;      // 大光圈：背景板/黑空间柔化，纸灵锐利
            dof.focalLength.value = 62f;
            dof.bladeCount.value = 6;
            dof.bladeCurvature.value = 0.85f;
            dof.bladeRotation.value = 12f;

            var bloom = postProfile.Add<Bloom>(true);
            bloom.threshold.value = 0.82f;
            bloom.intensity.value = 1.15f;
            bloom.scatter.value = 0.74f;
            bloom.tint.value = new Color(1f, 0.94f, 0.92f);

            var vig = postProfile.Add<Vignette>(true);
            vig.intensity.value = 0.46f;
            vig.smoothness.value = 0.42f;
            vig.color.value = new Color(0.02f, 0f, 0.01f);

            var ca = postProfile.Add<ColorAdjustments>(true);
            ca.postExposure.value = -0.28f;
            ca.contrast.value = 20f;
            ca.saturation.value = -34f;
            ca.colorFilter.value = new Color(0.96f, 0.93f, 0.94f);

            var wb = postProfile.Add<WhiteBalance>(true);
            wb.temperature.value = -14f;
            wb.tint.value = 4f;

            var grain = postProfile.Add<FilmGrain>(true);
            grain.type.value = FilmGrainLookup.Medium3;
            grain.intensity.value = 0.34f;
            grain.response.value = 0.8f;

            var tone = postProfile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.ACES;

            // 注：SSAO 在 URP 17 是 Renderer Feature（不是 VolumeComponent），
            // 这里不加；阴影与轮廓光已经足够把纸灵从黑里剥离出来。
        }

        /// <summary>进入对峙时把后处理拉满；退出时整体关闭，避免污染 2D 画面。</summary>
        private void ResetPostProcessing(bool enable)
        {
            if (postVolume != null) postVolume.enabled = enable;
            if (confrontCamera != null)
            {
                var data = confrontCamera.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = enable;
            }
        }

        private void RestorePostProcessing()
        {
            ResetPostProcessing(false);
        }

        /// <summary>退出对峙后必须把雾关掉，否则 2D 房间画面也会被雾污染。</summary>
        private void RestoreAtmosphere()
        {
            if (!fogCaptured) return;
            RenderSettings.fog = savedFog;
            RenderSettings.fogMode = savedFogMode;
            RenderSettings.fogColor = savedFogColor;
            RenderSettings.fogStartDistance = savedFogStart;
            RenderSettings.fogEndDistance = savedFogEnd;
            fogCaptured = false;
        }

        // ── 面部兜底（仅模型不可用时）──────────────────────────────────────────
        private void BuildSpiritFace(Transform parent)
        {
            spiritFace = new GameObject("SpiritFaceReadability");
            spiritFace.transform.SetParent(parent, false);
            spiritFace.SetActive(false);
            SetLayerRecursive(spiritFace.transform, ConfrontLayer);

            var paper = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
            MakeFacePart(spiritFace.transform, PrimitiveType.Quad, "PaperFace", paper,
                Vector3.zero, new Vector3(1.65f, 2.05f, 1f));
        }

        private static GameObject MakeFacePart(Transform parent, PrimitiveType type, string name,
            Material material, Vector3 localPosition, Vector3 localScale)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            var collider = part.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            SetLayerRecursive(part.transform, ConfrontLayer);
            return part;
        }

        private void AnimateSpiritFace()
        {
            if (spiritFace == null || spiritRoot == null || confrontCamera == null) return;
            var show = !modelUsable && spirit != null && spirit.activeInHierarchy && stage != Stage.Restore;
            if (spiritFace.activeSelf != show) spiritFace.SetActive(show);
            if (!show) return;

            var toCamera = (confrontCamera.transform.position - spiritRoot.position).normalized;
            spiritFace.transform.position = spiritRoot.position + toCamera * 0.95f;
            spiritFace.transform.rotation = Quaternion.LookRotation(toCamera);
            spiritFace.transform.localScale = spiritRoot.localScale;
        }

        // ── 蜡烛 ─────────────────────────────────────────────────────────────
        private void BuildCandle()
        {
            candleRoot = new GameObject("RepelCandle");
            candleRoot.transform.SetParent(worldRoot.transform, false);
            candleRoot.SetActive(false);

            var lit = FindLitShader();
            var waxMat = MakeLitMat(lit, null, new Color(0.94f, 0.88f, 0.72f), 0.25f, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Wax";
            body.transform.SetParent(candleRoot.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            body.transform.localScale = new Vector3(0.16f, 0.25f, 0.16f);
            body.GetComponent<Renderer>().sharedMaterial = waxMat;
            var col = body.GetComponent<Collider>();
            if (col != null) Destroy(col);
            SetLayerRecursive(body.transform, ConfrontLayer);

            var flameMat = MakeMat(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"),
                null, new Color(1f, 0.82f, 0.42f));
            if (flameMat.HasProperty("_EmissionColor"))
            {
                flameMat.EnableKeyword("_EMISSION");
                flameMat.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.35f) * 4f);
            }
            var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.name = "Flame";
            flame.transform.SetParent(candleRoot.transform, false);
            flame.transform.localPosition = new Vector3(0f, 0.62f, 0f);
            flame.transform.localScale = new Vector3(0.11f, 0.18f, 0.11f);
            flame.GetComponent<Renderer>().sharedMaterial = flameMat;
            var fcol = flame.GetComponent<Collider>();
            if (fcol != null) Destroy(fcol);
            candleFlame = flame.transform;
            SetLayerRecursive(flame.transform, ConfrontLayer);

            var lightGo = new GameObject("CandleLight");
            lightGo.transform.SetParent(candleRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            candleLight = lightGo.AddComponent<Light>();
            candleLight.type = LightType.Point;
            candleLight.color = new Color(1f, 0.72f, 0.32f);
            candleLight.intensity = 1.6f;
            candleLight.range = 16f;
            candleLight.cullingMask = 1 << ConfrontLayer;
        }

        // ── 相机接管 ─────────────────────────────────────────────────────────
        private void CaptureHostCamera()
        {
            if (hostCamera == null) return;
            var t = hostCamera.transform;
            hostCameraParent = t.parent;
            hostCameraOriginalMask = hostCamera.cullingMask;
            hostCameraOriginalDepth = hostCamera.depth;
            hostCameraOriginalPos = t.position;
            hostCameraOriginalRot = t.rotation;
            hostCameraOriginalLocalPos = t.localPosition;
            hostCameraOriginalLocalRot = t.localRotation;
            hostCameraOriginalFov = hostCamera.fieldOfView;
            hostCameraOriginalNear = hostCamera.nearClipPlane;
            hostCameraOriginalFar = hostCamera.farClipPlane;
            hostCameraOriginalClearFlags = hostCamera.clearFlags;
            hostCameraOriginalBg = hostCamera.backgroundColor;
            hostCameraOriginalHdr = hostCamera.allowHDR;
            hostCameraOriginalMsaa = hostCamera.allowMSAA;
            hostCameraOriginalTarget = hostCamera.targetTexture;
            hostCameraOriginalRect = hostCamera.rect;
            hostCameraOriginalType = hostCamera.cameraType;
            var data = hostCamera.GetUniversalAdditionalCameraData();
            hostCameraOriginalPostFx = data != null && data.renderPostProcessing;
            hostCameraCaptured = true;
        }

        private void PrepareHostCameraForConfront()
        {
            if (hostCamera == null || !hostCameraCaptured) CaptureHostCamera();
            if (hostCamera == null) return;

            var t = hostCamera.transform;
            if (t.parent != null) t.SetParent(null, true);
            t.position = new Vector3(0f, CameraEyeY, 0f);
            // 相机视线 = transform.forward；identity 的 forward 是 +Z，而纸灵在负 z。
            // 必须绕 Y 转 180° 才朝 -Z 看，否则永远纯黑（之前「黑屏」的真因）。
            t.rotation = Quaternion.Euler(0f, 180f, 0f);
            hostCamera.clearFlags = CameraClearFlags.SolidColor;
            // 与雾色一致：远处地面淡出成雾色后正好融进背景，不会留一条硬地平线。
            hostCamera.backgroundColor = new Color(0.007f, 0.006f, 0.008f);
            hostCamera.cullingMask = 1 << ConfrontLayer;
            hostCamera.fieldOfView = 72f;
            hostCamera.nearClipPlane = 0.04f;
            hostCamera.farClipPlane = 150f;
            hostCamera.depth = 100f;
            hostCamera.allowHDR = true;      // HDR 才能让 Bloom 有效果
            hostCamera.allowMSAA = true;
            hostCamera.targetTexture = null;
            hostCamera.rect = new Rect(0f, 0f, 1f, 1f);
            hostCamera.cameraType = CameraType.Game;
            hostCamera.enabled = true;
            ConfigureUrpCameraData(hostCamera);
        }

        private void RestoreHostCamera()
        {
            if (hostCamera == null || !hostCameraCaptured) return;
            hostCamera.cullingMask = hostCameraOriginalMask;
            hostCamera.depth = hostCameraOriginalDepth;
            hostCamera.transform.position = hostCameraOriginalPos;
            hostCamera.transform.rotation = hostCameraOriginalRot;
            hostCamera.fieldOfView = hostCameraOriginalFov;
            hostCamera.nearClipPlane = hostCameraOriginalNear;
            hostCamera.farClipPlane = hostCameraOriginalFar;
            hostCamera.clearFlags = hostCameraOriginalClearFlags;
            hostCamera.backgroundColor = hostCameraOriginalBg;
            hostCamera.allowHDR = hostCameraOriginalHdr;
            hostCamera.allowMSAA = hostCameraOriginalMsaa;
            hostCamera.targetTexture = hostCameraOriginalTarget;
            hostCamera.rect = hostCameraOriginalRect;
            hostCamera.cameraType = hostCameraOriginalType;
            hostCamera.enabled = true;
            var data = hostCamera.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = hostCameraOriginalPostFx;
            if (hostCameraParent != null) hostCamera.transform.SetParent(hostCameraParent, false);
            hostCamera.transform.localPosition = hostCameraOriginalLocalPos;
            hostCamera.transform.localRotation = hostCameraOriginalLocalRot;
            hostCameraCaptured = false;
        }

        private static void ConfigureUrpCameraData(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;

            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = true;   // ★ 景深 / Bloom / 暗角都依赖它
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.antialiasing = AntialiasingMode.None;
            data.volumeLayerMask = 1;           // Default：ContrastPostVolume 在 Default 层
            data.volumeTrigger = cam.transform;
        }

        // ── 2D Canvas 隐藏 / 恢复 ─────────────────────────────────────────────
        private void HideWorldCanvases()
        {
            if (worldCanvasesHidden) return;
            hiddenCanvases.Clear();
            var all = FindObjectsByType<Canvas>();
            for (var i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null) continue;
                if (worldRoot != null && c.transform.IsChildOf(worldRoot.transform)) continue;
                if (!c.enabled) continue;
                hiddenCanvases.Add(c);
                c.enabled = false;
            }
            worldCanvasesHidden = true;
        }

        private void RestoreWorldCanvases()
        {
            for (var i = 0; i < hiddenCanvases.Count; i++)
                if (hiddenCanvases[i] != null) hiddenCanvases[i].enabled = true;
            hiddenCanvases.Clear();
            worldCanvasesHidden = false;
        }

        // ── HUD 构建 ─────────────────────────────────────────────────────────
        private void BuildOverlay()
        {
            var go = new GameObject("Confront3DOverlay");
            go.transform.SetParent(worldRoot.transform, false);
            uiCanvas = go.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 900;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            go.AddComponent<GraphicRaycaster>();

            uiGroup = go.AddComponent<CanvasGroup>();
            uiGroup.alpha = 0f;
            uiGroup.blocksRaycasts = false;
            uiGroup.interactable = false;

            blackVeil = MakeUI<Image>(go.transform, "BlackVeil");
            Stretch(blackVeil.rectTransform);
            blackVeil.color = new Color(0f, 0f, 0f, 0f);
            blackVeil.raycastTarget = false;

            reticle = MakeUI<Image>(go.transform, "Reticle");
            var rr = reticle.rectTransform;
            rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f);
            rr.sizeDelta = new Vector2(14f, 14f);
            rr.anchoredPosition = Vector2.zero;
            reticle.color = new Color(0.9f, 0.9f, 0.9f, 0.45f);
            reticle.raycastTarget = false;

            lookHint = MakeUI<TextMeshProUGUI>(go.transform, "LookHint");
            var hr = lookHint.rectTransform;
            hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 1f);
            hr.pivot = new Vector2(0.5f, 1f);
            hr.anchoredPosition = new Vector2(0f, -46f);
            hr.sizeDelta = new Vector2(1100f, 64f);
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null) lookHint.font = font;
            lookHint.fontSize = 26f;
            lookHint.alignment = TextAlignmentOptions.Center;
            lookHint.color = new Color(0.88f, 0.84f, 0.76f, 0.92f);
            lookHint.raycastTarget = false;

            var barBg = MakeUI<Image>(go.transform, "ProgressBg");
            AnchorBottom(barBg.rectTransform, 220f, 9f);
            barBg.color = new Color(0.12f, 0.12f, 0.14f, 0.8f);
            barBg.raycastTarget = false;
            progressFill = MakeUI<Image>(barBg.transform, "ProgressFill");
            Stretch(progressFill.rectTransform);
            progressFill.type = Image.Type.Filled;
            progressFill.fillMethod = Image.FillMethod.Horizontal;
            progressFill.fillAmount = 0f;
            progressFill.color = new Color(0.86f, 0.16f, 0.16f, 0.95f);
            progressFill.raycastTarget = false;

            var pipBg = MakeUI<Image>(go.transform, "ChargeBg");
            AnchorBottom(pipBg.rectTransform, 250f, 4f);
            pipBg.color = new Color(0.1f, 0.1f, 0.12f, 0.7f);
            pipBg.raycastTarget = false;
            chargePips = MakeUI<Image>(pipBg.transform, "ChargePips");
            Stretch(chargePips.rectTransform);
            chargePips.color = new Color(0.95f, 0.75f, 0.32f, 0.95f);
            chargePips.raycastTarget = false;

            flashVeil = MakeUI<Image>(go.transform, "FlashVeil");
            Stretch(flashVeil.rectTransform);
            flashVeil.color = new Color(0f, 0f, 0f, 0f);
            flashVeil.raycastTarget = false;
            flashVeil.enabled = false;
        }

        private static T MakeUI<T>(Transform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.AddComponent<T>();
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        private static void AnchorBottom(RectTransform rt, float y, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(520f, height);
            rt.anchoredPosition = new Vector2(0f, y);
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (var i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }

        private void CacheBones(Transform root, bool openForm = false)
        {
            var map = openForm ? bonesOpen : bones;
            var rest = openForm ? boneRestOpen : boneRest;
            map.Clear();
            rest.Clear();
            var all = root.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (string.IsNullOrEmpty(t.name) || map.ContainsKey(t.name)) continue;
                map[t.name] = t;
                rest[t.name] = t.localRotation;
            }
        }

        private Transform FindBoneCached(string name)
        {
            Transform t;
            return bones.TryGetValue(name, out t) ? t : null;
        }

        private static Material MakeMat(Shader shader, Texture2D tex, Color tint)
        {
            Material mat;
            if (shader != null) mat = new Material(shader);
            else mat = new Material(Shader.Find("Sprites/Default"));
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            return mat;
        }

        // ── 对外接口（兼容旧调用）────────────────────────────────────────────
        public Transform MouthAnchor { get { return jaw; } }

        public void AttachMouthModel(GameObject mouthModel)
        {
            if (mouthModel != null) Destroy(mouthModel);
            SetMouthOpen(true);
        }

        public void SetMouthOpen(bool open)
        {
            mawOpenTarget = open ? 50f : 0f;
        }

        private void ReleaseWorld()
        {
            RestoreWorldCanvases();
            RestoreHostCamera();
            RestorePostProcessing();
            RestoreAtmosphere();
            if (postProfile != null)
            {
                Destroy(postProfile);
                postProfile = null;
            }
            if (worldRoot != null)
            {
                Destroy(worldRoot);
                worldRoot = null;
            }
            worldReady = false;
            spiritRoot = null;
            throat = null;
            spiritFace = null;
            spirit = null;
            spiritOpen = null;
            uiCanvas = null;
            blackVeil = null;
            reticle = null;
            lookHint = null;
            chargePips = null;
            progressFill = null;
            flashVeil = null;
            candleRoot = null;
            candleFlame = null;
            candleLight = null;
            keyLight = null;
            rimLight = null;
            faceLight = null;
            mawLight = null;
            backdrop = null;
            backdropMat = null;
            backdropTex = null;
            postVolume = null;
            dof = null;
            jaw = null;
            mouthOpenShown = false;
            modelUsable = false;
            bones.Clear();
            boneRest.Clear();
            bonesOpen.Clear();
            boneRestOpen.Clear();
        }
    }
}
