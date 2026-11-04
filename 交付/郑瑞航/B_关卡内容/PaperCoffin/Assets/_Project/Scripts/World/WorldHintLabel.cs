using System.Collections;
using PaperCoffin.Game.UI;
using TMPro;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 世界空间飘字。用来替代弹窗——「锁门提示」「盒中有一把钥匙」这类反馈
    /// 全部写在环境里，不用模态对话框打断沉浸。
    ///
    /// 一次只显示一条（后到者顶掉前一条）。文案在物体旁边向上飘出并淡出，
    /// 全程 <c>Mathf.Lerp</c>，无单帧跳变。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldHintLabel : MonoBehaviour
    {
        [Tooltip("文本组件。骨架期用世界空间的 TextMeshPro，不依赖 Canvas")]
        [SerializeField]
        private TMP_Text label;

        [Header("时序（秒）")]
        [SerializeField]
        private float fadeInDuration = 0.18f;

        [Tooltip("完全显示的停留时间")]
        [SerializeField]
        private float holdDuration = 1.2f;

        [SerializeField]
        private float fadeOutDuration = 0.45f;

        [Header("动画")]
        [Tooltip("飘出距离（世界单位）")]
        [SerializeField]
        private float riseDistance = 0.9f;

        private Coroutine routine;
        private Vector3 basePosition;
        private UIManager uiManager;
        private bool uiResolved;

        private void Awake()
        {
            if (label == null)
            {
                label = GetComponentInChildren<TMP_Text>(true);
            }

            if (label == null)
            {
                // 屏幕空间架构下提示统一走 UIManager.ShowNotice；这里只是没有 3D 兜底文本，
                // 不再禁用组件，否则连 UI 提示也会一起失效。
                Debug.LogWarning("[PaperCoffin] WorldHintLabel 没有绑定 TMP_Text，将只走 HUD 提示条。", this);
                return;
            }

            label.alpha = 0f;
        }

        /// <summary>在某世界坐标处飘出一句话。</summary>
        public void Show(string message, Vector3 worldPosition)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            // 屏幕空间架构下，3D 飘字看不见：统一转到 HUD 底部提示条。
            // 保留原 3D 路径作为兜底（例如没有 UIManager 的独立测试场景）。
            if (!uiResolved)
            {
                uiManager = FindAnyObjectByType<UIManager>();
                uiResolved = true;
            }

            if (uiManager != null)
            {
                uiManager.ShowNotice(message);
                return;
            }

            if (!enabled || label == null)
            {
                return;
            }

            if (routine != null)
            {
                StopCoroutine(routine);
            }

            basePosition = worldPosition;
            label.text = message;
            routine = StartCoroutine(PlayRoutine());
        }

        /// <summary>在某个锚点物体处飘出一句话。</summary>
        public void ShowAt(string message, Transform anchor)
        {
            if (anchor == null)
            {
                return;
            }

            Show(message, anchor.position);
        }

        /// <summary>立刻收起（切区域前调用，避免飘字跨房间残留）。</summary>
        public void HideImmediate()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }

            if (label != null)
            {
                label.alpha = 0f;
            }
        }

        private void LateUpdate()
        {
            if (label == null || label.alpha <= 0.001f)
            {
                return;
            }

            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            // 第一人称下飘字要始终正对镜头，否则侧墙上那扇门的提示会被看成一条线。
            label.rectTransform.rotation = cam.transform.rotation;
        }

        private IEnumerator PlayRoutine()
        {
            var rect = label.rectTransform;

            // 淡入 + 上浮第一段
            var t = 0f;
            while (t < fadeInDuration)
            {
                t += Time.deltaTime;
                var k = Mathf.Clamp01(t / fadeInDuration);
                label.alpha = Mathf.Lerp(0f, 1f, k);
                rect.position = basePosition + new Vector3(0f, Mathf.Lerp(0f, riseDistance * 0.3f, k), 0f);
                yield return null;
            }

            label.alpha = 1f;
            var holdStart = basePosition + new Vector3(0f, riseDistance * 0.3f, 0f);

            // 停留（仍缓慢上浮）
            t = 0f;
            while (t < holdDuration)
            {
                t += Time.deltaTime;
                var k = Mathf.Clamp01(t / holdDuration);
                rect.position = Vector3.Lerp(holdStart, basePosition + new Vector3(0f, riseDistance * 0.75f, 0f), k);
                yield return null;
            }

            // 淡出 + 上浮第二段
            t = 0f;
            var fadeStart = rect.position;
            var fadeEnd = basePosition + new Vector3(0f, riseDistance, 0f);
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                var k = Mathf.Clamp01(t / fadeOutDuration);
                label.alpha = Mathf.Lerp(1f, 0f, k);
                rect.position = Vector3.Lerp(fadeStart, fadeEnd, k);
                yield return null;
            }

            label.alpha = 0f;
            routine = null;
        }
    }
}
