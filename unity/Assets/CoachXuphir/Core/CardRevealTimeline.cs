using System;
using System.Collections.Generic;

namespace CoachXuphir.Core
{
    /// <summary>Id efek suara (nama file tanpa "sfx_"). Konstanta supaya tidak ada string baru per Play.</summary>
    public static class SfxId
    {
        public const string CardWhooshIn = "card_whoosh_in";
        public const string CardQuestionPulse = "card_question_pulse";
        public const string CardSpin = "card_spin";
        public const string CardSpinSlowmoLegend = "card_spin_slowmo_legend";
        public const string LegendRiser = "legend_riser";
        public const string OvrCounterTick = "ovr_counter_tick";
        public const string CardFlipFlash = "card_flip_flash";
        public const string StatTick = "stat_tick";
        public const string StatTickHigh = "stat_tick_high";
        public const string TierStamp = "tier_stamp";
        public const string CardToSide = "card_to_side";
        public const string DraftedStamp = "drafted_stamp";
        public const string DarksystemShatter = "darksystem_shatter";
        public const string PokeStamp = "poke_stamp";
        public const string FakeoutFail = "fakeout_fail";
        public const string GiftSmall = "gift_small";
        public const string GiftBig = "gift_big";
        public const string EnergyFull = "energy_full";
        public const string DoorOpen = "door_open";
        public const string DoorClose = "door_close";
        public const string FootstepWood = "footstep_wood";

        public static readonly string[] Tiers = { "darksystem", "rookie", "prospect", "rising", "pro", "mpl", "legend" };
        private static readonly Dictionary<string, string> reveal = new Dictionary<string, string>();

        static SfxId()
        {
            foreach (var t in Tiers) reveal[t] = "reveal_" + t;
        }

        /// <summary>"reveal_&lt;tier&gt;" (string dibuat sekali; tier tak dikenal → reveal_rookie).</summary>
        public static string Reveal(string tier) => tier != null && reveal.TryGetValue(tier, out var id) ? id : reveal["rookie"];

        /// <summary>
        /// Id yang belum punya file: boleh klip kosong, dilewati tanpa error.
        /// TODO(audio): door_close menyusul. Taruh <c>Assets/Audio/SFX/sfx/sfx_door_close.wav</c> (atau .mp3) lalu menu
        /// Coach Xuphir → Audio → Siapkan SFX + Mixer: klip terisi sendiri, tanpa ubah kode (RoomView sudah memutarnya).
        /// </summary>
        public static readonly string[] Placeholders = { DoorClose };

        /// <summary>Semua id yang dipakai kode (25 file paket chiptune + pintu + langkah kaki).</summary>
        public static IEnumerable<string> All()
        {
            yield return CardWhooshIn;
            yield return CardQuestionPulse;
            yield return CardSpin;
            yield return CardSpinSlowmoLegend;
            yield return LegendRiser;
            yield return OvrCounterTick;
            yield return CardFlipFlash;
            foreach (var t in Tiers) yield return Reveal(t);
            yield return StatTick;
            yield return StatTickHigh;
            yield return TierStamp;
            yield return CardToSide;
            yield return DraftedStamp;
            yield return DarksystemShatter;
            yield return PokeStamp;
            yield return FakeoutFail;
            yield return GiftSmall;
            yield return GiftBig;
            yield return EnergyFull;
            yield return DoorOpen;
            yield return DoorClose;
            yield return FootstepWood;
        }
    }

    /// <summary>Satu suara di timeline reveal: detik sejak kartu mulai terbang.</summary>
    public struct RevealCue
    {
        public float Time;
        public string Id;
        /// <summary>Indeks stat (0..5) untuk stat_tick, selain itu -1.</summary>
        public int Stat;

        public override string ToString() => $"{Time:0.00} {Id}";
    }

