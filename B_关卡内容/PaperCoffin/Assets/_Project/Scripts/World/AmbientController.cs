using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// T4.10｜场景氛围。把压力映射成看得见的画面反应，并在强度跨档时上报「环境变化」。
    ///
    /// 权威口径只有两种环境反应：暗角 0.2 → 0.5、雾 0.01 → 0.08；
    /// 另外加两处定点反应：天井「天空转血红」、其余房间「红烛闪烁」。
    ///
    /// 实现方式（对计划的偏离，已记入文档）：**用 uGUI 全屏叠加层，不接 URP Volume**。
    /// 骨架期引入后处理 profile 会把 <c>Unity.RenderPipelines.*</c> 程序集拖进依赖图，
    /// 而这里要的只是「一层可以插值的颜色」——叠加层零资产、零管线依赖，还能被 PlayMode 测试直接读到。
    /// 将来换 URP Volume 只改本文件内部，对外契约（压力 → 画面强度）不变。
    ///
    /// 三条硬约束：
    /// ① 一切过渡 <c>Mathf.Lerp</c>／<c>SmoothDamp</c>，禁止单帧跳变；
    /// ② **雾不闪烁**——雾层只做强度插值，不做任何振荡；
    ///    「红烛闪烁」只落在烛光层，且用 <c>PerlinNoise</c> 连续取样，不用逐帧随机数；
    /// ③ 叠加层一律 <c>raycastTarget = false</c>，绝不抢点击。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbientController : MonoBehaviour
    {
        [Header("注入")]
        [SerializeField]
        private StressDirector stressDirector;

        [Tooltip("用于读取当前区域的 alertMode")]
        [SerializeField]
        private GameStateManager stateManager;

        [Tooltip("环境变化次数上报给它。留空则只做画面、不计数")]
        [SerializeField]
        private SessionRecorder sessionRecorder;

        [Header("叠加层（由后到前：雾 → 暗角 → 血天 → 烛光）")]
        [Tooltip("径向暗角。sprite 留空则运行时生成")]
        [SerializeField]
        private Image vignetteLayer;

        [Tooltip("扁平雾层。**不做任何振荡**")]
        [SerializeField]
        private Image fogLayer;

        [Tooltip("天井的血红天色。只在 SkyBlood 区域显示")]
        [SerializeField]
        private Image skyLayer;

        [Tooltip("红烛暖光。只在 CandleLow 区域显示")]
        [SerializeField]
        private Image candleLayer;

        [Tooltip("径向血色隧道层。sprite 留空则运行时生成；中心透明、边缘渗血变黑")]
        [SerializeField]
        private Image fearTunnelLayer;

        [Header("压力 → 暗角")]
        [SerializeField]
        private float vignetteCalmAlpha = 0.2f;

        [SerializeField]
        private float vignettePanicAlpha = 0.5f;

        [Header("压力 → 雾（禁止闪烁）")]
        [Tooltip("冷静时必须是 0：这层是冷灰，压在插画的黑色门洞上会把它抬成灰，恐怖片最忌讳")]
        [SerializeField]
        private float fogCalmAlpha = 0f;

        [SerializeField]
        private float fogPanicAlpha = 0.08f;

        [SerializeField]
        private Color fogColor = new Color(0.55f, 0.56f, 0.60f, 1f);

        [Header("天井血天")]
        [Tooltip("低于此压力不显示血天叠加；与血红天井插画的切换阈值一致")]
        [SerializeField]
        private float skyOnset = 0.7f;

        [SerializeField]
        private float skyMaxAlpha = 0.3f;

        [Tooltip("血天缓慢脉动的周期（秒）")]
        [SerializeField]
        private float skyPulsePeriod = 7f;

        [SerializeField]
        private Color skyColor = new Color(0.45f, 0.05f, 0.05f, 1f);

        [Header("红烛")]
        [Tooltip("烛光峰值不透明度 50%。叠层用的是径向渐变光晕，不是全屏纯色平铺，" +
                 "所以 0.5 只作用在光晕中心，边缘自然衰减到 0")]
        [SerializeField]
        private float candleMaxAlpha = 0.5f;

        [Tooltip("压力低于此值时红烛完全不出。冷静状态必须严格为零，" +
                 "否则这层橙红会像滤镜一样糊在插画的暗部上")]
        [SerializeField]
        private float candleOnset = 0.25f;

        [Tooltip("烛火明暗变化一个来回的秒数量级")]
        [SerializeField]
        private float candleFlickerPeriod = 4f;

        [Tooltip("高恐惧时把暖色烛光染成血色的比例。只改颜色不改 alpha 契约，" +
                 "避免「该发红的画面被一团烛火光亮顶掉」")]
        [SerializeField, Range(0f, 1f)]
        private float candleFearSuppression = 1f;

        // 颜色不再写死在这里：RadialCandleGlow 纹理自带「暖白 → 琥珀 → 暗红」渐变，
        // 叠层 color 固定白色，只让 alpha 控制强度，才不会把渐变压成一坨平色。

        [Header("恐惧隧道（高压时视野收窄、边缘渗血发黑）")]
        [Tooltip("低于此压力完全不出；与压力条 70% 口径一致")]
        [SerializeField]
        private float fearTunnelOnset = 0.7f;

        [Tooltip("压力满格时血色隧道的最大不透明度")]
        [SerializeField]
        private float fearTunnelMaxAlpha = 0.82f;

        [Tooltip("心跳脉动一个来回的秒数。用连续 sin，不用逐帧随机数")]
        [SerializeField]
        private float fearPulsePeriod = 1.05f;

        [Tooltip("心跳脉动幅度（相对强度）。只收缩不闪烁")]
        [SerializeField, Range(0f, 0.4f)]
        private float fearPulseDepth = 0.14f;

        [Header("时序")]
        [Tooltip("压力强度收敛时间。要明显快于氛围的观感延迟（验收要求 <500ms）")]
        [SerializeField]
        private float smoothTime = 0.35f;

        private float intensity;
        private float velocity;
        private float clock;
        private int lastBand = -1;
        private AlertMode lastAlert = AlertMode.None;
        private bool initialised;
        private int ambientChanges;

        private Sprite generatedVignette;
        private Sprite generatedFog;
        private Sprite generatedSky;
        private Sprite generatedCandle;
        private Sprite generatedFearTunnel;

        /// <summary>当前用于画面的压力强度（0-1，已平滑）。</summary>
        public float Intensity
        {
            get { return intensity; }
        }

        /// <summary>当前区域的氛围模式。</summary>
        public AlertMode CurrentAlert
        {
            get { return lastAlert; }
        }

        /// <summary>本场景内已上报的环境变化次数。</summary>
        public int AmbientChanges
        {
            get { return ambientChanges; }
        }

        private void Awake()
        {
            if (stressDirector == null)
            {
                Debug.LogError("[PaperCoffin] AmbientController 未注入 StressDirector，氛围反应关闭。", this);
                enabled = false;
                return;
            }

            PrepareLayer(vignetteLayer, ref generatedVignette, ProceduralTextures.RadialVignette(128, 0.45f, 1.8f), Color.black);
            PrepareLayer(fogLayer, ref generatedFog, ProceduralTextures.Solid(), fogColor);
            PrepareLayer(skyLayer, ref generatedSky, ProceduralTextures.Solid(), skyColor);
            PrepareLayer(candleLayer, ref generatedCandle, ProceduralTextures.RadialCandleGlow(128), Color.white);
            PrepareLayer(fearTunnelLayer, ref generatedFearTunnel, ProceduralTextures.RadialFearVignette(128, 0.32f, 1.7f), Color.white);

            // 起步就对齐当前压力，避免开局第一帧从 0 猛涨上去。
            intensity = Mathf.Clamp01(stressDirector.Stress01);
            ApplyLayers(ResolveAlertMode(), intensity);
        }

        private void OnDestroy()
        {
            ProceduralTextures.DestroySprite(generatedVignette);
            ProceduralTextures.DestroySprite(generatedFog);
            ProceduralTextures.DestroySprite(generatedSky);
            ProceduralTextures.DestroySprite(generatedCandle);
            ProceduralTextures.DestroySprite(generatedFearTunnel);
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            clock += dt;

            var target = Mathf.Clamp01(stressDirector.Stress01);
            intensity = Mathf.SmoothDamp(intensity, target, ref velocity, Mathf.Max(0.01f, smoothTime), Mathf.Infinity, dt);

            var alert = ResolveAlertMode();
            TrackChanges(intensity, alert);
            ApplyLayers(alert, intensity);
        }

        // ── 画面 ──────────────────────────────────────────────────────────────

        private void ApplyLayers(AlertMode alert, float value)
        {
            // 恐惧隧道强度：只在高压区间出现，0.7 以下完全不出。
            // 用它把「整屏平铺红」压下去，改由边缘渗血 + 视野收窄来表现紧张。
            var fear = Mathf.InverseLerp(fearTunnelOnset, 1f, value);
            var flatSuppression = 1f - 0.2f * fear; // 温和压低，不影响既有的冷静=0 / 满压>0.05 断言

            // 暗角：唯一不做振荡的全局反应之一。保留 0.2 → 0.5 契约（EEG 证据链读它）。
            SetAlpha(vignetteLayer, Mathf.Lerp(vignetteCalmAlpha, vignettePanicAlpha, value));

            // 雾：只做强度插值，不闪烁；颜色从冷灰过渡到暗红，
            // 让高恐惧真的是「屏幕发红」而不是中心一团暖黄烛光。
            SetAlpha(fogLayer, Mathf.Lerp(fogCalmAlpha, fogPanicAlpha, value));
            if (fogLayer != null)
            {
                var fc = Color.Lerp(fogColor, new Color(0.42f, 0.025f, 0.025f, 1f), fear * 0.9f);
                fogLayer.color = new Color(fc.r, fc.g, fc.b, fogLayer.color.a);
            }

            if (skyLayer != null)
            {
                var skyRoom = alert == AlertMode.SkyBlood && value >= skyOnset;
                if (skyLayer.gameObject.activeSelf != skyRoom)
                {
                    skyLayer.gameObject.SetActive(skyRoom);
                }

                if (skyRoom)
                {
                    var pulse = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * clock / Mathf.Max(0.5f, skyPulsePeriod));
                    SetAlpha(skyLayer, skyMaxAlpha * Mathf.Lerp(0.35f, 1f, value) * pulse * flatSuppression);
                }
            }

            if (candleLayer != null)
            {
                var candleRoom = alert == AlertMode.CandleLow;
                if (candleLayer.gameObject.activeSelf != candleRoom)
                {
                    candleLayer.gameObject.SetActive(candleRoom);
                }

                if (candleRoom)
                {
                    // 冷静时必须严格为零。
                    // 旧写法 Mathf.Lerp(0.3f, 1f, value) 留了 30% 底噪：
                    // 起始卧室插画的暗部只有 0.05 左右，叠上 5% 的橙红后红色通道会涨 85%，
                    // 观感就是"一进游戏整个屏幕泛红"，而且还跟着 Perlin 一起闪。
                    var lit = Mathf.InverseLerp(candleOnset, 1f, value);
                    // PerlinNoise 在时间轴上连续：看上去在跳，但两条相邻帧之间没有断崖。
                    var noise = Mathf.PerlinNoise(clock / Mathf.Max(0.5f, candleFlickerPeriod), 0.37f);
                    var flicker = Mathf.Lerp(0.72f, 1.05f, noise);
                    // 高恐惧区间由血色隧道/暗角主导：把暖白烛光染向血红，
                    // 否则「压力高时画面发红」会被一团橙黄烛火光晕取代（发布版实测差异）。
                    // 只改 rgb，不改 alpha 公式，保留「冷静=0 / 满压>0.05」的既有契约。
                    // 满压时 G/B 必须压到接近 0：RadialCandleGlow 的核心是暖黄 (1, 0.88, 0.60)，
                    // 旧目标色 (0.72, 0.20, 0.18) 乘完仍是橙色，玩家看到的就是「中间发黄」。
                    var tint = Color.Lerp(Color.white, new Color(0.92f, 0.02f, 0.02f, 1f),
                        candleFearSuppression * fear);
                    var cc = candleLayer.color;
                    cc.r = tint.r;
                    cc.g = tint.g;
                    cc.b = tint.b;
                    cc.a = candleMaxAlpha * lit * flicker * flatSuppression;
                    candleLayer.color = cc;
                }
            }

            // 血色隧道：连续 sin 脉动，只收缩不闪烁；高压时中心清晰、边缘渗血发黑。
            if (fearTunnelLayer != null)
            {
                var beat = 1f - fearPulseDepth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * clock / Mathf.Max(0.2f, fearPulsePeriod)));
                SetAlpha(fearTunnelLayer, fearTunnelMaxAlpha * fear * beat);
            }
        }

        private void PrepareLayer(Image layer, ref Sprite generated, Sprite fallback, Color color)
        {
            if (layer == null)
            {
                return;
            }

            layer.raycastTarget = false;

            if (layer.sprite == null)
            {
                layer.sprite = fallback;
                generated = fallback;
            }

            layer.color = new Color(color.r, color.g, color.b, 0f);
        }

        private static void SetAlpha(Image layer, float alpha)
        {
            if (layer == null)
            {
                return;
            }

            var c = layer.color;
            var a = Mathf.Clamp01(alpha);
            if (Mathf.Approximately(c.a, a))
            {
                return;
            }

            c.a = a;
            layer.color = c;
        }

        // ── 统计 ──────────────────────────────────────────────────────────────

        private void TrackChanges(float value, AlertMode alert)
        {
            var band = Mathf.Clamp(Mathf.FloorToInt(value * 4f), 0, 3);

            if (!initialised)
            {
                // 第一次读取只是建立基线：开局那一下不算「变化」。
                initialised = true;
                lastBand = band;
                lastAlert = alert;
                return;
            }

            if (band != lastBand)
            {
                lastBand = band;
                RaiseAmbientChange();
            }

            if (alert != lastAlert)
            {
                lastAlert = alert;
                RaiseAmbientChange();
            }
        }

        private void RaiseAmbientChange()
        {
            ambientChanges++;

            if (sessionRecorder != null)
            {
                sessionRecorder.NotifyAmbientChange();
            }
        }

        private AlertMode ResolveAlertMode()
        {
            if (stateManager == null)
            {
                return AlertMode.None;
            }

            var state = stateManager.State;
            var layout = stateManager.Layout;

            if (state == null || layout == null || string.IsNullOrEmpty(state.currentRoomId))
            {
                return AlertMode.None;
            }

            var room = layout.FindRoom(state.currentRoomId);
            return room != null ? room.alertMode : AlertMode.None;
        }
    }
}
