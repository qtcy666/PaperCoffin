using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PaperCoffin.MVP
{
    // ========== UI 工厂（动态创建，统一样式） ==========
    public static class UIFactory
    {
        public static Font ChineseFont;
        static Font cached;
        static Sprite ringSprite;

        static Sprite glowSprite;

        /// <summary>热点光点：运行时生成的径向渐变软光晕，白色，靠 Image.color 染色。</summary>
        public static Sprite GetGlowSprite()
        {
            if (glowSprite != null) return glowSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "HotspotGlow";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            glowSprite.name = "HotspotGlow";
            return glowSprite;
        }

        /// <summary>交互点圆环标记：运行时生成，避免依赖美术资源；白色，靠 Image.color 染色。</summary>
        public static Sprite GetRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "HotspotRing";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float outer = Mathf.Clamp01((30f - d) / 2.5f);
                    float inner = Mathf.Clamp01((d - 20f) / 2.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Min(outer, inner) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            ringSprite.name = "HotspotRing";
            return ringSprite;
        }

        public static Font GetFont()
        {
            if (cached != null) return cached;
            cached = Resources.Load<Font>("Fonts/ZCOOLXiaoWei-Regular");
            if (cached == null) cached = Resources.Load<Font>("Fonts/MaShanZheng-Regular");
            if (cached == null) cached = Resources.GetBuiltinResource<Font>("Arial.ttf");
            ChineseFont = cached;
            return cached;
        }

        public static Canvas CreateCanvas(string name, int sortOrder, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return c;
        }

        public static Image CreateImage(Transform parent, string name, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = Color.white;
            return img;
        }

        public static Text CreateText(Transform parent, string name, string content, int fontSize, TextAnchor anchor, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var t = go.GetComponent<Text>();
            t.font = GetFont();
            t.text = content;
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = new Color(0.92f, 0.88f, 0.80f, 1f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Button CreateButton(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Color? bg = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = bg ?? new Color(0.08f, 0.06f, 0.05f, 0.78f);
            img.raycastTarget = true;
            return go.GetComponent<Button>();
        }
    }

    // ========== 提示文本（静态） ==========
    public static class Toast
    {
        static Text text;
        static CoroutineRunner runner;
        static float hideTime = 0f;
        static string current = "";
        static bool started = false;

        static void Ensure()
        {
            if (started) return;
            started = true;
            var go = new GameObject("ToastHost");
            runner = go.AddComponent<CoroutineRunner>();
            Object.DontDestroyOnLoad(go);
            var canvas = UIFactory.CreateCanvas("ToastCanvas", 50, go.transform);
            text = UIFactory.CreateText(canvas.transform, "toast", "", 42, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1600, 160));
            text.raycastTarget = false; // 提示文字绝不拦截点击，否则热区会被它盖住
            text.color = new Color(0.96f, 0.92f, 0.85f, 1f);
        }

        public static void Show(string msg, float dur = 3.2f)
        {
            Ensure();
            text.text = msg;
            current = msg;
            hideTime = Time.unscaledTime + dur;
            runner.StartTask(Blink());
        }

        static IEnumerator Blink()
        {
            var c = text.color;
            while (Time.unscaledTime < hideTime) { text.color = c; yield return null; }
            for (float t = 0; t < 0.4f; t += Time.unscaledDeltaTime) { text.color = new Color(c.r, c.g, c.b, 1 - t / 0.4f); yield return null; }
            if (text.text == current) text.text = "";
        }
    }

    public class CoroutineRunner : MonoBehaviour { public void StartTask(IEnumerator e) => StartCoroutine(e); }

    // ========== 心气 HUD（格 + 积温条） ==========
    public class HeartMeterUI : MonoBehaviour
    {
        Text heartText;
        Image warmthBar;

        public static HeartMeterUI Create(Transform parent, GameState g)
        {
            var go = new GameObject("HeartMeter", typeof(RectTransform), typeof(HeartMeterUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
            rt.pivot = new Vector2(0, 0); rt.anchoredPosition = new Vector2(28, 26);
            rt.sizeDelta = new Vector2(340, 110);

            var ui = go.GetComponent<HeartMeterUI>();
            ui.heartText = UIFactory.CreateText(go.transform, "hearts", "心气 ◆◆", 36, TextAnchor.MiddleLeft, new Vector2(0, 40), new Vector2(300, 44));
            var barBg = UIFactory.CreateImage(go.transform, "barBg", new Vector2(0, -8), new Vector2(300, 26));
            barBg.color = new Color(0.15f, 0.12f, 0.10f, 0.85f);
            ui.warmthBar = UIFactory.CreateImage(go.transform, "barFill", new Vector2(0, -8), new Vector2(300, 26));
            ui.warmthBar.color = new Color(0.78f, 0.30f, 0.16f, 0.95f);
            return ui;
        }

        public void Refresh(GameState g)
        {
            string hearts = "";
            for (int i = 0; i < g.heartMax; i++) hearts += i < g.heart ? "◆" : "◇";
            heartText.text = $"心气 {hearts}";
            heartText.color = g.heart <= 1 ? new Color(0.9f, 0.25f, 0.2f, 1f) : new Color(0.92f, 0.88f, 0.80f, 1f);
            var rt = (RectTransform)warmthBar.transform;
            rt.sizeDelta = new Vector2(300f * Mathf.Clamp01(g.warmth / 100f), 26f);
        }
    }

    // ========== 物品栏 ==========
    public class InventoryUI : MonoBehaviour
    {
        GameState state;
        List<Text> slots = new List<Text>();
        List<Image> icons = new List<Image>();
        static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();

        static Sprite LoadUiSprite(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (spriteCache.TryGetValue(name, out var s)) return s;
            s = Resources.Load<Sprite>("Art/UI/" + name);
            spriteCache[name] = s;
            if (s == null) Debug.LogWarning("[UI] 缺少图标 Resources/Art/UI/" + name);
            return s;
        }

        public static InventoryUI Create(Transform parent, GameState g)
        {
            var go = new GameObject("Inventory", typeof(RectTransform), typeof(InventoryUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0); rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0); rt.anchoredPosition = new Vector2(0, 16);
            rt.sizeDelta = new Vector2(1200, 70);

            var ui = go.GetComponent<InventoryUI>();
            ui.state = g;
            for (int i = 0; i < 12; i++)
            {
                var slot = UIFactory.CreateButton(go.transform, $"slot{i}", new Vector2(-550 + i * 100, 0), new Vector2(88, 60), new Color(0.08f, 0.06f, 0.05f, 0.72f));
                var frame = UIFactory.CreateImage(slot.transform, "frame", Vector2.zero, new Vector2(88, 60));
                frame.sprite = LoadUiSprite("ui_slot_frame");
                frame.raycastTarget = false;
                if (frame.sprite == null) frame.enabled = false;
                var icon = UIFactory.CreateImage(slot.transform, "icon", new Vector2(0, 9), new Vector2(36, 36));
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.enabled = false;
                var t = UIFactory.CreateText(slot.transform, "txt", "", 14, TextAnchor.MiddleCenter, new Vector2(0, -20), new Vector2(84, 18));
                t.raycastTarget = false;
                int idx = i;
                slot.onClick.AddListener(() => ui.Describe(idx));
                ui.slots.Add(t);
                ui.icons.Add(icon);
            }
            return ui;
        }

        void Describe(int idx)
        {
            var list = new List<ItemId>(state.items.Keys);
            if (idx >= list.Count) return;
            var id = list[idx];
            Toast.Show($"{Items.Name(id)}：{Items.Desc(id)}");
        }

        public void Refresh(GameState g)
        {
            var list = new List<ItemId>(g.items.Keys);
            for (int i = 0; i < slots.Count; i++)
            {
                if (i < list.Count)
                {
                    var id = list[i];
                    slots[i].text = Items.Name(id).Length <= 4 ? Items.Name(id) : Items.Name(id).Substring(0, 4);
                    slots[i].color = new Color(0.95f, 0.85f, 0.70f, 1f);
                    var sprite = LoadUiSprite("ui_icon_" + Items.IconKey(id));
                    icons[i].sprite = sprite;
                    icons[i].enabled = sprite != null;
                }
                else
                {
                    slots[i].text = "";
                    icons[i].enabled = false;
                }
            }
        }
    }
}
