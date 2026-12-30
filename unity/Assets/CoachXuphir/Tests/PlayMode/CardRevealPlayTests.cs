using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CoachXuphir.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>
    /// CardRevealSequence saat Play: setiap SFX berbunyi pada waktu yang sama dengan animasinya (dari timeline yang
    /// sama), Dark System pecah lalu cap POKE NIH, Legend memakai spin slow-mo + riser, fake-out memadamkan glow emas.
    /// </summary>
    public class CardRevealPlayTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<(string id, float t)> played = new List<(string, float)>();
        private SfxPlayer sfx;
        private float t0;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Pemutar sendiri (bukan Instance GameRoot yang mungkin sedang memutar giliran live): cooldown tidak tercampur.
            var go = new GameObject("SfxUji");
            created.Add(go);
            sfx = go.AddComponent<SfxPlayer>();
            sfx.Played += OnPlayed;
            yield return null;
        }

        private void OnPlayed(string id, float t) => played.Add((id, t - t0));

        [TearDown]
        public void TearDown()
        {
            if (sfx != null) sfx.Played -= OnPlayed;
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
            played.Clear();
        }

        private PlayerCardView Card()
        {
            var catalog = PrefabCatalog.Load();
            if (catalog == null || !(catalog.card is PlayerCardView prefab)) { Assert.Ignore("PrefabCatalog.card bukan PlayerCardView"); return null; }
            var c = Object.Instantiate(prefab);
            created.Add(c.gameObject);
            c.transform.position = new Vector3(0, 50, 0);
            c.Prepare(new TurnPlayer { Slot = 0, UserId = "uji-reveal", Name = "Uji Reveal", Role = "mid" }, BootstrapData.Defaults());
            return c;
        }

        private static CardData Data(string tier, int ovr)
        {
            var card = new CardData { Slot = 0, UserId = "uji-reveal", Role = "mid", Tier = tier, Ovr = ovr };
            var v = new[] { 70, 92, 65, 90, 50, 88 };
            for (var i = 0; i < 6; i++) card.Stats.Add(new KeyValuePair<string, int>(PlayerCardView.StatOrder[i], v[i]));
            card.Signature = new Signature { Stat = "makro" };
            return card;
        }

        private IEnumerator Run(PlayerCardView c, CardData card, Transform side = null)
        {
            c.sideTarget = side;
            t0 = Time.time;
            c.BeginReveal(card, BootstrapData.Defaults(), 6.75f, sfx);
            var limit = Time.time + 12f;
            while (c.Busy && Time.time < limit) yield return null;
            Assert.IsFalse(c.Busy, "reveal selesai");
        }

        /// <summary>Setiap cue timeline berbunyi (kecuali dibuang cooldown) dalam satu-dua frame dari waktunya.</summary>
        private void AssertInSync(CardRevealTimeline tl)
        {
            var cues = new List<RevealCue>();
            tl.Cues(new[] { 70, 92, 65, 90, 50, 88 }, cues);
            var pool = played.ToList();
            var missing = new List<string>();
            foreach (var cue in cues)
            {
                var i = pool.FindIndex(p => p.id == cue.Id && Mathf.Abs(p.t - cue.Time) < 0.12f);
                if (i < 0)
                {
                    if (cue.Id != SfxId.OvrCounterTick) missing.Add(cue.ToString());
                    continue;
                }
                pool.RemoveAt(i);
            }
            CollectionAssert.IsEmpty(missing, "SFX tidak sinkron:\n" + string.Join("\n", played.Select(p => $"{p.t:0.00} {p.id}")));
            var ticks = played.Count(p => p.id == SfxId.OvrCounterTick);
            Assert.GreaterOrEqual(ticks, cues.Count(c => c.Id == SfxId.OvrCounterTick) * 0.7f, "tick OVR selama spin");
        }

        [UnityTest]
        public IEnumerator Pro_SFX_sinkron_dengan_animasi_dan_kartu_ke_samping()
        {
            var c = Card();
            var side = new GameObject("Samping").transform;
            created.Add(side.gameObject);
            side.position = new Vector3(1.5f, 50, 0);
            yield return Run(c, Data("pro", 82), side);
            var tl = c.Timeline;
            Assert.AreEqual(1f, tl.Scale, "6 dtk muat di jendela 6,75 dtk");
            AssertInSync(tl);
            Assert.IsTrue(c.MovedToSide);
            Assert.Less(Vector3.Distance(c.transform.position, side.position), 0.01f);
            Assert.AreEqual("82", c.OvrText);
            Assert.AreEqual("92", c.StatValueText(1));
            Assert.IsTrue(played.Any(p => p.id == SfxId.StatTickHigh), "stat ≥ 90 → stat_tick_high");
        }

        [UnityTest]
        public IEnumerator Legend_spin_slowmo_riser_dan_skala_timeline()
        {
            var c = Card();
            yield return Run(c, Data("legend", 96));
            var tl = c.Timeline;
            Assert.Less(tl.Scale, 1f, "Legend 7,4 dtk diskalakan ke 6,75");
            AssertInSync(tl);
            var spin = played.First(p => p.id == SfxId.CardSpinSlowmoLegend).t;
            Assert.AreEqual(spin, played.First(p => p.id == SfxId.LegendRiser).t, 0.02f, "riser bersamaan dengan spin");
            Assert.IsFalse(played.Any(p => p.id == SfxId.CardSpin));
            Assert.IsTrue(c.GlowVisible, "glow emas Legend tetap");
        }

        [UnityTest]
        public IEnumerator Dark_System_pecah_lalu_cap_POKE_NIH()
        {
            var c = Card();
            yield return Run(c, Data("darksystem", 25));
            AssertInSync(c.Timeline);
            Assert.IsTrue(c.Shattered, "kartu pecah");
            Assert.IsTrue(c.PokeVisible, "cap POKE NIH");
            Assert.Greater(played.First(p => p.id == SfxId.PokeStamp).t, played.First(p => p.id == SfxId.DarksystemShatter).t);
            Assert.IsFalse(c.MovedToSide);
            c.Prepare(new TurnPlayer { Slot = 0, UserId = "x", Name = "x", Role = "mid" }, BootstrapData.Defaults());
            Assert.IsFalse(c.Shattered, "Prepare memulihkan kartu");
            Assert.IsFalse(c.PokeVisible);
        }

        [UnityTest]
        public IEnumerator Slider_volume_operator_masuk_ke_mixer()
        {
            var mixer = AudioMix.Mixer;
            if (mixer == null) Assert.Ignore("AudioMixer belum dibuat");
            try
            {
                AudioMix.SetVolumes(1f, 0.5f, 0.25f);
                yield return null;
                Assert.IsTrue(mixer.GetFloat(AudioMix.SfxParam, out var s));
                Assert.AreEqual(-6f + 20f * Mathf.Log10(0.5f), s, 0.05f);
                Assert.IsTrue(mixer.GetFloat(AudioMix.MusicParam, out var m));
                Assert.AreEqual(20f * Mathf.Log10(0.25f), m, 0.05f);
                Assert.IsTrue(mixer.GetFloat(AudioMix.VoiceParam, out var v));
                Assert.AreEqual(0f, v, 0.05f);
            }
            finally
            {
                AudioMix.SetVolumes(1, 1, 1);
            }
        }

        [UnityTest]
        public IEnumerator Fake_out_glow_emas_padam_dengan_fakeout_fail()
        {
            var c = Card();
            c.forceFakeOut = true;
            yield return Run(c, Data("rookie", 45));
            var tl = c.Timeline;
            Assert.IsTrue(tl.FakeOut);
            AssertInSync(tl);
            var fail = played.First(p => p.id == SfxId.FakeoutFail).t;
            Assert.Greater(fail, played.First(p => p.id == SfxId.CardFlipFlash).t, "setelah flip");
            Assert.IsFalse(c.GlowVisible, "glow emas sudah padam");
        }
    }
}
