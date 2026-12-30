using System.Collections.Generic;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    public class JsonTests
    {
        [Test]
        public void Parse_nilai_dasar()
        {
            var o = Json.Parse("{\"a\":1.5,\"b\":\"x\",\"c\":true,\"d\":null,\"e\":[1,2,{\"f\":-3e2}]}").AsObj();
            Assert.AreEqual(1.5, o.Num("a"));
            Assert.AreEqual("x", o.Str("b"));
            Assert.IsTrue(o.Bool("c"));
            Assert.IsNull(o.Get("d"));
            Assert.AreEqual(-300, o.Arr("e")[2].AsObj().Num("f"));
        }

        [Test]
        public void Escape_dan_unicode()
        {
            var s = Json.Parse("\"baris\\nbaru \\\"kutip\\\" \\u00e9 \\\\ emoji 🎉\"") as string;
            Assert.AreEqual("baris\nbaru \"kutip\" é \\ emoji 🎉", s);
            Assert.AreEqual(s, Json.Parse(Json.Serialize(s)));
        }

        [Test]
        public void Serialize_bolak_balik()
        {
            var v = new Dictionary<string, object> { { "type", "turn.done" }, { "turnId", 7 }, { "x", new List<object> { 1.25, "a", null, false } } };
            var back = Json.Parse(Json.Serialize(v)).AsObj();
            Assert.AreEqual("turn.done", back.Str("type"));
            Assert.AreEqual(7, back.Int("turnId"));
            Assert.AreEqual(1.25, back.Arr("x")[0]);
            Assert.IsNull(back.Arr("x")[2]);
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("{\"a\":}")]
        [TestCase("[1,]")]
        [TestCase("\"tidak ditutup")]
        [TestCase("{} sisa")]
        [TestCase("nul")]
        public void Json_rusak_melempar(string bad)
        {
            Assert.Throws<System.FormatException>(() => Json.Parse(bad));
        }

        [Test]
        public void Akses_aman_untuk_field_hilang_atau_salah_tipe()
        {
            var o = Json.Parse("{\"n\":\"12\",\"s\":5}").AsObj();
            Assert.AreEqual(12, o.Int("n"));
            Assert.AreEqual("5", o.Str("s"));
            Assert.AreEqual(9, o.Int("hilang", 9));
            Assert.IsFalse(o.Bool("s"));
            Assert.IsEmpty(o.Arr("hilang"));
        }
    }

    // Kriteria layout zona aman TikTok (PRD): atas 0–180 px dan bawah ±35% dibiarkan kosong.
    public class HudLayoutTests
    {
        [Test]
        public void Semua_elemen_di_luar_zona_tiktok()
        {
            foreach (var z in HudLayout.All)
            {
                Assert.GreaterOrEqual(z.Y, HudLayout.TopReserved, z.ToString());
                // Pengecualian yang disengaja: bubble dialog di area kursi (lihat test bubble di bawah).
                if (z.Name != "Bubble") Assert.LessOrEqual(z.Bottom, HudLayout.BottomReservedFrom, z.ToString());
                Assert.GreaterOrEqual(z.X, 0, z.ToString());
                Assert.LessOrEqual(z.Right, HudLayout.Width, z.ToString());
            }
        }

        [Test]
        public void Elemen_tidak_saling_tumpang_tindih()
        {
            var all = HudLayout.All;
            for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++)
                Assert.IsFalse(all[i].Overlaps(all[j]), $"{all[i]} menimpa {all[j]}");
        }

        [Test]
        public void Posisi_sesuai_tabel_prd()
        {
            // Antrian di kanan atas, Top 3 di kiri tengah, judul di atas-tengah.
            Assert.Greater(HudLayout.Queue.X, HudLayout.Width / 2);
            Assert.Less(HudLayout.Queue.Y, HudLayout.Height / 3);
            Assert.Less(HudLayout.Top3.Right, HudLayout.Width / 2);
            Assert.That(HudLayout.Top3.Y + HudLayout.Top3.H / 2, Is.InRange(HudLayout.Height * 0.3f, HudLayout.Height * 0.55f));
            Assert.AreEqual(HudLayout.Width / 2, HudLayout.Title.X + HudLayout.Title.W / 2, 1);
            Assert.Less(HudLayout.Title.Y, HudLayout.Queue.Y);
        }

        [Test]
        public void Bubble_di_area_kursi_berjarak_dari_banner()
        {
            // Bubble tidak menutupi teks hasil draft, Coach, maupun pemain: turun ke area kursi, tapi tetap di
            // bagian atas zona komentar supaya bawahnya masih untuk komentar dan tombol gift TikTok.
            Assert.GreaterOrEqual(HudLayout.Bubble.Y - HudLayout.Banner.Bottom, HudLayout.BannerBubbleGap);
            Assert.GreaterOrEqual(HudLayout.Bubble.Y, HudLayout.BottomReservedFrom, "di area kursi");
            Assert.LessOrEqual(HudLayout.Bubble.Bottom, HudLayout.BubbleMaxBottom);
            Assert.GreaterOrEqual(HudLayout.Bubble.H, 160, "muat header + 2 baris teks");
        }

        [Test]
        public void Status_operator_hanya_di_zona_bawah()
        {
            Assert.GreaterOrEqual(HudLayout.Status.Y, HudLayout.BottomReservedFrom);
        }
    }
}
