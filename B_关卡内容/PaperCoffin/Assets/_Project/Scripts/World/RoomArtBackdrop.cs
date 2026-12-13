using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 房间插画背景：一张铺满视野的精灵，跟随当前房间与视向切换。
    ///
    /// 为什么不用「贴在房间北墙上」：终稿插画是 16:9，而房间墙面普遍是 3~4:1，
    /// 直接贴墙会被纵向压扁或大幅裁切。改成「相机前方的一块平面」后：
    /// <list type="bullet">
    /// <item>插画按 16:9 完整呈现，不变形；</item>
    /// <item>转头时平面只做**平移**（视差），不会露出边缘；</item>
    /// <item>平面本身不随 yaw 旋转，所以「转头」看起来像是看向插画的不同位置。</item>
    /// </list>
    ///
    /// 没有插画的房间（终稿只做了 5 个区域）会自动隐藏，回落到原来的占位外壳。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomArtBackdrop : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private SceneArtLibrary library;
        [SerializeField] private RoomPresenter presenter;
        [SerializeField] private PlayerLook look;
        [SerializeField] private AmbientController ambient;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private SpriteRenderer spriteRenderer;

        [Header("布局")]
        [Tooltip("平面离相机的距离（米）。越大越不受透视影响，但没必要太大。")]
        [SerializeField] private float distance = 2.5f;

        [Tooltip("平面比视野宽多少倍。>1 时转头不会露边。")]
        [SerializeField] private float overscan = 1.35f;

        [Tooltip("已废弃：平面改为固定在世界空间，靠相机转头自然产生视差。保留仅为兼容旧场景。")]
        [SerializeField] private float parallaxPerDegree = 0.011f;

        [Tooltip("切换房间时的淡入速度（0 表示立即）。")]
        [SerializeField] private float fadeSpeed = 6f;

        [Tooltip("走廊切到「高压」插画所需的压力强度。")]
        [SerializeField] private float tensionThreshold = 0.6f;

        [Tooltip("天井切到血红插画所需的压力强度。低于此值保持正常月夜，避免一进天井就满屏红。")]
        [SerializeField] private float bloodThreshold = 0.7f;

        private string currentRoomId;
        private string currentAltTag;
        private bool currentFacingNorth = true;
        private float currentAlpha;

        public bool HasActiveArt => spriteRenderer != null && spriteRenderer.sprite != null;

        /// <summary>平面离相机的距离（米）。热点定位需要它换算出可见视野的世界尺寸。</summary>
        public float Distance => distance;

        /// <summary>
        /// 当前解析出的插画朝向（换房瞬间按当时的基准朝向定格，之后不随转头变化）。
        /// 门热区对位必须和它一致，否则会出现「画面是北向图、热区却按南向查表」的错位。
        /// </summary>
        public bool CurrentFacingNorth => currentFacingNorth;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            ApplyAlpha(0f);
            Hide();
        }

        private void LateUpdate()
        {
            if (presenter == null || targetCamera == null || spriteRenderer == null)
            {
                return;
            }

            var room = presenter.CurrentRoom;
            var roomId = room != null ? room.RoomId : null;
            // 朝向判定必须用「进房间定格的基准朝向」，不能用实时 Yaw：
            // 实时 Yaw 在边界（90°/270°）附近抖动会让 facingNorth 反复翻转，
            // 插画反复重解析、热点反复复位——观感就是整层画面都在闪。
            var yaw = look != null ? look.BaseYaw : 180f;
            var facingNorth = Mathf.Abs(Mathf.DeltaAngle(180f, yaw)) < 90f;
            var altTag = ResolveAltTag(roomId);

            if (roomId != currentRoomId || facingNorth != currentFacingNorth ||
                !string.Equals(altTag, currentAltTag, System.StringComparison.Ordinal))
            {
                currentRoomId = roomId;
                currentFacingNorth = facingNorth;
                currentAltTag = altTag;
                ApplySprite();
            }

            if (spriteRenderer.sprite == null)
            {
                return;
            }

            UpdateTransform(yaw);
            UpdateFade();
        }

        /// <summary>状态变体标签。天井血红看 AlertMode.SkyBlood，走廊高压看压力强度。</summary>
        private string ResolveAltTag(string roomId)
        {
            if (ambient == null || string.IsNullOrEmpty(roomId))
            {
                return null;
            }

            if (ambient.CurrentAlert == AlertMode.SkyBlood && ambient.Intensity >= bloodThreshold)
            {
                return "blood";
            }

            if (ambient.Intensity >= tensionThreshold && IsCorridor(roomId))
            {
                return "tension";
            }

            return null;
        }

        private static bool IsCorridor(string roomId)
        {
            return roomId == "north_corridor" || roomId == "central_corridor" ||
                   roomId == "south_corridor" || roomId == "west_corridor_lower" ||
                   roomId == "east_corridor_lower";
        }

        private void ApplySprite()
        {
            var sprite = library != null
                ? library.Resolve(currentRoomId, currentFacingNorth, currentAltTag)
                : null;

            spriteRenderer.sprite = sprite;

            if (sprite != null && spriteRenderer.sharedMaterial != null)
            {
                // ★ URP/Unlit 采样的是 _BaseMap，而 SpriteRenderer 只会自动填 _MainTex。
                // 不手动补这一步，平面会渲染成一片纯色（曾经就是这样，看起来像"什么都没显示"）。
                spriteRenderer.sharedMaterial.SetTexture("_BaseMap", sprite.texture);
            }

            if (sprite == null)
            {
                Hide();
                currentAlpha = 0f;
                return;
            }

            spriteRenderer.enabled = true;
            // 换图时从当前透明度重新淡入，避免硬切。
            if (currentAlpha <= 0.01f)
            {
                ApplyAlpha(0f);
            }
        }

        private void UpdateTransform(float yaw)
        {
            var halfFov = targetCamera.fieldOfView * 0.5f;
            var height = 2f * distance * Mathf.Tan(halfFov * Mathf.Deg2Rad);
            var width = height * Mathf.Max(0.1f, targetCamera.aspect);

            var sprite = spriteRenderer.sprite;
            if (sprite != null && sprite.bounds.size.y > 0.001f)
            {
                // 让精灵按 16:9 完整铺到视野里（放大 overscan 倍）。
                // 注意：SpriteRenderer 的显示尺寸已经由 sprite.bounds 决定，
                // transform.localScale 是**在此基础上再缩放的倍数**，不能乘上 bounds.size。
                var spriteAspect = sprite.bounds.size.x / sprite.bounds.size.y;
                var viewAspect = width / height;
                var scale = overscan * (spriteAspect > viewAspect ? width / sprite.bounds.size.x : height / sprite.bounds.size.y);
                transform.localScale = new Vector3(scale, scale, 1f);
            }

            // 平面固定在「房间基准朝向」的正前方，**不跟随相机转头**。
            // 相机在 ±limit 内转头时平面不动，视差自然产生 —— 这比手动横移稳得多：
            // 横移量一旦超过 overscan 的余量，平面就会被推出画面（曾经就是这个 bug）。
            var baseYaw = look != null ? look.BaseYaw : yaw;
            var baseRotation = Quaternion.Euler(0f, baseYaw, 0f);
            var baseForward = baseRotation * Vector3.forward;

            var anchor = targetCamera.transform.position;
            transform.position = anchor + baseForward * distance;
            transform.rotation = baseRotation;
        }

        private void UpdateFade()
        {
            var target = 1f;
            currentAlpha = Mathf.MoveTowards(currentAlpha, target, fadeSpeed * Time.deltaTime);
            ApplyAlpha(currentAlpha);
        }

        private void ApplyAlpha(float alpha)
        {
            if (spriteRenderer == null)
            {
                return;
            }

            var color = spriteRenderer.color;
            color.a = alpha;
            spriteRenderer.color = color;
        }

        private void Hide()
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = null;
                spriteRenderer.enabled = false;
            }
        }

        public void Bind(SceneArtLibrary artLibrary, RoomPresenter roomPresenter, PlayerLook playerLook,
            AmbientController ambientController, Camera cam, SpriteRenderer renderer)
        {
            library = artLibrary;
            presenter = roomPresenter;
            look = playerLook;
            ambient = ambientController;
            targetCamera = cam;
            spriteRenderer = renderer;
            currentRoomId = null;
            currentFacingNorth = true;
            currentAltTag = null;
            currentAlpha = 0f;
        }
    }
}