    /// <summary>
    /// Timeline CardRevealSequence (6 detik dasar). Animasi kartu DAN jadwal suara dihitung dari angka yang sama di
    /// sini, jadi bila satu durasi diubah, SFX ikut bergeser. Dasar (detik):
    /// 0.0 kartu terbang dari meja · 0.6 "?" berdenyut · 1.2 spin (Legend: slow-mo 3 dtk) · 2.8 flip + reveal tier ·
    /// 3.0 stat satu per satu tiap 0,15 dtk · 4.2 cap tier · 4.6 kartu ke samping (Dark System: pecah, lalu cap POKE NIH).
    /// Bila jendela reveal dari server lebih pendek, semua waktu diskalakan sama rata.
    /// </summary>
    public sealed class CardRevealTimeline
    {
        // Angka dasar (detik). Bisa diubah dari satu tempat ini.
        public const float BaseWhooshIn = 0f;
        public const float BaseWhooshLength = 0.5f;
        public const float BaseQuestionPulse = 0.6f;
        public const float BaseSpinStart = 1.2f;
        public const float BaseSpinLength = 1.6f;
        public const float BaseLegendSpinLength = 3.0f;
        public const float BaseStatsAfterFlip = 0.2f;
        public const float BaseStatStep = 0.15f;
        public const float BaseStatFill = 0.25f;
        public const float BaseTierStampAfterFlip = 1.4f;
        public const float BaseToSideAfterFlip = 1.8f;
        public const float BaseToSideLength = 0.6f;
        public const float BaseEndAfterFlip = 3.2f;
        public const float BaseFakeoutFadeAfterFlip = 0.25f;
        public const float BasePokeAfterShatter = 0.55f;
        public const float BaseShatterLength = 1.1f;
        public const int StatCount = 6;

        public string Tier { get; private set; }
        public bool Legend { get; private set; }
        public bool DarkSystem { get; private set; }
        public bool FakeOut { get; private set; }
        /// <summary>Faktor skala (≤ 1) bila jendela reveal lebih pendek dari timeline dasar.</summary>
        public float Scale { get; private set; } = 1f;

        public float WhooshIn { get; private set; }
        public float WhooshLength { get; private set; }
        public float QuestionPulse { get; private set; }
        public float SpinStart { get; private set; }
        public float SpinLength { get; private set; }
        public float Flip { get; private set; }
        public float StatsStart { get; private set; }
        public float StatStep { get; private set; }
        public float StatFill { get; private set; }
        public float TierStamp { get; private set; }
        public float ToSide { get; private set; }
        public float ToSideLength { get; private set; }
        public float End { get; private set; }
        /// <summary>Fake-out: glow emas padam (setelah flip).</summary>
        public float FakeoutFade { get; private set; }
        /// <summary>Dark System: kartu pecah (menggantikan "ke samping").</summary>
        public float Shatter { get; private set; }
        public float ShatterLength { get; private set; }
        public float PokeStamp { get; private set; }

        public float StatAt(int i) => StatsStart + i * StatStep;

        /// <summary>Timeline untuk tier ini; <paramref name="available"/> = detik yang tersedia (≤ 0: tanpa batas).</summary>
        public static CardRevealTimeline For(string tier, bool fakeOut, float available)
        {
            var t = new CardRevealTimeline
            {
                Tier = tier,
                Legend = tier == "legend",
                DarkSystem = tier == "darksystem",
                FakeOut = fakeOut && tier != "legend" && tier != "darksystem",
            };
            var spin = t.Legend ? BaseLegendSpinLength : BaseSpinLength;
            var flip = BaseSpinStart + spin;
            var end = flip + BaseEndAfterFlip;
            var s = available > 0 && available < end ? Math.Max(0.5f, available / end) : 1f;
            t.Scale = s;
            t.WhooshIn = BaseWhooshIn * s;
            t.WhooshLength = BaseWhooshLength * s;
            t.QuestionPulse = BaseQuestionPulse * s;
            t.SpinStart = BaseSpinStart * s;
            t.SpinLength = spin * s;
            t.Flip = flip * s;
            t.StatsStart = (flip + BaseStatsAfterFlip) * s;
            t.StatStep = BaseStatStep * s;
            t.StatFill = BaseStatFill * s;
            t.TierStamp = (flip + BaseTierStampAfterFlip) * s;
            t.ToSide = (flip + BaseToSideAfterFlip) * s;
            t.ToSideLength = BaseToSideLength * s;
            t.End = end * s;
            t.FakeoutFade = (flip + BaseFakeoutFadeAfterFlip) * s;
            t.Shatter = t.ToSide;
            t.ShatterLength = BaseShatterLength * s;
            t.PokeStamp = (flip + BaseToSideAfterFlip + BasePokeAfterShatter) * s;
            return t;
        }

