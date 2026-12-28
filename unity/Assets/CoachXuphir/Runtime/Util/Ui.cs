using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Pembantu uGUI. Koordinat memakai sistem layar 1080×1920 dengan titik (0,0) di kiri atas dan
    /// y ke bawah, sama seperti tabel zona aman di PRD.
    /// </summary>
    public static class Ui
    {
        private static Font font;

        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Rect yang berpusat (pivot 0,5) di titik (cx, cy).</summary>
        public static RectTransform Centered(Transform parent, string name, float cx, float cy, float w, float h)
        {
            var rt = Rect(parent, name, cx - w / 2, cy - h / 2, w, h);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        public static void Stretch(RectTransform rt, float inset = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        public static Image Panel(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image Fill(Transform parent, string name, Color color, float inset = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Stretch(rt, inset);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string name, float x, float y, float w, float h, string text, int size,
            TextAnchor anchor = TextAnchor.MiddleLeft, Color? color = null, FontStyle style = FontStyle.Normal, bool bestFit = false)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = anchor;
            t.color = color ?? Palette.TextMain;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            if (bestFit)
            {
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.Max(10, size / 3);
                t.resizeTextMaxSize = size;
            }
            return t;
        }

        public static Shadow Outline(Graphic g, Color? color = null, float dist = 2f)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = color ?? new Color(0, 0, 0, 0.85f);
            o.effectDistance = new Vector2(dist, -dist);
            return o;
        }

        /// <summary>Bar horizontal: latar + isi (Image Filled). Kembalikan isi untuk diatur fillAmount-nya.</summary>
        public static Image Bar(Transform parent, string name, float x, float y, float w, float h, Color bg, Color fill)
        {
            var back = Panel(parent, name, x, y, w, h, bg);
            var f = Fill(back.transform, "Fill", fill);
            f.sprite = WhiteSprite;
            f.type = Image.Type.Filled;
            f.fillMethod = Image.FillMethod.Horizontal;
            f.fillOrigin = 0;
            f.fillAmount = 0;
            return f;
        }

        private static Sprite whiteSprite;

        /// <summary>Sprite putih 4x4; Image.Type.Filled butuh sprite.</summary>
        public static Sprite WhiteSprite
        {
            get
            {
                if (whiteSprite != null) return whiteSprite;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "White" };
                var px = new Color32[16];
                for (var i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply();
                whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100);
                whiteSprite.name = "White";
                return whiteSprite;
            }
        }

        /// <summary>Canvas world-space berukuran <paramref name="sizePx"/> piksel, <paramref name="metersPerPx"/> meter per piksel.</summary>
        public static Canvas WorldCanvas(Transform parent, string name, Vector2 sizePx, float metersPerPx, int sortingOrder = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizePx;
            rt.localScale = Vector3.one * metersPerPx;
            return canvas;
        }

        public static RawImage Raw(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var n = name.Trim().TrimStart('@');
            return n.Length == 0 ? "?" : char.ToUpperInvariant(n[0]).ToString();
        }

        public static string Clip(string s, int max)
            => string.IsNullOrEmpty(s) || s.Length <= max ? s ?? "" : s.Substring(0, max - 1) + "…";
    }
}
