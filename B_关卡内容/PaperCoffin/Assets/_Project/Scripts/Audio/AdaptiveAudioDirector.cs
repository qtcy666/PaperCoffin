using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Audio
{
    /// <summary>
    /// 自适应音频层：压力驱动的 BGM 低通 / 音量 / 音高 + 程序心跳 + 对峙换曲。
    ///
    /// 设计取舍：
    /// ① 参数映射全部在 <see cref="AdaptiveAudioMath"/>（纯函数），本组件只负责「采样 → 施加」；
    /// ② 用 <c>unscaledDeltaTime</c>：暂停（timeScale=0）时音频参数冻结但不跳变；
    /// ③ 模态面板（背包/阅读/机关盒）打开时压力目标 × 0.6 降权——不静音（信息还在），只是退半步；
    /// ④ 对峙（<see cref="GameEvents.StandoffStarted"/>）切换到 Dread 曲，结束后切回；
    /// ⑤ BGM/心跳都是自己的子对象，不依赖场景里任何已有 AudioSource，构建器只需注入引用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AdaptiveAudioDirector : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [SerializeField]
        private UIManager uiManager;

        [Header("曲目")]
        [SerializeField]
        private AudioClip bgmClipMain;

        [SerializeField]
        private AudioClip bgmClipDread;

        [Header("参数")]
        [Tooltip("压力为 0 时的 BGM 音量")]
        [SerializeField]
        private float baseVolume = 0.55f;

        [Tooltip("模态面板打开时压力目标的保留比例")]
        [SerializeField]
        private float modalDamp = 0.6f;

        private AudioSource bgm;
        private AudioLowPassFilter lowpass;
        private AudioSource heart;
        private float intensity;
        private float heartTimer;
        /// <summary>外部临时压低因子（突然寂静时由 HorrorSfxDirector 设 0，让 BGM 也一起掉下去）。</summary>
        public float ExtraDuck { get; set; } = 1f;

        private bool dread;

        /// <summary>当前平滑后的强度（0~1，测试与 HUD 用）。</summary>
        public float Intensity
        {
            get { return intensity; }
        }

        /// <summary>是否处于对峙（Dread）曲目。</summary>
        public bool DreadTrack
        {
            get { return dread; }
        }

        /// <summary>BGM 源（测试与后续混音用）。</summary>
        public AudioSource BgmSource
        {
            get { return bgm; }
        }

        private void Awake()
        {
            var bgmGo = new GameObject("BGM");
            bgmGo.transform.SetParent(transform, false);
            bgm = bgmGo.AddComponent<AudioSource>();
            bgm.playOnAwake = false;
            bgm.loop = true;
            bgm.volume = baseVolume;
            bgm.clip = bgmClipMain != null ? bgmClipMain : bgmClipDread;

            lowpass = bgmGo.AddComponent<AudioLowPassFilter>();
            lowpass.cutoffFrequency = AdaptiveAudioMath.CutoffOpen;
            lowpass.lowpassResonanceQ = 1f;

            var heartGo = new GameObject("Heartbeat");
            heartGo.transform.SetParent(transform, false);
            heart = heartGo.AddComponent<AudioSource>();
            heart.clip = MakeThump();
            heart.playOnAwake = false;
            heart.loop = false;
            heart.volume = 0f;
        }

        private void OnEnable()
        {
            GameEvents.StandoffStarted += HandleStandoffStarted;
            GameEvents.StandoffEnded += HandleStandoffEnded;

            if (bgm != null && bgm.clip != null)
            {
                bgm.Play();
            }
        }

        private void OnDisable()
        {
            GameEvents.StandoffStarted -= HandleStandoffStarted;
            GameEvents.StandoffEnded -= HandleStandoffEnded;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            var target = stressDirector != null ? stressDirector.Stress01 : 0f;
            if (uiManager != null && uiManager.IsModalOpen)
            {
                target *= modalDamp;
            }

            intensity = AdaptiveAudioMath.SmoothIntensity(intensity, target, dt);

            if (lowpass != null)
            {
                lowpass.cutoffFrequency = AdaptiveAudioMath.ComputeCutoff(intensity);
            }

            if (bgm != null)
            {
                bgm.volume = baseVolume * AdaptiveAudioMath.ComputeVolumeScale(intensity) * ExtraDuck;
                bgm.pitch = AdaptiveAudioMath.ComputePitch(intensity);
            }

            if (heart == null)
            {
                return;
            }

            var beat = AdaptiveAudioMath.ComputeHeartbeat(intensity);
            if (!beat.active)
            {
                heartTimer = 0f;
                return;
            }

            heartTimer -= dt;
            if (heartTimer > 0f)
            {
                return;
            }

            heart.volume = beat.volume;
            heart.pitch = beat.pitch;
            heart.Play();
            heartTimer = beat.interval;
        }

        /// <summary>强制回落到零压力表现（读档/重开时调用，避免继承上一局的闷响）。</summary>
        public void Reset()
        {
            intensity = 0f;
            heartTimer = 0f;
            dread = false;
            ExtraDuck = 1f;
            SwitchTrack(bgmClipMain);

            if (lowpass != null)
            {
                lowpass.cutoffFrequency = AdaptiveAudioMath.CutoffOpen;
            }

            if (bgm != null)
            {
                bgm.volume = baseVolume;
                bgm.pitch = 1f;
            }
        }

        private void HandleStandoffStarted()
        {
            dread = true;
            SwitchTrack(bgmClipDread);
        }

        private void HandleStandoffEnded()
        {
            dread = false;
            SwitchTrack(bgmClipMain);
        }

        private void SwitchTrack(AudioClip clip)
        {
            if (bgm == null || clip == null || bgm.clip == clip)
            {
                return;
            }

            bgm.clip = clip;
            bgm.Play();
        }

        /// <summary>
        /// 程序生成的双拍心跳（44100Hz 单声道 0.22s）：55Hz 主体 + 92Hz 泛音，
        /// 指数衰减包络。不依赖任何音频素材，包体零成本。
        /// </summary>
        private static AudioClip MakeThump()
        {
            const int Rate = 44100;
            const float Duration = 0.22f;
            var n = Mathf.RoundToInt(Rate * Duration);
            var data = new float[n];
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)Rate;
                var env = Mathf.Exp(-t * 26f);
                var a = Mathf.Sin(2f * Mathf.PI * 55f * t);
                var b = Mathf.Sin(2f * Mathf.PI * 92f * t) * Mathf.Exp(-t * 9f) * 0.45f;
                data[i] = (a + b) * env * 0.9f;
            }

            var clip = AudioClip.Create("HeartThump", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
