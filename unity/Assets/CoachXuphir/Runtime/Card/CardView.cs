using System;
using Random = UnityEngine.Random;
using System.Collections;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Kontrak kartu pemain. Kartu asli: <see cref="PlayerCardView"/> (player_card.glb, prefab di PrefabCatalog.card).
    /// <see cref="CardView"/> adalah kartu cadangan buatan kode bila prefab belum ada. Gambar di kartu memakai potret
    /// avatar blocky pemain (<see cref="AvatarPortraitRenderer"/>), bukan foto profil TikTok.
    /// Sumbu +Z kartu menjauhi penonton.
    /// </summary>
    public abstract class CardViewBase : MonoBehaviour
    {
        /// <summary>Animasi kartu sedang berjalan (turn.done menunggu sampai selesai).</summary>
        public bool Busy { get; protected set; }

        /// <summary>Studio potret avatar (diisi GameRoot). Null = kartu tanpa potret (ikon role).</summary>
        public AvatarPortraitRenderer portraits;
        /// <summary>Slot RenderTexture potret yang dipakai kartu ini (0/1 = slot kartu giliran).</summary>
        public int portraitSlot;

        /// <summary>Avatar pemain (id katalog) dan ekspresinya untuk potret.</summary>
        public string AvatarId { get; protected set; }
        public PlayerExpression PortraitExpression { get; protected set; } = PlayerExpression.Normal;
        /// <summary>Tier yang sedang dipakai untuk latar potret (null sebelum reveal).</summary>
        protected string portraitTier;
        protected string userId;
        protected string role;

        /// <summary>Sebelum reveal: isi identitas penonton, sembunyikan kartu.</summary>
        public abstract void Prepare(TurnPlayer player, BootstrapData data);

        /// <summary>
        /// Pasang avatar yang SAMA dengan yang dipilih AvatarSelector/pool untuk pemain ini. Bila potret sudah tampil
        /// (avatar diganti pool di tengah giliran), potret dirender ulang.
        /// </summary>
        public void SetAvatar(string avatarId, PlayerExpression expression = PlayerExpression.Normal)
        {
            var changed = avatarId != AvatarId;
            AvatarId = avatarId;
            if (portraitTier == null) PortraitExpression = expression;
            if (changed && portraitTier != null) RefreshPortrait(true);
        }

        /// <summary>Render potret (latar tier) bila ada yang berubah. <paramref name="head"/>: crop kepala juga.</summary>
        protected void RenderPortrait(string tier, bool head)
        {
            portraitTier = tier;
            RefreshPortrait(head);
        }

        /// <summary>Ekspresi avatar di potret berganti (hanya saat beda: satu render).</summary>
        protected void ChangePortraitExpression(PlayerExpression e)
        {
            if (e == PortraitExpression) return;
            PortraitExpression = e;
            if (portraitTier != null) RefreshPortrait(false);
        }

        private void RefreshPortrait(bool head)
        {
            if (portraits == null || string.IsNullOrEmpty(AvatarId))
            {
                OnPortrait(null, null);
                return;
            }
            var p = portraits.RenderPortrait(portraitSlot, AvatarId, PortraitExpression, portraitTier, userId);
            var h = head ? portraits.RenderHead(portraitSlot, AvatarId, portraitTier) : null;
            OnPortrait(p, head ? h : portraits.HeadTexture(portraitSlot));
        }

        /// <summary>Tekstur potret 512² dan crop kepala 128² siap dipasang (null = tidak ada avatar).</summary>
        protected virtual void OnPortrait(Texture portrait, Texture head) { }

        protected void ResetPortrait(TurnPlayer player)
        {
            portraitTier = null;
            AvatarId = null;
            PortraitExpression = PlayerExpression.Normal;
            userId = player?.UserId;
            role = player?.Role;
            if (portraits != null) portraits.Invalidate(portraitSlot);
        }

        /// <summary>Tujuan "kartu ke samping" (kartu tunggal); null = tetap di tempat (Double Scout).</summary>
        [NonSerialized] public Transform sideTarget;

        /// <summary>Uji: paksa fake-out pada reveal berikutnya (null = diputuskan <see cref="CardRevealTimeline.DecideFakeOut"/>).</summary>
        [NonSerialized] public bool? forceFakeOut;

        /// <summary>Timeline reveal terakhir (sama dengan yang dipakai animasi dan SFX).</summary>
        public CardRevealTimeline Timeline { get; protected set; }

        /// <summary>Kartu sudah bergeser ke samping selama reveal (TurnPresenter tidak perlu menggesernya lagi).</summary>
        public bool MovedToSide { get; protected set; }

        /// <summary>Kartu berputar, frame tier menyala, stat terisi satu per satu (CardRevealSequence).</summary>
        public abstract IEnumerator Reveal(CardData card, BootstrapData data, float seconds, SfxPlayer sfx);

        /// <summary>
        /// Mulai animasi reveal. Kartu diaktifkan dulu: Unity menolak StartCoroutine pada objek nonaktif,
        /// dan Prepare menyembunyikan kartu. Pakai ini, jangan StartCoroutine(Reveal(...)) langsung.
        /// </summary>
        public void BeginReveal(CardData card, BootstrapData data, float seconds, SfxPlayer sfx)
        {
            gameObject.SetActive(true);
            if (!gameObject.activeInHierarchy)
            {
                Debug.LogWarning($"[CoachXuphir] kartu '{name}' tidak bisa tampil: parent-nya nonaktif.");
                return;
            }
            StopAllCoroutines();
            Busy = true;
            StartCoroutine(Reveal(card, data, seconds, sfx));
        }

        /// <summary>Hasil draft: logo/nama tim dicap ke kartu dan teks hasil ditampilkan.</summary>
        public abstract void ApplyResult(TurnResultData result, BootstrapData data, SfxPlayer sfx);

        public abstract void Hide(float seconds);
    }

    public sealed class CardView : CardViewBase
    {
        private const float PxToM = 0.001f;
        private static readonly Vector2 Size = new Vector2(600, 900);

        private Transform pivot;
        private Renderer slab;
        private Material slabMat;
        private RectTransform front;
        private Image stripe;
        private RawImage photo;
        private Text photoInitial;
        private Text ovr;
        private Text ovrCaption;
        private Text tierLabel;
        private GameObject boosted;
        private Text nameLabel;
        private Text roleLabel;
        private readonly List<StatRow> rows = new List<StatRow>();
        private RectTransform stamp;
        private Image stampBg;
        private Text stampText;
        private Text resultText;
        private ParticleSystem sparkles;
        private Text glitchText;

        private string tier;
        private float frameGlow;
        private Vector2 frontBase;

        private sealed class StatRow
        {
            public string Id;
            public Text Label;
            public Image Bar;
            public Text Value;
        }

        public static CardView Create(Transform parent, string name = "Card")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var card = go.AddComponent<CardView>();
            card.Build();
            go.SetActive(false);
            return card;
        }

        private void Build()
        {
            pivot = new GameObject("Pivot").transform;
            pivot.SetParent(transform, false);
            var slabGo = Mats.Primitive(PrimitiveType.Cube, "Slab", pivot, Vector3.zero, new Vector3(0.62f, 0.92f, 0.03f), Color.gray);
            slab = slabGo.GetComponent<Renderer>();
            slabMat = Mats.LitInstance(Color.gray, "CardFrame");
            slab.sharedMaterial = slabMat;

            // Sisi depan (menghadap penonton, -Z).
            var fc = Ui.WorldCanvas(pivot, "Front", Size, PxToM, 10);
            fc.transform.localPosition = new Vector3(0, 0, -0.017f);
            front = (RectTransform)fc.transform;
            frontBase = Vector2.zero;
            var f = fc.transform;
            Ui.Fill(f, "Inner", new Color(0.07f, 0.075f, 0.09f, 1f), 16);
            stripe = Ui.Panel(f, "TierStripe", 16, 16, 568, 14, Color.gray);
            photo = Ui.Raw(f, "Photo", 36, 46, 190, 190, Color.gray);
            photoInitial = Ui.Label(photo.transform, "Initial", 0, 0, 190, 190, "?", 110, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ovr = Ui.Label(f, "Ovr", 330, 30, 240, 160, "", 150, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);
            Ui.Outline(ovr, new Color(0, 0, 0, 0.9f), 3);
            ovrCaption = Ui.Label(f, "OvrCaption", 330, 178, 240, 36, "OVR", 30, TextAnchor.MiddleRight, Palette.TextDim, FontStyle.Bold);
            tierLabel = Ui.Label(f, "Tier", 236, 206, 334, 52, "", 42, TextAnchor.MiddleRight, Color.white, FontStyle.Bold, bestFit: true);
            var boostBg = Ui.Panel(f, "Boosted", 240, 50, 120, 36, Palette.Accent);
            Ui.Label(boostBg.transform, "Text", 0, 0, 120, 36, "BOOSTED", 22, TextAnchor.MiddleCenter, Palette.Ink, FontStyle.Bold);
            boosted = boostBg.gameObject;
            nameLabel = Ui.Label(f, "Name", 36, 252, 528, 62, "", 50, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold, bestFit: true);
            roleLabel = Ui.Label(f, "Role", 36, 314, 528, 44, "", 32, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            Ui.Panel(f, "Divider", 36, 366, 528, 3, new Color(1, 1, 1, 0.12f));
            for (var i = 0; i < 6; i++)
            {
                var y = 380 + i * 66;
                rows.Add(new StatRow
                {
                    Label = Ui.Label(f, "StatLabel" + i, 36, y, 210, 60, "", 32, TextAnchor.MiddleLeft, Palette.TextMain),
                    Bar = Ui.Bar(f, "StatBar" + i, 250, y + 20, 220, 22, new Color(1, 1, 1, 0.1f), Color.white),
                    Value = Ui.Label(f, "StatValue" + i, 478, y, 86, 60, "", 40, TextAnchor.MiddleRight, Color.white, FontStyle.Bold),
                });
            }
            resultText = Ui.Label(f, "Result", 30, 790, 540, 96, "", 34, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(resultText);

            stamp = Ui.Centered(f, "TeamStamp", 300, 560, 440, 140);
            stamp.localRotation = Quaternion.Euler(0, 0, 12);
            stampBg = stamp.gameObject.AddComponent<Image>();
            stampBg.raycastTarget = false;
            var stampInner = Ui.Fill(stamp, "Border", Color.white, 0);
            stampInner.color = new Color(1, 1, 1, 0.9f);
            var stampFill = Ui.Fill(stamp, "Fill", Color.gray, 8);
            stampText = Ui.Label(stampFill.transform, "Text", 0, 0, 424, 124, "", 76, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Stretch(stampText.rectTransform);
            Ui.Outline(stampText, new Color(0, 0, 0, 0.8f), 3);
            stampBg.color = Color.clear;
            stamp.gameObject.SetActive(false);

            glitchText = Ui.Label(f, "Glitch", 0, 380, 600, 400, "", 60, TextAnchor.MiddleCenter, Palette.TierAccent("darksystem").WithAlpha(0.8f), FontStyle.Bold);
            glitchText.enabled = false;

            // Sisi belakang.
            var bc = Ui.WorldCanvas(pivot, "Back", Size, PxToM, 10);
            bc.transform.localPosition = new Vector3(0, 0, 0.017f);
            bc.transform.localRotation = Quaternion.Euler(0, 180, 0);
            Ui.Fill(bc.transform, "Inner", Palette.Hex("#141821"), 16);
            var logo = Ui.Label(bc.transform, "Logo", 0, 300, 600, 300, "SCOUT\nXUPHIR", 96, TextAnchor.MiddleCenter, Palette.Accent, FontStyle.Bold);
            Ui.Outline(logo);

            sparkles = BuildSparkles(pivot);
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
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.playOnAwake = false;
            var emission = ps.emission;
            emission.rateOverTime = 60;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.66f, 0.96f, 0.01f);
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

        public override void Prepare(TurnPlayer player, BootstrapData data)
        {
            ResetPortrait(player);
            StopAllCoroutines();
            Busy = false;
            tier = null;
            frameGlow = 0;
            gameObject.SetActive(false);
            transform.localScale = Vector3.one;
            pivot.localRotation = Quaternion.Euler(0, 180, 0);
            pivot.localScale = Vector3.one;
            front.anchoredPosition = frontBase;
            var roleColor = Palette.Role(player.Role);
            photo.texture = null;
            photo.color = roleColor * 0.8f;
            photoInitial.text = Ui.Initials(player.Name);
            photoInitial.enabled = true;
            nameLabel.text = Ui.Clip(player.Name, 24);
            roleLabel.text = $"{Palette.RoleShort(player.Role)}  ·  {data.RoleLabel(player.Role)}";
            roleLabel.color = roleColor;
            ovr.text = "";
            ovrCaption.enabled = false;
            tierLabel.text = "";
            boosted.SetActive(false);
            stamp.gameObject.SetActive(false);
            resultText.text = "";
            glitchText.enabled = false;
            for (var i = 0; i < rows.Count; i++)
            {
                var id = i < data.Stats.Count ? data.Stats[i].Id : "";
                rows[i].Id = id;
                rows[i].Label.text = data.StatLabel(id);
                rows[i].Label.color = Palette.TextMain;
                rows[i].Value.text = "";
                rows[i].Bar.fillAmount = 0;
            }
            stripe.color = Color.gray;
            slabMat.SetColor(Mats.ColorId, Palette.Hex("#2A2E38"));
            slabMat.SetColor(Mats.EmissionId, Color.black);
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public override IEnumerator Reveal(CardData card, BootstrapData data, float seconds, SfxPlayer sfx)
        {
            Busy = true;
            gameObject.SetActive(true);
            seconds = Mathf.Max(1.5f, seconds);
            var flip = seconds * 0.16f;
            var perStat = seconds * 0.095f;
            var ovrDur = seconds * 0.16f;

            // 1. Kartu muncul dan berputar (dari sisi belakang, 1,5 putaran).
            // Kartu cadangan: urutan suara ringkas (kartu glb memakai CardRevealSequence lengkap).
            Timeline = CardRevealTimeline.For(card.Tier, false, seconds);
            sfx?.Play(SfxId.CardWhooshIn);
            sfx?.Play(SfxId.CardSpin);
            pivot.localScale = Vector3.one * 0.2f;
            yield return Tween.Run(flip, k =>
            {
                pivot.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Ease.OutBack(Mathf.Clamp01(k * 1.6f)));
                pivot.localRotation = Quaternion.Euler(0, Mathf.Lerp(540f, 0f, k), 0);
            }, Ease.OutCubic);

            // 2. Frame tier menyala, potret avatar dengan latar tier.
            tier = card.Tier;
            RenderPortrait(tier, false);
            var frame = Palette.Tier(tier);
            var accent = Palette.TierAccent(tier);
            stripe.color = accent;
            slabMat.SetColor(Mats.ColorId, frame);
            yield return Tween.Run(seconds * 0.06f, k => frameGlow = k);

            // 3. Stat terisi satu per satu.
            var sig = card.Signature?.Stat;
            foreach (var row in rows)
            {
                var value = card.Stat(row.Id);
                var color = value >= 90 ? Palette.TierAccent("pro") : value <= 40 ? Palette.Hex("#E0533D") : Color.white;
                row.Bar.color = color;
                sfx?.Play(value >= 90 ? SfxId.StatTickHigh : SfxId.StatTick);
                yield return Tween.Run(perStat, k =>
                {
                    var v = Mathf.RoundToInt(Mathf.Lerp(30, value, k));
                    row.Value.text = v.ToString();
                    row.Bar.fillAmount = Mathf.InverseLerp(30, 99, v);
                }, Ease.OutCubic);
                row.Value.color = color;
            }

            // 4. OVR terakhir.
            ovrCaption.enabled = true;
            yield return Tween.Run(ovrDur * 0.6f, k => ovr.text = Mathf.RoundToInt(Mathf.Lerp(30, card.Ovr, k)).ToString(), Ease.OutCubic);
            ovr.text = card.Ovr.ToString();
            ovr.color = accent;
            tierLabel.text = data.TierLabel(tier).ToUpperInvariant();
            tierLabel.color = accent;
            boosted.SetActive(card.Boosted);
            ChangePortraitExpression(PlayerReactions.ForTier(tier).Expression);
            sfx?.Play(SfxId.Reveal(tier));
            sfx?.Play(SfxId.TierStamp);
            foreach (var row in rows)
                if (row.Id == sig) row.Label.text = "★ " + data.StatLabel(row.Id);
            if (tier == "mpl" || tier == "legend")
            {
                var main = sparkles.main;
                main.startColor = new ParticleSystem.MinMaxGradient(accent, Color.white);
                var em = sparkles.emission;
                em.rateOverTime = tier == "legend" ? 140 : 60;
                sparkles.Play();
            }
            if (tier == "darksystem") glitchText.enabled = true;
            yield return Tween.Run(ovrDur * 0.4f, k => pivot.localScale = Vector3.one * (1 + 0.08f * Ease.Pulse(k)));
            Busy = false;
        }

        protected override void OnPortrait(Texture portrait, Texture head)
        {
            if (portrait == null) return;
            photo.texture = portrait;
            photo.color = Color.white;
            photoInitial.enabled = false;
        }

        public override void ApplyResult(TurnResultData result, BootstrapData data, SfxPlayer sfx)
        {
            resultText.text = result.Text ?? "";
            var bad = result.Outcome == "poke" || result.Outcome == "fail";
            resultText.color = bad ? Palette.Hex("#FF6B5B") : Color.white;
            if (result.Team == null) return;
            var team = data.Team(result.Team);
            var color = Palette.Hex(team?.Color, Palette.Accent);
            stampText.text = data.TeamName(result.Team);
            stamp.Find("Fill").GetComponent<Image>().color = color;
            if (gameObject.activeInHierarchy) StartCoroutine(Stamp(sfx));
            else stamp.gameObject.SetActive(true);
        }

        private IEnumerator Stamp(SfxPlayer sfx)
        {
            Busy = true;
            stamp.gameObject.SetActive(true);
            stamp.localScale = Vector3.one * 2.2f;
            yield return Tween.Run(0.28f, k => stamp.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, k), Ease.OutCubic);
            sfx?.Play(SfxId.DraftedStamp);
            yield return Tween.Run(0.15f, k => stamp.localScale = Vector3.one * (1 + 0.06f * Ease.Pulse(k)));
            Busy = false;
        }

        public override void Hide(float seconds)
        {
            if (!gameObject.activeInHierarchy) return;
            StopAllCoroutines();
            Busy = false;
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
            if (tier == null) return;
            var accent = Palette.TierAccent(tier);
            switch (tier)
            {
                case "legend":
                {
                    // Hitam-emas beranimasi.
                    var k = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
                    slabMat.SetColor(Mats.ColorId, Color.Lerp(Palette.Tier("legend"), accent, k * 0.8f));
                    slabMat.SetColor(Mats.EmissionId, accent * (0.25f + 0.5f * k) * frameGlow);
                    break;
                }
                case "darksystem":
                {
                    // Hitam retak + glitch merah.
                    var glitch = Mathf.Repeat(Time.time * 7.3f, 1f) < 0.12f;
                    slabMat.SetColor(Mats.EmissionId, glitch ? accent * 0.9f * frameGlow : Color.black);
                    stripe.color = glitch ? accent : Palette.Hex("#3A0D0D");
                    front.anchoredPosition = glitch ? frontBase + new Vector2(Random.Range(-10f, 10f), Random.Range(-4f, 4f)) : frontBase;
                    if (glitchText.enabled) glitchText.text = glitch ? "<b>ERR0R</b>\nDARK SYSTEM" : "";
                    break;
                }
                default:
                {
                    var pulse = tier == "mpl" || tier == "pro" ? 0.35f + 0.15f * Mathf.Sin(Time.time * 4f) : 0.18f;
                    slabMat.SetColor(Mats.EmissionId, accent * pulse * frameGlow);
                    break;
                }
            }
        }

        private void OnDestroy()
        {
            if (slabMat != null) Destroy(slabMat);
        }
    }
}
