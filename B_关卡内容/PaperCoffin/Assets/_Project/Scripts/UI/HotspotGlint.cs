using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 互动提示：热点中央「偶尔闪一下」的白色四芒星。
    ///
    /// 设计取舍：
    /// - 纯 <see cref="MaskableGraphic.OnPopulateMesh"/> 自绘两层四芒星（外层柔光 + 内层实心），
    ///   不引入任何 PNG / Sprite 资源，也不改 ItemArtLibrary 的素材口径。
    /// - 不接收射线（raycastTarget=false），点击与悬停仍完全由父级
    ///   <see cref="ScreenHotspotButton"/> 负责，既有交互逻辑零改动。
    /// - 每个实例按创建序号取确定性初相（黄金比例步长），避免所有热点在同一帧一起闪；
    ///   之后每次间隔仍随机，保持「偶尔」的感觉。不用 GetInstanceID / GetEntityId，
    ///   与 Unity 版本无关。用 unscaledDeltaTime 驱动，换房黑场 / 暂停时也不会卡住。
    /// - 由 ScreenRoomPresenter.CreateHotspot 在「非门」热点下创建，
    ///   随热点一起被 ClearHotspots 销毁，天然幂等。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotspotGlint : MaskableGraphic
    {
        /// <summary>默认边长（1920×1080 参考分辨率下的像素）。</summary>
        public const float DefaultSize = 44f;

        [Header("闪烁节奏")]
        [SerializeField]
        [Tooltip("两次闪光之间的最短间隔（秒）")]
        private float minInterval = 2.0f;

        [SerializeField]
        [Tooltip("两次闪光之间的最长间隔（秒）")]
        private float maxInterval = 4.6f;

        [SerializeField]
        [Tooltip("单次闪光时长（秒）")]
        private float flashDuration = 0.55f;

        [SerializeField]
        [Range(0.04f, 0.40f)]
        [Tooltip("四芒星腰部宽度 / 半径，越小越尖锐")]
        private float waistRatio = 0.16f;

        // Unity 6 起 GetInstanceID 已是 error 级废弃；用创建序号做确定性相位，
        // 既不依赖引擎 API，也保证相邻热点初相一定不同。
        private static int createdCount;

        /// <summary>
        /// 无障碍：减少动态 / 闪烁。开启后四芒星不再偶发闪光，只保持极低的常亮微光，
        /// 降低对光敏性癫痫与注意力敏感玩家的影响（其他D）。
        /// </summary>
        public static bool ReduceMotion { get; set; }

        private CanvasRenderer rendererCache;
        private System.Random random;
        private int phaseIndex;
        private float waitTimer;
        private float flashTimer;
        private bool flashing;

        /// <summary>当前整体透明度（0 = 不可见）。测试与调试用。</summary>
        public float CurrentAlpha { get; private set; }

        /// <summary>累计闪光次数。测试用。</summary>
        public int FlashCount { get; private set; }

        /// <summary>
        /// 是否允许闪光。默认 false——四芒星提示默认隐藏，只有按 F1 打开热点调试显示
        /// （或测试显式开启）才会闪烁。悬停反馈由父级 ScreenHotspotButton 负责，不受此开关影响。
        /// </summary>
        /// 默认 true 以兼容「直接 Create 就应闪烁」的既有测试；
        /// 游戏里由 ScreenRoomPresenter.CreateHotspot 立即按 F1 状态显式设为 false。
        private bool revealed = true;

        public void SetRevealed(bool value)
        {
            revealed = value;
            if (!revealed)
            {
                SetAlpha(0f);
                ApplyPulse(0f);
            }
        }

        /// <summary>在热点中央创建一枚四芒星。</summary>
        public static HotspotGlint Create(RectTransform parent, float size = DefaultSize)
        {
            var go = new GameObject("Glint", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(HotspotGlint));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(size, size);

            var glint = go.GetComponent<HotspotGlint>();
            glint.raycastTarget = false;
            glint.SetVerticesDirty();
            return glint;
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            rendererCache = GetComponent<CanvasRenderer>();

            // 确定性初相：创建序号 × 黄金比例小数部分，在 [min,max] 上均匀错开。
            // 之后每次等待仍走随机 NextInterval，保持「偶尔闪一下」的节奏。
            phaseIndex = ++createdCount;
            random = new System.Random(phaseIndex * 7919 + 104729);
            waitTimer = InitialInterval();
            CurrentAlpha = 0f;
            // 必须直接把 CanvasRenderer 压到 0：SetAlpha(0) 会因 CurrentAlpha 已经是 0
            // 被近似判断短路，导致新建的四芒星在第一次闪光前一直常亮。
            if (rendererCache != null)
            {
                rendererCache.SetAlpha(0f);
            }
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>推进动画。Update 自动调用；测试可手动驱动。</summary>
        public void Tick(float dt)
        {
            // 热点提示默认隐藏：F1 未开启时四芒星完全不参与动画。
            if (!revealed)
            {
                if (CurrentAlpha > 0f || flashing)
                {
                    SetAlpha(0f);
                    ApplyPulse(0f);
                    flashing = false;
                    waitTimer = InitialInterval();
                }
                return;
            }

            if (dt <= 0f)
            {
                return;
            }

            // 无障碍：减少动态。保持常亮微光，不再忽闪。
            if (ReduceMotion)
            {
                SetAlpha(0.10f);
                ApplyPulse(0.10f);
                return;
            }

            if (!flashing)
            {
                waitTimer -= dt;
                if (waitTimer > 0f)
                {
                    SetAlpha(0f);
                    return;
                }

                flashing = true;
                flashTimer = 0f;
                FlashCount++;
            }

            flashTimer += dt;
            var t = flashTimer / Mathf.Max(0.01f, flashDuration);
            if (t >= 1f)
            {
                flashing = false;
                waitTimer = NextInterval();
                SetAlpha(0f);
                ApplyPulse(0f);
                return;
            }

            // 快速亮起、缓慢消散；同时轻微放大与旋转，像纸扎上的一点反光。
            var alpha = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 1.4f);
            SetAlpha(alpha);
            ApplyPulse(alpha);
        }

        private float IntervalRange(out float min, out float max)
        {
            min = Mathf.Max(0.1f, minInterval);
            max = Mathf.Max(min, maxInterval);
            return max - min;
        }

        private float InitialInterval()
        {
            float min;
            float max;
            var span = IntervalRange(out min, out max);
            var fraction = (phaseIndex * 0.6180339887f) % 1f;
            return min + span * fraction;
        }

        private float NextInterval()
        {
            float min;
            float max;
            IntervalRange(out min, out max);
            return random != null
                ? Mathf.Lerp(min, max, (float)random.NextDouble())
                : min;
        }

        private void SetAlpha(float alpha)
        {
            var a = Mathf.Clamp01(alpha);
            if (Mathf.Approximately(CurrentAlpha, a))
            {
                return;
            }

            CurrentAlpha = a;
            // CanvasRenderer.SetAlpha 不触发 mesh 重建，每帧改亮度很轻量。
            if (rendererCache == null)
            {
                rendererCache = GetComponent<CanvasRenderer>();
            }

            if (rendererCache != null)
            {
                rendererCache.SetAlpha(a);
            }
        }

        private void ApplyPulse(float alpha)
        {
            var tr = rectTransform;
            tr.localScale = Vector3.one * (0.72f + 0.42f * alpha);
            tr.localRotation = Quaternion.Euler(0f, 0f, 14f * alpha);
        }

        /// <summary>
        /// 画两层四芒星：外层半径更大、alpha 更低，充当柔光；内层是实心亮星。
        /// 轮廓 8 个点（上/右/下/左四个尖 + 四个内凹腰），用中心扇形三角化。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var radius = GetPixelAdjustedRect().width * 0.46f;
            if (radius <= 0f)
            {
                return;
            }

            AddStar(vh, radius * 1.5f, radius * 1.5f * Mathf.Max(0.3f, waistRatio),
                new Color32(255, 255, 255, 55));
            AddStar(vh, radius, radius * waistRatio, new Color32(255, 255, 255, 255));
        }

        private static void AddStar(VertexHelper vh, float radius, float waist, Color32 tint)
        {
            var outline = new[]
            {
                new Vector2(0f, radius), new Vector2(waist, waist),
                new Vector2(radius, 0f), new Vector2(waist, -waist),
                new Vector2(0f, -radius), new Vector2(-waist, -waist),
                new Vector2(-radius, 0f), new Vector2(-waist, waist)
            };

            var centreIndex = vh.currentVertCount;
            vh.AddVert(Vector3.zero, tint, Vector2.zero);

            var tipTint = new Color32(tint.r, tint.g, tint.b, (byte)(tint.a * 0.45f));
            var indices = new int[outline.Length];
            for (var i = 0; i < outline.Length; i++)
            {
                indices[i] = vh.currentVertCount;
                vh.AddVert(outline[i], tipTint, Vector2.zero);
            }

            for (var i = 0; i < outline.Length; i++)
            {
                vh.AddTriangle(centreIndex, indices[i], indices[(i + 1) % outline.Length]);
            }
        }
    }
}
