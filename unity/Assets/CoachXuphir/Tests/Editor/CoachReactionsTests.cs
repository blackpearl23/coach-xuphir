using System;
using System.Linq;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    // Pemetaan tier → animasi + ekspresi Coach saat turn.result.
    public class CoachReactionsTests
    {
        [Test]
        public void Semua_tier_config_punya_reaksi()
        {
            var tiers = BootstrapData.Defaults().Tiers.Select(t => t.Id).ToArray();
            Assert.IsNotEmpty(tiers);
            CollectionAssert.AreEquivalent(tiers, CoachReactions.Tiers, "daftar tier CoachReactions sama dengan config");
            foreach (var t in tiers) Assert.IsTrue(CoachReactions.TryGet(t, out _), $"tier {t} tidak punya reaksi");
        }

        [Test]
        public void Semua_tier_dari_server_punya_reaksi()
        {
            var fixture = ProtocolTests.FixtureMessages();
            var tiers = fixture.Select(Protocol.Parse).OfType<CardRevealMsg>().SelectMany(m => m.Cards).Select(c => c.Tier).Distinct().ToList();
            Assert.IsNotEmpty(tiers);
            foreach (var t in tiers) Assert.IsTrue(CoachReactions.TryGet(t, out _), $"tier {t} dari server tidak punya reaksi");
        }

        [TestCase("darksystem", CoachGesture.Facepalm, CoachExpression.Marah, null, false)]
        [TestCase("rookie", CoachGesture.ShakeHead, CoachExpression.Kecewa, null, false)]
        [TestCase("prospect", CoachGesture.Talk, CoachExpression.Normal, null, true)]
        [TestCase("rising", CoachGesture.Talk, CoachExpression.Normal, null, true)]
        [TestCase("pro", CoachGesture.Clap, CoachExpression.Senang, null, false)]
        [TestCase("mpl", CoachGesture.PointCamera, CoachExpression.Kaget, CoachExpression.Senang, false)]
        [TestCase("legend", CoachGesture.StandHype, CoachExpression.Kaget, CoachExpression.Senang, false)]
        public void Reaksi_sesuai_spesifikasi(string tier, CoachGesture gesture, CoachExpression face, CoachExpression? then, bool nod)
        {
            var r = CoachReactions.ForTier(tier);
            Assert.AreEqual(gesture, r.Gesture, r.ToString());
            Assert.AreEqual(face, r.Expression, r.ToString());
            Assert.AreEqual(then, r.Then, r.ToString());
            Assert.AreEqual(nod, r.Nod, r.ToString());
            if (then.HasValue) Assert.Greater(r.ThenAfterSeconds, 0);
        }

        [Test]
        public void Tier_tidak_dikenal_memakai_fallback()
        {
            Assert.IsFalse(CoachReactions.TryGet("tier-baru", out _));
            Assert.AreEqual(CoachReactions.Fallback.Gesture, CoachReactions.ForTier("tier-baru").Gesture);
            Assert.AreEqual(CoachReactions.Fallback.Gesture, CoachReactions.ForTier(null).Gesture);
        }

        [Test]
        public void Setiap_ekspresi_punya_nama_file_wajah()
        {
            // faces/face_<nama>.png, nama = enum huruf kecil (normal, bicara, kaget, senang, kecewa, marah).
            var names = Enum.GetNames(typeof(CoachExpression)).Select(n => n.ToLowerInvariant()).ToArray();
            CollectionAssert.AreEqual(new[] { "normal", "bicara", "kaget", "senang", "kecewa", "marah" }, names);
        }
    }
}
