using PaperCoffin.EEG;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 界面 B｜右下角心电图：自绘顶点的滚动折线。
    ///
    /// 刻意不用 <c>LineRenderer</c>（它是世界空间组件，塞进 Canvas 要额外换算且被 Shader 限制），
    /// 而是继承 <see cref="MaskableGraphic"/> 直接写 <c>OnPopulateMesh</c>：
    /// 每两个相邻采样点生成一段四边形，整体就是一条带宽度的折线。
    ///
    /// 「理智」与「压力」是两条独立的记录：
    /// 波形振幅随**压力**变化（压力越高越抖），
    /// 而理智是自己累计的——压力长期高位时被消耗，压力低时缓慢回补，
    /// 理智低会让波形基线漂移（<c>AverageSanity</c> 可被调试层与摘要读取）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EcgGraph : MaskableGraphic
    {
        [Header("注入")]
        [Tooltip("压力值的唯一出口")]
        [SerializeField]
        private StressDirector stressDirector;

        [Header("采样")]
        [Tooltip("折线上保留的采样点数")]
        [Range(16, 256)]
        [SerializeField]
        private int sampleCount = 96;

        [Tooltip("推入新采样点的频率（Hz）")]
        [SerializeField]
        private float sampleHz = 30f;

        [Header("波形")]
        [Tooltip("静息时的振幅下限（占半高的比例）")]
        [Range(0.05f, 1f)]
        [SerializeField]
        private float minAmplitude = 0.35f;

        [Tooltip("高压时的振幅上限")]
        [Range(0.05f, 1f)]
        [SerializeField]
        private float maxAmplitude = 1f;

        [SerializeField]
        private float minBpm = 58f;

        [SerializeField]
        private float maxBpm = 108f;

        [Tooltip("折线宽度（UI 像素）")]
        [SerializeField]
        private float lineWidth = 3f;

        [Tooltip("右下角底衬：压住插画，让绿色波形在任何房间都看得清")]
        [SerializeField]
        private Color backgroundColor = new Color(0.01f, 0.03f, 0.02f, 0.58f);

        [Header("理智（独立于压力，单独记录）")]
        [Tooltip("超过阈值后每秒消耗的理智（按超过程度加权）")]
        [SerializeField]
        private float sanityDrainRate = 0.18f;

        [Tooltip("低于阈值时每秒回补的理智")]
        [SerializeField]
        private float sanityRecoverRate = 0.02f;

        [Tooltip("压力超过这个比例才开始消耗理智")]
        [Range(0f, 1f)]
        [SerializeField]
        private float highStressThreshold = 0.35f;

        private float[] samples;
        private int head;
        private float accum;
        private float beatPhase;
        private float amplitude = 0.35f;
        private float sanity = 1f;
        private float sumSanitySeconds;
        private float sanitySeconds;
        private bool initialised;

        /// <summary>当前理智（0-1）。</summary>
        public float Sanity
        {
            get { return sanity; }
        }

        /// <summary>时间加权平均理智。没有采样到就是 1，不猜。</summary>
        public float AverageSanity
        {
            get { return sanitySeconds > 0.01f ? sumSanitySeconds / sanitySeconds : 1f; }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            EnsureInitialised();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            if (samples == null || samples.Length < 2)
            {
                return;
            }

            var rect = GetPixelAdjustedRect();
            AddBackdrop(vh, rect);

            var half = Mathf.Max(0.5f, lineWidth) * 0.5f;
            var stepX = rect.width / (samples.Length - 1);
            var centreY = rect.yMin + rect.height * 0.5f;
            var scaleY = rect.height * 0.5f * 0.9f;

            // head 指向「下一个要被覆盖的槽」，也就是缓冲里最旧的点。
            var previous = new Vector2(rect.xMin, centreY + samples[head] * scaleY);

            for (var i = 1; i < samples.Length; i++)
            {
                var index = (head + i) % samples.Length;
                var current = new Vector2(rect.xMin + stepX * i, centreY + samples[index] * scaleY);
                AddSegment(vh, previous, current, half);
                previous = current;
            }
        }

        private void AddBackdrop(VertexHelper vh, Rect rect)
        {
            var start = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = backgroundColor;
            v.position = new Vector2(rect.xMin, rect.yMin); vh.AddVert(v);
            v.position = new Vector2(rect.xMin, rect.yMax); vh.AddVert(v);
            v.position = new Vector2(rect.xMax, rect.yMax); vh.AddVert(v);
            v.position = new Vector2(rect.xMax, rect.yMin); vh.AddVert(v);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        private void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, float half)
        {
            var direction = b - a;
            var length = direction.magnitude;
            if (length < 0.0001f)
            {
                return;
            }

            var normal = new Vector2(-direction.y, direction.x) / length * half;
            var start = vh.currentVertCount;

            var vertex = UIVertex.simpleVert;
            vertex.color = color;

            vertex.position = a - normal;
            vh.AddVert(vertex);
            vertex.position = a + normal;
            vh.AddVert(vertex);
            vertex.position = b + normal;
            vh.AddVert(vertex);
            vertex.position = b - normal;
            vh.AddVert(vertex);

            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        private void EnsureInitialised()
        {
            if (initialised)
            {
                return;
            }

            // 骨架期场景序列化时没带 CanvasRenderer，Graph 不会进场；这里兜底补上。
            if (GetComponent<CanvasRenderer>() == null)
            {
                gameObject.AddComponent<CanvasRenderer>();
            }

            sampleCount = Mathf.Clamp(sampleCount, 8, 512);
            samples = new float[sampleCount];
            initialised = true;
            raycastTarget = false;
        }

        private void Update()
        {
            EnsureInitialised();

            if (stressDirector == null)
            {
                return;
            }

            var dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            var stress01 = Mathf.Clamp01(stressDirector.Stress01);

            // —— 理智：自己累计，与压力分开记录 ——
            if (stress01 > highStressThreshold)
            {
                sanity -= (stress01 - highStressThreshold) * (1f / Mathf.Max(0.01f, 1f - highStressThreshold)) * sanityDrainRate * dt;
            }
            else
            {
                sanity += sanityRecoverRate * dt;
            }

            sanity = Mathf.Clamp01(sanity);
            sumSanitySeconds += sanity * dt;
            sanitySeconds += dt;

            // —— 波形：振幅与心率随压力变化 ——
            amplitude = Mathf.Lerp(minAmplitude, maxAmplitude, stress01);
            var bpm = Mathf.Lerp(minBpm, maxBpm, stress01);
            var interval = 1f / Mathf.Max(1f, sampleHz);

            accum += dt;
            var pushed = false;
            while (accum >= interval)
            {
                accum -= interval;

                beatPhase += interval * (bpm / 60f);
                if (beatPhase >= 1f)
                {
                    beatPhase -= 1f;
                }

                // 理智越低，基线漂移越明显——这是「理智」在画面上唯一的可见形式。
                var wander = (1f - sanity) * 0.18f * Mathf.Sin(beatPhase * Mathf.PI * 2f * 1.7f);
                samples[head] = Mathf.Clamp(Beat(beatPhase) * amplitude + wander, -1f, 1f);
                head = (head + 1) % samples.Length;
                pushed = true;
            }

            if (pushed)
            {
                SetVerticesDirty();
            }
        }

        private static float Gaussian(float x, float centre, float width)
        {
            var d = (x - centre) / width;
            return Mathf.Exp(-0.5f * d * d);
        }

        /// <summary>合成一个 P-QRS-T 形状的搏动，输入为 0-1 的相位。</summary>
        private static float Beat(float phase)
        {
            var p = 0.13f * Gaussian(phase, 0.16f, 0.030f);
            var q = -0.18f * Gaussian(phase, 0.27f, 0.010f);
            var r = 1.00f * Gaussian(phase, 0.31f, 0.012f);
            var s = -0.28f * Gaussian(phase, 0.35f, 0.014f);
            var t = 0.22f * Gaussian(phase, 0.56f, 0.045f);
            return p + q + r + s + t;
        }
    }
}
