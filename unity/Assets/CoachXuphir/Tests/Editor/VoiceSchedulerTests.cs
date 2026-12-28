using System.Collections.Generic;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    public class VoiceSchedulerTests
    {
        private VoiceScheduler v;
        private Dictionary<string, double> lengths;

        [SetUp]
        public void SetUp()
        {
            lengths = new Dictionary<string, double>();
            v = new VoiceScheduler { ClipLength = id => lengths.TryGetValue(id, out var l) ? l : (double?)null, DefaultLength = 4 };
        }

        private static VoiceRequest R(string id, VoicePriority p, int turn = 1) => new VoiceRequest { LineId = id, Priority = p, TurnId = turn };

        [Test]
        public void Diputar_langsung_bila_kosong()
        {
            lengths["a"] = 3;
            Assert.AreEqual("a", v.Request(R("a", VoicePriority.Turn), 0)?.LineId);
            Assert.IsTrue(v.IsSpeaking(2.9));
            Assert.IsFalse(v.IsSpeaking(3.1));
        }

        [Test]
        public void Kalimat_giliran_antre_di_belakang_kalimat_giliran()
        {
            lengths["intro"] = 4;
            lengths["stat"] = 2;
            v.Request(R("intro", VoicePriority.Turn), 5);
            Assert.IsNull(v.Request(R("stat", VoicePriority.Turn), 6));
            Assert.IsNull(v.Tick(8.9));
            Assert.AreEqual("stat", v.Tick(9.0)?.LineId);
        }

        [Test]
        public void Kalimat_giliran_memotong_idle_dan_ambient()
        {
            v.Request(R("idle", VoicePriority.Idle), 0);
            Assert.AreEqual("turn", v.Request(R("turn", VoicePriority.Turn), 1)?.LineId);
            v.Stop(true);
            v.Request(R("gift", VoicePriority.Ambient), 0);
            Assert.AreEqual("turn2", v.Request(R("turn2", VoicePriority.Turn), 1)?.LineId);
        }

        [Test]
        public void Idle_dibuang_bila_suara_sibuk()
        {
            v.Request(R("turn", VoicePriority.Turn), 0);
            Assert.IsNull(v.Request(R("idle", VoicePriority.Idle), 1));
            Assert.AreEqual(0, v.QueueCount);
            Assert.AreEqual(1, v.Dropped);
        }

        [Test]
        public void Ambient_menunggu_lalu_dibuang_bila_terlalu_lama()
        {
            lengths["turn"] = 10;
            v.Request(R("turn", VoicePriority.Turn), 0);
            var gift = R("gift", VoicePriority.Ambient);
            gift.MaxWait = 6;
            v.Request(gift, 0.5);
            Assert.AreEqual(1, v.QueueCount);
            Assert.IsNull(v.Tick(10.1), "sudah menunggu 9,6 dtk > 6 dtk");
            Assert.AreEqual(1, v.Dropped);
        }

        [Test]
        public void Kalimat_giliran_didahulukan_dari_antrean_ambient()
        {
            lengths["intro"] = 4;
            v.Request(R("intro", VoicePriority.Turn), 0);
            v.Request(R("gift", VoicePriority.Ambient), 1);
            v.Request(R("stat", VoicePriority.Turn), 2);
            Assert.AreEqual("stat", v.Tick(4)?.LineId);
        }

        [Test]
        public void FinishBy_membuang_kalimat_yang_tidak_muat()
        {
            lengths["stat"] = 5;
            var req = R("stat", VoicePriority.Turn);
            req.FinishBy = 15.3;
            Assert.IsNull(v.Request(req, 11), "11 + 5 > 15,3");
            Assert.AreEqual(1, v.Dropped);
            var ok = R("stat", VoicePriority.Turn);
            ok.FinishBy = 15.3;
            Assert.IsNotNull(v.Request(ok, 10));
        }

        [Test]
        public void FinishBy_dicek_saat_mulai_bukan_saat_diajukan()
        {
            lengths["intro"] = 4;
            lengths["stat"] = 3;
            v.Request(R("intro", VoicePriority.Turn), 5);
            var stat = R("stat", VoicePriority.Turn);
            stat.FinishBy = 11.5;
            v.Request(stat, 9);
            Assert.IsNull(v.Tick(9.2), "mulai 9 + 3 = 12 > 11,5");
            Assert.AreEqual(1, v.Dropped);
        }

        [Test]
        public void CancelTurn_hanya_membuang_kalimat_giliran_itu()
        {
            v.Request(R("a", VoicePriority.Turn, 1), 0);
            v.Request(R("b", VoicePriority.Turn, 1), 0);
            v.Request(R("c", VoicePriority.Turn, 2), 0);
            Assert.IsTrue(v.CancelTurn(1));
            Assert.AreEqual("c", v.Tick(0.1)?.LineId);
        }

        [Test]
        public void Panjang_klip_dikoreksi_setelah_dimuat()
        {
            v.Request(R("x", VoicePriority.Turn), 0);
            Assert.AreEqual(4, v.CurrentEndsAt, 1e-9, "perkiraan bawaan");
            v.UpdateCurrentLength("x", 0.2, 2.5);
            Assert.AreEqual(2.7, v.CurrentEndsAt, 1e-9);
        }
    
        [Test]
        public void HoldsTurn_selama_kalimat_giliran_itu_diputar()
        {
            lengths["react"] = 6;
            v.Request(R("react", VoicePriority.Turn, 7), 0);
            Assert.IsTrue(v.HoldsTurn(7, 5.9));
            Assert.IsFalse(v.HoldsTurn(8, 1), "giliran lain tidak ditahan");
            Assert.IsFalse(v.HoldsTurn(7, 6.1));
        }

        [Test]
        public void HoldsTurn_kalimat_antre_yang_masih_bisa_diputar()
        {
            lengths["react"] = 4;
            lengths["team"] = 5;
            v.Request(R("react", VoicePriority.Turn, 7), 0);
            v.Request(new VoiceRequest { LineId = "team", Priority = VoicePriority.Turn, TurnId = 7, FinishBy = 20, MaxWait = 8 }, 0);
            Assert.IsTrue(v.HoldsTurn(7, 4.5), "kalimat tim masih antre dan masih muat");

            var w = new VoiceScheduler { ClipLength = id => lengths.TryGetValue(id, out var l) ? l : (double?)null };
            w.Request(R("react", VoicePriority.Turn, 7), 0);
            w.Request(new VoiceRequest { LineId = "team", Priority = VoicePriority.Turn, TurnId = 7, FinishBy = 6, MaxWait = 8 }, 0);
            Assert.IsFalse(w.HoldsTurn(7, 4.5), "kalimat yang tidak muat sebelum FinishBy tidak menahan giliran");
        }

        [Test]
        public void HoldsTurn_tidak_untuk_kalimat_ambient()
        {
            v.Request(R("thanks", VoicePriority.Ambient, 7), 0);
            Assert.IsFalse(v.HoldsTurn(7, 1));
        }
    }
}
