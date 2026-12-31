using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Overlay video promo (ikut terekam): teks layar font pixel putih ber-outline hitam dengan pop kecil,
    /// gelembung komentar, label "30 detik sebelumnya", stempel, badge, kartu CTA, dan subtitle.
    /// Semua elemen dibuat sekali dari timeline lalu tampil/hilang murni dari detik t, jadi setiap frame
    /// rekaman deterministik. Setiap elemen dicek terhadap area aman TikTok; pelanggaran dicatat.
    /// </summary>
    public sealed class PromoOverlay : MonoBehaviour
    {
        public float W = 1080, H = 1920;
        public Rect Safe; // px kanvas, origin kiri-atas, y ke bawah

        private sealed class Element
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public float At, Until;
            public float Pop = 0.2f;
            public float PopFrom = 0.75f;
            public float Rotation;
            public bool Stamp;
            public bool Wobble;
            public Vector2 SlideFrom;
            public string Name;
        }

        private readonly List<Element> elements = new List<Element>();
        private RectTransform root;
        private Image flash;
        private readonly List<(float at, float len)> flashes = new List<(float, float)>();
        public readonly List<string> SafeViolations = new List<string>();
        public int ElementCount => elements.Count;

        private static Sprite rounded;

        public static PromoOverlay Create(Transform parent, PromoTimeline tl)
        {
            var go = new GameObject("PromoOverlay", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            canvas.pixelPerfect = false;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(tl.Width, tl.Height);
            scaler.matchWidthOrHeight = 0.5f;
            var o = go.AddComponent<PromoOverlay>();
            o.W = tl.Width;
            o.H = tl.Height;
            var m = tl.SafeMarginPx;
            o.Safe = Rect.MinMaxRect(tl.SafeLeft * o.W + m, tl.SafeTop * o.H + m, o.W * (1 - tl.SafeRight) - m, o.H * (1 - tl.SafeBottom) - m);
            var rootRt = Ui.Rect(go.transform, "Root", 0, 0, o.W, o.H);
            o.root = rootRt;
            o.flash = Ui.Panel(go.transform, "Flash", 0, 0, o.W, o.H, new Color(1, 1, 1, 0));
            o.Build(tl);
            return o;
        }

        // ---- Bangun dari timeline ----------------------------------------------------------------

        private void Build(PromoTimeline tl)
        {
            foreach (var s in tl.Shots)
            {
                var top = Safe.yMin + 6;
                if (s.Badge != null)
                {
                    var b = Badge(s.Badge.Str("text", ""), (float)s.Badge.Num("at", s.Start), (float)s.Badge.Num("until", s.End), top);
                    top = b.yMax + 18;
                }
                if (s.Label != null) top = LabelStrip(s.Label.Str("text", ""), (float)s.Label.Num("at", s.Start), (float)s.Label.Num("until", s.End), top).yMax + 12;
                foreach (var t in s.Texts) top = TextBlock(t, top).yMax + 12;
                var stampY = Safe.yMin + 20;
                for (var i = 0; i < s.Stamps.Count; i++)
                {
                    var r = Stamp(s.Stamps[i].Lines[0], s.Stamps[i].At, s.Stamps[i].Until, Safe.xMin + 24 + (i % 2) * 40, stampY, i % 2 == 0 ? -7 : 5);
                    stampY = r.yMax + 22;
                }
                if (s.Comment != null)
                    Comment(s.Comment.Str("user", tl.Username), s.Comment.Str("text", ""), (float)s.Comment.Num("at", s.Start), (float)s.Comment.Num("until", s.End), s.Comment.Str("place", "middle"));
                if (s.Cta != null)
                {
                    var lines = new List<string>();
                    foreach (var l in s.Cta.Arr("lines")) if (l is string ls) lines.Add(ls);
                    Cta(lines, (float)s.Cta.Num("at", s.Start), (float)s.Cta.Num("until", s.End));
                }
            }
            foreach (var (cue, voice) in tl.AllVoices()) pendingSubs.Add((cue, voice));
        }

        private readonly List<(PromoTimeline.Cue cue, PromoTimeline.Voice voice)> pendingSubs = new List<(PromoTimeline.Cue, PromoTimeline.Voice)>();

        /// <summary>Subtitle dibuat setelah panjang audio diketahui (dari mixer).</summary>
        public void BuildSubtitles(PromoTimeline tl, System.Func<string, float> lengthOf)
        {
            foreach (var (cue, voice) in pendingSubs)
            {
                var len = lengthOf(voice.Id);
                if (len <= 0) len = 2;
                Subtitle(tl.SpeakerLabel(voice.Speaker), voice.Text, tl.SpeakerColor(voice.Speaker), cue.At, cue.At + len + tl.SubtitleHold);
            }
            pendingSubs.Clear();
        }

        public void Flash(float at, float seconds = 0.25f) => flashes.Add((at, seconds));

        private static int ScaleFor(string style)
        {
            switch (style)
            {
                case "huge": return 13;
                case "small": return 5;
                default: return 8;
            }
        }

        /// <summary>Pilih skala terbesar (≤ maks) yang membuat teks muat lebar area aman dalam ≤ maxLines baris.</summary>
        private List<string> Fit(string text, int maxScale, int minScale, int maxLines, float width, out int scale)
        {
            for (scale = maxScale; scale > minScale; scale--)
            {
                var lines = PixelFont.Wrap(text, Mathf.FloorToInt(width / scale) - 2);
                var ok = lines.Count <= maxLines;
                foreach (var l in lines) if ((PixelFont.Measure(l) + 2) * scale > width) ok = false;
                if (ok) return lines;
            }
            return PixelFont.Wrap(text, Mathf.FloorToInt(width / scale) - 2);
        }

        private Rect TextBlock(PromoTimeline.TextItem item, float top)
        {
            var maxScale = ScaleFor(item.Style);
            var width = Safe.width;
            var y = top;
            var rect = new Rect(Safe.center.x, top, 0, 0);
            if (item.Paragraph)
            {
                var text = string.Join(" ", item.Lines);
                var lines = Fit(text, maxScale, 3, item.Style == "huge" ? 3 : 4, width, out var scale);
                var tex = PixelFont.Render(lines, Color.white, Color.black, 1);
                var e = TextImage("Text", tex, scale, Safe.center.x, y + tex.height * scale / 2f, item.At, item.Until);
                return Bounds(e);
            }
            // Baris per baris (lineTimes): setiap baris pop sendiri.
            var common = maxScale;
            foreach (var l in item.Lines)
            {
                Fit(l, maxScale, 3, 1, width, out var s);
                common = Mathf.Min(common, s);
            }
            for (var i = 0; i < item.Lines.Count; i++)
            {
                var lines = PixelFont.Wrap(item.Lines[i], Mathf.FloorToInt(width / common) - 2);
                var tex = PixelFont.Render(lines, Color.white, Color.black, 1);
                var at = i < item.LineTimes.Count ? item.LineTimes[i] : item.At;
                var e = TextImage("Line" + i, tex, common, Safe.center.x, y + tex.height * common / 2f, at, item.Until);
                var b = Bounds(e);
                rect = i == 0 ? b : Rect.MinMaxRect(Mathf.Min(rect.xMin, b.xMin), rect.yMin, Mathf.Max(rect.xMax, b.xMax), b.yMax);
                y = b.yMax + 4;
            }
            return rect;
        }

        private Rect LabelStrip(string text, float at, float until, float top)
        {
            var lines = Fit(text, 8, 4, 1, Safe.width - 60, out var scale);
            var tex = PixelFont.Render(lines, Color.white, Color.black, 1);
            var h = tex.height * scale + 40;
            var go = Panel("Label", Safe.center.x, top + h / 2f, Safe.width, h, new Color(0.06f, 0.06f, 0.09f, 0.82f));
            AddImage(go.Rt, tex, scale, 0, 0);
            Track(go, at, until, pop: 0.22f);
            return Bounds(go);
        }

        private Rect Stamp(string text, float at, float until, float x, float y, float rot)
        {
            var red = new Color(0.86f, 0.12f, 0.14f);
            var lines = new List<string> { PixelFont.Normalize(text) };
            var scale = 5;
            var tex = PixelFont.Render(lines, red, new Color(1, 0.93f, 0.88f), 1);
            var w = tex.width * scale + 44;
            var h = tex.height * scale + 30;
            var e = Panel("Stamp_" + text, x + w / 2f, y + h / 2f, w, h, new Color(1, 0.95f, 0.9f, 0.92f), red, 7);
            AddImage(e.Rt, tex, scale, 0, 0);
            e.Rotation = rot;
            e.Stamp = true;
            Track(e, at, until, pop: 0.16f, popFrom: 2.2f);
            return Bounds(e);
        }

        private Rect Badge(string text, float at, float until, float top)
        {
            var gold = new Color(1f, 0.79f, 0.2f);
            var lines = Fit(text, 7, 4, 1, Safe.width - 80, out var scale);
            var tex = PixelFont.Render(lines, new Color(0.25f, 0.12f, 0.02f), new Color(1f, 0.95f, 0.7f), 1);
            var w = tex.width * scale + 64;
            var h = tex.height * scale + 44;
            var e = Panel("Badge", Safe.center.x, top + h / 2f, w, h, gold, new Color(0.55f, 0.32f, 0.02f), 8);
            AddImage(e.Rt, tex, scale, 0, 0);
            e.Wobble = true;
            Track(e, at, until, pop: 0.2f, popFrom: 2.4f);
            return Bounds(e);
        }

        private void Comment(string user, string text, float at, float until, string place)
        {
            var maxW = Mathf.Min(Safe.width - 20, 820);
            var userLines = new List<string> { PixelFont.Normalize(user) };
            var userTex = PixelFont.Render(userLines, new Color(1f, 0.85f, 0.45f), new Color(0, 0, 0, 0.9f), 1);
            var textLines = PixelFont.Wrap(text, Mathf.FloorToInt((maxW - 150) / 5f) - 2);
            var textTex = PixelFont.Render(textLines, Color.white, Color.black, 1);
            var contentW = Mathf.Max(userTex.width * 4, textTex.width * 5);
            var w = Mathf.Min(maxW, contentW + 150);
            var h = Mathf.Max(112, userTex.height * 4 + textTex.height * 5 + 46);
            // "middle" (bawaan): di atas area subtitle; "top": tepat di bawah batas atas area aman.
            var y = place == "top" ? Safe.yMin + 20 : Safe.yMax - 300 - h;
            var e = Panel("Comment", Safe.xMin + 10 + w / 2f, y + h / 2f, w, h, new Color(0.02f, 0.02f, 0.04f, 0.62f));
            // Avatar bulat warna role EXP dengan inisial.
            var av = Panel("Avatar", 0, 0, 76, 76, new Color(0.95f, 0.45f, 0.2f), null, 0, e.Rt);
            av.Rt.anchorMin = av.Rt.anchorMax = new Vector2(0, 1);
            av.Rt.anchoredPosition = new Vector2(20 + 38, -18 - 38);
            av.Rt.GetComponent<UnityEngine.UI.Image>().sprite = Circle;
            var ini = PixelFont.Render(new List<string> { user.Length > 0 ? char.ToUpperInvariant(user[0]).ToString() : "?" }, Color.white, new Color(0.4f, 0.15f, 0.05f), 1);
            AddImage(av.Rt, ini, 5, 0, 0);
            var u = AddImage(e.Rt, userTex, 4, 0, 0);
            u.anchorMin = u.anchorMax = new Vector2(0, 1);
            u.pivot = new Vector2(0, 1);
            u.anchoredPosition = new Vector2(112, -16);
            var tx = AddImage(e.Rt, textTex, 5, 0, 0);
            tx.anchorMin = tx.anchorMax = new Vector2(0, 1);
            tx.pivot = new Vector2(0, 1);
            tx.anchoredPosition = new Vector2(112, -16 - userTex.height * 4 - 10);
            e.SlideFrom = new Vector2(-60, 0);
            Track(e, at, until, pop: 0.2f, popFrom: 0.9f);
        }

        private void Cta(List<string> lines, float at, float until)
        {
            var gold = new Color(1f, 0.79f, 0.2f);
            var w = Safe.width - 20;
            var head = Fit(lines.Count > 0 ? lines[0] : "", 11, 5, 1, w - 80, out var s1);
            var sub = Fit(lines.Count > 1 ? lines[1] : "", 7, 4, 2, w - 80, out var s2);
            var t1 = PixelFont.Render(head, Color.white, Color.black, 1);
            var t2 = PixelFont.Render(sub, gold, Color.black, 1);
            var h = t1.height * s1 + t2.height * s2 + 140;
            var cy = Safe.center.y + 60;
            var e = Panel("CTA", Safe.center.x, cy, w, h, new Color(0.07f, 0.05f, 0.12f, 0.93f), gold, 8);
            var a = AddImage(e.Rt, t1, s1, 0, 0);
            a.anchoredPosition = new Vector2(0, h / 2f - 66 - t1.height * s1 / 2f);
            var b = AddImage(e.Rt, t2, s2, 0, 0);
            b.anchoredPosition = new Vector2(0, -h / 2f + 46 + t2.height * s2 / 2f);
            // Pil "LIVE" merah di sudut kiri atas kartu.
            var live = PixelFont.Render(new List<string> { "LIVE" }, Color.white, new Color(0.4f, 0, 0), 1);
            var pill = Panel("Live", 0, 0, live.width * 4 + 36, live.height * 4 + 20, new Color(0.93f, 0.1f, 0.25f), null, 0, e.Rt);
            pill.Rt.anchorMin = pill.Rt.anchorMax = new Vector2(0, 1);
            pill.Rt.anchoredPosition = new Vector2(28 + pill.Rt.sizeDelta.x / 2f, -pill.Rt.sizeDelta.y / 2f + 18);
            AddImage(pill.Rt, live, 4, 0, 0);
            e.Wobble = true;
            Track(e, at, until, pop: 0.24f, popFrom: 0.6f);
        }

        private void Subtitle(string speaker, string text, Color color, float at, float until)
        {
            var width = Safe.width - 20;
            var lines = PixelFont.Wrap(text, Mathf.FloorToInt(width / 4f) - 2);
            var scale = 4;
            if (lines.Count > 3)
            {
                scale = 3;
                lines = PixelFont.Wrap(text, Mathf.FloorToInt(width / 3f) - 2);
            }
            var tex = PixelFont.Render(lines, color, Color.black, 1);
            var tag = PixelFont.Render(new List<string> { speaker ?? "" }, color, Color.black, 1);
            var h = tex.height * scale + tag.height * 3 + 8;
            var top = Safe.yMax - h;
            var go = new GameObject("Sub_" + speaker, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Mathf.Max(tex.width * scale, tag.width * 3), h);
            rt.anchoredPosition = new Vector2(Safe.center.x, -(top + h / 2f));
            var a = AddImage(rt, tag, 3, 0, 0);
            a.anchoredPosition = new Vector2(0, h / 2f - tag.height * 3 / 2f);
            var b = AddImage(rt, tex, scale, 0, 0);
            b.anchoredPosition = new Vector2(0, -h / 2f + tex.height * scale / 2f);
            var e = new Element { Rt = rt, Group = go.AddComponent<CanvasGroup>(), Name = "Sub" };
            Track(e, at, until, pop: 0.1f, popFrom: 0.92f);
        }

        // ---- Primitif -------------------------------------------------------------------------

        private Element TextImage(string name, Texture2D tex, int scale, float cx, float cy, float at, float until)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(tex.width * scale, tex.height * scale);
            rt.anchoredPosition = new Vector2(cx, -cy);
            var raw = go.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            var e = new Element { Rt = rt, Group = go.AddComponent<CanvasGroup>(), Name = name };
            Track(e, at, until);
            return e;
        }

        private static RectTransform AddImage(RectTransform parent, Texture2D tex, int scale, float x, float y)
        {
            var go = new GameObject("Img", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(tex.width * scale, tex.height * scale);
            rt.anchoredPosition = new Vector2(x, y);
            var raw = go.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            return rt;
        }

        private Element Panel(string name, float cx, float cy, float w, float h, Color fill, Color? border = null, float borderPx = 0, RectTransform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent != null ? parent : root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, -cy);
            if (border != null && borderPx > 0)
            {
                var bg = go.AddComponent<Image>();
                bg.sprite = Rounded;
                bg.type = UnityEngine.UI.Image.Type.Sliced;
                bg.color = border.Value;
                bg.raycastTarget = false;
                var inner = new GameObject("Fill", typeof(RectTransform));
                var irt = (RectTransform)inner.transform;
                irt.SetParent(rt, false);
                Ui.Stretch(irt, borderPx);
                var img = inner.AddComponent<Image>();
                img.sprite = Rounded;
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.color = fill;
                img.raycastTarget = false;
            }
            else
            {
                var img = go.AddComponent<Image>();
                img.sprite = Rounded;
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.color = fill;
                img.raycastTarget = false;
            }
            return new Element { Rt = rt, Group = parent == null ? go.AddComponent<CanvasGroup>() : null, Name = name };
        }

        private void Track(Element e, float at, float until, float pop = 0.2f, float popFrom = 0.75f)
        {
            e.At = at;
            e.Until = until;
            e.Pop = pop;
            e.PopFrom = popFrom;
            elements.Add(e);
            CheckSafe(e);
            e.Rt.gameObject.SetActive(false);
        }

        private Rect Bounds(Element e)
        {
            var p = e.Rt.anchoredPosition;
            var s = e.Rt.sizeDelta;
            return new Rect(p.x - s.x / 2f, -p.y - s.y / 2f, s.x, s.y);
        }

        private void CheckSafe(Element e)
        {
            var b = Bounds(e);
            if (e.Rotation != 0)
            {
                // Kotak miring: pakai lingkaran luar supaya pasti.
                var ext = Mathf.Abs(Mathf.Sin(e.Rotation * Mathf.Deg2Rad)) * Mathf.Max(b.width, b.height) / 2f;
                b = Rect.MinMaxRect(b.xMin - ext, b.yMin - ext, b.xMax + ext, b.yMax + ext);
            }
            var lim = Rect.MinMaxRect(Safe.xMin - 24.5f, Safe.yMin - 24.5f, Safe.xMax + 24.5f, Safe.yMax + 24.5f);
            if (b.xMin < lim.xMin || b.yMin < lim.yMin || b.xMax > lim.xMax || b.yMax > lim.yMax)
                SafeViolations.Add($"{e.Name} {b} di luar area aman {lim} ({e.At:0.00}-{e.Until:0.00} dtk)");
        }

        /// <summary>Kotak semua elemen yang tampil di detik t (untuk tes area aman).</summary>
        public List<Rect> VisibleRects(float t)
        {
            var list = new List<Rect>();
            foreach (var e in elements) if (t >= e.At && t < e.Until) list.Add(Bounds(e));
            return list;
        }

        // ---- Per frame -------------------------------------------------------------------------

        public void Apply(float t)
        {
            foreach (var e in elements)
            {
                var on = t >= e.At && t < e.Until;
                if (e.Rt.gameObject.activeSelf != on) e.Rt.gameObject.SetActive(on);
                if (!on) continue;
                var k = (t - e.At) / Mathf.Max(0.01f, e.Pop);
                float scale;
                if (k >= 1) scale = 1;
                else if (e.PopFrom > 1) scale = Mathf.Lerp(e.PopFrom, 1, Ease.OutCubic(k)); // stempel menghantam
                else scale = k < 0.6f ? Mathf.Lerp(e.PopFrom, 1.1f, Ease.OutCubic(k / 0.6f)) : Mathf.Lerp(1.1f, 1f, (k - 0.6f) / 0.4f);
                var rot = e.Rotation;
                if (e.Wobble && k >= 1) rot += 2.2f * Mathf.Sin((t - e.At) * 5f);
                e.Rt.localScale = Vector3.one * scale;
                e.Rt.localRotation = Quaternion.Euler(0, 0, rot);
                if (e.Group != null) e.Group.alpha = e.SlideFrom != Vector2.zero ? Mathf.Clamp01(k * 2) : 1;
            }
            var a = 0f;
            foreach (var (at, len) in flashes)
                if (t >= at && t < at + len) a = Mathf.Max(a, 1 - (t - at) / len);
            flash.color = new Color(1, 1, 1, a * 0.85f);
        }

        // ---- Sprite ---------------------------------------------------------------------------

        private static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;
                const int size = 64, r = 18;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                    {
                        var dx = Mathf.Max(0, Mathf.Max(r - x, x - (size - 1 - r)));
                        var dy = Mathf.Max(0, Mathf.Max(r - y, y - (size - 1 - r)));
                        var d = Mathf.Sqrt(dx * dx + dy * dy);
                        var a = Mathf.Clamp01(r - d + 0.5f);
                        px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return rounded;
            }
        }

        private static Sprite circle;

        private static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                    {
                        var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                        px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(size / 2f - d) * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                circle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return circle;
            }
        }
    }
}
