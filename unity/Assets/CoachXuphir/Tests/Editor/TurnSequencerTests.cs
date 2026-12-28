using System.Collections.Generic;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    // Kriteria: satu giliran selesai dalam 20 ± 1 detik, termasuk adegan avatar masuk, dan animasi
    // tidak pernah terpotong (Unity membalas turn.done setelah animasi selesai, sebelum timeout 30 dtk).
    public class TurnSequencerTests
    {
        private TestPresenter presenter;
        private TurnSequencer seq;
        private List<(int id, double at)> done;
        private double now;

        [SetUp]
        public void SetUp()
        {
            presenter = new TestPresenter();
            done = new List<(int, double)>();
            seq = new TurnSequencer(presenter, id => done.Add((id, now)));
            // Test logika memakai timeline PRD awal (0/5/9/15/20, timeout 30); timeline config.yaml dites terpisah.
            seq.Timing = Msg.TestTiming();
            now = 100;
        }

        /// <summary>Majukan jam lokal per frame 60 fps.</summary>
        private void Run(double until)
        {
            while (now < until)
            {
                now = System.Math.Min(until, now + 1.0 / 60);
                seq.Tick(now);
            }
        }

        /// <summary>Server: turn.start di t0, card.reveal di +9 dtk, turn.result di +15 dtk.</summary>
        private void ServerTurn(int id, double t0, double durationMs = 20000)
        {
            var k = durationMs / 20000;
            now = t0;
            seq.OnTurnStart(Msg.Start(id, durationMs), now);
            Run(t0 + 9 * k);
            seq.OnCardReveal(Msg.Reveal(id), now);
            Run(t0 + 15 * k);
            seq.OnTurnResult(Msg.Result(id), now);
        }

        [Test]
        public void Urutan_timeline_20_detik()
        {
            ServerTurn(1, 100);
            Run(125);
            CollectionAssert.AreEqual(new[] { "begin:1", "intro:1", "reveal:1", "result:1", "finish:1" }, presenter.Calls);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(1, done[0].id);
        }

        [Test]
        public void Komentar_coach_di_detik_ke_5()
        {
            seq.OnTurnStart(Msg.Start(1), now);
            Run(104.9);
            CollectionAssert.DoesNotContain(presenter.Calls, "intro:1");
            Run(105.05);
            CollectionAssert.Contains(presenter.Calls, "intro:1");
            Assert.AreEqual(TurnPhase.Intro, seq.Phase);
        }

        [Test]
        public void Turn_done_dalam_20_plus_minus_1_detik()
        {
            ServerTurn(1, 100);
            Run(130);
            var length = done[0].at - 100;
            Assert.That(length, Is.InRange(19.0, 21.0), $"panjang giliran {length:0.00} dtk");
            Assert.AreEqual(0, seq.ForcedDone);
        }

        [Test]
        public void Turn_done_tidak_sebelum_durasi_giliran_lewat()
        {
            ServerTurn(1, 100);
            Run(119.9);
            Assert.IsEmpty(done);
        }

        [Test]
        public void Turn_done_menunggu_animasi_selesai()
        {
            ServerTurn(1, 100);
            presenter.Busy = true;
            Run(123);
            Assert.IsEmpty(done, "animasi masih berjalan: turn.done belum boleh dikirim");
            presenter.Busy = false;
            Run(123.1);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(0, seq.ForcedDone);
        }

        [Test]
        public void Turn_done_dipaksa_sebelum_timeout_server()
        {
            ServerTurn(1, 100);
            presenter.Busy = true;
            Run(140);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(1, seq.ForcedDone);
            Assert.Less(done[0].at - 100, 30.0, "harus sebelum timeout 30 dtk server");
            Assert.That(done[0].at - 100, Is.InRange(28.0, 29.0));
        }

        [Test]
        public void Tanpa_turn_result_tidak_pernah_balas()
        {
            seq.OnTurnStart(Msg.Start(1), now);
            Run(140);
            Assert.IsEmpty(done, "server yang memutuskan timeout bila hasil tidak datang");
        }

        [Test]
        public void Hasil_terlambat_tetap_diberi_jeda_outro()
        {
            now = 100;
            seq.OnTurnStart(Msg.Start(1), now);
            Run(109);
            seq.OnCardReveal(Msg.Reveal(1), now);
            Run(122); // hasil datang telat (jaringan)
            seq.OnTurnResult(Msg.Result(1), now);
            Run(122.5);
            Assert.IsEmpty(done);
            Run(123.2);
            Assert.AreEqual(1, done.Count);
        }

        [Test]
        public void Skip_membatalkan_tanpa_turn_done()
        {
            seq.OnTurnStart(Msg.Start(1), now);
            Run(110);
            seq.OnTurnSkip(1);
            Run(140);
            Assert.IsEmpty(done);
            CollectionAssert.Contains(presenter.Calls, "abort:1");
            Assert.IsNull(seq.ActiveTurnId);
        }

        [Test]
        public void Skip_giliran_lain_diabaikan()
        {
            seq.OnTurnStart(Msg.Start(2), now);
            seq.OnTurnSkip(1);
            Assert.AreEqual(2, seq.ActiveTurnId);
        }

        [Test]
        public void Pesan_dengan_turnId_lain_diabaikan()
        {
            seq.OnTurnStart(Msg.Start(2), now);
            seq.OnCardReveal(Msg.Reveal(1), now);
            seq.OnTurnResult(Msg.Result(1), now);
            CollectionAssert.DoesNotContain(presenter.Calls, "reveal:1");
            CollectionAssert.DoesNotContain(presenter.Calls, "result:1");
        }

        [Test]
        public void Turn_start_baru_menutup_giliran_lama()
        {
            seq.OnTurnStart(Msg.Start(1), now);
            Run(110);
            seq.OnTurnStart(Msg.Start(2), now);
            CollectionAssert.AreEqual(new[] { "begin:1", "intro:1", "finish:1", "begin:2" }, presenter.Calls);
            Assert.AreEqual(2, seq.ActiveTurnId);
        }

        [Test]
        public void Koneksi_putus_membatalkan_giliran()
        {
            seq.OnTurnStart(Msg.Start(1), now);
            seq.OnDisconnected();
            CollectionAssert.Contains(presenter.Calls, "abort:1");
            Assert.AreEqual(TurnPhase.None, seq.Phase);
        }

        [Test]
        public void Durasi_giliran_diubah_operator_ikut_diskalakan()
        {
            ServerTurn(1, 100, 26000);
            Assert.AreEqual(100 + 6.5, presenter.LastTimeline.IntroAt, 1e-9);
            Assert.AreEqual(100 + 9 * 1.3, presenter.LastTimeline.RevealAt, 1e-9);
            Assert.AreEqual(100 + 15 * 1.3, presenter.LastTimeline.ResultAt, 1e-9);
            Run(140);
            Assert.That(done[0].at - 100, Is.InRange(25.0, 27.0));
        }

        [Test]
        public void Timeline_mengikuti_config_server()
        {
            seq.Timing = new TurnTiming { DurationMs = 20000, IntroAtMs = 5000, RevealAtMs = 8000, ResultAtMs = 14000, DoneTimeoutMs = 25000 };
            seq.OnTurnStart(Msg.Start(1), 0);
            var tl = presenter.LastTimeline;
            Assert.AreEqual(8, tl.RevealAt, 1e-9);
            Assert.AreEqual(14, tl.ResultAt, 1e-9);
            Assert.AreEqual(23.5, tl.Deadline, 1e-9);
        }

        [Test]
        public void Seratus_giliran_beruntun_semua_dibalas()
        {
            var t = 100.0;
            for (var id = 1; id <= 100; id++)
            {
                ServerTurn(id, t);
                Run(t + 20.5);
                // Server memulai giliran berikutnya segera setelah turn.done.
                t = done[done.Count - 1].at;
            }
            Assert.AreEqual(100, done.Count);
            for (var i = 0; i < done.Count; i++) Assert.AreEqual(i + 1, done[i].id);
            Assert.AreEqual(0, seq.ForcedDone);
        }
    
        [Test]
        public void Timeline_config_30_detik()
        {
            var tl = new TurnTimeline(100, 30000, new TurnTiming());
            Assert.AreEqual(105.5, tl.IntroAt, 1e-9);
            Assert.AreEqual(113.5, tl.RevealAt, 1e-9);
            Assert.AreEqual(121.0, tl.ResultAt, 1e-9);
            Assert.AreEqual(130.0, tl.End, 1e-9);
            Assert.AreEqual(143.5, tl.Deadline, 1e-9);
            Assert.AreEqual(8.0, tl.RevealAt - tl.IntroAt, 1e-9, "jendela intro muat kalimat intro terpanjang (7,5 dtk)");
        }

        [Test]
        public void Timeline_config_diskalakan_termasuk_timeout()
        {
            var tl = new TurnTimeline(0, 20000, new TurnTiming());
            Assert.AreEqual(20.0 * 5.5 / 30, tl.IntroAt, 1e-9);
            Assert.AreEqual(9.0, tl.RevealAt, 1e-9);
            Assert.AreEqual(14.0, tl.ResultAt, 1e-9);
            Assert.AreEqual(30.0 - 1.5, tl.Deadline, 1e-9);
        }

        [Test]
        public void Server_lama_tanpa_introAtMs_memakai_seperempat_durasi()
        {
            var tl = new TurnTimeline(0, 20000, new TurnTiming { DurationMs = 20000, IntroAtMs = 0, RevealAtMs = 9000, ResultAtMs = 15000, DoneTimeoutMs = 30000 });
            Assert.AreEqual(5.0, tl.IntroAt, 1e-9);
        }

        [Test]
        public void Coach_masih_bicara_menahan_turn_done_sampai_selesai()
        {
            seq.Timing = new TurnTiming();
            now = 100;
            seq.OnTurnStart(Msg.Start(1, 30000), now);
            Run(113.5);
            seq.OnCardReveal(Msg.Reveal(1), now);
            Run(121);
            seq.OnTurnResult(Msg.Result(1), now);
            presenter.Busy = true; // kalimat reaksi + komentar tim masih diputar
            Run(133.9);
            Assert.AreEqual(0, done.Count, "avatar berikutnya tidak boleh masuk saat Coach masih bicara");
            presenter.Busy = false;
            Run(134.1);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(0, seq.ForcedDone);
        }

        [Test]
        public void Coach_bicara_terlalu_lama_turn_done_dipaksa_sebelum_timeout_45_detik()
        {
            seq.Timing = new TurnTiming();
            now = 100;
            seq.OnTurnStart(Msg.Start(1, 30000), now);
            Run(113.5);
            seq.OnCardReveal(Msg.Reveal(1), now);
            Run(121);
            seq.OnTurnResult(Msg.Result(1), now);
            presenter.Busy = true;
            Run(150);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(143.5, done[0].at, 0.05);
            Assert.AreEqual(1, seq.ForcedDone);
        }
    }
}
