using System;
using System.Collections.Generic;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Audio;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PaperCoffin.Game.UI
{
    /// <summary>
    /// 天平的「三态素材 + 伪 3D 物理」视图（用户反馈 #3 / #6）。
    ///
    /// 素材是 2D 图，但拖出来的物品按有重量、有碰撞体积的刚体表现：
    /// 自由落体 → 撞到托盘回弹 → 压扁再恢复 → 堆叠在盘上，天平横梁按两侧力矩倾斜。
    /// 用代码模拟而不是 Rigidbody：Screen Space Overlay 的 UI 坐标与物理世界坐标不同，
    /// 引入真实刚体反而会导致坐标漂移；这里保留「重量 / 碰撞 / 力矩」全部可观察效果，
    /// 且不受 Time.timeScale 与批量模式影响。
    ///
    /// 三张正式素材（用户交付）：
    ///   item_scale_idle  平衡 /  item_scale_left  左盘重（左低） /  item_scale_right  右盘重（右低）
    /// 重量规则见 <see cref="ScaleItemWeights"/>：灵眼 2，其余 1。
    /// 是否解开只看 <c>MansionLayout.scaleRecipes</c>，与是否平衡无关 ——
    /// 「可以自由组合，但只有目前的解密答案能够解开」。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScalePhysicsView : MonoBehaviour
    {
        public enum Tilt
        {
            Balanced,
            LeftHeavy,
            RightHeavy
        }

        public const string IdleArtId = "item_scale_idle";
        public const string LeftArtId = "item_scale_left";
        public const string RightArtId = "item_scale_right";

        // 用户反馈：天平再放大（600 → 720，布局同比放大，保证落点对准托盘）。
        private const float ArtSize = 720f;
        private const float PanOffsetX = 238f;
        private const float PanCenterY = -104f;
        private const float PanWidth = 306f;
        private const float PanHeight = 270f;
        private const float BodySize = 108f;
        private const float Gravity = 1500f;
        private const float Bounce = 0.30f;
        private const float SpawnHeight = 500f;
        private const float TiltAngle = 6f;

        private sealed class Body
        {
            public string itemId;
            public int slot;
            public RectTransform rect;
            public RectTransform shadow;
            public Vector2 target;
            public float velocityY;
            public float squash;
            public bool settled;
        }

        private readonly List<Body> bodies = new List<Body>();
        private readonly List<string> leftIds = new List<string>();
        private readonly List<string> rightIds = new List<string>();

        private UIManager uiManager;
        private RectTransform rootRect;
        private RectTransform bodiesRoot;
        private RectTransform panLeft;
        private RectTransform panRight;
        private Image artImage;
        private Sprite idleSprite;
        private Sprite leftSprite;
        private Sprite rightSprite;
        private float currentAngle;
        private Tilt tilt = Tilt.Balanced;

        /// <summary>放置 / 取回后触发，<see cref="ScalePanel"/> 据此更新提示与配方判定。</summary>
        public event Action Changed;

        /// <summary>
        /// 是否接收拖放。面板关闭时必须为 false ——
        /// RectTransformUtility 的命中判定不理会 CanvasGroup.blocksRaycasts，
        /// 不挡住的话「拖到屏幕中部」会在看不见的天平上悄悄放进物品。
        /// </summary>
        public bool AcceptsDrops { get; set; }

        public IList<string> LeftItemIds
        {
            get { return leftIds; }
        }

        public IList<string> RightItemIds
        {
            get { return rightIds; }
        }

        public int LeftWeight
        {
            get { return ScaleItemWeights.Total(leftIds); }
        }

        public int RightWeight
        {
            get { return ScaleItemWeights.Total(rightIds); }
        }

        public Tilt CurrentTilt
        {
            get { return tilt; }
        }

        /// <summary>当前显示的三态素材 id。测试与调试用。</summary>
        public string CurrentArtId
        {
            get
            {
                if (tilt == Tilt.LeftHeavy) return LeftArtId;
                if (tilt == Tilt.RightHeavy) return RightArtId;
                return IdleArtId;
            }
        }

        /// <summary>当前真正挂在 Image 上的素材（测试用，用于确认不是占位色块）。</summary>
        public Sprite CurrentSprite
        {
            get { return artImage != null ? artImage.sprite : null; }
        }

        /// <summary>由 <see cref="ScalePanel.Awake"/> 创建。</summary>
        public static ScalePhysicsView Create(Transform parent, UIManager ui)
        {
            var go = new GameObject("ScalePhysicsView", typeof(RectTransform), typeof(ScalePhysicsView));
            go.transform.SetParent(parent, false);
            var view = go.GetComponent<ScalePhysicsView>();
            view.Initialize(ui);
            return view;
        }

        private void OnDestroy()
        {
            ScaleDragContext.Dropped -= HandleDropped;
            ScaleDragContext.Cancelled -= HandleDragCancelled;
        }

        private void Initialize(UIManager ui)
        {
            uiManager = ui != null ? ui : FindAnyObjectByType<UIManager>();
            rootRect = (RectTransform)transform;
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            var artGo = new GameObject("ScaleArt", typeof(RectTransform), typeof(Image));
            artGo.transform.SetParent(rootRect, false);
            var artRt = (RectTransform)artGo.transform;
            artRt.anchorMin = new Vector2(0.5f, 0.5f);
            artRt.anchorMax = new Vector2(0.5f, 0.5f);
            artRt.pivot = new Vector2(0.5f, 0.5f);
            artRt.anchoredPosition = new Vector2(0f, 28f);
            artRt.sizeDelta = new Vector2(ArtSize, ArtSize);
            artImage = artGo.GetComponent<Image>();
            artImage.preserveAspect = true;
            artImage.raycastTarget = false;

            panLeft = MakePan("PanLeft", -PanOffsetX);
            panRight = MakePan("PanRight", PanOffsetX);

            var bodiesGo = new GameObject("Bodies", typeof(RectTransform));
            bodiesGo.transform.SetParent(rootRect, false);
            bodiesRoot = (RectTransform)bodiesGo.transform;
            bodiesRoot.anchorMin = Vector2.zero;
            bodiesRoot.anchorMax = Vector2.one;
            bodiesRoot.offsetMin = Vector2.zero;
            bodiesRoot.offsetMax = Vector2.zero;

            ApplySprites();
            ScaleDragContext.Dropped += HandleDropped;
            ScaleDragContext.Cancelled += HandleDragCancelled;
        }

        private RectTransform MakePan(string name, float x)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(rootRect, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, PanCenterY);
            rt.sizeDelta = new Vector2(PanWidth, PanHeight);
            var image = go.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0.0f);
            image.raycastTarget = true; // 托盘需要接收 drop 命中

            // 点一下托盘 = 取回该盘物品，方便反复试组合。
            var click = go.AddComponent<ScalePanClick>();
            click.view = this;
            click.slot = x < 0f ? 0 : 1;
            return rt;
        }

        /// <summary>取三张正式素材；打开面板时再调一次，避免 Awake 早于 UIManager 注入。</summary>
        public void ApplySprites()
        {
            if (uiManager == null)
            {
                uiManager = FindAnyObjectByType<UIManager>();
            }

            var library = uiManager != null ? uiManager.ArtLibrary : null;
            if (library == null)
            {
                return;
            }

            idleSprite = library.FindUi(IdleArtId);
            leftSprite = library.FindUi(LeftArtId);
            rightSprite = library.FindUi(RightArtId);
            ApplyTiltVisual(true);
        }

        /// <summary>点击天平（或由交互物打开）时确保素材已就位。</summary>
        public void Poke()
        {
            if (idleSprite == null)
            {
                ApplySprites();
            }
        }

        private void HandleDragCancelled()
        {
            // 拖拽取消不需要改变盘面，留空即可（保留订阅便于以后做高亮复位）。
        }

        private void HandleDropped(string itemId, Vector2 screenPosition)
        {
            if (!AcceptsDrops || string.IsNullOrEmpty(itemId) || GamePauseContext.ScaleSequenceHold)
            {
                return;
            }

            // Screen Space Overlay → cam 传 null。
            if (RectTransformUtility.RectangleContainsScreenPoint(panLeft, screenPosition, null))
            {
                Place(itemId, 0);
                return;
            }

            if (RectTransformUtility.RectangleContainsScreenPoint(panRight, screenPosition, null))
            {
                Place(itemId, 1);
            }
        }

        /// <summary>
        /// 把一件物品放到指定盘（0 左 / 1 右）。每盘只放一件：
        /// 再拖一件过来会替换原物，相当于「取回 + 重新放置」。
        /// 返回 false 表示未持有或拖到了盘外。
        /// </summary>
        public bool Place(string itemId, int slot)
        {
            if (string.IsNullOrEmpty(itemId) || (slot != 0 && slot != 1))
            {
                return false;
            }

            var state = uiManager != null ? uiManager.StateManagerForHud : null;
            if (state != null && state.ItemCount(itemId) <= 0)
            {
                return false;
            }

            // 两端需要不同物品（与 ScaleManager.PlaceAt 一致），否则配方永远不成立。
            var otherIds = slot == 0 ? rightIds : leftIds;
            if (otherIds.Count > 0 && string.Equals(otherIds[0], itemId, StringComparison.Ordinal))
            {
                return false;
            }

            RemoveBodiesOfSlot(slot);
            var ids = slot == 0 ? leftIds : rightIds;
            ids.Clear();
            ids.Add(itemId);

            // 先定最终倾角，再按该倾角生成落点，避免第一帧物品悬在旧托盘高度。
            ApplyTiltVisual(false);
            SpawnBody(itemId, slot);
            RaiseChanged();
            HorrorSfxDirector.PlayScalePlace();
            return true;
        }

        /// <summary>取回某盘上的物品（点盘或点物品）。</summary>
        public void TakeBack(int slot)
        {
            if (slot != 0 && slot != 1)
            {
                return;
            }

            RemoveBodiesOfSlot(slot);
            (slot == 0 ? leftIds : rightIds).Clear();
            ApplyTiltVisual(false);
            RaiseChanged();
            HorrorSfxDirector.PlayScaleTake();
        }

        public void Clear()
        {
            for (var i = bodies.Count - 1; i >= 0; i--)
            {
                if (bodies[i].rect != null)
                {
                    Destroy(bodies[i].rect.gameObject);
                }
            }

            bodies.Clear();
            leftIds.Clear();
            rightIds.Clear();
            currentAngle = 0f;
            ApplyTiltVisual(true);
            RaiseChanged();
            HorrorSfxDirector.PlayScaleTake();
        }

        /// <summary>两盘各一件时给出这对组合；否则返回 false。</summary>
        public bool TryGetPair(out string a, out string b)
        {
            a = leftIds.Count > 0 ? leftIds[0] : null;
            b = rightIds.Count > 0 ? rightIds[0] : null;
            return a != null && b != null;
        }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null)
            {
                handler();
            }
        }

        // ── 伪 3D 刚体 ──────────────────────────────────────────────────────

        private void SpawnBody(string itemId, int slot)
        {
            var library = uiManager != null ? uiManager.ArtLibrary : null;
            var sprite = library != null ? library.ResolveItemIcon(itemId) : null;

            var shadowGo = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
            shadowGo.transform.SetParent(bodiesRoot, false);
            var shadowRt = (RectTransform)shadowGo.transform;
            shadowRt.anchorMin = new Vector2(0.5f, 0.5f);
            shadowRt.anchorMax = new Vector2(0.5f, 0.5f);
            shadowRt.pivot = new Vector2(0.5f, 0.5f);
            shadowRt.sizeDelta = new Vector2(BodySize * 0.9f, BodySize * 0.28f);
            var shadowImage = shadowGo.GetComponent<Image>();
            shadowImage.color = new Color(0f, 0f, 0f, 0.45f);
            shadowImage.raycastTarget = false;

            var go = new GameObject("Body_" + itemId, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(bodiesRoot, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(BodySize, BodySize);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            if (sprite == null)
            {
                image.color = ScaleItemWeights.Of(itemId) > 1
                    ? new Color(0.85f, 0.35f, 0.30f, 1f)
                    : new Color(0.82f, 0.74f, 0.45f, 1f);
            }

            var target = PanTarget(slot);
            rt.anchoredPosition = new Vector2(target.x, target.y + SpawnHeight);
            shadowRt.anchoredPosition = new Vector2(target.x, target.y - BodySize * 0.42f);

            bodies.Add(new Body
            {
                itemId = itemId,
                slot = slot,
                rect = rt,
                shadow = shadowRt,
                target = target,
                velocityY = 0f,
                squash = 0f,
                settled = false
            });
        }

        /// <summary>
        /// 托盘实时高度。托盘围绕横梁中心旋转 currentAngle，
        /// 因此 x 处的高度变化为 x * sin(angle)；物品目标点必须跟着它走。
        /// </summary>
        private Vector2 PanTarget(int slot)
        {
            var x = slot == 0 ? -PanOffsetX : PanOffsetX;
            return new Vector2(x, PanCenterY + x * Mathf.Sin(currentAngle) + 6f);
        }

        private void RemoveBodiesOfSlot(int slot)
        {
            for (var i = bodies.Count - 1; i >= 0; i--)
            {
                if (bodies[i].slot != slot)
                {
                    continue;
                }

                if (bodies[i].rect != null)
                {
                    Destroy(bodies[i].rect.gameObject);
                }

                if (bodies[i].shadow != null)
                {
                    Destroy(bodies[i].shadow.gameObject);
                }

                bodies.RemoveAt(i);
            }
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // 先推进横梁角度，再算托盘高度，保证物品和托盘同帧一致。
            StepArt(dt);
            StepBodies(dt);
        }

        private void StepBodies(float dt)
        {
            for (var i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                if (body.rect == null)
                {
                    continue;
                }

                // 天平在动画中倾斜，托盘高度每帧都在变；物品 / 影子都必须跟着它。
                body.target = PanTarget(body.slot);
                var pos = body.rect.anchoredPosition;

                if (!body.settled)
                {
                    body.velocityY -= Gravity * dt;
                    pos.y += body.velocityY * dt;

                    if (pos.y <= body.target.y)
                    {
                        pos.y = body.target.y;
                        // 撞到托盘：回弹 + 压扁，表现碰撞体积与重量。
                        if (body.velocityY < -180f)
                        {
                            body.velocityY = -body.velocityY * Bounce;
                            body.squash = Mathf.Clamp01(Mathf.Abs(body.velocityY) / 900f + 0.35f);
                        }
                        else
                        {
                            body.velocityY = 0f;
                            body.settled = true;
                            body.squash = 0.8f;
                        }
                    }
                }
                else
                {
                    // 已落稳：直接贴着托盘升降，像真的放在盘上而不是固定在屏幕底部。
                    pos.y = Mathf.MoveTowards(pos.y, body.target.y, dt * 900f);
                }

                body.rect.anchoredPosition = pos;

                body.squash = Mathf.MoveTowards(body.squash, 0f, dt * 3.2f);
                var s = body.squash;
                body.rect.localScale = new Vector3(1f + s * 0.22f, 1f - s * 0.26f, 1f);
                // 轻微侧倾：2D 贴图模拟 3D 厚度，越重倾斜越明显，并随托盘一起倾斜。
                var weight = ScaleItemWeights.Of(body.itemId);
                body.rect.localRotation = Quaternion.Euler(0f, 0f,
                    currentAngle + (body.slot == 0 ? -1f : 1f) * weight * 1.5f);

                if (body.shadow != null)
                {
                    body.shadow.anchoredPosition = new Vector2(body.target.x, body.target.y - BodySize * 0.42f);
                    var height = Mathf.Max(0f, pos.y - body.target.y);
                    var shrink = Mathf.Clamp01(1f - height / (SpawnHeight * 1.2f));
                    body.shadow.localScale = new Vector3(shrink, shrink, 1f);
                }
            }
        }

        private void StepArt(float dt)
        {
            var targetAngle = tilt == Tilt.LeftHeavy ? TiltAngle
                : tilt == Tilt.RightHeavy ? -TiltAngle : 0f;
            currentAngle = Mathf.Lerp(currentAngle, targetAngle, 1f - Mathf.Exp(-dt * 6f));
            if (artImage != null)
            {
                artImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, currentAngle);
            }
        }

        private void ApplyTiltVisual(bool immediate)
        {
            var left = LeftWeight;
            var right = RightWeight;
            tilt = left > right ? Tilt.LeftHeavy : right > left ? Tilt.RightHeavy : Tilt.Balanced;

            if (artImage != null)
            {
                Sprite wanted = idleSprite;
                if (tilt == Tilt.LeftHeavy && leftSprite != null) wanted = leftSprite;
                else if (tilt == Tilt.RightHeavy && rightSprite != null) wanted = rightSprite;
                if (wanted != null)
                {
                    artImage.sprite = wanted;
                }
            }

            if (immediate)
            {
                currentAngle = tilt == Tilt.LeftHeavy ? TiltAngle
                    : tilt == Tilt.RightHeavy ? -TiltAngle : 0f;
                if (artImage != null)
                {
                    artImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, currentAngle);
                }
            }
        }
    }

    /// <summary>点托盘取回物品（只有点击触发，拖拽落盘不会误触）。</summary>
    public sealed class ScalePanClick : MonoBehaviour, IPointerClickHandler
    {
        public ScalePhysicsView view;
        public int slot;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (view == null || eventData == null || eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            if (GamePauseContext.ScaleSequenceHold)
            {
                return;
            }

            view.TakeBack(slot);
        }
    }
}
