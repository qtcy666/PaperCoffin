using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PaperCoffin.EEG;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 3D 纸灵对峙导演（第八轮：完整人形 + 口腔贴图 + 六段式流程 + 光影景深）。
    ///
    /// 流程（用户定稿；开场与突脸按最新要求调整）：
    ///   ① 遭遇即突脸：进入对峙的第一帧，纸灵就以血盆大口贴在玩家脸上（极短扑脸 + 定格）。
    ///      做法：仍把当前房间插画当作 3D 背景板（视觉与 2D 完全一致 → 无缝），
    ///      但不再有「远景静止凝视」—— 一看到它就是一张怼到鼻尖的脸。
    ///   ② 画面变黑：整屏黑幕快速压下来，把纸灵和房间一起吞掉（不再是只压暗背景板）。
    ///   ③ 全黑一瞬无缝传送到对峙黑空间（纸灵退回远处，背景板换成地面/后墙），随后淡入。
    ///   ④ 后续对峙环节的突脸序列（四段顺序固定，不再有背面形式；次数改为随机）：
    ///      移动   → 1~3 次等概率随机的瞬移逼近，最后一次落在「设定最近距离」step3Dist；
    ///      隐藏   → 到达最近距离后先隐藏/消失，短暂停顿；
    ///      再出现 → 在目标正面附近（reappearDist，偏角 ≤ reappearYaw）突然出现；
    ///      冲刺   → 从再出现点高速冲到脸上（nearDist），切血盆大口 + 咆哮完成突脸。
    ///   ⑤ 贴脸对峙（Gaze）：注视纸灵累计击退进度（原有交互逻辑完全不变）。
    ///   ⑥ 击退成功：尖叫挣扎 → 瞬移到最远处并同时隐藏（随机脚步声）→ 基准间隔 ×2~3
    ///      后重新从「移动」开始，第一次瞬移才显形；第三次击退结束对峙。
    ///   openingScareEnabled=0 可一键回退到旧的「远景凝视 + 背景渐暗」开场。
    ///
    /// 视角输入：鼠标 / 方向键 / WASD 始终可用；检测到头环陀螺仪时，额外把
    /// 「头部相对偏转」叠加到同一个 yaw/pitch 上（G 开关、R 回中），两者可同时用。
    /// 无设备 / 掉线 / 玩家关闭时自动退回纯鼠标，视角不跳、其它交互零影响。
    ///
    /// 衔接方式（关键）：不新增事件、不改 GhostDirector / PhoneEventController。
    /// 本导演每帧检测 <see cref="StandoffController.Active"/> 的上升/下降沿：
    ///   - 上升沿 → 接管表现层（StandoffPanel 已被 3D 模式隐藏，2D 判定停摆）；
    ///   - 结束 → 调 <see cref="StandoffController.ForceFinish"/>，走原结算路径。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Ghost3DConfrontationDirector : MonoBehaviour, ISceneUiRebindable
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
            SceneUiRebinder.Register(this);
            RebindToScene();
        }

        /// <summary>
        /// 换场景后重取 StressDirector：发布版首发 Calibration 时缓存的压力源随场景卸载，
        /// 旧引用会变成伪 null，对峙导演读不到真实恐惧值。
        /// </summary>
        public void RebindToScene()
        {
            if (stressDirector == null) stressDirector = FindFirstObjectByType<StressDirector>();
        }

        private void OnDisable()
        {
            RestoreCursor();
            RestoreWorldCanvases();
            RestoreHostCamera();
        }

        private void OnDestroy()
        {
            SceneUiRebinder.Unregister(this);
            ReleaseWorld();
            if (s_instance == this) s_instance = null;
        }

        // ── 阶段机 ───────────────────────────────────────────────────────────
        private enum Stage
        {
            Idle,          // 未对峙
            OpeningScare,  // ① 遭遇即突脸：第一帧就贴脸（可回退为旧远景凝视）
            Blackout,      // ② 画面变黑：整屏黑幕压下来（可回退为旧背景渐暗）
            Transfer,      // ③ 全黑瞬间传送到对峙空间，随后淡入
            Approach,      // ④-1 移动：分段瞬移逼近到「设定最近距离」
            Vanish,        // ④-2 隐藏：到达最近距离后隐藏 / 消失
            Reappear,      // ④-3 再出现：在目标正面附近突然出现（仅正面）
            Rush,          // ④-4 冲刺：高速冲到脸上完成突脸
            Gaze,          // ⑤ 贴脸对峙：注视纸灵累计击退进度（原交互不变）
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
        /// <summary>纸灵模型专用受光层：四点布光只照这一层，环境/地面/背景一律不受光。</summary>
        private const int SpiritLitLayer = 29;
        private const int ConfrontCameraMask = (1 << ConfrontLayer) | (1 << SpiritLitLayer);

        private static int ChargeCountToWin = 3;       // 三次击退后结束

        // ① 开场突脸 / ② 画面变黑（均由包外 JSON 热调参）
        private static int OpeningScareEnabled = 1;      // 0=回退旧的「远景凝视 + 背景渐暗」
        private static float OpeningFromDist = 1.6f;     // 扑脸起点（米），终点固定 NearDist
        private static float OpeningRushSeconds = 0.12f; // 扑到脸上的时长（秒）
        private static float OpeningHoldSeconds = 0.55f; // 贴脸定格（秒）
        private static float BlackoutSeconds = 0.22f;    // 整屏变黑（秒）

        // 回退模式专用的两个旧参数（默认开场流程不使用）
        private static float EncounterSeconds = 2.6f;  // 旧远景静止凝视时长
        private static float EncounterDarkSeconds = 1.35f; // 旧背景渐暗时长
        private static float TransferBlackHold = 0.28f;    // ③ 全黑保持（切换瞬间）
        private static float TransferFadeIn = 0.80f;       // ③ 淡入对峙空间

        private static float HoldMin = 0.75f;          // ④ 两次瞬移之间的停留
        private static float HoldMax = 1.25f;
        private static float BlinkFlashSeconds = 0.10f; // 瞬移时的黑闪

        // 纸灵是完整人形（HeadShell = 身体，HeadShell.001 = 头），按真人比例略高一点更压迫。
        private static float SpiritHeight = 2.05f;
        private static float CameraEyeY = 1.55f;
        // ④ 突脸四阶段的落点（相对相机视线方向的水平偏角 / 距离 / 离地高度由 stands 计算）
        private static float FarZ = -13f;              // 对峙空间起点（远处）
        private static float Step2Dist = 7.6f;         // 移动：第 1 段瞬移落点
        private static float Step3Dist = 3.5f;         // 移动：第 2 段落点 = 「设定最近距离」，到达后隐藏
        private static float NearDist = 0.56f;         // 冲刺：终点贴脸距离（快贴到鼻尖）

        // ④ 突脸四阶段的节奏参数（均由包外 JSON 热调参；背面形式已整体删除）。
        private static float ApproachHold = 0.35f;     // 移动结束 → 隐藏之前的静止一拍（秒）
        private static float VanishSeconds = 0.45f;    // 隐藏持续时间（秒）
        private static float ReappearDist = 2.2f;      // 再出现：目标正面附近的水平距离（米）
        private static float ReappearYaw = 8f;         // 再出现：正面左右随机偏角上限（度，硬夹 ≤45°）
        private static float ReappearHold = 0.16f;     // 再出现后停顿，让玩家看清它突然出现（秒）
        private static float RushSeconds = 0.22f;      // 冲刺：从再出现点冲到脸上的时长（秒，越短越猛）
        private static int BlinkCountMin = 1;          // 逼近瞬移次数：1~3 等概率随机
        private static int BlinkCountMax = 3;

        // 可见范围 = 纸灵初始站立的最远距离再收紧一点：它站在起点时只剩一层隐约的轮廓。
        private static float FogStart = 6.8f;
        private static float FogEnd = 14.2f;
        private static Color FogTint = new Color(0.007f, 0.006f, 0.008f);

        private static float FocusAngle = 20f;         // 「处于视野中央」判定角
        private static float GazeRequired = 1.45f;     // 一次击退需要累计注视秒数
        private static float DistractionLimit = 12f;   // 一直不看纸灵多久判负

        private static float RepelStruggle = 0.75f;    // ⑥ 尖叫挣扎时长
        private static float RepelAwayHold = 1.0f;     // ⑥ 传送到最远处的基准静止（实际间隔 ×随机倍率）
        private static float HiddenFootstepMin = 0.6f; // ⑥ 隐身期间脚步声随机间隔（秒）
        private static float HiddenFootstepMax = 1.8f;
        private static float NextAttackMinMultiplier = 2f; // ⑥ 下一次攻势最短 = 基准 ×2
        private static float NextAttackMaxMultiplier = 3f; // ⑥ 最长 = 基准 ×3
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

        // ── 姿态层（程序化，无 Animator / 无 .anim）──────────────────────────
        private static int PoseEnabled = 1;
        private static float ArmSpreadDeg = 10f;
        private static float ShoulderTuckDeg = 3f;
        private static float ElbowBendDeg = 8f;
        private static float FingerCurlDeg = 0f;
        private static float PoseBlendSeconds = 0.35f;
        private static float EncounterAmp = 0.30f;
        private static float LegSwingDeg = 9f;
        private static float LandRecoilDeg = 6f;
        private static float LandRecoilSeconds = 0.18f;
        private static float ArmFlailDeg = 22f;
        private static float CollapseDeg = 18f;
        private static float GazeReachWeight = 1f;
        private static float ReachNearDist = 0.8f;
        private static float ReachFarDist = 2.2f;
        private static float ReachMinWeight = 0.25f;
        private static float ReachForwardSign = 1f;

        /// <summary>把包外 JSON 的参数镜像到上面的字段；缺失字段保留 C# 默认值。</summary>
        private static void ApplyTuning()
        {
            var t = ConfrontTuning.Data;
            ChargeCountToWin = t.chargeCountToWin;
            OpeningScareEnabled = t.openingScareEnabled;
            OpeningFromDist = t.openingFromDist;
            OpeningRushSeconds = t.openingRushSeconds;
            OpeningHoldSeconds = t.openingHoldSeconds;
            BlackoutSeconds = t.blackoutSeconds;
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
            ApproachHold = t.approachHold;
            VanishSeconds = t.vanishSeconds;
            ReappearDist = t.reappearDist;
            ReappearYaw = t.reappearYaw;
            ReappearHold = t.reappearHold;
            RushSeconds = t.rushSeconds;
            BlinkCountMin = t.blinkCountMin;
            BlinkCountMax = t.blinkCountMax;
            FogStart = t.fogStart;
            FogEnd = t.fogEnd;
            FogTint = new Color(t.fogR, t.fogG, t.fogB, 1f);
            FocusAngle = t.focusAngle;
            GazeRequired = t.gazeRequired;
            DistractionLimit = t.distractionLimit;
            RepelStruggle = t.repelStruggle;
            RepelAwayHold = t.repelAwayHold;
            HiddenFootstepMin = t.hiddenFootstepMin;
            HiddenFootstepMax = t.hiddenFootstepMax;
            NextAttackMinMultiplier = t.nextAttackMinMultiplier;
            NextAttackMaxMultiplier = t.nextAttackMaxMultiplier;
            FinalRepelSeconds = t.finalRepelSeconds;
            RestoreDarkSeconds = t.restoreDarkSeconds;
            RestoreLightSeconds = t.restoreLightSeconds;
            CandleFocusAngle = t.candleFocusAngle;
            CandleGazeRequired = t.candleGazeRequired;
            LookSensitivity = t.lookSensitivity;
            KeyLightIntensity = t.keyIntensity;
            RimLightIntensity = t.rimIntensity;
            FaceLightIntensity = t.faceIntensity;
            MawLightIntensity = t.mawIntensity;
            MawLightRange = t.mawRange;

            PoseEnabled = t.poseEnabled;
            ArmSpreadDeg = t.armSpreadDeg;
            ShoulderTuckDeg = t.shoulderTuckDeg;
            ElbowBendDeg = t.elbowBendDeg;
            FingerCurlDeg = t.fingerCurlDeg;
            PoseBlendSeconds = t.poseBlendSeconds;
            EncounterAmp = t.encounterAmp;
            LegSwingDeg = t.legSwingDeg;
            LandRecoilDeg = t.landRecoilDeg;
            LandRecoilSeconds = t.landRecoilSeconds;
            ArmFlailDeg = t.armFlailDeg;
            CollapseDeg = t.collapseDeg;
            GazeReachWeight = t.gazeReachWeight;
            ReachNearDist = t.reachNearDist;
            ReachFarDist = t.reachFarDist;
            ReachMinWeight = t.reachMinWeight;
            ReachForwardSign = t.reachForwardSign;

            // 陀螺仪视角：无设备 / 掉线时这些参数全都不生效，纯鼠标行为完全不变。
            GyroLookInput.Enabled = t.gyroEnabled;
            GyroLookInput.Sensitivity = t.gyroSensitivity;
            GyroLookInput.DeadzoneDeg = t.gyroDeadzoneDeg;
            GyroLookInput.SmoothSeconds = t.gyroSmoothSeconds;
            GyroLookInput.MaxYawDeg = t.gyroMaxYawDeg;
            GyroLookInput.MaxPitchDeg = t.gyroMaxPitchDeg;
            GyroLookInput.StaleSeconds = t.gyroStaleSeconds;
            GyroLookInput.InvertYaw = t.gyroInvertYaw;
            GyroLookInput.InvertPitch = t.gyroInvertPitch;
            GyroLookInput.AutoRecenter = t.gyroAutoRecenter;
        }

        /// <summary>热重载后把颜色/强度类参数即时作用到已存在的灯光与雾。</summary>
        private void ReapplyLiveTuning()
        {
            // 姿态角度变了必须重新求解垂手 / 前伸四元数，否则仍用旧角度。
            RebuildPoseBases();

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

        // 恐惧驱动的对峙画面变式：血色隧道 + 老式黑白电视雪花。
        // 2D 的 AmbientController 在进对峙时会被 HideWorldCanvases 关掉，
        // 所以这一套必须挂在对峙自己的 Canvas / Volume 上，才会「对峙也受恐惧值影响」。
        private StressDirector stressDirector;
        private ColorAdjustments fearColorAdjust;
        private FilmGrain fearGrain;
        private Vignette fearVignette;
        private Image fearTunnelLayer;
        private RawImage staticLayer;
        private Sprite generatedFearTunnel;
        private float fearSmooth;
        private float staticClock;

        // 全屏黑白电视抖动 shader 的全局参数 id（RendererFeature 按这些值门控/驱动）。
        private static readonly int FearTvAmountId = Shader.PropertyToID("_FearTVAmount");
        private static readonly int FearTvResId = Shader.PropertyToID("_FearTVResolution");
        private static readonly int FearTvTimeId = Shader.PropertyToID("_FearTVTime");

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
        // ④ 隐藏阶段的显隐总闸：与 mouthOpenShown 正交。
        // 闭嘴版 / 张嘴版 / 喉球都由 ApplySpiritVisibility 统一驱动，
        // 避免「隐藏时切形态」把纸灵重新激活、导致消失失效。
        private bool spiritVisible = true;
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
        private Transform candleBody;
        private Transform candleGlowHalo;
        private Sprite generatedCandleGlow;
        private Transform candleFlame;
        private Transform candleFlameCore;
        private Transform candleHalo;
        private Light candleLight;
        private bool candleAvailable;
        private float candleGazeTime;

        private GameStateManager stateManager;

        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> boneRest = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Transform> bonesOpen = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> boneRestOpen = new Dictionary<string, Quaternion>();

        // ── 姿态层状态 ───────────────────────────────────────────────────────
        // basePose 是「绑定姿态 → 目标姿态」的前置增量，SetBone 会自动乘在 rest 之后、
        // 微摆 delta 之前。这样原有 21 处 SetBone 调用无需改动，且闭嘴/张嘴两版同步。
        private readonly Dictionary<string, Quaternion> basePose = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Quaternion> basePoseOpen = new Dictionary<string, Quaternion>();

        private struct ArmPose
        {
            public Quaternion dropL, dropR, reachL, reachR;
        }
        private ArmPose armClosed;
        private ArmPose armOpen;
        private bool poseSolved;

        // 阶段姿态权重（平滑过渡，避免切换时弹回 A-pose）
        private float poseAmp = 1f;
        private float poseReach;
        private float poseLeg;
        private float poseFlail;
        private float poseCollapse;
        private float landRecoil;

        private static readonly string[] FingerBoneNames = BuildFingerNames();
        private static string[] BuildFingerNames()
        {
            var fingers = new[] { "thumb", "index", "middle", "ring" };
            var joints = new[] { "proximal", "intermediate", "distal" };
            var sides = new[] { "L", "R" };
            var list = new List<string>();
            foreach (var f in fingers)
                foreach (var j in joints)
                    foreach (var s in sides)
                        list.Add(f + "_" + j + "." + s);
            return list.ToArray();
        }

        private float yaw;
        private float pitch;
        private Vector2 lastMouseDelta;

        // 陀螺仪视角：只把「相对基准的偏移量的增量」叠加到 yaw/pitch，
        // 因此鼠标转过的角度不会被绝对姿态覆盖，两者可同时使用。
        private Vector2 lastGyroOffset;
        private int lastGyroVersion;
        private bool prevGyroKey;
        private bool prevRecenterKey;
        private int lastGyroHintState = -1;   // 0=无设备 1=可用 2=手动关闭，用于按需刷新提示
        private bool distractionHintShown;    // 顶部提示是否已被「走神警告」接管

        private int repelDone;
        private float gazeTime;
        private float distractionTime;
        private bool worldReady;

        // ④ 突脸四阶段状态
        private int huntStep;           // 本轮已瞬移次数（0=远处待机）
        private int huntStepsTotal;     // 本轮瞬移总次数：1~3 等概率随机
        private float huntHold;         // 距离下一次移动的秒数
        private bool hiddenUntilBlink;  // 击退后已在最远处隐藏：直到本轮第一次瞬移才显形
        private float hiddenFootstepTimer; // 隐身脚步声倒计时
        private float nextAttackDelay;  // 击退后到下一次攻势的随机间隔（秒）
        private float reappearYawUsed;  // 本次再出现的正面偏角（缓存，保证停顿期间锚在正面）
        private Vector3 rushFrom;       // 冲刺起点（再出现点，世界坐标）
        private float rushTime;         // 冲刺已用秒数
        private bool blinkFlash;
        private float blinkFlashTime;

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

            // 开场突脸 / 变黑 / 转场三段锁视角：背景是一张铺满的插画板，玩家一转就会露出板边。
            // 这几段本来就是「被它钉在原地」的演出，等进入对峙才放开鼠标。
            if (stage != Stage.OpeningScare && stage != Stage.Blackout && stage != Stage.Transfer)
                ApplyLookInput(dt);

            switch (stage)
            {
                case Stage.OpeningScare: TickOpeningScare(dt); break;
                case Stage.Blackout: TickBlackout(dt); break;
                case Stage.Transfer: TickTransfer(dt); break;
                // ④ 突脸四阶段：顺序固定，任何一段都不会跳段
                case Stage.Approach: TickApproach(dt); break;
                case Stage.Vanish: TickVanish(dt); break;
                case Stage.Reappear: TickReappear(dt); break;
                case Stage.Rush: TickRush(dt); break;
                case Stage.Gaze: TickGaze(dt); break;
                case Stage.Repelled: TickRepelled(dt); break;
                case Stage.FinalRepel: TickFinalRepel(dt); break;
                case Stage.CandleFlash: TickCandleFlash(); break;
                case Stage.Restore: TickRestore(); break;
            }

            TickHiddenFootsteps(dt);
            AnimateSpirit(dt);
            AnimateSpiritFace();
            AnimateMaw(dt);
            AnimateCandle(dt);
            TickBlinkFlash(dt);
            UpdateLightsAndFocus();
            UpdateFearVisuals(dt);
        }

        /// <summary>
        /// 对峙阶段也读同一份恐惧值：压力越高，画面越红、越黑白、颗粒越粗。
        /// 0.70 以下完全不出，1.00 时饱和度压到黑白 + 雪花层可见。
        /// 2D 层的 AmbientController 在对峙时会被隐藏，所以这里必须自带一套。
        /// </summary>
        private void UpdateFearVisuals(float dt)
        {
            if (stressDirector == null) stressDirector = FindFirstObjectByType<StressDirector>();
            var stress = stressDirector != null ? Mathf.Clamp01(stressDirector.Stress01) : 0f;
            var fear = Mathf.InverseLerp(0.70f, 1f, stress);
            fearSmooth = Mathf.Lerp(fearSmooth, fear, 1f - Mathf.Exp(-dt * 7f));

            var beat = 1f - 0.14f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * Time.unscaledTime / 1.05f));
            if (fearTunnelLayer != null)
            {
                var alpha = 0.82f * fearSmooth * beat;
                var c = fearTunnelLayer.color;
                if (!Mathf.Approximately(c.a, alpha))
                {
                    c.a = alpha;
                    fearTunnelLayer.color = c;
                }
            }

            if (staticLayer != null && staticLayer.texture != null)
            {
                staticClock += dt;
                if (staticClock >= FearNoiseTuning.ScrollInterval(0.05f))
                {
                    staticClock = 0f;
                    staticLayer.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
                }

                // 原 0.55 → 只留 10% 不透明度，雪花仅作极淡的一层底噪。
                var alpha = FearNoiseTuning.Alpha * fearSmooth;
                var c = staticLayer.color;
                if (!Mathf.Approximately(c.a, alpha))
                {
                    c.a = alpha;
                    staticLayer.color = c;
                }
            }

            // 后处理：从对峙原有的低饱和基调平滑推向全黑白 + 高对比 + 血色滤镜。
            if (fearColorAdjust != null)
            {
                fearColorAdjust.saturation.value = Mathf.Lerp(-34f, -100f, fearSmooth);
                fearColorAdjust.contrast.value = Mathf.Lerp(20f, 58f, fearSmooth);
                fearColorAdjust.colorFilter.value = Color.Lerp(
                    new Color(0.96f, 0.93f, 0.94f), new Color(1f, 0.42f, 0.38f), fearSmooth * 0.75f);
            }
            if (fearGrain != null)
            {
                // 颗粒的「恐惧增量」只保留 40%，基准 0.34 不动。
                fearGrain.intensity.value = 0.34f + (1f - 0.34f) * fearSmooth * FearNoiseTuning.EffectScale;
            }
            if (fearVignette != null)
            {
                fearVignette.intensity.value = Mathf.Lerp(0.46f, 0.82f, fearSmooth);
            }

            // 全屏老电视黑白抖动：renderer feature 用这些全局参数门控与驱动。
            // 反馈要求只留 40% 效果，故满恐惧时 amount 上限为 0.4（原来是 1）。
            Shader.SetGlobalFloat(FearTvAmountId, fearSmooth * FearNoiseTuning.EffectScale);
            Shader.SetGlobalVector(FearTvResId, new Vector4(Screen.width, Screen.height, 0f, 0f));
            Shader.SetGlobalFloat(FearTvTimeId, Time.unscaledTime);
        }

        /// <summary>灯光跟随纸灵 + 景深对焦到纸灵（景深把背景板/黑空间虚化，纸灵保持锐利）。</summary>
        private void UpdateLightsAndFocus()
        {
            if (spiritRoot == null || confrontCamera == null) return;

            if (!spiritVisible)
            {
                // ④ 隐藏阶段：跟随纸灵的三支点光已在 SetSpiritVisible 里整个关掉，
                // 这里直接返回，不去改写强度，避免覆盖 Darken 阶段的轮廓光渐亮。
                return;
            }

            var headPos = HeadPosition;

            if (faceLight != null)
            {
                // 面部补光贴着头前方一点，永远把脸照出来（不随纸灵跑远而失效）。
                var toCam = (confrontCamera.transform.position - headPos).normalized;
                faceLight.transform.position = headPos + toCam * 1.35f + Vector3.up * 0.25f;
                faceLight.intensity = Mathf.Lerp(faceLight.intensity, FaceLightIntensity, 0.12f);
            }
            if (rimLight != null)
            {
                // 轮廓光从纸灵背后打，勾出纸壳边缘与头发丝，避免整个人糊成黑影。
                // 强度由 Darken / 热调参控制，这里只挪位置，不回写强度。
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
                          "  可见=" + spiritVisible);
            sb.AppendLine("  模型高 " + modelHeight.ToString("F2") + "m 缩放 " + spiritScale.ToString("F2") +
                          " → 人高 " + (modelHeight * spiritScale).ToString("F2") + "m");
            sb.AppendLine("突脸阶段=" + stage + "  移动段=" + huntStep + "  hold=" + huntHold.ToString("F2") +
                          "  gaze=" + gazeTime.ToString("F2") + "/" + GazeRequired);
            sb.AppendLine("yaw=" + yaw.ToString("F1") + " pitch=" + pitch.ToString("F1") +
                          "  mouse=" + lastMouseDelta.ToString("F2") +
                          "  gyro=" + lastGyroOffset.ToString("F1"));
            sb.AppendLine(GyroLookInput.Describe() + "  [G]开关 [R]回中");
            sb.AppendLine("黑幕=" + (blackVeil != null ? blackVeil.color.a.ToString("F2") : "-") +
                          "  背景板=" + (backdrop != null && backdrop.gameObject.activeSelf) +
                          "  2D隐藏=" + worldCanvasesHidden);

            GUI.Box(new Rect(12f, 12f, 640f, 288f), GUIContent.none);
            GUI.Label(new Rect(22f, 16f, 625f, 282f), sb.ToString(), debugStyle);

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
            huntStepsTotal = 0;
            huntHold = 0f;
            rushTime = 0f;
            reappearYawUsed = 0f;
            repelTeleported = false;
            hiddenUntilBlink = false;
            hiddenFootstepTimer = 0f;
            nextAttackDelay = 0f;
            blinkFlash = false;
            transferSwitched = false;
            // 新一轮对峙必须重新可见：上一轮可能在「隐藏」阶段被中途结束。
            SetSpiritVisible(true);
            if (jaw != null) jaw.localRotation = jawRest;
            // 新一轮对峙：姿态权重从零起，避免残留上一轮的抬手/甩臂。
            poseAmp = 1f;
            poseReach = 0f;
            poseLeg = 0f;
            poseFlail = 0f;
            poseCollapse = 0f;
            landRecoil = 0f;
            stageTime = 0f;
            yaw = 0f;
            pitch = 0f;
            lastMouseDelta = Vector2.zero;

            // 新一轮对峙：重新探测陀螺仪，并以玩家此刻的头部姿态作为「正视」基准。
            // 无设备时 Available=false，整条链路自动退化为纯鼠标，不改变任何既有行为。
            GyroLookInput.Reset();
            lastGyroOffset = Vector2.zero;
            lastGyroVersion = GyroLookInput.RecenterVersion;
            prevGyroKey = false;
            prevRecenterKey = false;
            lastGyroHintState = -1;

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

            // ① 开场：把当前房间插画搬进 3D 世界当背景板（同一张图、同一机位 → 切 Canvas 无缝），
            //    纸灵不再站在远处，而是直接怼到玩家脸上（见 BeginOpeningScare）。
            ShowBackdropFromCurrentRoom();
            // 开场阶段的世界 = 「房间插画背景板 + 贴脸纸灵」，地面/墙与蜡烛必须收起来，
            // 否则 60m 的灰地面会横在插画前面，一眼穿帮。
            if (floorGo != null) floorGo.SetActive(false);
            if (wallGo != null) wallGo.SetActive(false);
            if (candleRoot != null) candleRoot.SetActive(false);
            SetMouthForm(false);
            SetBackdropDarkness(0f);

            ResetPostProcessing(true);
            BeginOpeningScare();   // ① 遭遇即突脸 → ② 画面变黑 → ③ 转场 → 后续对峙
        }

        private void BeginRestore()
        {
            // 退出对峙：释放本机姿态传感器（EEG 桥 / 外部 Push 不受影响）。
            GyroLookInput.Suspend();
            restoreVeilStart = blackVeil != null ? blackVeil.color.a : 0f;
            stageTime = 0f;
            hiddenUntilBlink = false;   // 中途退出也要停止隐身脚步声
            hiddenFootstepTimer = 0f;
            SetStage(Stage.Restore);
        }

        private void SetStage(Stage next)
        {
            stage = next;
            stageTime = 0f;
        }

        // ── ① 遭遇即突脸 ────────────────────────────────────────────────────
        private Vector3 openingFrom;
        private bool openingLanded;

        /// <summary>回退模式专用：纸灵站在背景板前「偏中心的随机位置」，面向玩家一动不动。</summary>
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

        /// <summary>
        /// 进入对峙的第一帧就完成突脸：不再有远景凝视，纸灵直接以血盆大口从
        /// openingFromDist 扑到 nearDist（贴脸点），定格 openingHoldSeconds 后画面变黑。
        /// 变黑结束才交给 Transfer / 后续四阶段对峙，开场与对峙两条惊吓彼此独立。
        /// </summary>
        private void BeginOpeningScare()
        {
            openingLanded = false;
            spiritLean = 0f;
            gazeTime = 0f;
            distractionTime = 0f;
            if (progressFill != null) progressFill.fillAmount = 0f;
            SetStage(Stage.OpeningScare);   // 先切阶段，SetMouthForm 的咆哮才不会被 Restore 吞掉

            if (OpeningScareEnabled == 0)
            {
                // 安全回退：恢复旧的「远景静止凝视 + 背景渐暗」开场。
                PlaceSpiritForEncounter();
                SetMouthForm(false);
                return;
            }

            // 起点在玩家正前方稍远处，终点固定为相机正前方的贴脸点。
            openingFrom = CameraSpacePoint(0f, Mathf.Max(OpeningFromDist, NearDist + 0.05f), 0.70f);
            if (spiritRoot != null)
            {
                spiritRoot.position = openingFrom;
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            // 先给口腔幅度灌满：AnimateMaw 的合嘴阈值是 ≤8°，
            // 若从 0 起跳，开场第一帧会把刚切好的血盆大口又合上一次。
            mawOpenCur = 58f;
            mawOpenTarget = 58f;
            SetMouthForm(true);     // 一看到它就是血盆大口 + 咆哮
            spiritLean = 0.6f;
            landRecoil = 1f;
            HorrorSfxDirector.PlayChargeLunge(2);
        }

        private void TickOpeningScare(float dt)
        {
            if (OpeningScareEnabled == 0)
            {
                // 旧版遭遇：极轻微呼吸，静止凝视 EncounterSeconds 后进入变黑。
                if (spiritRoot != null)
                {
                    var breathe = Mathf.Sin(stageTime * 1.25f) * 0.012f;
                    var p = spiritRoot.position;
                    spiritRoot.position = new Vector3(p.x, spiritStandY + breathe, p.z);
                }
                if (stageTime >= EncounterSeconds) SetStage(Stage.Blackout);
                return;
            }

            var rushSec = Mathf.Max(OpeningRushSeconds, 0.03f);
            var k = Mathf.Clamp01(stageTime / rushSec);
            var e = k * k;   // 起步一瞬凝滞，随后加速扑脸
            var facePoint = CameraSpacePoint(0f, NearDist, 0.70f);
            if (spiritRoot != null)
            {
                spiritRoot.position = Vector3.Lerp(openingFrom, facePoint, e);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            spiritLean = Mathf.Lerp(0.6f, 1f, k);

            if (k >= 1f && !openingLanded)
            {
                openingLanded = true;
                if (spiritRoot != null) spiritRoot.position = facePoint;
                spiritLean = 1f;
                landRecoil = 1f;
                if (!mouthOpenShown) SetMouthForm(true);   // 兜底：极短冲刺也必须张口
            }

            // 贴脸定格结束 → 画面变黑（之后才进入后续对峙环节）。
            if (stageTime >= rushSec + OpeningHoldSeconds)
                SetStage(Stage.Blackout);
        }

        // ── ② 画面变黑 ──────────────────────────────────────────────────────
        private void TickBlackout(float dt)
        {
            if (OpeningScareEnabled == 0)
            {
                // 旧版渐黑：只压暗背景板与补光，纸灵保持可见。
                var oldK = Mathf.Clamp01(stageTime / EncounterDarkSeconds);
                var oldE = oldK * oldK * (3f - 2f * oldK);
                SetBackdropDarkness(oldE);
                if (faceLight != null) faceLight.intensity = Mathf.Lerp(8f, 6.2f, oldE);
                if (rimLight != null) rimLight.intensity = Mathf.Lerp(9f, 14f, oldE);
                if (oldK >= 1f) SetStage(Stage.Transfer);
                return;
            }

            // 整屏黑幕：把纸灵和房间一起吞掉，不留「它还亮着」的余韵。
            var k = Mathf.Clamp01(stageTime / Mathf.Max(BlackoutSeconds, 0.03f));
            var s = k * k * (3f - 2f * k);
            SetVeil(s);
            SetBackdropDarkness(s);   // 黑幕半透明时房间插画同步压暗，避免抢画面
            if (k >= 1f)
            {
                SetVeil(1f);
                SetStage(Stage.Transfer);
            }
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
                // 开场突脸留下的血盆大口 / 前倾在这里收干净：淡入后是远处闭嘴站姿，
                // 后续对峙的四阶段突脸才有「重新逼近」的层次。
                SetMouthForm(false);
                spiritLean = 0f;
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
                RefreshLookHint();   // 有陀螺仪 / 无陀螺仪 / 手动关闭 → 三种不同提示
                BeginApproach();
            }
        }

        // ── ④ 突脸四阶段：移动 → 隐藏 → 再出现 → 冲刺 ──────────────────────────
        // 触发顺序由状态机保证：Approach 只能进 Vanish，Vanish 只能进 Reappear，
        // Reappear 只能进 Rush，Rush 完成后才交还 Gaze（原击退/蜡烛/走神判定）。
        // 全程只在相机正面取点（偏角 |yaw| ≤ ReappearYaw ≤ 45°），背面形式已删除。

        /// <summary>④-1 移动：回到最远点，开始 1~3 次等概率随机的瞬移逼近。</summary>
        private void BeginApproach()
        {
            huntStep = 0;
            // Random.Range(int,int) 上界独占，1~3 三种次数完全等概率。
            huntStepsTotal = Random.Range(Mathf.Min(BlinkCountMin, BlinkCountMax),
                                          Mathf.Max(BlinkCountMin, BlinkCountMax) + 1);
            huntHold = Random.Range(HoldMin, HoldMax);
            rushTime = 0f;
            gazeTime = 0f;
            distractionTime = 0f;
            hiddenFootstepTimer = 0f;
            // 新一轮突脸把上一轮残留的注视进度条清零，避免四阶段期间看起来「已经快击退了」。
            if (progressFill != null) progressFill.fillAmount = 0f;

            // 被击退后已藏在最远处：此时保持隐藏，直到本轮第一次瞬移才显形。
            if (!hiddenUntilBlink) SetSpiritVisible(true);
            SetMouthForm(false);
            if (spiritRoot != null)
            {
                var yawOff = Random.Range(-14f, 14f);
                spiritRoot.position = CameraSpacePoint(yawOff, Mathf.Abs(FarZ), spiritStandY);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            spiritLean = 0f;
            SetStage(Stage.Approach);
        }

        private void TickApproach(float dt)
        {
            huntHold -= dt;
            if (huntHold > 0f) return;

            if (huntStep < huntStepsTotal)
            {
                huntStep++;
                DoBlink(huntStep);
                // 最后一次瞬移落在「设定最近距离」：留一拍再隐藏，让消失有可读的停顿。
                huntHold = huntStep < huntStepsTotal ? Random.Range(HoldMin, HoldMax) : ApproachHold;
                return;
            }

            // 移动结束 → 隐藏。此处不再做贴脸，也不再随机正面/背面。
            BeginVanish();
        }

        /// <summary>
        /// 一次逼近瞬移：最后一次必落 step3Dist；3 次时中间多一个远段，1 次时直接从最远扑到最近。
        /// 本轮第一次瞬移同时解除「击退后隐藏」。
        /// </summary>
        private void DoBlink(int step)
        {
            if (spiritRoot == null) return;
            float dist;
            if (step >= huntStepsTotal)
            {
                dist = Step3Dist;
            }
            else if (huntStepsTotal >= 3 && step == 1)
            {
                dist = Mathf.Lerp(Mathf.Abs(FarZ), Step2Dist, 0.55f);
            }
            else
            {
                dist = Step2Dist;
            }

            if (step == 1 && hiddenUntilBlink)
            {
                hiddenUntilBlink = false;
                SetSpiritVisible(true);
            }
            var yawOff = Random.Range(-11f, 11f);
            var y = Mathf.Lerp(spiritStandY, spiritStandY - 0.06f, huntStepsTotal <= 1 ? 1f : (step - 1f) / (huntStepsTotal - 1f));
            spiritRoot.position = CameraSpacePoint(yawOff, dist, y);
            spiritRoot.rotation = FacingCamera(Quaternion.identity);
            TriggerBlinkFlash();
            landRecoil = 1f;   // 瞬移落地：2~3 帧的僵直回弹
            HorrorSfxDirector.PlayChargeLunge(Mathf.Clamp(step - 1, 0, 2));
        }

        /// <summary>击退后藏在最远处时，随机间隔播放湿软脚步声，直到第一次瞬移显形。</summary>
        private void TickHiddenFootsteps(float dt)
        {
            if (!hiddenUntilBlink || stage == Stage.Vanish || stage == Stage.Reappear || stage == Stage.Restore)
                return;
            hiddenFootstepTimer -= dt;
            if (hiddenFootstepTimer > 0f) return;
            HorrorSfxDirector.PlayGhostFootstep();
            hiddenFootstepTimer = Random.Range(HiddenFootstepMin, HiddenFootstepMax);
        }

        /// <summary>④-2 隐藏：原地消失，不移动、不切形态、不发声。</summary>
        private void BeginVanish()
        {
            SetSpiritVisible(false);
            spiritLean = 0f;
            SetStage(Stage.Vanish);
        }

        private void TickVanish(float dt)
        {
            if (stageTime < VanishSeconds) return;
            BeginReappear();
        }

        /// <summary>④-3 再出现：在目标正面附近凭空出现（永远不是背后）。</summary>
        private void BeginReappear()
        {
            // 隐藏期间玩家可能转头：按「当前相机正面」重新取点，
            // 偏角上限由 ReappearYaw 夹住，保证只做正面突脸。
            reappearYawUsed = Random.Range(-ReappearYaw, ReappearYaw);
            if (spiritRoot != null)
            {
                spiritRoot.position = CameraSpacePoint(reappearYawUsed, ReappearDist, spiritStandY - 0.06f);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            SetMouthForm(false);      // 突然出现时先闭嘴，冲刺途中再切血盆大口
            SetSpiritVisible(true);   // 先切形态再恢复可见，避免隐藏中被形态切换重新激活
            TriggerBlinkFlash();      // 短黑闪，卖「凭空出现」
            landRecoil = 1f;
            HorrorSfxDirector.PlayChargeLunge(2);
            rushTime = 0f;
            SetStage(Stage.Reappear);
        }

        private void TickReappear(float dt)
        {
            // 停顿期间继续锚在玩家当前正面：转头也不会退化成侧面 / 背面惊吓。
            if (spiritRoot != null)
            {
                spiritRoot.position = CameraSpacePoint(reappearYawUsed, ReappearDist, spiritStandY - 0.06f);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
            }
            if (stageTime < ReappearHold) return;
            BeginRush();
        }

        /// <summary>④-4 冲刺：记下起点，随后按加速曲线扑到脸上。</summary>
        private void BeginRush()
        {
            rushFrom = spiritRoot != null
                ? spiritRoot.position
                : CameraSpacePoint(0f, ReappearDist, spiritStandY);
            rushTime = 0f;
            SetStage(Stage.Rush);
        }

        private void TickRush(float dt)
        {
            rushTime += dt;
            var k = Mathf.Clamp01(rushTime / Mathf.Max(RushSeconds, 0.04f));
            var e = k * k;   // 起步一瞬凝滞，随后加速扑脸

            // 终点每帧取「当前相机正前方」：玩家即使转头，也是被迎面扑中。
            var facePoint = CameraSpacePoint(0f, NearDist, 0.70f);
            if (spiritRoot != null)
            {
                spiritRoot.position = Vector3.Lerp(rushFrom, facePoint, e);
                spiritRoot.rotation = FacingCamera(Quaternion.identity);
                spiritRoot.localScale = Vector3.one * spiritScale;
            }
            spiritLean = k;   // 边冲边前倾，贴脸瞬间压到最大

            if (k < 1f) return;

            if (spiritRoot != null) spiritRoot.position = facePoint;
            spiritLean = 1f;
            landRecoil = 1f;
            // 兜底：极短冲刺时血盆大口可能还来不及张开，完成瞬间强制补齐。
            if (!mouthOpenShown) SetMouthForm(true);
            gazeTime = 0f;
            distractionTime = 0f;
            // 突脸完成 → 交还原有的注视击退 / 蜡烛 / 走神判定，交互逻辑不变。
            SetStage(Stage.Gaze);
        }

        // ── ⑤ 注视对峙 ───────────────────────────────────────────────────────
        private void TickGaze(float dt)
        {
            var looking = IsLookingAtSpirit();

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

        /// <summary>尖叫挣扎 → 瞬移到最远处并隐藏（随机脚步声）→ 2~3 倍间隔后重新随机 1~3 次瞬移。</summary>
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
                    // 击退后瞬移到最远点，并在同一帧隐藏：此后只听得见随机脚步声。
                    var awayYaw = Random.Range(-14f, 14f);
                    repelAwayPos = CameraSpacePoint(awayYaw, Mathf.Abs(FarZ), spiritStandY);
                    if (spiritRoot != null)
                    {
                        spiritRoot.position = repelAwayPos;
                        spiritRoot.rotation = FacingCamera(Quaternion.identity);
                        spiritRoot.localScale = Vector3.one * spiritScale;
                    }
                    spiritLean = 0f;
                    SetMouthForm(false);
                    hiddenUntilBlink = true;
                    hiddenFootstepTimer = Random.Range(HiddenFootstepMin, HiddenFootstepMax);
                    // 下一次攻势间隔 = 原基准 ×2~3 随机（原来固定 1 倍，太短）。
                    nextAttackDelay = RepelAwayHold * Random.Range(NextAttackMinMultiplier, NextAttackMaxMultiplier);
                    SetSpiritVisible(false);
                    repelTeleported = true;
                    stageTime = 0f;
                }
                return;
            }

            // 在最远处的黑暗中等待随机 2~3 倍间隔，只闻脚步声；随后重新开始瞬移循环。
            if (stageTime >= nextAttackDelay)
            {
                BeginApproach();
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
            // 三频叠加的不规则跳动：避免原来单一正弦的「呼吸灯」感。
            var flicker = 1f + Mathf.Sin(t * 13f) * 0.07f
                               + Mathf.Sin(t * 21f + 1.7f) * 0.04f
                               + Mathf.Sin(t * 37f + 0.6f) * 0.02f;
            var gazeK = candleAvailable ? Mathf.Clamp01(candleGazeTime / CandleGazeRequired) : 0f;
            candleLight.intensity = Mathf.Lerp(1.6f, 22f, gazeK * gazeK) * flicker;
            candleLight.color = Color.Lerp(new Color(1f, 0.72f, 0.32f), new Color(1f, 0.95f, 0.78f), gazeK);

            // 素材图是平面 Quad，跟随相机做 billboard（与背景板同一朝向公式），
            // 玩家转头时不会看到蜡身变薄或镜像；渐变光晕也一起转。
            if (confrontCamera != null && (candleBody != null || candleGlowHalo != null))
            {
                var face = confrontCamera.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
                if (candleBody != null) candleBody.rotation = face;
                if (candleGlowHalo != null) candleGlowHalo.rotation = face;
            }
            if (candleGlowHalo != null)
            {
                var haloScale = (2.6f + gazeK * 1.8f) * flicker;
                candleGlowHalo.localScale = new Vector3(haloScale, haloScale, 1f);
            }
            if (candleFlame != null)
            {
                var s = 1f + gazeK * 1.5f;
                // 火苗左右轻摆 + 上下抖动；注视蓄力越久火苗越大。
                candleFlame.localPosition = new Vector3(
                    Mathf.Sin(t * 7.3f) * 0.016f,
                    0.78f + Mathf.Sin(t * 11f) * 0.012f,
                    Mathf.Cos(t * 6.1f) * 0.012f);
                candleFlame.localScale = new Vector3(s * flicker,
                    s * (1f + Mathf.Sin(t * 9f) * 0.14f), s * flicker);
            }
            if (candleFlameCore != null)
            {
                candleFlameCore.localScale = new Vector3(
                    0.45f + gazeK * 0.10f, 0.55f + gazeK * 0.18f, 0.45f + gazeK * 0.10f);
            }
            if (candleHalo != null)
            {
                // 现在是贴地的渐变 Quad（不再是薄圆盘），缩放走 XY 平面。
                var r = (2.2f + gazeK * 2.4f) * flicker;
                candleHalo.localScale = new Vector3(r, r, 1f);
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
            // 用显隐总闸收掉两种形态：此后 AnimateMaw 即使切形态也不会把纸灵露回来。
            SetSpiritVisible(false);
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
            // G=开关陀螺仪、R=回中。用边沿检测，长按不会每帧反复触发。
            // 先 ProbeInput：KeyHeld 依赖它初始化的新输入系统反射缓存。
            ProbeInput();
            var gyroKey = KeyHeld("gKey");
            var recenterKey = KeyHeld("rKey");
#if ENABLE_LEGACY_INPUT_MANAGER
            // 只启用旧输入系统时新输入系统反射拿不到按键，这里兜底。
            gyroKey |= Input.GetKey(KeyCode.G);
            recenterKey |= Input.GetKey(KeyCode.R);
#endif
            if (gyroKey && !prevGyroKey) GyroLookInput.Toggle();
            if (recenterKey && !prevRecenterKey) GyroLookInput.Recenter();
            prevGyroKey = gyroKey;
            prevRecenterKey = recenterKey;

            // 鼠标 / 方向键 / WASD：原有逻辑完全保留，灵敏度与平滑不变。
            var delta = ReadLookDelta(dt);
            var smooth = 1f - Mathf.Exp(-34f * Mathf.Max(dt, 0.0001f));
            lastMouseDelta = Vector2.Lerp(lastMouseDelta, delta, smooth);
            yaw += lastMouseDelta.x * LookSensitivity;
            pitch = Mathf.Clamp(pitch - lastMouseDelta.y * LookSensitivity, -85f, 85f);

            // 陀螺仪：每帧自动探测来源（外部 Push / EEG 桥 / 本机传感器）。
            // 没有设备、掉线或玩家按 G 关掉时，SampleOffset 返回冻结值 → 增量为 0，
            // 视角停在原地、不回弹，鼠标继续独立工作。
            GyroLookInput.Tick();
            if (GyroLookInput.RecenterVersion != lastGyroVersion)
            {
                // 回中带来基准跳变：这一帧只对齐基准，不施加角度差，避免瞬跳。
                lastGyroVersion = GyroLookInput.RecenterVersion;
                lastGyroOffset = Vector2.zero;
            }
            else
            {
                var gyro = GyroLookInput.SampleOffset(dt);
                // 叠加「偏移量的增量」而非绝对角度：鼠标与陀螺仪是累加关系，互不覆盖。
                yaw += gyro.x - lastGyroOffset.x;
                pitch = Mathf.Clamp(pitch - (gyro.y - lastGyroOffset.y), -85f, 85f);
                lastGyroOffset = gyro;
            }
            RefreshLookHint();

            if (confrontCamera != null)
            {
                // 基准 180°：相机朝 -Z 才看得见 z 为负的纸灵；180 + yaw 才是「鼠标右移视角右转」。
                confrontCamera.transform.rotation = Quaternion.Euler(pitch, 180f + yaw, 0f);
            }
        }

        /// <summary>按陀螺仪可用性刷新提示；只在状态变化时写 UI，避免每帧重排 TMP。</summary>
        private void RefreshLookHint()
        {
            if (lookHint == null) return;
            var state = GyroLookInput.Available ? 1 : (GyroLookInput.UserEnabled ? 0 : 2);
            if (state == lastGyroHintState) return;
            lastGyroHintState = state;
            switch (state)
            {
                case 1:
                    lookHint.text = "转头或移动鼠标转动视角 · 盯住纸灵   [G] 关陀螺仪 [R] 回中";
                    break;
                case 2:
                    lookHint.text = "移动鼠标转动视角 · 盯住纸灵   [G] 开陀螺仪";
                    break;
                default:
                    // 未检测到设备：文案与加陀螺仪之前逐字一致，无设备流程零变化。
                    lookHint.text = "移动鼠标转动视角 · 盯住纸灵";
                    break;
            }
        }

        // ── 骨骼动画：三层姿态合成 ───────────────────────────────────────────
        //   rest（FBX 绑定姿态，天然张手）
        // × base（垂手 / 贴脸前伸 / 肩肘手指静态姿态，由姿态层每帧写入）
        // + delta（原有 21 处微摆 + 阶段附加动作）
        // 关闭 poseEnabled 或求解失败时，完整回退到下方的旧版逻辑，零风险。
        private void AnimateSpirit(float dt)
        {
            if (!worldReady || bones.Count == 0) return;
            if (PoseEnabled == 0 || !poseSolved) { AnimateSpiritLegacy(dt); return; }

            // ① 阶段 → 目标姿态权重
            var ampTarget = 1f;
            var reachTarget = 0f;
            var legTarget = 0f;
            var flailTarget = 0f;
            var collapseTarget = 0f;
            switch (stage)
            {
                case Stage.OpeningScare:
                case Stage.Blackout:
                    if (OpeningScareEnabled == 0)
                    {
                        // 回退开场：僵立，垂手一动不动，只留发丝/破袖的极慢飘动。
                        ampTarget = EncounterAmp;
                        break;
                    }
                    // 遭遇即突脸：和贴脸对峙同款抬手前伸，幅度随距离自动收敛防穿模。
                    ampTarget = 1f;
                    reachTarget = GazeReachTarget();
                    break;
                case Stage.Transfer:
                    // 转场：下肢轻摆，做「飘」而不是「走」。
                    ampTarget = 0.60f;
                    legTarget = 1f;
                    break;
                case Stage.Approach:
                    // 移动：僵立逼近，只有瞬移落地的回弹。
                    ampTarget = 0.85f;
                    break;
                case Stage.Vanish:
                    // 隐藏：不可见，姿态保持静止即可（不额外耗算力做表情）。
                    ampTarget = 0.60f;
                    break;
                case Stage.Reappear:
                    // 再出现：正面僵立一瞬，手自然垂着，给玩家一个「它怎么在这」的定格。
                    ampTarget = 0.85f;
                    break;
                case Stage.Rush:
                case Stage.Gaze:
                    // 冲刺 / 贴脸：抬手前伸，幅度与相机距离联动（越近抬得越少）。
                    ampTarget = 1f;
                    reachTarget = GazeReachTarget();
                    break;
                case Stage.Repelled:
                    // 击退：不对称甩臂 + 上身后仰。
                    ampTarget = 1.15f;
                    flailTarget = 1f;
                    break;
                case Stage.FinalRepel:
                case Stage.CandleFlash:
                case Stage.Restore:
                    // 溃散：手臂失力垂落，姿态权重随整体缩放淡出。
                    ampTarget = 0.70f;
                    collapseTarget = 1f;
                    break;
                default:
                    ampTarget = 1f;
                    break;
            }

            // ② 线性淡入淡出，避免阶段切换时弹回 A-pose。
            var step = dt / Mathf.Max(PoseBlendSeconds, 0.02f);
            poseAmp = Mathf.MoveTowards(poseAmp, ampTarget, step * 1.5f);
            poseReach = Mathf.MoveTowards(poseReach, reachTarget, step);
            poseLeg = Mathf.MoveTowards(poseLeg, legTarget, step);
            poseFlail = Mathf.MoveTowards(poseFlail, flailTarget, step);
            poseCollapse = Mathf.MoveTowards(poseCollapse, collapseTarget, step);
            landRecoil = Mathf.MoveTowards(landRecoil, 0f,
                dt / Mathf.Max(LandRecoilSeconds, 0.03f));

            // ③ 上臂基础姿态：垂手 ↔ 前伸 插值（双形态同步）。
            basePose["upper_arm.L"] = Quaternion.Slerp(armClosed.dropL, armClosed.reachL, poseReach);
            basePose["upper_arm.R"] = Quaternion.Slerp(armClosed.dropR, armClosed.reachR, poseReach);
            basePoseOpen["upper_arm.L"] = Quaternion.Slerp(armOpen.dropL, armOpen.reachL, poseReach);
            basePoseOpen["upper_arm.R"] = Quaternion.Slerp(armOpen.dropR, armOpen.reachR, poseReach);

            var t = Time.unscaledTime;
            var fierce = 1f + repelDone * 0.35f;
            var amp = poseAmp;

            var flail = Mathf.Sin(t * 19f) * ArmFlailDeg * poseFlail;
            var recoil = landRecoil * LandRecoilDeg;
            var legSw = Mathf.Sin(t * 2.2f) * LegSwingDeg * poseLeg;
            var col = CollapseDeg * poseCollapse;
            var leanBack = poseFlail * ArmFlailDeg * 0.45f;
            var reachElbow = poseReach * ElbowBendDeg * 1.6f;

            // ④ 原有 21 处微摆保留，只去掉旧的 ±14° 假垂手常量（已由 base 精确求解），
            //    并叠加各阶段附加量。
            SetBone("hips", Mathf.Sin(t * 1.1f) * 1.6f * amp, Mathf.Sin(t * 0.8f) * 2.2f * amp, 0f);
            SetBone("spine", Mathf.Sin(t * 1.5f + 0.7f) * 2.4f * amp - leanBack,
                Mathf.Sin(t * 1.0f + 1f) * 2.6f * amp, 0f);
            SetBone("chest", Mathf.Sin(t * 1.8f + 1.2f) * 2.0f * amp - leanBack * 0.6f,
                Mathf.Sin(t * 1.2f) * 3.2f * amp, 0f);
            SetBone("neck", Mathf.Sin(t * 2.2f) * 3.4f * amp + poseReach * 5f,
                Mathf.Sin(t * 1.3f) * 5.5f * fierce, 0f);

            SetBone("head",
                Mathf.Sin(t * 3.0f + 0.5f) * 6f * amp + Mathf.Sin(t * 11f) * 1.3f + poseReach * 7f,
                Mathf.Sin(t * 0.8f) * 9f * fierce + Mathf.Sin(t * 7.7f) * 1.0f,
                Mathf.Sin(t * 2.3f + 2f) * 7f * fierce + Mathf.Sin(t * 9.1f) * 1.1f);

            SetBone("hair_main_1", Mathf.Sin(t * 2.9f + 0.8f) * 7f * fierce, 0f, Mathf.Sin(t * 2.1f) * 5f);
            SetBone("hair_main_2", Mathf.Sin(t * 3.4f + 1.6f) * 10f * fierce, 0f, Mathf.Sin(t * 2.6f + 1f) * 8f);

            SetBone("shoulder.L", Mathf.Sin(t * 1.9f) * 3.5f * amp + flail * 0.25f, 0f,
                Mathf.Sin(t * 1.5f) * 2.5f);
            SetBone("shoulder.R", Mathf.Sin(t * 1.9f + Mathf.PI) * 4f * amp - flail * 0.25f, 0f,
                Mathf.Sin(t * 1.7f + 1f) * 3f);

            // 上臂：base 已负责垂手/前伸，这里只叠微摆、甩臂、落地回弹、失力。
            SetBone("upper_arm.L", Mathf.Sin(t * 1.6f + 0.6f) * 5f * amp + flail + recoil,
                0f, Mathf.Sin(t * 1.2f) * 4f * amp - col);
            SetBone("upper_arm.R", Mathf.Sin(t * 1.7f + 3.4f) * 6f * amp - flail + recoil,
                0f, Mathf.Sin(t * 1.4f + 2f) * 5f * amp + col);

            // 前臂：抬手时肘保持微屈，不要直挺挺戳向近裁剪面。
            SetBone("lower_arm.L", Mathf.Sin(t * 2.3f + 1f) * 5f * amp + flail * 0.6f,
                0f, Mathf.Sin(t * 1.8f) * 4f - reachElbow);
            SetBone("lower_arm.R", Mathf.Sin(t * 2.5f + 4f) * 6f * amp - flail * 0.6f,
                0f, Mathf.Sin(t * 2.0f + 1.2f) * 5f + reachElbow);

            SetBone("sleeve_L_1", Mathf.Sin(t * 2.6f + 0.4f) * 9f * fierce, 0f, 0f);
            SetBone("sleeve_L_2", Mathf.Sin(t * 3.1f + 1.2f) * 12f * fierce, 0f, 0f);
            SetBone("sleeve_R_1", Mathf.Sin(t * 2.6f + 3.4f) * 9f * fierce, 0f, 0f);
            SetBone("sleeve_R_2", Mathf.Sin(t * 3.1f + 4.2f) * 12f * fierce, 0f, 0f);

            SetBone("skirt_main_1", Mathf.Sin(t * 1.4f) * 3f, 0f, Mathf.Sin(t * 1.2f) * 3f);
            SetBone("skirt_main_2", Mathf.Sin(t * 1.7f + 0.9f) * 4f, 0f, Mathf.Sin(t * 1.4f + 1f) * 4f);

            SetBone("eye.L", Mathf.Sin(t * 5.3f) * 2.4f, Mathf.Sin(t * 3.9f + 1f) * 4f, 0f);
            SetBone("eye.R", Mathf.Sin(t * 5.1f + 2f) * 2.4f, Mathf.Sin(t * 4.1f) * 4f, 0f);

            // ⑤ 原先完全未驱动的腿脚/手腕：转场做悬浮轻摆，溃散时跟着失力。
            SetBone("upper_leg.L", legSw, 0f, 0f);
            SetBone("upper_leg.R", -legSw * 0.8f, 0f, 0f);
            SetBone("lower_leg.L", -Mathf.Abs(legSw) * 0.5f, 0f, 0f);
            SetBone("lower_leg.R", Mathf.Abs(legSw) * 0.4f, 0f, 0f);
            SetBone("foot.L", -legSw * 0.3f, 0f, col * 0.25f);
            SetBone("foot.R", legSw * 0.3f, 0f, -col * 0.25f);
            SetBone("toes.L", legSw * 0.2f, 0f, 0f);
            SetBone("toes.R", -legSw * 0.2f, 0f, 0f);
            SetBone("hand.L", 0f, 0f, -col * 0.3f);
            SetBone("hand.R", 0f, 0f, col * 0.3f);

            // 贴脸时身体前倾，把脸压到玩家眼前。
            if (spiritRoot != null && spiritLean > 0.001f)
            {
                var leanAngle = spiritLean * 8f;
                spiritRoot.rotation = FacingCamera(Quaternion.identity) * Quaternion.Euler(-leanAngle, 0f, 0f);
            }
        }

        /// <summary>贴脸抬手权重：相机越近抬得越少，避免手被近裁剪面削掉半只。</summary>
        private float GazeReachTarget()
        {
            if (spiritRoot == null || confrontCamera == null) return GazeReachWeight;
            var dist = Vector3.Distance(confrontCamera.transform.position, spiritRoot.position);
            var k = Mathf.InverseLerp(ReachNearDist, ReachFarDist, dist);
            return GazeReachWeight * Mathf.Lerp(ReachMinWeight, 1f, k);
        }

        /// <summary>姿态层关闭 / 求解失败时的完整旧版行为，作为安全回退。</summary>
        private void AnimateSpiritLegacy(float dt)
        {
            if (!worldReady || bones.Count == 0) return;
            var t = Time.unscaledTime;
            var fierce = 1f + repelDone * 0.35f;

            // 回退开场阶段：极轻微（它必须「一动不动」），只留发丝和呼吸。
            var amp = (stage == Stage.OpeningScare && OpeningScareEnabled == 0) ? 0.18f : 1f;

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

        /// <summary>
        /// rest（FBX 绑定姿态）× base（垂手/前伸等基础姿态）× delta（每帧微摆）。
        /// base 由姿态层写入；未配置的骨骼自动退化为 identity，与旧版行为完全一致。
        /// 双写 bones / bonesOpen，保证切张嘴版时姿态不弹回 A-pose。
        /// </summary>
        private void SetBone(string name, float rx, float ry, float rz)
        {
            var delta = Quaternion.Euler(rx, ry, rz);
            Transform bone; Quaternion rest; Quaternion b;
            if (bones.TryGetValue(name, out bone) && boneRest.TryGetValue(name, out rest))
            {
                if (!basePose.TryGetValue(name, out b)) b = Quaternion.identity;
                bone.localRotation = rest * b * delta;
            }
            Transform bone2; Quaternion rest2; Quaternion b2;
            if (bonesOpen.TryGetValue(name, out bone2) && boneRestOpen.TryGetValue(name, out rest2))
            {
                if (!basePoseOpen.TryGetValue(name, out b2)) b2 = Quaternion.identity;
                bone2.localRotation = rest2 * b2 * delta;
            }
        }

        /// <summary>只写基础姿态（手指等无需每帧微摆的骨骼），同样双写两版。</summary>
        private void SetBaseBone(string name, float rx, float ry, float rz)
        {
            var q = Quaternion.Euler(rx, ry, rz);
            basePose[name] = q;
            basePoseOpen[name] = q;
            Transform bone; Quaternion rest;
            if (bones.TryGetValue(name, out bone) && boneRest.TryGetValue(name, out rest))
                bone.localRotation = rest * q;
            Transform bone2; Quaternion rest2;
            if (bonesOpen.TryGetValue(name, out bone2) && boneRestOpen.TryGetValue(name, out rest2))
                bone2.localRotation = rest2 * q;
        }

        /// <summary>
        /// 求解「垂手」与「贴脸前伸」两组上臂姿态。
        ///
        /// 为什么不写死 ±70°：FBX 是 Generic Rig，绑定姿态可能是 T/A-pose，
        /// 每根骨骼的局部轴也各不相同，硬编码欧拉角很容易把手臂拧到背后。
        /// 这里改用骨架几何定义目标方向 —— 髋→头是「上」、左肩→右肩是「右」，
        /// 上叉乘得「前」—— 再反算成该骨骼局部空间的 delta 四元数。
        /// 所有方向都在 spiritRoot 局部空间表达，因此纸灵整体转身面向相机时结果依然成立。
        /// </summary>
        private void RebuildPoseBases()
        {
            basePose.Clear();
            basePoseOpen.Clear();
            poseSolved = false;
            if (PoseEnabled == 0 || !worldReady || bones.Count == 0 || spiritRoot == null) return;

            // ① 在 spiritRoot 局部空间里建立骨架的三个基准方向。
            var invRoot = Quaternion.Inverse(spiritRoot.rotation);
            Vector3 hip, top, sl, sr;
            if (!TryBoneWorld(bones, "hips", out hip)) { Debug.LogWarning("[Ghost3D] 姿态层：缺少 hips 骨骼，跳过。"); return; }
            if (!TryBoneWorld(bones, "head", out top) &&
                !TryBoneWorld(bones, "neck", out top) &&
                !TryBoneWorld(bones, "chest", out top)) { Debug.LogWarning("[Ghost3D] 姿态层：缺少头/颈骨骼，跳过。"); return; }
            if (!TryBoneWorld(bones, "shoulder.L", out sl) ||
                !TryBoneWorld(bones, "shoulder.R", out sr)) { Debug.LogWarning("[Ghost3D] 姿态层：缺少肩骨骼，跳过。"); return; }

            var upVec = invRoot * (top - hip);
            var rightVec = invRoot * (sr - sl);
            if (upVec.sqrMagnitude < 1e-8f || rightVec.sqrMagnitude < 1e-8f) return;
            upVec.Normalize();
            rightVec.Normalize();
            var downVec = -upVec;
            // right × up = +Z，与 FacingCamera 的约定一致（模型 +Z 是正脸）。
            // 实测骨架：right=+X、up=+Y，故这里必须是 Cross(right, up)；
            // 写成 Cross(up, right) 会得到 -Z，贴脸时手会往身后伸。
            var fwdVec = Vector3.Cross(rightVec, upVec) * ReachForwardSign;
            if (fwdVec.sqrMagnitude < 1e-8f) return;
            fwdVec.Normalize();

            // ② 四个目标方向：垂手（下 + 僵硬微张）与前伸（斜前下 + 略外张）。
            var s = Mathf.Sin(ArmSpreadDeg * Mathf.Deg2Rad);
            var c = Mathf.Cos(ArmSpreadDeg * Mathf.Deg2Rad);
            var dropL = (downVec * c - rightVec * s).normalized;
            var dropR = (downVec * c + rightVec * s).normalized;
            var reachL = (fwdVec * 0.88f + downVec * 0.28f - rightVec * 0.22f).normalized;
            var reachR = (fwdVec * 0.88f + downVec * 0.28f + rightVec * 0.22f).normalized;

            armClosed = new ArmPose
            {
                dropL = SolveArmDelta(bones, boneRest, "upper_arm.L", "lower_arm.L", dropL),
                dropR = SolveArmDelta(bones, boneRest, "upper_arm.R", "lower_arm.R", dropR),
                reachL = SolveArmDelta(bones, boneRest, "upper_arm.L", "lower_arm.L", reachL),
                reachR = SolveArmDelta(bones, boneRest, "upper_arm.R", "lower_arm.R", reachR)
            };
            armOpen = new ArmPose
            {
                dropL = SolveArmDelta(bonesOpen, boneRestOpen, "upper_arm.L", "lower_arm.L", dropL),
                dropR = SolveArmDelta(bonesOpen, boneRestOpen, "upper_arm.R", "lower_arm.R", dropR),
                reachL = SolveArmDelta(bonesOpen, boneRestOpen, "upper_arm.L", "lower_arm.L", reachL),
                reachR = SolveArmDelta(bonesOpen, boneRestOpen, "upper_arm.R", "lower_arm.R", reachR)
            };

            basePose["upper_arm.L"] = armClosed.dropL;
            basePose["upper_arm.R"] = armClosed.dropR;
            basePoseOpen["upper_arm.L"] = armOpen.dropL;
            basePoseOpen["upper_arm.R"] = armOpen.dropR;

            // ③ 静态小姿态：肩内收、肘微屈、手指轻握。
            //    放在求解成功之后写，失败时字典保持全空 → AnimateSpirit 完整回退旧版。
            SetBaseBone("shoulder.L", 0f, 0f, -ShoulderTuckDeg);
            SetBaseBone("shoulder.R", 0f, 0f, ShoulderTuckDeg);
            SetBaseBone("lower_arm.L", 0f, 0f, -ElbowBendDeg);
            SetBaseBone("lower_arm.R", 0f, 0f, ElbowBendDeg);
            for (var i = 0; i < FingerBoneNames.Length; i++)
            {
                // 顺序为 fingers × (proximal/intermediate/distal) × (L/R)，
                // 逐节加重再收一点，形成「半握」而不是鸡爪。
                var joint = (i % 6) / 3;
                var w = joint == 0 ? 1f : (joint == 1 ? 1.3f : 0.9f);
                SetBaseBone(FingerBoneNames[i], FingerCurlDeg * w, 0f, 0f);
            }

            poseSolved = true;
            Debug.Log("[Ghost3D] 姿态层已求解：垂手微张 " + ArmSpreadDeg.ToString("F1") +
                      "°，肩内收 " + ShoulderTuckDeg.ToString("F1") +
                      "°，肘屈 " + ElbowBendDeg.ToString("F1") + "°（双形态同步）。");
        }

        private static bool TryBoneWorld(Dictionary<string, Transform> map, string name, out Vector3 pos)
        {
            Transform t;
            if (map.TryGetValue(name, out t) && t != null) { pos = t.position; return true; }
            pos = Vector3.zero;
            return false;
        }

        /// <summary>
        /// 求「让上臂指向 targetRootLocal」所需的局部 delta。
        /// 推导：肘方向(world) = P · (rest · delta) · d  （P=父世界旋转，d=肘在上臂局部空间的方向）
        /// 令其等于 targetWorld，则 delta = FromToRotation(d, rest⁻¹ · P⁻¹ · targetWorld)。
        /// </summary>
        private Quaternion SolveArmDelta(Dictionary<string, Transform> map,
                                         Dictionary<string, Quaternion> restMap,
                                         string upperName, string lowerName,
                                         Vector3 targetRootLocal)
        {
            Transform upper, lower;
            Quaternion rest;
            if (!map.TryGetValue(upperName, out upper) || upper == null ||
                !map.TryGetValue(lowerName, out lower) || lower == null ||
                !restMap.TryGetValue(upperName, out rest))
                return Quaternion.identity;

            var parent = upper.parent;
            var P = parent != null ? parent.rotation : Quaternion.identity;
            var restWorld = P * rest;

            // 临时把上臂放回绑定姿态，量出「肩→肘」在该骨骼局部空间的真实方向。
            // 同帧内立刻还原，不影响渲染。
            var saved = upper.localRotation;
            upper.localRotation = rest;
            var elbowWorld = lower.position - upper.position;
            upper.localRotation = saved;

            var d = Quaternion.Inverse(restWorld) * elbowWorld;
            if (d.sqrMagnitude < 1e-8f) return Quaternion.identity;
            d.Normalize();

            var targetWorld = spiritRoot != null
                ? spiritRoot.rotation * targetRootLocal.normalized
                : targetRootLocal.normalized;
            var want = Quaternion.Inverse(rest) * (Quaternion.Inverse(P) * targetWorld);
            return Quaternion.FromToRotation(d, want);
        }

        // ── 血盆大口 ─────────────────────────────────────────────────────────
        private void AnimateMaw(float dt)
        {
            if (!worldReady) return;

            switch (stage)
            {
                case Stage.OpeningScare:
                case Stage.Blackout:
                    // 遭遇即突脸：开场第一帧就是血盆大口，变黑期间保持，
                    // 避免黑幕半透明时看到嘴突然合上。
                    mawOpenTarget = OpeningScareEnabled == 0 ? 0f : 58f;
                    break;
                case Stage.Rush:
                case Stage.Gaze:
                    // 冲刺途中张口（配合冲刺咆哮），贴脸后保持张口。
                    // 背面形态删掉后不再有 40°/52° 两套幅度。
                    mawOpenTarget = 52f;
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
            // 显隐与形态是两个正交的开关：隐藏阶段即便切形态也不会把纸灵露出来。
            ApplySpiritVisibility();
            if (changed && open && spiritVisible && stage != Stage.Restore)
                HorrorSfxDirector.PlayGhostRoar();
        }

        /// <summary>④ 隐藏阶段的总闸：一次性收掉闭嘴版 / 张嘴版 / 喉球与三支点光。</summary>
        private void SetSpiritVisible(bool visible)
        {
            spiritVisible = visible;
            ApplySpiritVisibility();
            // 关灯而不是把强度写 0：恢复时原强度（含 Darken 渐亮、热调参结果）原样回来。
            if (faceLight != null) faceLight.enabled = visible;
            if (rimLight != null) rimLight.enabled = visible;
            if (mawLight != null) mawLight.enabled = visible;
        }

        private void ApplySpiritVisibility()
        {
            if (spirit != null) spirit.SetActive(spiritVisible && !mouthOpenShown);
            if (spiritOpen != null) spiritOpen.SetActive(spiritVisible && mouthOpenShown);
            if (throat != null) throat.gameObject.SetActive(spiritVisible && mouthOpenShown);
        }

        // ── HUD ──────────────────────────────────────────────────────────────
        private void UpdateGazeHud(bool lookingSpirit, bool lookingCandle)
        {
            // 走神可视警告：以前「不看纸灵会被袭击」只在代码里默默累计 12 秒，
            // 玩家完全看不出机制还在，直到突然被踢出对峙。这里在走神 2 秒后
            // 把顶部提示换成红色倒数，让机制与失败原因都看得见。
            UpdateDistractionHint(lookingSpirit || lookingCandle);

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

        private void UpdateDistractionHint(bool focused)
        {
            if (lookHint == null || stage != Stage.Gaze)
            {
                if (distractionHintShown)
                {
                    distractionHintShown = false;
                    lastGyroHintState = -1;
                    RefreshLookHint();
                }
                return;
            }

            if (focused || distractionTime < 2f)
            {
                if (distractionHintShown)
                {
                    distractionHintShown = false;
                    lastGyroHintState = -1;
                    RefreshLookHint();
                    lookHint.color = new Color(0.88f, 0.84f, 0.76f, 0.92f);
                }
                return;
            }

            distractionHintShown = true;
            var remain = Mathf.Max(0f, DistractionLimit - distractionTime);
            var text = "视线离开纸灵 · 盯回去！还有 " + remain.ToString("F1") + " s 就会被袭击";
            if (lookHint.text != text) lookHint.text = text;
            lookHint.color = new Color(1f, 0.32f, 0.28f, 1f);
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
            SetLayerRecursive(spirit.transform, SpiritLitLayer);
            spirit.transform.localPosition = Vector3.zero;
            spirit.transform.localRotation = Quaternion.identity;
            spirit.transform.localScale = Vector3.one;
            CacheBones(spirit.transform);
            ApplyMaterials(spirit.transform);

            if (prefabOpen != prefabClosed)
            {
                spiritOpen = Instantiate(prefabOpen, modelPivot);
                spiritOpen.name = "PaperSpirit3D_Open";
                SetLayerRecursive(spiritOpen.transform, SpiritLitLayer);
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

            // 骨架已就位（且已完成 AutoFrame），此时求解垂手/前伸姿态最稳。
            RebuildPoseBases();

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
            SetLayerRecursive(go.transform, SpiritLitLayer);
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

        private static Shader FindUnlitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s != null) return s;
            s = Shader.Find("Unlit/Color");
            if (s != null) return s;
            return Shader.Find("Sprites/Default");
        }

        /// <summary>不受光材质：环境只保留固定暗色，任何灯都打不出光斑。</summary>
        private static Material MakeUnlitMat(Shader shader, Color tint)
        {
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            return mat;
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
            keyLight.cullingMask = 1 << SpiritLitLayer;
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
            rimLight.cullingMask = 1 << SpiritLitLayer;

            var faceGo = new GameObject("ConfrontFaceLight");
            faceGo.transform.SetParent(worldRoot.transform, false);
            faceLight = faceGo.AddComponent<Light>();
            faceLight.type = LightType.Point;
            faceLight.color = new Color(1f, 0.72f, 0.52f);  // 暖得像烛光/血光
            faceLight.intensity = FaceLightIntensity;
            faceLight.range = 5.5f;
            faceLight.shadows = LightShadows.None;
            faceLight.cullingMask = 1 << SpiritLitLayer;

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
            mawLight.cullingMask = 1 << SpiritLitLayer;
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

        /// <summary>
        /// 极暗地面 + 后墙：给黑空间纵深感。
        /// 这里必须用**不受光**材质：以前用 URP Lit，脸光/轮廓光/烛光（cullingMask 含本层）
        /// 会在地面和后墙上打出一团跟着视角移动的圆形光斑，雪花一起来就特别明显。
        /// 现在四点布光只照 SpiritLitLayer 的纸灵模型，环境完全不吃光。
        /// </summary>
        private void BuildVoidRoom()
        {
            var unlit = FindUnlitShader();
            if (unlit == null) return;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ConfrontFloor";
            floorGo = floor;
            floor.transform.SetParent(worldRoot.transform, false);
            floor.transform.position = new Vector3(0f, 0f, -8f);
            floor.transform.localScale = new Vector3(6f, 1f, 6f); // 60m × 60m
            var floorCol = floor.GetComponent<Collider>();
            if (floorCol != null) Destroy(floorCol);
            var floorMat = MakeUnlitMat(unlit, new Color(0.042f, 0.040f, 0.042f));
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
            var wallMat = MakeUnlitMat(unlit, new Color(0.055f, 0.052f, 0.058f));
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

            var vig = fearVignette = postProfile.Add<Vignette>(true);
            vig.intensity.value = 0.46f;
            vig.smoothness.value = 0.42f;
            vig.color.value = new Color(0.02f, 0f, 0.01f);

            var ca = fearColorAdjust = postProfile.Add<ColorAdjustments>(true);
            ca.postExposure.value = -0.28f;
            ca.contrast.value = 20f;
            ca.saturation.value = -34f;
            ca.colorFilter.value = new Color(0.96f, 0.93f, 0.94f);

            var wb = postProfile.Add<WhiteBalance>(true);
            wb.temperature.value = -14f;
            wb.tint.value = 4f;

            var grain = fearGrain = postProfile.Add<FilmGrain>(true);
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
            if (!enable)
            {
                fearSmooth = 0f;
                // 关闭抖动 feature：强度归零使其不入队，不污染 2D 房间画面。
                Shader.SetGlobalFloat(FearTvAmountId, 0f);
                if (fearColorAdjust != null)
                {
                    fearColorAdjust.saturation.value = -34f;
                    fearColorAdjust.contrast.value = 20f;
                    fearColorAdjust.colorFilter.value = new Color(0.96f, 0.93f, 0.94f);
                }
                if (fearGrain != null) fearGrain.intensity.value = 0.34f;
                if (fearVignette != null) fearVignette.intensity.value = 0.46f;
                if (fearTunnelLayer != null)
                {
                    var c = fearTunnelLayer.color;
                    c.a = 0f;
                    fearTunnelLayer.color = c;
                }
                if (staticLayer != null)
                {
                    var c = staticLayer.color;
                    c.a = 0f;
                    staticLayer.color = c;
                }
            }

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
            SetLayerRecursive(spiritFace.transform, SpiritLitLayer);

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
            SetLayerRecursive(part.transform, SpiritLitLayer);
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
        private static Transform CreateCandlePart(PrimitiveType type, string name, Transform parent,
            Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var rend = go.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            SetLayerRecursive(go.transform, ConfrontLayer);
            return go.transform;
        }

        /// <summary>烛光峰值不透明度 50%（渐变纹理自身还带一圈向外衰减）。</summary>
        private const float CandleGlowOpacity = 0.5f;

        /// <summary>
        /// 对峙用驱灵蜡烛（再次优化）：
        ///   - 蜡身改用正式素材 <c>item_candle_lit</c>（从 ItemArtLibrary 取，不复制资源）；
        ///   - 烛光由「纯色平铺圆盘」改成径向颜色渐变光晕，峰值不透明度 50%；
        ///   - 渐变纹理 wrapMode=Clamp、只铺一次，不做 textureScale 平铺。
        /// 玩法仍只看 candleAvailable / 注视累计。素材缺失时回退到旧的程序化蜡烛。
        /// </summary>
        private void BuildCandle()
        {
            candleRoot = new GameObject("RepelCandle");
            candleRoot.transform.SetParent(worldRoot.transform, false);
            candleRoot.SetActive(false);

            var spriteShader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Texture");
            generatedCandleGlow = ProceduralTextures.RadialCandleGlow(128);
            var glowTex = generatedCandleGlow != null ? generatedCandleGlow.texture : null;
            // _Color.a = 0.5：纹理自身的 alpha 衰减叠上来，中心 50%、边缘 0%。
            var glowMat = MakeMat(spriteShader, glowTex, new Color(1f, 1f, 1f, CandleGlowOpacity));

            var root = candleRoot.transform;
            var bodySprite = ResolveCandleBodySprite();
            if (bodySprite != null && bodySprite.texture != null)
            {
                var body = MakeGradientQuad(root, "CandleBody_item_candle_lit",
                    MakeMat(spriteShader, bodySprite.texture, Color.white),
                    new Vector3(0f, 0.48f, 0f), new Vector3(0.78f, 0.94f, 1f), false);
                // 图集裁 UV：与背景板同一套换算，保证素材换版本也不会被拉伸平铺。
                var mat = body.GetComponent<Renderer>() != null
                    ? body.GetComponent<Renderer>().sharedMaterial : null;
                var tex = bodySprite.texture;
                var r = bodySprite.rect;
                if (mat != null && r.width > 0f && r.height > 0f)
                {
                    var scale = new Vector2(r.width / tex.width, r.height / tex.height);
                    var offset = new Vector2(r.x / tex.width, r.y / tex.height);
                    if (mat.HasProperty("_MainTex"))
                    {
                        mat.SetTextureScale("_MainTex", scale);
                        mat.SetTextureOffset("_MainTex", offset);
                    }
                    if (mat.HasProperty("_BaseMap"))
                    {
                        mat.SetTextureScale("_BaseMap", scale);
                        mat.SetTextureOffset("_BaseMap", offset);
                    }
                }
                candleBody = body;
                Debug.Log("[Ghost3D] 蜡烛蜡身已使用 item_candle_lit 素材图。");
            }
            else
            {
                BuildProceduralCandleBody(root);
            }

            // 竖向光晕（在蜡身后一点）+ 地面径向光斑：都是同一张渐变纹理，非平铺。
            candleGlowHalo = MakeGradientQuad(root, "CandleLightGlow", glowMat,
                new Vector3(0f, 0.72f, -0.06f), new Vector3(2.6f, 2.6f, 1f), false);
            candleHalo = MakeGradientQuad(root, "GroundGlow", glowMat,
                new Vector3(0f, 0.012f, 0f), new Vector3(2.2f, 2.2f, 1f), true);

            var lightGo = new GameObject("CandleLight");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.88f, 0f);
            candleLight = lightGo.AddComponent<Light>();
            candleLight.type = LightType.Point;
            candleLight.color = new Color(1f, 0.72f, 0.32f);
            candleLight.intensity = 1.6f;
            candleLight.range = 16f;
            candleLight.cullingMask = ConfrontCameraMask;
        }

        /// <summary>正式素材从运行时的 ItemArtLibrary 取；Resources 里放同名副本时也可兜底。</summary>
        private static Sprite ResolveCandleBodySprite()
        {
            var ui = FindAnyObjectByType<UIManager>();
            if (ui != null && ui.ArtLibrary != null)
            {
                var sprite = ui.ArtLibrary.Find("item_candle_lit");
                if (sprite != null) return sprite;
            }
            return Resources.Load<Sprite>("item_candle_lit");
        }

        /// <summary>单张 Quad：Clamp 渐变纹理只铺一次，绝不使用 textureScale > 1 的平铺。</summary>
        private static Transform MakeGradientQuad(Transform parent, string name, Material mat,
            Vector3 localPos, Vector3 localScale, bool onGround)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (onGround) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var rend = go.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            SetLayerRecursive(go.transform, ConfrontLayer);
            return go.transform;
        }

        /// <summary>素材缺失时的旧程序化蜡身（底座 / 铜托 / 蜡身 / 灯芯 / 双层火焰）。</summary>
        private void BuildProceduralCandleBody(Transform root)
        {
            var lit = FindLitShader();
            var baseMat = MakeLitMat(lit, null, new Color(0.16f, 0.12f, 0.10f), 0.55f, false, 0.02f);
            var brassMat = MakeLitMat(lit, null, new Color(0.42f, 0.29f, 0.13f), 0.70f, false, 0.03f);
            var waxMat = MakeLitMat(lit, null, new Color(0.96f, 0.90f, 0.76f), 0.28f, false, 0.06f);
            var wickMat = MakeLitMat(lit, null, new Color(0.08f, 0.05f, 0.04f), 0.10f, false, 0f);

            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var flameMat = MakeMat(unlit, null, new Color(1f, 0.62f, 0.20f));
            if (flameMat.HasProperty("_EmissionColor"))
            {
                flameMat.EnableKeyword("_EMISSION");
                flameMat.SetColor("_EmissionColor", new Color(1f, 0.58f, 0.18f) * 5f);
            }
            var coreMat = MakeMat(unlit, null, new Color(1f, 0.97f, 0.78f));
            if (coreMat.HasProperty("_EmissionColor"))
            {
                coreMat.EnableKeyword("_EMISSION");
                coreMat.SetColor("_EmissionColor", new Color(1f, 0.94f, 0.70f) * 7f);
            }

            CreateCandlePart(PrimitiveType.Cylinder, "BasePlate", root,
                new Vector3(0f, 0.025f, 0f), new Vector3(0.38f, 0.025f, 0.38f), baseMat);
            CreateCandlePart(PrimitiveType.Cylinder, "BrassStem", root,
                new Vector3(0f, 0.10f, 0f), new Vector3(0.22f, 0.05f, 0.22f), brassMat);
            CreateCandlePart(PrimitiveType.Cylinder, "Wax", root,
                new Vector3(0f, 0.35f, 0f), new Vector3(0.16f, 0.24f, 0.16f), waxMat);
            CreateCandlePart(PrimitiveType.Cylinder, "WaxTop", root,
                new Vector3(0f, 0.60f, 0f), new Vector3(0.13f, 0.02f, 0.13f), waxMat);
            CreateCandlePart(PrimitiveType.Cylinder, "Wick", root,
                new Vector3(0f, 0.655f, 0f), new Vector3(0.02f, 0.035f, 0.02f), wickMat);
            candleFlame = CreateCandlePart(PrimitiveType.Sphere, "Flame", root,
                new Vector3(0f, 0.78f, 0f), new Vector3(0.12f, 0.20f, 0.12f), flameMat);
            candleFlameCore = CreateCandlePart(PrimitiveType.Sphere, "FlameCore", candleFlame,
                new Vector3(0f, -0.12f, 0f), new Vector3(0.45f, 0.55f, 0.45f), coreMat);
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
            hostCamera.cullingMask = ConfrontCameraMask;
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

            // 高压时和 2D 房间同一套「血色隧道」，只是挂在对峙自己的 Canvas 上。
            generatedFearTunnel = ProceduralTextures.RadialFearVignette(128, 0.32f, 1.7f);
            fearTunnelLayer = MakeUI<Image>(go.transform, "FearTunnel");
            Stretch(fearTunnelLayer.rectTransform);
            fearTunnelLayer.sprite = generatedFearTunnel;
            fearTunnelLayer.color = new Color(1f, 1f, 1f, 0f);
            fearTunnelLayer.raycastTarget = false;
            fearTunnelLayer.transform.SetSiblingIndex(1);

            // 黑白电视雪花：RawImage 滚动 UV 就有「活」的噪点，不像静态贴图那样死板。
            staticLayer = MakeUI<RawImage>(go.transform, "TVStatic");
            Stretch(staticLayer.rectTransform);
            staticLayer.texture = Resources.Load<Texture2D>("TVNoise_Overlay");
            staticLayer.color = new Color(1f, 1f, 1f, 0f);
            staticLayer.raycastTarget = false;
            staticLayer.transform.SetSiblingIndex(2);
            if (staticLayer.texture == null)
            {
                Debug.LogWarning("[PaperCoffin] 找不到 Resources/TVNoise_Overlay，对峙雪花层降级为不显示。");
            }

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
            ProceduralTextures.DestroySprite(generatedFearTunnel);
            generatedFearTunnel = null;
            ProceduralTextures.DestroySprite(generatedCandleGlow);
            generatedCandleGlow = null;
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
            fearTunnelLayer = null;
            staticLayer = null;
            fearColorAdjust = null;
            fearGrain = null;
            fearVignette = null;
            reticle = null;
            lookHint = null;
            chargePips = null;
            progressFill = null;
            flashVeil = null;
            candleRoot = null;
            candleBody = null;
            candleGlowHalo = null;
            candleFlame = null;
            candleFlameCore = null;
            candleHalo = null;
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
            basePose.Clear();
            basePoseOpen.Clear();
            poseSolved = false;
            poseReach = poseLeg = poseFlail = poseCollapse = landRecoil = 0f;
            poseAmp = 1f;
        }
    }
}
