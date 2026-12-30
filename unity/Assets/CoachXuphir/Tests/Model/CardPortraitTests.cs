using System.Collections.Generic;
using System.Linq;
using CoachXuphir.Core;
using CoachXuphir.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>Kartu player_card.glb (slot, tier, nilai) dan potret avatar blocky (framing kepala, pool RenderTexture).</summary>
    public class CardPortraitTests
    {
        private static readonly string[] SlotNames =
        {
            "ovr", "role", "photo", "portrait", "name", "tier", "stamp",
            "stat1_label", "stat1_bar", "stat2_label", "stat2_bar", "stat3_label", "stat3_bar",
            "stat4_label", "stat4_bar", "stat5_label", "stat5_bar", "stat6_label", "stat6_bar",
        };

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        private PlayerCardView Card()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(CardSetup.PrefabPath);
            Assert.IsNotNull(go, $"{CardSetup.PrefabPath} belum ada (menu Coach Xuphir → Kartu → Buat Prefab Kartu)");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(go);
            created.Add(inst);
            var view = inst.GetComponent<PlayerCardView>();
            Assert.IsNotNull(view);
            view.Build();
            return view;
        }

        private AvatarPortraitRenderer Studio()
        {
            var catalog = AvatarCatalog.Load();
            Assert.IsNotNull(catalog, "AvatarCatalog");
            var r = AvatarPortraitRenderer.Create(null, catalog);
            created.Add(r.gameObject);
            return r;
        }

        [Test]
        public void Tiap_tier_punya_CardTierStyle()
        {
            CardTierStyle.ClearCache();
            var assets = Resources.LoadAll<CardTierStyle>(CardTierStyle.ResourceFolder);
            foreach (var tier in CardTierStyle.Tiers)
            {
                var s = assets.FirstOrDefault(a => a.tier == tier);
                Assert.IsNotNull(s, $"CardTierStyle {tier} di Resources/{CardTierStyle.ResourceFolder}");
                Assert.AreNotEqual(s.portraitTop, s.portraitBottom, $"{tier}: gradasi latar potret");
                Assert.AreSame(s, CardTierStyle.For(tier));
            }
        }

        [Test]
        public void Prefab_kartu_terdaftar_di_katalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            Assert.IsNotNull(catalog);
            Assert.IsInstanceOf<PlayerCardView>(catalog.card, "PrefabCatalog.card harus PlayerCard.prefab");
            Assert.GreaterOrEqual(LayerMask.NameToLayer(AvatarPortraitRenderer.LayerName), 0, "layer Portrait");
        }

        [Test]
        public void Semua_slot_ditemukan_di_ketujuh_Front()
        {
            var card = Card();
            Assert.AreEqual(7, card.fronts.Count);
            foreach (var tier in CardTierStyle.Tiers)
            {
                var layout = card.Layout(tier);
                Assert.AreEqual(tier, layout.tier);
                Assert.IsNotNull(layout.front, $"Front_{tier}");
                Assert.AreEqual("Front_" + tier, layout.front.name);
                foreach (var slot in SlotNames)
                {
                    Assert.IsNotNull(ScoutRoomSetup.Find(layout.front.transform, "Slot_" + slot), $"Front_{tier}/Slot_{slot}");
                    Assert.IsTrue(layout.TryGet(slot, out var pct), $"{tier}: {slot} di card_slots.json");
                    Assert.Less(pct.x, pct.z);
                    Assert.Less(pct.y, pct.w);
                }
                Assert.Greater(layout.quadSize.x, 0.3f);
            }
            Assert.IsNotNull(card.back, "Back");
            Assert.IsNotNull(card.core, "Core");
        }

        [Test]
        public void Nilai_kartu_sama_dengan_data_card_reveal()
        {
            var card = Card();
            var data = BootstrapData.Defaults();
            data.Teams.Add(new TeamInfo { Id = "epos", Name = "EPOS", Color = "#3366FF" });
            var stats = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>("mekanik", 91), new KeyValuePair<string, int>("makro", 40),
                new KeyValuePair<string, int>("rotasi", 66), new KeyValuePair<string, int>("teamfight", 99),
                new KeyValuePair<string, int>("mental", 30), new KeyValuePair<string, int>("heropool", 75),
            };
            foreach (var tier in CardTierStyle.Tiers)
            {
                card.ShowInstant("NamaPenontonYangPanjangSekali", "gold", tier, 87, stats, data, "teamfight", "epos");
                Assert.AreEqual("87", card.OvrText, tier);
                Assert.AreEqual(PlayerCardView.TierName(tier, data), card.TierText);
                Assert.AreEqual("NamaPenontonYa...", card.NameText, "nama maks 14 karakter + ...");
                Assert.AreEqual("GL", card.RoleText);
                var expectLabels = new[] { "MEK", "MAK", "ROT", "★TFT", "MEN", "HPL" };
                for (var i = 0; i < 6; i++)
                {
                    Assert.AreEqual(stats[i].Value.ToString(), card.StatValueText(i), $"{tier} stat{i + 1}");
                    Assert.AreEqual(stats[i].Value / 99f, card.StatFill(i), 0.001f, $"{tier} bar stat{i + 1} = nilai/99");
                    Assert.AreEqual(expectLabels[i], card.StatLabelText(i));
                }
                Assert.IsTrue(card.StampVisible, "cap tim");
                foreach (var f in card.fronts) Assert.AreEqual(f.tier == tier, f.front.activeSelf, $"hanya Front_{tier} aktif");
            }
            Assert.AreEqual(Palette.Hex("#FFC93A"), PlayerCardView.BarColor(90, CardTierStyle.For("rookie")), "bar ≥ 90 emas");
            Assert.AreEqual(CardTierStyle.For("rookie").primary, PlayerCardView.BarColor(89, CardTierStyle.For("rookie")), "bar lain warna tier");
        }

        [Test]
        public void Tiap_avatar_kepala_di_dalam_frame_potret()
        {
            var studio = Studio();
            var catalog = AvatarCatalog.Load();
            Assert.AreEqual(10, catalog.avatars.Count);
            foreach (var e in catalog.avatars)
            {
                Assert.IsTrue(studio.FrameForTest(e.id, false, out var head), $"{e.id}: potret");
                Assert.GreaterOrEqual(head.xMin, 0.02f, $"{e.id}: kepala di dalam frame (kiri) {head}");
                Assert.LessOrEqual(head.xMax, 0.98f, $"{e.id}: kanan {head}");
                Assert.GreaterOrEqual(head.yMin, 0.02f, $"{e.id}: bawah {head}");
                Assert.LessOrEqual(head.yMax, 0.98f, $"{e.id}: atas {head}");
                Assert.AreEqual(0.6f, head.height, 0.06f, $"{e.id}: tinggi kepala ±60% gambar {head}");
                Assert.AreEqual(0.5f, head.center.x, 0.08f, $"{e.id}: kepala di tengah {head}");
                Assert.Greater(head.center.y, 0.55f, $"{e.id}: kepala di tengah atas {head}");

                Assert.IsTrue(studio.FrameForTest(e.id, true, out var crop), $"{e.id}: crop kepala");
                Assert.GreaterOrEqual(crop.xMin, 0f, $"{e.id}: crop {crop}");
                Assert.LessOrEqual(crop.xMax, 1f, $"{e.id}: crop {crop}");
                Assert.GreaterOrEqual(crop.yMin, 0f, $"{e.id}: crop {crop}");
                Assert.LessOrEqual(crop.yMax, 1f, $"{e.id}: crop {crop}");
            }
        }

        [Test]
        public void Tiap_avatar_menghasilkan_potret_tanpa_error_dengan_pool_tetap()
        {
            var studio = Studio();
            Assert.AreEqual(4, studio.AllocatedTextures, "2 potret 512² + 2 kepala 128²");
            Assert.AreEqual(512, studio.PortraitTexture(0).width);
            Assert.AreEqual(128, studio.HeadTexture(1).width);
            var catalog = AvatarCatalog.Load();
            foreach (var e in catalog.avatars)
                foreach (PlayerExpression x in System.Enum.GetValues(typeof(PlayerExpression)))
                {
                    studio.BeginTurn();
                    var rt = studio.RenderPortrait(0, e.id, x, "pro", "u-" + e.id);
                    Assert.AreSame(studio.PortraitTexture(0), rt, $"{e.id} {x}");
                    Assert.IsNotNull(studio.RenderHead(0, e.id, "pro"));
                    Assert.AreEqual(1, studio.TurnRenders);
                    // Sama persis: tidak dirender ulang.
                    studio.RenderPortrait(0, e.id, x, "pro", "u-" + e.id);
                    Assert.AreEqual(1, studio.TurnRenders, "render ulang hanya saat ada yang berubah");
                    Assert.AreEqual("u-" + e.id, studio.SlotUser(0));
                }
            Assert.AreEqual(4, studio.AllocatedTextures, "tidak ada RenderTexture baru");
        }

        [Test]
        public void Kartu_memakai_potret_avatar_bukan_foto()
        {
            var studio = Studio();
            var card = Card();
            card.portraits = studio;
            card.portraitSlot = 1;
            var id = AvatarCatalog.Load().avatars[3].id;
            card.Prepare(new TurnPlayer { Slot = 1, UserId = "u1", Name = "Budi", Role = "gold" }, BootstrapData.Defaults());
            card.SetAvatar(id);
            card.ShowInstant("Budi", "gold", "mpl", 90, new List<KeyValuePair<string, int>>(), BootstrapData.Defaults());
            Assert.AreSame(studio.PortraitTexture(1), card.PortraitShown, "Slot_portrait = RenderTexture potret");
            Assert.AreSame(studio.HeadTexture(1), card.HeadShown, "Slot_photo = crop kepala avatar yang sama");
            Assert.AreEqual(id, card.AvatarId);
        }

        [Test]
        public void Nama_dipotong_14_karakter()
        {
            Assert.AreEqual("Budi", PlayerCardView.ClipName("Budi"));
            Assert.AreEqual("ABCDEFGHIJKLMN", PlayerCardView.ClipName("ABCDEFGHIJKLMN"));
            Assert.AreEqual("ABCDEFGHIJKLMN...", PlayerCardView.ClipName("ABCDEFGHIJKLMNO"));
        }
    }
}
