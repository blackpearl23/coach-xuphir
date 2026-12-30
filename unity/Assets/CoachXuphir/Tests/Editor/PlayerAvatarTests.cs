using System.Collections.Generic;
using System.Linq;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    // Pemilihan avatar (role + hash userId), reaksi avatar per tier, dan zona aman nametag.
    public class PlayerAvatarTests
    {
        private static readonly string[] Ids =
            { "jungle_a", "jungle_b", "roam_a", "roam_b", "gold_a", "gold_b", "exp_a", "exp_b", "mid_a", "mid_b" };

        private static List<KeyValuePair<string, string>> Catalog(IEnumerable<string> ids = null) =>
            (ids ?? Ids).Select(id => new KeyValuePair<string, string>(id, id.Substring(0, id.IndexOf('_')))).ToList();

        [Test]
        public void UserId_sama_selalu_avatar_sama()
        {
            var catalog = Catalog();
            for (var i = 0; i < 200; i++)
            {
                var user = "user-" + i;
                foreach (var role in AvatarSelector.Roles)
                {
                    var a = AvatarSelector.Pick(user, role, catalog);
                    var b = AvatarSelector.Pick(user, role, catalog);
                    Assert.AreEqual(a.Id, b.Id);
                    Assert.AreEqual(role, a.Id.Substring(0, a.Id.IndexOf('_')), $"{user} {role} → {a.Id}");
                }
            }
        }

        [Test]
        public void Urutan_katalog_tidak_mengubah_pilihan()
        {
            var forward = Catalog();
            var reversed = Catalog(Ids.Reverse());
            for (var i = 0; i < 100; i++)
                Assert.AreEqual(AvatarSelector.Pick("u" + i, "mid", forward).Id, AvatarSelector.Pick("u" + i, "mid", reversed).Id);
        }

        [Test]
        public void Hash_stabil_antar_mesin()
        {
            // Nilai tetap: FNV-1a atas UTF-16 (byte rendah lalu tinggi). Bila berubah, penonton lama dapat avatar lain.
            Assert.AreEqual(2166136261u, AvatarSelector.Hash(""));
            Assert.AreEqual(AvatarSelector.Hash("sim-221"), AvatarSelector.Hash("sim-221"));
            Assert.AreNotEqual(AvatarSelector.Hash("sim-221"), AvatarSelector.Hash("sim-222"));
            Assert.AreEqual(0x2b24d044u, AvatarSelector.Hash("a"));
        }

        [Test]
        public void Kedua_varian_role_terpakai()
        {
            var catalog = Catalog();
            foreach (var role in AvatarSelector.Roles)
            {
                var picked = Enumerable.Range(0, 400).Select(i => AvatarSelector.Pick("user" + i, role, catalog).Id).ToList();
                var a = picked.Count(id => id.EndsWith("_a"));
                Assert.That(a, Is.InRange(120, 280), $"{role}: varian a {a}/400");
            }
        }

        [TestCase("jungle", "scout", "jungle")]
        [TestCase("scout", "scout", "scout")]
        [TestCase("all", "mid", "mid")]
        [TestCase(null, "exp", "exp")]
        [TestCase("gold", "mid", "gold")]
        public void Role_scout_memakai_hasil_undian(string role, string requested, string expected)
        {
            Assert.AreEqual(expected, AvatarSelector.EffectiveRole(role, requested));
        }

        [Test]
        public void Role_tidak_dikenal_memilih_dari_semua_avatar()
        {
            var c = AvatarSelector.Pick("u1", "scout", Catalog());
            Assert.IsTrue(c.AnyRole);
            CollectionAssert.Contains(Ids, c.Id);
            Assert.IsNull(AvatarSelector.Pick("u1", "mid", new List<KeyValuePair<string, string>>()).Id);
        }

        [Test]
        public void Role_dari_turn_start_server_dikenal()
        {
            var roles = ProtocolTests.FixtureMessages().Select(Protocol.Parse).OfType<TurnStartMsg>()
                .SelectMany(m => m.Players).Select(p => AvatarSelector.EffectiveRole(p.Role, p.RequestedRole)).Distinct().ToList();
            Assert.IsNotEmpty(roles);
            foreach (var r in roles) Assert.IsTrue(AvatarSelector.IsConcrete(r), $"role {r} dari server tidak punya avatar");
        }

        // --- Reaksi ---------------------------------------------------------------------------------

        [Test]
        public void Semua_tier_punya_reaksi_avatar()
        {
            foreach (var t in BootstrapData.Defaults().Tiers.Select(t => t.Id))
                Assert.IsTrue(PlayerReactions.TryGet(t, out _), $"tier {t} tidak punya reaksi avatar");
        }

        [TestCase("legend", PlayerExit.Selebrasi, true, PlayerExpression.Kaget, PlayerExpression.Senang)]
        [TestCase("mpl", PlayerExit.Selebrasi, false, PlayerExpression.Senang, null)]
        [TestCase("pro", PlayerExit.Selebrasi, false, PlayerExpression.Senang, null)]
        [TestCase("rising", PlayerExit.Biasa, false, PlayerExpression.Normal, PlayerExpression.Senang)]
        [TestCase("prospect", PlayerExit.Biasa, false, PlayerExpression.Normal, PlayerExpression.Senang)]
        [TestCase("rookie", PlayerExit.Lesu, false, PlayerExpression.Kecewa, null)]
        [TestCase("darksystem", PlayerExit.Lesu, false, PlayerExpression.Kecewa, null)]
        public void Reaksi_avatar_sesuai_spesifikasi(string tier, PlayerExit exit, bool surprised, PlayerExpression face, PlayerExpression? then)
        {
            var r = PlayerReactions.ForTier(tier);
            Assert.AreEqual(exit, r.Exit, r.ToString());
            Assert.AreEqual(surprised, r.SurprisedFirst, r.ToString());
            Assert.AreEqual(face, r.Expression, r.ToString());
            Assert.AreEqual(then, r.Then, r.ToString());
            // Rising/Prospect: Senang hanya singkat.
            if (exit == PlayerExit.Biasa) Assert.That(r.ThenForSeconds, Is.GreaterThan(0).And.LessThan(3));
        }

        // --- Zona aman nametag ------------------------------------------------------------------------

        [Test]
        public void Nametag_di_zona_atas_digeser_ke_bawah()
        {
            var shift = HudLayout.NametagShift(100, 180);
            Assert.AreEqual(HudLayout.TopReserved + HudLayout.NametagMargin - 100, shift);
            Assert.GreaterOrEqual(100 + shift, HudLayout.TopReserved);
        }

        [Test]
        public void Nametag_di_zona_bawah_digeser_ke_atas()
        {
            var shift = HudLayout.NametagShift(1220, 1300);
            Assert.Less(shift, 0);
            Assert.LessOrEqual(1300 + shift, HudLayout.BottomReservedFrom);
        }

        [Test]
        public void Nametag_aman_tidak_digeser()
        {
            Assert.AreEqual(0, HudLayout.NametagShift(600, 680));
        }
    }
}