        /// <summary>
        /// Waktu angka OVR berganti selama spin ("mesin slot" melambat): jeda membesar dari 0,05 ke 0,24 dtk.
        /// Angka terakhir (nilai asli) muncul tepat saat flip.
        /// </summary>
        public void OvrTicks(List<float> into)
        {
            into.Clear();
            var t = SpinStart;
            var end = Flip;
            while (true)
            {
                var k = (t - SpinStart) / Math.Max(0.001f, end - SpinStart);
                var gap = (0.05f + 0.19f * k * k) * Scale;
                if (t + gap >= end - 0.02f * Scale) break;
                into.Add(t);
                t += gap;
            }
            into.Add(end);
        }

        /// <summary>Semua suara reveal, urut waktu. <paramref name="stats"/> = nilai 6 stat sesuai urutan kartu.</summary>
        public void Cues(IList<int> stats, List<RevealCue> into, List<float> ovrTicks = null)
        {
            into.Clear();
            Add(into, WhooshIn, SfxId.CardWhooshIn);
            Add(into, QuestionPulse, SfxId.CardQuestionPulse);
            if (Legend)
            {
                Add(into, SpinStart, SfxId.CardSpinSlowmoLegend);
                Add(into, SpinStart, SfxId.LegendRiser);
            }
            else Add(into, SpinStart, SfxId.CardSpin);
            var ticks = ovrTicks ?? new List<float>();
            OvrTicks(ticks);
            // Tick terakhir = flip, tertutup kilatan flip.
            for (var i = 0; i < ticks.Count - 1; i++) Add(into, ticks[i], SfxId.OvrCounterTick);
            Add(into, Flip, SfxId.CardFlipFlash);
            Add(into, Flip, SfxId.Reveal(Tier));
            if (FakeOut) Add(into, FakeoutFade, SfxId.FakeoutFail);
            for (var i = 0; i < StatCount; i++)
            {
                var v = stats != null && i < stats.Count ? stats[i] : 0;
                into.Add(new RevealCue { Time = StatAt(i), Id = v >= 90 ? SfxId.StatTickHigh : SfxId.StatTick, Stat = i });
            }
            Add(into, TierStamp, SfxId.TierStamp);
            if (DarkSystem)
            {
                Add(into, Shatter, SfxId.DarksystemShatter);
                Add(into, PokeStamp, SfxId.PokeStamp);
            }
            else Add(into, ToSide, SfxId.CardToSide);
            into.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        private static void Add(List<RevealCue> into, float t, string id) => into.Add(new RevealCue { Time = t, Id = id, Stat = -1 });

        /// <summary>
        /// Fake-out diputuskan klien (server tidak tahu): Rookie/Prospect, ±25%, deterministik dari kunci kartu supaya
        /// kartu yang sama selalu sama.
        /// </summary>
        public static bool DecideFakeOut(string tier, string key, double chance = 0.25)
        {
            if (tier != "rookie" && tier != "prospect") return false;
            unchecked
            {
                var h = 2166136261u;
                foreach (var ch in key ?? "") h = (h ^ ch) * 16777619u;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h % 10000u) / 10000.0 < chance;
            }
        }
    }
}
