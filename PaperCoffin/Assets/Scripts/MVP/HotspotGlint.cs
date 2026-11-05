using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 交互点亮点提醒（v3.1）
    //   - 每个当前视向可交互的热点中心，显示一个缓慢呼吸的暖色光圈 + 光点
    //   - 只提示“这里能点”，不显示名称、不画整件物品轮廓，保留观察感
    //   - H 键全局开关；纯脑机扫描时扫描焦点框仍然优先，不冲突
    //   - raycastTarget 全部关闭，绝不拦截热点点击
    // ======================================================================
    public class HotspotGlint : MonoBehaviour
    {
        public static bool HintsEnabled = true;

        static readonly List<HotspotGlint> all = new List<HotspotGlint>();

        Image ring;
        Image dot;
        float phase;

        public static HotspotGlint Create(Transform parent)
        {
            var go = new GameObject("glint", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(48, 48);

            var g = go.AddComponent<HotspotGlint>();
            g.phase = Random.value;

            g.ring = UIFactory.CreateImage(go.transform, "ring", Vector2.zero, new Vector2(44, 44));
            g.ring.sprite = UIFactory.GetRingSprite();
            g.ring.color = new Color(1f, 0.78f, 0.40f, 0.55f);
            g.ring.raycastTarget = false;

            g.dot = UIFactory.CreateImage(go.transform, "dot", Vector2.zero, new Vector2(20, 20));
            g.dot.sprite = UIFactory.GetGlowSprite();
            g.dot.color = new Color(1f, 0.88f, 0.62f, 0.75f);
            g.dot.raycastTarget = false;

            g.Apply(HintsEnabled);
            return g;
        }

        void Awake()
        {
            all.Add(this);
        }

        void OnDestroy()
        {
            all.Remove(this);
        }

        void Update()
        {
            if (!HintsEnabled || ring == null) return;
            // 1.4 秒一次呼吸；每个热点相位不同，避免整屏同步闪烁。
            float breath = 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime * 0.72f + phase) * Mathf.PI * 2f);
            float a = Mathf.Lerp(0.16f, 0.85f, breath);
            ring.color = new Color(1f, 0.76f, 0.38f, a * 0.62f);
            dot.color = new Color(1f, 0.88f, 0.62f, a);
            float s = Mathf.Lerp(0.82f, 1.10f, breath);
            transform.localScale = new Vector3(s, s, 1f);
        }

        void Apply(bool visible)
        {
            if (ring != null) ring.enabled = visible;
            if (dot != null) dot.enabled = visible;
            if (!visible) transform.localScale = Vector3.one;
        }

        public static void ToggleHints()
        {
            HintsEnabled = !HintsEnabled;
            foreach (var g in all)
                if (g != null) g.Apply(HintsEnabled);
            Toast.Show(HintsEnabled ? "交互亮点：开" : "交互亮点：关");
        }
    }
}
