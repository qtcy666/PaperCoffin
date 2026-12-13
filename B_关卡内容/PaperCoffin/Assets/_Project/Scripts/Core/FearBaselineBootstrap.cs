using PaperCoffin.Game.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 开场基线自举：保证「打开游戏先测静息基线」，并让结果**在正式构建里也看得见**。
    ///
    /// 之前为什么「没看到」：
    ///   ① CalibrationOverlay 的界面是纯黑 + 0.54 灰的小字，看起来就是黑屏加载页
    ///      （已由 CalibrationOverlay.BuildVisibleScreen 自建高对比度校准屏修复）；
    ///   ② 采不到实时概率时 Succeed() 会静默 Clear() 档案，画面却仍显示「基线已记录」；
    ///   ③ 唯一的证据叠层在 AthenaFearBinding.OnGUI 里被
    ///      「仅 Editor / Development Build」门控，正式 Release 完全不绘制；
    ///   ④ 早期版本只订阅 SceneManager.sceneLoaded，首个场景不会触发评估，
    ///      日志里连 FEAR_BASELINE_BOOT 都没有；现在逐帧轮询激活场景；
    ///   ⑤ 早期版本用 IMGUI 画提示，Release 里不一定渲染；现在与校准屏一样用
    ///      Canvas + TMP（ChineseFontBootstrap 的中文动态字体），已实机验证可见。
    ///
    /// 本组件用 RuntimeInitializeOnLoadMethod 在首个场景加载前创建（无需场景接线）：
    ///   - 正式构建若不是从 Calibration 进来且没有个体档案 → 强制回到校准场景；
    ///   - 进入关卡后显示 ~9 秒的非调试提示，明确写清
    ///     「已应用个体阈值 / 未应用、退回 0.450」。
    /// 编辑器里不做重定向（PlayMode 测试会直接加载 Mansion），但提示仍显示。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FearBaselineBootstrap : MonoBehaviour
    {
        private const string CalibrationScene = "Calibration";
        private const float NoticeSeconds = 9f;

        private static FearBaselineBootstrap instance;

        private string notice = string.Empty;
        private bool redirectDone;
        private bool calibrationSeen;
        private string evaluatedScene = string.Empty;
        private GameObject noticeRoot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("[FearBaselineBootstrap]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FearBaselineBootstrap>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Update()
        {
            // 轮询而非只靠 sceneLoaded：首个场景在 BeforeSceneLoad 阶段订阅时可能已排队，
            // 旧实现因此完全没有留下 FEAR_BASELINE_BOOT 日志，也无法显示提示。
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name == evaluatedScene) return;
            evaluatedScene = scene.name;
            Evaluate(scene);
        }

        private void Evaluate(Scene scene)
        {
            HideNotice();

            if (scene.name == CalibrationScene)
            {
                calibrationSeen = true;
                notice = string.Empty;
                Debug.Log("[PaperCoffin] FEAR_BASELINE_BOOT=CALIBRATION 开场进入静息校准场景。");
                return;
            }

            // 正式构建：打开游戏必须先测量静息基线，不允许从关卡场景直接开局。
            // calibrationSeen 很关键：没接到真头环时校准会「成功但未落档」，
            // 此时应允许沿用 0.450 正常进游戏，否则会被反复拉回校准场景死循环。
            if (!Application.isEditor && !FearBaselineProfile.HasProfile
                && !redirectDone && !calibrationSeen)
            {
                redirectDone = true;
                Debug.Log("[PaperCoffin] FEAR_BASELINE_BOOT=REDIRECT 未校准，强制返回 Calibration 场景。");
                SceneManager.LoadScene(CalibrationScene);
                return;
            }

            notice = FearBaselineProfile.HasProfile
                ? "静息基线已应用 · 紧张阈值 " + FearBaselineProfile.Onset.ToString("0.000")
                  + " · 需持续 " + FearBaselineProfile.HoldSeconds.ToString("0.0") + "s"
                : "未应用个体静息基线 · 沿用默认阈值 0.450"
                  + (Application.isEditor ? "（编辑器请从 Calibration 场景启动）" : "");

            ShowNotice(notice);
            Debug.Log("[PaperCoffin] FEAR_BASELINE_BOOT="
                      + (FearBaselineProfile.HasProfile ? "APPLIED" : "DEFAULT")
                      + " scene=" + scene.name + " " + FearBaselineProfile.Summary());
        }

        /// <summary>与开场校准屏同款 Canvas + TMP，保证 Release 里中文清晰可见。</summary>
        private void ShowNotice(string content)
        {
            var go = new GameObject("[BaselineNotice]", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var root = go.GetComponent<RectTransform>();
            var banner = new GameObject("Banner", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            banner.transform.SetParent(root, false);
            var bannerRect = banner.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0.1f, 0.90f);
            bannerRect.anchorMax = new Vector2(0.9f, 0.975f);
            bannerRect.offsetMin = Vector2.zero;
            bannerRect.offsetMax = Vector2.zero;
            var image = banner.GetComponent<Image>();
            image.color = new Color(0.12f, 0.03f, 0.025f, 0.96f);
            image.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(root, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0.1f, 0.90f);
            textRect.anchorMax = new Vector2(0.9f, 0.975f);
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            var text = textGo.GetComponent<TextMeshProUGUI>();
            var font = ChineseFontBootstrap.ChineseFont;
            if (font != null) text.font = font;
            text.text = content;
            text.fontSize = 34f;
            text.color = new Color(1f, 0.90f, 0.72f, 1f);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;

            noticeRoot = go;
            Destroy(go, NoticeSeconds);
        }

        private void HideNotice()
        {
            if (noticeRoot == null) return;
            Destroy(noticeRoot);
            noticeRoot = null;
        }
    }
}
