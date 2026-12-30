using System.Collections.Generic;
using System.Linq;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    // Kriteria: timeline reveal 6 detik sesuai BACA-DULU paket SFX, dan suara dihitung dari angka yang sama dengan
    // animasi (durasi diubah → SFX ikut bergeser).
    public class CardRevealTimelineTests
    {
        private static readonly int[] Stats = { 70, 92, 65, 90, 50, 88 };

        private static List<RevealCue> Cues(CardRevealTimeline tl)
        {
            var list = new List<RevealCue>();
            tl.Cues(Stats, list);
            return list;
        }

        private static float At(List<RevealCue> cues, string id) => cues.First(c => c.Id == id).Time;

        [Test]
        public void Timeline_dasar_sesuai_paket_SFX()
        {
            var tl = CardRevealTimeline.For("pro", false, 0);
            var c = Cues(tl);
            Assert.AreEqual(0f, At(c, SfxId.CardWhooshIn), 1e-4);
            Assert.AreEqual(0.6f, At(c, SfxId.CardQuestionPulse), 1e-4);
            Assert.AreEqual(1.2f, At(c, SfxId.CardSpin), 1e-4);
            Assert.AreEqual(2.8f, At(c, SfxId.CardFlipFlash), 1e-4);
            Assert.AreEqual(2.8f, At(c, "reveal_pro"), 1e-4);
            Assert.AreEqual(3.0f, c.First(x => x.Stat == 0).Time, 1e-4);
            Assert.AreEqual(4.2f, At(c, SfxId.TierStamp), 1e-4);
            Assert.AreEqual(4.6f, At(c, SfxId.CardToSide), 1e-4);
            Assert.AreEqual(6.0f, tl.End, 1e-4);
            Assert.AreEqual(1f, tl.Scale);
        }

        [Test]
        public void Stat_tick_tiap_015_detik_dan_high_untuk_90_ke_atas()
        {
            var c = Cues(CardRevealTimeline.For("rising", false, 0));
            var stats = c.Where(x => x.Stat >= 0).OrderBy(x => x.Stat).ToList();
            Assert.AreEqual(6, stats.Count);
            for (var i = 0; i < 6; i++)
            {
                Assert.AreEqual(3.0f + 0.15f * i, stats[i].Time, 1e-4);
                Assert.AreEqual(Stats[i] >= 90 ? SfxId.StatTickHigh : SfxId.StatTick, stats[i].Id, "stat " + i);
            }
        }

        [Test]
        public void Legend_spin_slowmo_dan_riser_bersamaan()
        {
            var tl = CardRevealTimeline.For("legend", false, 0);
            var c = Cues(tl);
            Assert.AreEqual(1.2f, At(c, SfxId.CardSpinSlowmoLegend), 1e-4);
            Assert.AreEqual(1.2f, At(c, SfxId.LegendRiser), 1e-4);
            Assert.IsFalse(c.Any(x => x.Id == SfxId.CardSpin));
            Assert.AreEqual(3.0f, tl.SpinLength, 1e-4);
            Assert.AreEqual(tl.Flip, At(c, "reveal_legend"), 1e-4);
        }

        [Test]
        public void Jendela_pendek_menggeser_animasi_dan_SFX_sama_rata()
        {
            var full = CardRevealTimeline.For("legend", false, 0);
            var tl = CardRevealTimeline.For("legend", false, 6.75f);
            Assert.Less(tl.Scale, 1f);
            Assert.LessOrEqual(tl.End, 6.75f + 1e-4);
            var a = Cues(full);
            var b = Cues(tl);
            Assert.AreEqual(a.Count, b.Count);
            for (var i = 0; i < a.Count; i++) Assert.AreEqual(a[i].Time * tl.Scale, b[i].Time, 1e-3, a[i].Id);
            // Cue = angka animasi yang sama.
            Assert.AreEqual(tl.Flip, At(b, SfxId.CardFlipFlash), 1e-5);
            Assert.AreEqual(tl.TierStamp, At(b, SfxId.TierStamp), 1e-5);
            Assert.AreEqual(tl.StatAt(3), b.First(x => x.Stat == 3).Time, 1e-5);
        }

        [Test]
        public void Ovr_berganti_selama_spin_melambat_dan_berhenti_saat_flip()
        {
            var tl = CardRevealTimeline.For("mpl", false, 0);
            var ticks = new List<float>();
            tl.OvrTicks(ticks);
            Assert.Greater(ticks.Count, 8);
            Assert.AreEqual(tl.Flip, ticks.Last(), 1e-5);
            Assert.GreaterOrEqual(ticks[0], tl.SpinStart);
            Assert.Greater(ticks[ticks.Count - 2] - ticks[ticks.Count - 3], ticks[1] - ticks[0], "jeda membesar");
            var c = Cues(tl);
            Assert.AreEqual(ticks.Count - 1, c.Count(x => x.Id == SfxId.OvrCounterTick));
            Assert.IsTrue(c.Where(x => x.Id == SfxId.OvrCounterTick).All(x => x.Time >= tl.SpinStart && x.Time < tl.Flip));
        }

        [Test]
        public void Dark_System_pecah_lalu_poke_tanpa_ke_samping()
        {
            var tl = CardRevealTimeline.For("darksystem", true, 0);
            var c = Cues(tl);
            Assert.IsFalse(tl.FakeOut, "Dark System tidak pernah fake-out");
            Assert.AreEqual(tl.Shatter, At(c, SfxId.DarksystemShatter), 1e-5);
            Assert.Greater(At(c, SfxId.PokeStamp), At(c, SfxId.DarksystemShatter));
            Assert.IsFalse(c.Any(x => x.Id == SfxId.CardToSide));
            Assert.AreEqual(tl.Flip, At(c, "reveal_darksystem"), 1e-5);
        }

        [Test]
        public void Fake_out_glow_padam_setelah_flip()
        {
            var tl = CardRevealTimeline.For("rookie", true, 0);
            var c = Cues(tl);
            Assert.IsTrue(tl.FakeOut);
            Assert.Greater(At(c, SfxId.FakeoutFail), tl.Flip);
            Assert.Less(At(c, SfxId.FakeoutFail), tl.StatAt(1));
            Assert.AreEqual(tl.FakeoutFade, At(c, SfxId.FakeoutFail), 1e-5);
            Assert.IsFalse(Cues(CardRevealTimeline.For("rookie", false, 0)).Any(x => x.Id == SfxId.FakeoutFail));
            Assert.IsFalse(CardRevealTimeline.For("legend", true, 0).FakeOut, "Legend asli bukan fake-out");
        }

        [Test]
        public void Fake_out_deterministik_dan_sekitar_25_persen_untuk_rookie_prospect()
        {
            var n = 0;
            for (var i = 0; i < 2000; i++)
            {
                var key = "user" + i + ":" + (40 + i % 30);
                var a = CardRevealTimeline.DecideFakeOut("rookie", key);
                Assert.AreEqual(a, CardRevealTimeline.DecideFakeOut("rookie", key));
                if (a) n++;
                Assert.IsFalse(CardRevealTimeline.DecideFakeOut("pro", key));
                Assert.IsFalse(CardRevealTimeline.DecideFakeOut("darksystem", key));
            }
            Assert.That(n / 2000.0, Is.InRange(0.18, 0.32));
        }

        [Test]
        public void Semua_cue_memakai_id_yang_terdaftar()
        {
            var ids = new HashSet<string>(SfxId.All());
            Assert.AreEqual(SfxId.All().Count(), ids.Count, "id duplikat");
            foreach (var tier in SfxId.Tiers)
            foreach (var fake in new[] { false, true })
                foreach (var cue in Cues(CardRevealTimeline.For(tier, fake, 6.75f)))
                    Assert.IsTrue(ids.Contains(cue.Id), cue.Id);
            Assert.AreEqual(28, ids.Count, "25 file chiptune + door_open, door_close, footstep_wood");
        }
    }
}
