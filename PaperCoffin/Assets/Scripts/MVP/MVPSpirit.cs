using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 纸灵素材（吴宇桐 第 4 批「纸灵形象定稿」）
    //   八种缝线组合：1=左眼窝 / 2=右眼窝 / 3=额头竖缝
    //   剪影：远处第一次出现；跳脸：失败惩罚；face_1/face_2：全崩开与血泪
    // ======================================================================
    public static class SpiritArt
    {
        const string Dir = "Art/Spirit/";
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        static Sprite Load(string name)
        {
            if (cache.TryGetValue(name, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(Dir + name);
            var sp = tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f))
                : null;
            cache[name] = sp;
            if (sp == null) Debug.LogWarning("[SPIRIT] 缺少素材 " + Dir + name);
            return sp;
        }

        public static Sprite Silhouette => Load("paper_spirit_silhouette");
        public static Sprite Jumpscare => Load("paper_men_jumpscare");
        public static Sprite Rage => Load("paper_spirit_face_1");
        public static Sprite Weep => Load("paper_spirit_face_2");

        /// <summary>按已崩开的缝线取对应脸部：base / open_1 / open_12 / open_123 …</summary>
        public static Sprite Face(bool leftEye, bool rightEye, bool forehead)
        {
            var key = string.Empty;
            if (leftEye) key += "1";
            if (rightEye) key += "2";
            if (forehead) key += "3";
            return string.IsNullOrEmpty(key)
                ? Load("paper_spirit_face_0_base")
                : Load("paper_spirit_face_0_open_" + key);
        }
    }

    // ======================================================================
    // 纸灵出场演出（融合郑瑞航《电话 / 纸灵出场演出方案》）
    //   不瞬移、不闪现：剪影从画面深处缓缓立起，alpha 与身高同步爬升，
    //   最后 0.3 秒压黑，交给对峙界面接脸。
    // ======================================================================
    public static class SpiritStage
    {
        /// <summary>演出进行中（用于外部禁用交互）。</summary>
        public static bool Busy { get; private set; }

        public static IEnumerator Emerge(Transform parent, float duration)
        {
            if (MVPGame.AutoTestMode) yield break;   // 无头自动测试跳过演出

            Busy = true;
            var canvas = UIFactory.CreateCanvas("SpiritStage", 70, parent);

            // 全屏拦截：演出期间不允许点热点/背包，避免"看着它还在翻箱倒柜"。
            var blocker = UIFactory.CreateImage(canvas.transform, "blocker", Vector2.zero, new Vector2(1920, 1080));
            blocker.color = new Color(0f, 0f, 0f, 0f);
            blocker.raycastTarget = true;

            // 暗角：随剪影一起加深。
            var vignette = UIFactory.CreateImage(canvas.transform, "vignette", Vector2.zero, new Vector2(1920, 1080));
            vignette.raycastTarget = false;
            vignette.color = new Color(0f, 0f, 0f, 0f);

            var silhouette = UIFactory.CreateImage(canvas.transform, "silhouette", new Vector2(0f, -430f), new Vector2(140f, 210f));
            silhouette.sprite = SpiritArt.Silhouette;
            silhouette.preserveAspect = true;
            silhouette.raycastTarget = false;
            silhouette.color = new Color(1f, 1f, 1f, 0f);

            var blackout = UIFactory.CreateImage(canvas.transform, "blackout", Vector2.zero, new Vector2(1920, 1080));
            blackout.raycastTarget = false;
            blackout.color = new Color(0f, 0f, 0f, 0f);

            float d = Mathf.Max(0.6f, duration);
            float hold = Mathf.Max(0.35f, d * 0.25f);          // 立定后停顿
            float travel = d - hold;
            float startH = 210f, endH = 620f;
            float startY = -430f, endY = -200f;

            for (float t = 0f; t < travel; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / travel);
                float ease = 1f - Mathf.Pow(1f - k, 2.2f);      // 先慢后稳，像被慢慢推近
                float h = Mathf.Lerp(startH, endH, ease);
                var rt = (RectTransform)silhouette.transform;
                rt.sizeDelta = new Vector2(h * 0.667f, h);
                rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, endY, ease));
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 2.1f) * 0.8f);
                silhouette.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 1.15f) * 0.88f);
                vignette.color = new Color(0f, 0f, 0f, Mathf.Clamp01(k) * 0.42f);
                yield return null;
            }

            // 立定：偏头 2°，像在看你。
            var finalRt = (RectTransform)silhouette.transform;
            finalRt.sizeDelta = new Vector2(endH * 0.667f, endH);
            finalRt.anchoredPosition = new Vector2(0f, endY);
            silhouette.color = new Color(1f, 1f, 1f, 0.88f);
            for (float t = 0f; t < hold; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / hold);
                finalRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, 2f, k));
                vignette.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.42f, 0.55f, k));
                yield return null;
            }

            // 压黑，交给对峙界面。
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                blackout.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / 0.3f));
                yield return null;
            }

            if (canvas != null) Object.Destroy(canvas.gameObject);
            Busy = false;
        }
    }
}
