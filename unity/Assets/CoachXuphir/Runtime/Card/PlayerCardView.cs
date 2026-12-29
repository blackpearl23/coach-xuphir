using System;
using System.Collections;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CoachXuphir
{
    /// <summary>
    /// Kartu pemain asli dari <c>Assets/UI/Cards/player_card.glb</c> (prefab dibuat menu Coach Xuphir → Kartu).
    /// Hanya Front_&lt;tier&gt; yang aktif; Back (sisi "?") selalu aktif, Core (inti opaque) menutup isi depan saat
    /// kartu terlihat dari belakang. Isi slot (posisi dan ukuran dari card_slots.json, disalin ke
    /// <see cref="fronts"/> saat prefab dibuat) digambar di satu canvas world-space di depan Front:
    /// OVR, ikon + singkatan role, kepala avatar 128² berbingkai warna role, potret avatar 512², nama, tier,
    /// 6 stat dengan bar dinamis (menimpa bar bawaan gambar), dan cap tim.
    /// </summary>
    public sealed class PlayerCardView : CardViewBase
    {
        [Serializable]
        public sealed class SlotRect
        {
            public string name;
            [Tooltip("x0, y0, x1, y1 dalam persen tekstur (dari kiri atas).")]
            public Vector4 pct;
        }

        [Serializable]
        public sealed class FrontLayout
        {
            public string tier;
            public GameObject front;
            [Tooltip("Ukuran quad tekstur (meter).")]
            public Vector2 quadSize;
            [Tooltip("Pusat quad di koordinat lokal kartu Unity (meter).")]
            public Vector2 quadCenter;
            public List<SlotRect> slots = new List<SlotRect>();

            public bool TryGet(string slot, out Vector4 pct)
            {
                foreach (var s in slots)
                    if (s.name == slot) { pct = s.pct; return true; }
                pct = default;
                return false;
            }
        }

        [Tooltip("Pivot putaran kartu. Anaknya model glb, diputar 180° supaya depan (+Z glb) menghadap penonton.")]
        public Transform pivot;
        [Tooltip("Akar model (PlayerCard): canvas slot ditaruh di ruang lokal ini.")]
        public Transform model;
        public GameObject back;
        public GameObject core;
        public List<FrontLayout> fronts = new List<FrontLayout>();
        [Tooltip("Jarak canvas slot di depan permukaan kartu (meter).")]
        public float surfaceOffset = 0.0012f;

        /// <summary>Singkatan stat di kartu (urutan stat1..stat6: MEK, MAK, ROT, TFT, MEN, HPL).</summary>
        public static readonly Dictionary<string, string> StatShort = new Dictionary<string, string>
        {
            ["mekanik"] = "MEK", ["makro"] = "MAK", ["rotasi"] = "ROT", ["teamfight"] = "TFT", ["mental"] = "MEN", ["heropool"] = "HPL",
        };
        public static readonly string[] StatOrder = { "mekanik", "makro", "rotasi", "teamfight", "mental", "heropool" };
        public const int NameMax = 14;
        private const float PxPerM = 2000f;

        private sealed class StatRow
        {
            public string Id;
            public Text Label;
            public Image BarBg;
            public Image Bar;
            public Text Value;
            public RectTransform LabelRt;
            public RectTransform BarRt;
            public int Target;
        }

        private RectTransform canvasRt;
        private Canvas canvas;
        private Text ovr;
        private RectTransform ovrRt;
        private RectTransform roleRt;
        private RawImage roleIcon;
        private Text roleText;
        private RectTransform photoRt;
        private Image photoFrame;
        private RawImage photo;
        private RectTransform portraitRt;
        private RawImage portrait;
        private Text nameLabel;
        private RectTransform nameRt;
        private Text tierLabel;
        private RectTransform tierRt;
        private RectTransform stampRt;
        private RawImage stampDisc;
        private Text stampText;
        private readonly List<StatRow> rows = new List<StatRow>();
        private ParticleSystem sparkles;
        private bool built;
        private string tier;
        private string signature;
        private Vector3 canvasBase;
        private FrontLayout layout;
        private static Texture2D disc;

        public string Tier => tier;
        public FrontLayout ActiveLayout => layout;
        public string OvrText => ovr != null ? ovr.text : null;
        public string NameText => nameLabel != null ? nameLabel.text : null;
        public string TierText => tierLabel != null ? tierLabel.text : null;
        public string RoleText => roleText != null ? roleText.text : null;
        public Texture PortraitShown => portrait != null ? portrait.texture : null;
        public Texture HeadShown => photo != null ? photo.texture : null;
        public string StatValueText(int i) => i >= 0 && i < rows.Count ? rows[i].Value.text : null;
        public string StatLabelText(int i) => i >= 0 && i < rows.Count ? rows[i].Label.text : null;
        public float StatFill(int i) => i >= 0 && i < rows.Count ? rows[i].Bar.fillAmount : 0;
        public bool StampVisible => stampRt != null && stampRt.gameObject.activeSelf;

        private void Awake() => Build();

        public void Build()
        {
            if (built) return;
            built = true;
            if (model == null) model = transform;
            if (pivot == null) pivot = model.parent != null ? model.parent : transform;

            canvas = Ui.WorldCanvas(model, "Slots", new Vector2(800, 1200), 1f / PxPerM, 20);
            canvasRt = (RectTransform)canvas.transform;
            // Canvas UI menghadap -Z; depan kartu glb = +Z, jadi canvas diputar 180°.
            canvasRt.localRotation = Quaternion.Euler(0, 180, 0);
            canvas.gameObject.layer = gameObject.layer;
            var c = canvasRt;

            portrait = Ui.Raw(c, "Portrait", 0, 0, 10, 10, Color.white);
            portraitRt = portrait.rectTransform;

            ovr = Ui.Label(c, "Ovr", 0, 0, 10, 10, "", 150, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(ovr, new Color(0.05f, 0.03f, 0.02f, 0.95f), 4);
            ovrRt = ovr.rectTransform;

            roleRt = Ui.Rect(c, "Role", 0, 0, 10, 10);
            roleIcon = Ui.Raw(roleRt, "Icon", 0, 0, 10, 10, Color.white);
            roleText = Ui.Label(roleRt, "Short", 0, 0, 10, 10, "", 60, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(roleText, new Color(0, 0, 0, 0.9f), 3);

            photoFrame = Ui.Panel(c, "Photo", 0, 0, 10, 10, Color.white);
            photoRt = photoFrame.rectTransform;
            photo = Ui.Raw(photoRt, "Head", 0, 0, 10, 10, Color.white);

            nameLabel = Ui.Label(c, "Name", 0, 0, 10, 10, "", 90, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(nameLabel, new Color(0, 0, 0, 0.9f), 4);
            nameRt = nameLabel.rectTransform;
            tierLabel = Ui.Label(c, "Tier", 0, 0, 10, 10, "", 60, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(tierLabel, new Color(0, 0, 0, 0.9f), 3);
            tierRt = tierLabel.rectTransform;

            for (var i = 0; i < 6; i++)
            {
                var row = new StatRow();
                row.Label = Ui.Label(c, $"Stat{i + 1}Label", 0, 0, 10, 10, "", 40, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
                row.LabelRt = row.Label.rectTransform;
                // Latar gelap menutup bar bawaan gambar, lalu bar dinamis + angka di ujung kanan.
                row.BarBg = Ui.Panel(c, $"Stat{i + 1}Bar", 0, 0, 10, 10, new Color(0.06f, 0.05f, 0.07f, 0.96f));
                row.BarRt = row.BarBg.rectTransform;
                var fill = Ui.Rect(row.BarRt, "FillArea", 0, 0, 10, 10);
                row.Bar = fill.gameObject.AddComponent<Image>();
                row.Bar.raycastTarget = false;
                row.Bar.sprite = Ui.WhiteSprite;
                row.Bar.type = Image.Type.Filled;
                row.Bar.fillMethod = Image.FillMethod.Horizontal;
                row.Bar.fillAmount = 0;
                row.Value = Ui.Label(row.BarRt, "Value", 0, 0, 10, 10, "", 40, TextAnchor.MiddleRight, Color.white, FontStyle.Bold, bestFit: true);
                Ui.Outline(row.Value, new Color(0, 0, 0, 0.9f), 2);
                rows.Add(row);
            }

            stampRt = Ui.Rect(c, "Stamp", 0, 0, 10, 10);
            stampDisc = Ui.Raw(stampRt, "Disc", 0, 0, 10, 10, Color.white);
            Ui.Stretch(stampDisc.rectTransform);
            stampDisc.texture = Disc;
            stampText = Ui.Label(stampRt, "Team", 0, 0, 10, 10, "", 44, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Stretch(stampText.rectTransform, 4);
            Ui.Outline(stampText, new Color(0, 0, 0, 0.9f), 2);
            stampRt.gameObject.SetActive(false);

            sparkles = BuildSparkles(pivot);
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        }

        /// <summary>Lingkaran putih lembut 64² untuk cap tim.</summary>
        private static Texture2D Disc
        {
            get
            {
                if (disc != null) return disc;
                const int n = 64;
                disc = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "StampDisc", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    var a = Mathf.Clamp01((1f - d) * 18f);
                    var edge = d > 0.86f ? 0.75f : 1f;
                    px[y * n + x] = new Color(edge, edge, edge, a);
                }
                disc.SetPixels32(px);
                disc.Apply();
                return disc;
            }
        }

        private static ParticleSystem BuildSparkles(Transform parent)
        {
            var go = new GameObject("Sparkles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 0, -0.03f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            main.playOnAwake = false;
            var emission = ps.emission;
            emission.rateOverTime = 60;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.48f, 0.72f, 0.01f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.Particle();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        // --- Layout per tier ---------------------------------------------------------------------------

        public FrontLayout Layout(string tierId)
        {
            foreach (var f in fronts)
                if (f.tier == tierId) return f;
            return fronts.Count > 0 ? fronts[0] : null;
        }

        /// <summary>Aktifkan Front tier ini saja dan tata semua elemen di slot-nya.</summary>
        public void ApplyLayout(string tierId)
        {
            Build();
            layout = Layout(tierId);
            foreach (var f in fronts)
                if (f.front != null) f.front.SetActive(f == layout);
            if (layout == null) return;
            var w = layout.quadSize.x * PxPerM;
            var h = layout.quadSize.y * PxPerM;
            canvasRt.sizeDelta = new Vector2(w, h);
            canvasRt.localPosition = new Vector3(layout.quadCenter.x, layout.quadCenter.y, SurfaceZ() + surfaceOffset);
            canvasBase = canvasRt.localPosition;

            Place(portraitRt, "portrait", inset: 0.012f);
            Place(ovrRt, "ovr");
            Place(roleRt, "role");
            var rs = roleRt.sizeDelta;
            // Ikon role di kiri (persegi setinggi slot), singkatan di kanan.
            var icon = Mathf.Min(rs.y, rs.x * 0.45f);
            SetRect((RectTransform)roleIcon.transform, 0, (rs.y - icon) / 2, icon, icon);
            SetRect(roleText.rectTransform, icon, 0, rs.x - icon, rs.y);
            Place(photoRt, "photo");
            var ps = photoRt.sizeDelta;
            var border = Mathf.Max(3, Mathf.Min(ps.x, ps.y) * 0.09f);
            var side = Mathf.Min(ps.x, ps.y) - border * 2;
            SetRect(photo.rectTransform, (ps.x - side) / 2, (ps.y - side) / 2, side, side);
            Place(nameRt, "name");
            Place(tierRt, "tier");
            Place(stampRt, "stamp", square: true);
            for (var i = 0; i < rows.Count; i++)
            {
                Place(rows[i].LabelRt, $"stat{i + 1}_label");
                Place(rows[i].BarRt, $"stat{i + 1}_bar");
                var bs = rows[i].BarRt.sizeDelta;
                var pad = bs.y * 0.18f;
                var valueW = bs.x * 0.3f;
                SetRect((RectTransform)rows[i].Bar.transform, pad, bs.y * 0.3f, bs.x - valueW - pad * 2, bs.y * 0.4f);
                SetRect(rows[i].Value.rectTransform, bs.x - valueW - pad, 0, valueW, bs.y);
            }
            FitPortraitUv();
        }

        private float SurfaceZ()
        {
            if (layout?.front == null) return 0.0035f;
            var mf = layout.front.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return 0.0035f;
            var b = mf.sharedMesh.bounds;
            var top = mf.transform.TransformPoint(b.center + new Vector3(0, 0, b.extents.z));
            return model.InverseTransformPoint(top).z;
        }

        private void Place(RectTransform rt, string slot, bool square = false, float inset = 0)
        {
            if (layout == null || !layout.TryGet(slot, out var p))
            {
                rt.gameObject.SetActive(false);
                return;
            }
            var w = canvasRt.sizeDelta.x;
            var h = canvasRt.sizeDelta.y;
            var x0 = p.x / 100f * w;
            var y0 = p.y / 100f * h;
            var x1 = p.z / 100f * w;
            var y1 = p.w / 100f * h;
            if (inset > 0)
            {
                // Sedikit di dalam jendela supaya tepi bingkai gambar tidak tertutup.
                var d = inset * w;
                x0 += d; x1 -= d; y0 += d; y1 -= d;
            }
            if (square)
            {
                var s = Mathf.Min(x1 - x0, y1 - y0);
                var cx = (x0 + x1) / 2;
                var cy = (y0 + y1) / 2;
                x0 = cx - s / 2; x1 = cx + s / 2; y0 = cy - s / 2; y1 = cy + s / 2;
            }
            SetRect(rt, x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Kotak kiri-atas (px) di dalam induk dengan pivot kiri-atas.</summary>
        private static void SetRect(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Potret 512² dipotong ke rasio jendela potret, kepala tetap di atas (potong lebih banyak dari bawah).</summary>
        private void FitPortraitUv()
        {
            var s = portraitRt.sizeDelta;
            if (s.x <= 0 || s.y <= 0) return;
            var aspect = s.x / s.y;
            if (aspect >= 1)
            {
                var hFrac = 1f / aspect;
                var headTop = portraits != null ? portraits.headTop : 0.93f;
                var y0 = Mathf.Clamp(headTop - 0.96f * hFrac, 0, 1 - hFrac);
                portrait.uvRect = new Rect(0, y0, 1, hFrac);
            }
            else
            {
                var wFrac = aspect;
                portrait.uvRect = new Rect((1 - wFrac) / 2, 0, wFrac, 1);
            }
        }

        // --- Isi kartu ---------------------------------------------------------------------------------

        public override void Prepare(TurnPlayer player, BootstrapData data)
        {
            Build();
            StopAllCoroutines();
            Busy = false;
            ResetPortrait(player);
            tier = null;
            signature = null;
            gameObject.SetActive(false);
            transform.localScale = Vector3.one;
            pivot.localRotation = Quaternion.Euler(0, 180, 0);
            pivot.localScale = Vector3.one;
            ApplyLayout("rookie");
            FillIdentity(player?.Name, player?.Role, data);
            ovr.text = "";
            tierLabel.text = "";
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i].Value.text = "";
                rows[i].Bar.fillAmount = 0;
                rows[i].Target = 0;
            }
            stampRt.gameObject.SetActive(false);
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            canvas.enabled = false;
        }

        private void FillIdentity(string displayName, string roleId, BootstrapData data)
        {
            nameLabel.text = ClipName(displayName);
            var roleColor = Palette.Role(roleId);
            roleIcon.texture = RoleIcons.Get(roleId);
            roleIcon.color = Color.Lerp(Color.white, roleColor, 0.2f);
            roleText.text = RoleShort(roleId);
            roleText.color = Color.white;
            photoFrame.color = roleColor;
            photo.texture = RoleIcons.Get(roleId);
            photo.color = Color.white;
            portrait.texture = null;
            portrait.color = new Color(0, 0, 0, 0);
            for (var i = 0; i < rows.Count; i++)
            {
                var id = i < StatOrder.Length ? StatOrder[i] : "";
                rows[i].Id = id;
                rows[i].Label.text = StatShort.TryGetValue(id, out var s) ? s : (data?.StatLabel(id) ?? id).ToUpperInvariant();
                rows[i].Label.color = Color.white;
            }
        }

        /// <summary>Singkatan role di kartu: JG / RM / GL / EXP / MID.</summary>
        public static string RoleShort(string roleId)
        {
            switch (roleId)
            {
                case "jungle": return "JG";
                case "roam": return "RM";
                case "gold": return "GL";
                case "exp": return "EXP";
                case "mid": return "MID";
                default: return "SC";
            }
        }

        /// <summary>Nama maksimal 14 karakter + "..." (auto-shrink lewat best fit).</summary>
        public static string ClipName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            name = name.Trim();
            return name.Length <= NameMax ? name : name.Substring(0, NameMax) + "...";
        }

        private void ApplyTierColors()
        {
            var style = CardTierStyle.For(tier);
            tierLabel.color = style.primary;
            ovr.color = tier == "darksystem" ? Palette.TierAccent("darksystem") : Color.white;
            foreach (var row in rows)
                row.Bar.color = BarColor(row.Target, style);
        }

        /// <summary>Bar ≥ 90 emas, lainnya warna utama tier.</summary>
        public static Color BarColor(int value, CardTierStyle style) => value >= 90 ? Palette.Hex("#FFC93A") : style.primary;

        protected override void OnPortrait(Texture portraitTex, Texture head)
        {
            if (portraitTex != null)
            {
                portrait.texture = portraitTex;
                portrait.color = Color.white;
            }
            if (head != null)
            {
                photo.texture = head;
                photo.color = Color.white;
            }
        }

        /// <summary>Pasang tekstur potret yang sudah ada (Wall of Legend memakai potret kartu yang sedang tampil).</summary>
        public void SetPortraitTextures(Texture portraitTex, Texture head) => OnPortrait(portraitTex, head);

        /// <summary>Tampilkan kartu lengkap tanpa animasi (Wall of Legend, uji).</summary>
        public void ShowInstant(string displayName, string roleId, string tierId, int ovrValue, IList<KeyValuePair<string, int>> stats,
            BootstrapData data, string signatureStat = null, string teamId = null, PlayerExpression? expression = null)
        {
            Build();
            StopAllCoroutines();
            Busy = false;
            gameObject.SetActive(true);
            role = roleId;
            tier = tierId;
            signature = signatureStat;
            ApplyLayout(tierId);
            FillIdentity(displayName, roleId, data);
            canvas.enabled = true;
            pivot.localRotation = Quaternion.identity;
            pivot.localScale = Vector3.one;
            ovr.text = ovrValue.ToString();
            tierLabel.text = TierName(tierId, data);
            for (var i = 0; i < rows.Count; i++)
            {
                var v = Value(stats, rows[i].Id);
                rows[i].Target = v;
                rows[i].Value.text = v.ToString();
                rows[i].Bar.fillAmount = Fill(v);
                if (rows[i].Id == signature) rows[i].Label.text = "★" + rows[i].Label.text;
            }
            ApplyTierColors();
            if (expression.HasValue) PortraitExpression = expression.Value;
            RenderPortrait(tierId, true);
            if (teamId != null) ShowStamp(teamId, data);
            Canvas.ForceUpdateCanvases();
        }

        public static string TierName(string tierId, BootstrapData data) => (data ?? BootstrapData.Defaults()).TierLabel(tierId).ToUpperInvariant();

        private static int Value(IList<KeyValuePair<string, int>> stats, string id)
        {
            if (stats != null)
                foreach (var kv in stats)
                    if (kv.Key == id) return kv.Value;
            return 0;
        }

        /// <summary>Panjang bar = nilai / 99.</summary>
        public static float Fill(int value) => Mathf.Clamp01(value / 99f);

        public override IEnumerator Reveal(CardData card, BootstrapData data, float seconds, Sfx sfx)
        {
            Busy = true;
            Build();
            gameObject.SetActive(true);
            seconds = Mathf.Max(1.5f, seconds);
            var flip = seconds * 0.2f;
            var perStat = seconds * 0.075f;
            var ovrDur = seconds * 0.16f;

            // Tier diketahui: Front tier ini, potret avatar dengan latar tier (render 1) + kepala 128².
            tier = card.Tier;
            signature = card.Signature?.Stat;
            ApplyLayout(tier);
            canvas.enabled = true;
            for (var i = 0; i < rows.Count; i++) rows[i].Target = card.Stat(rows[i].Id);
            ApplyTierColors();
            RenderPortrait(tier, true);

            // 1. Kartu muncul dan berputar dari sisi belakang.
            sfx?.Play(SfxKind.CardFlip);
            pivot.localScale = Vector3.one * 0.3f;
            yield return Tween.Run(flip, k =>
            {
                pivot.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, Ease.OutBack(Mathf.Clamp01(k * 1.5f)));
                pivot.localRotation = Quaternion.Euler(0, Mathf.Lerp(900f, 0f, k), 0);
            }, Ease.OutCubic);
            pivot.localRotation = Quaternion.identity;

            // 2. Stat satu per satu, bar mengisi.
            foreach (var row in rows)
            {
                var value = row.Target;
                sfx?.Play(SfxKind.StatTick, 0.6f);
                yield return Tween.Run(perStat, k =>
                {
                    var v = Mathf.RoundToInt(Mathf.Lerp(0, value, k));
                    row.Value.text = v.ToString();
                    row.Bar.fillAmount = Fill(v);
                }, Ease.OutCubic);
                row.Value.text = value.ToString();
                row.Bar.fillAmount = Fill(value);
                if (row.Id == signature) row.Label.text = "★" + row.Label.text;
            }

            // 3. OVR seperti mesin slot, berhenti di nilai asli.
            yield return Tween.Run(ovrDur * 0.6f, k => ovr.text = Mathf.RoundToInt(Mathf.Lerp(30, card.Ovr, k)).ToString(), Ease.OutCubic);
            ovr.text = card.Ovr.ToString();

            // 4. Teks tier dicap (punch scale) dan ekspresi avatar di potret berganti (render 2, hanya bila berubah).
            tierLabel.text = TierName(tier, data);
            ChangePortraitExpression(PlayerReactions.ForTier(tier).Expression);
            sfx?.Play(tier == "legend" ? SfxKind.LegendHit : tier == "darksystem" || tier == "rookie" ? SfxKind.Fail : SfxKind.OvrHit);
            if (tier == "mpl" || tier == "legend" || tier == "pro")
            {
                var main = sparkles.main;
                var glow = CardTierStyle.For(tier).glow;
                main.startColor = new ParticleSystem.MinMaxGradient(glow, Color.white);
                var em = sparkles.emission;
                em.rateOverTime = tier == "legend" ? 140 : tier == "mpl" ? 70 : 35;
                sparkles.Play();
            }
            yield return Tween.Run(ovrDur * 0.4f, k =>
            {
                tierRt.localScale = Vector3.one * (1 + 0.5f * Ease.Pulse(k));
                pivot.localScale = Vector3.one * (1 + 0.06f * Ease.Pulse(k));
            });
            tierRt.localScale = Vector3.one;
            Busy = false;
        }

        public override void ApplyResult(TurnResultData result, BootstrapData data, Sfx sfx)
        {
            if (result.Team == null) return;
            ShowStamp(result.Team, data);
            if (gameObject.activeInHierarchy) StartCoroutine(Stamp(sfx));
        }

        private void ShowStamp(string teamId, BootstrapData data)
        {
            var team = data?.Team(teamId);
            var color = Palette.Hex(team?.Color, Palette.Accent);
            stampDisc.color = color;
            var name = data != null ? data.TeamName(teamId) : teamId.ToUpperInvariant();
            stampText.text = name.Length > 6 ? name.Substring(0, 6) : name;
            stampRt.gameObject.SetActive(true);
            stampRt.localScale = Vector3.one;
        }

        private IEnumerator Stamp(Sfx sfx)
        {
            Busy = true;
            stampRt.localScale = Vector3.one * 2.4f;
            yield return Tween.Run(0.28f, k => stampRt.localScale = Vector3.one * Mathf.Lerp(2.4f, 1f, k), Ease.OutCubic);
            sfx?.Play(SfxKind.Stamp);
            yield return Tween.Run(0.15f, k => stampRt.localScale = Vector3.one * (1 + 0.08f * Ease.Pulse(k)));
            Busy = false;
        }

        public override void Hide(float seconds)
        {
            if (!gameObject.activeInHierarchy) return;
            StopAllCoroutines();
            Busy = false;
            if (seconds <= 0)
            {
                gameObject.SetActive(false);
                return;
            }
            StartCoroutine(HideRoutine(seconds));
        }

        private IEnumerator HideRoutine(float seconds)
        {
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var from = transform.localScale;
            yield return Tween.Run(seconds, k => transform.localScale = Vector3.Lerp(from, Vector3.zero, k), Ease.InOutCubic);
            gameObject.SetActive(false);
            transform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (tier == null || canvasRt == null) return;
            // Stat signature berdenyut.
            foreach (var row in rows)
                if (row.Id == signature && !string.IsNullOrEmpty(row.Value.text))
                    row.LabelRt.localScale = Vector3.one * (1 + 0.12f * (0.5f + 0.5f * Mathf.Sin(Time.time * 6f)));
            if (tier == "darksystem")
            {
                // Glitch merah: isi kartu bergeser sesaat.
                var glitch = Mathf.Repeat(Time.time * 7.3f, 1f) < 0.1f;
                canvasRt.localPosition = glitch ? canvasBase + new Vector3(UnityEngine.Random.Range(-0.004f, 0.004f), 0, 0) : canvasBase;
                tierLabel.color = glitch ? Color.white : CardTierStyle.For(tier).primary;
            }
        }
    }
}
