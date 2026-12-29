using System.Collections;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>
    /// Ruang Scouting saat Play (tanpa server): pintu 0→80° + lampu lorong, mood event (sirene/disco/confetti/neon),
    /// plakat Draft Board menyala 2 dtk, dan Wall of Legend tersimpan ke disk lalu dimuat lagi setelah "restart".
    /// </summary>
    public class ScoutRoomPlayTests
    {
        private const string Folder = "WallOfLegend-PlayTest";
        private readonly List<Object> created = new List<Object>();

        private static RoomView Prefab()
        {
            var catalog = PrefabCatalog.Load();
            if (catalog == null || catalog.room == null || !catalog.room.UsesRoutes) Assert.Ignore("PrefabCatalog.room bukan ScoutRoom (jalankan Coach Xuphir → Ruangan → Buat Prefab ScoutRoom).");
            return catalog.room;
        }

        private RoomView Spawn()
        {
            // Induk nonaktif: folder simpan uji terpasang sebelum Awake WallOfLegendView.
            var holder = new GameObject("Holder");
            holder.SetActive(false);
            var room = Object.Instantiate(Prefab(), holder.transform);
            room.wallOfLegend.saveFolder = Folder;
            room.transform.SetParent(null, false);
            Object.Destroy(holder);
            room.gameObject.SetActive(true);
            created.Add(room.gameObject);
            return room;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pintu_buka_80_derajat_lalu_tutup_dan_lorong_lebih_terang()
        {
            var room = Spawn();
            yield return null;
            Assert.IsTrue(room.DoorClosed);
            var closed = room.hallwayLight.intensity;
            room.SetDoor(true);
            yield return new WaitForSeconds(RoomView.DoorOpenSeconds + 0.2f);
            Assert.AreEqual(room.doorOpenAngle, room.DoorAngle, 0.5f);
            Assert.AreEqual(80f, Mathf.Abs(room.DoorAngle), 0.5f);
            Assert.Greater(room.hallwayLight.intensity, closed + 0.5f, "Light_Hallway lebih terang saat pintu terbuka");
            room.SetDoor(false);
            yield return new WaitForSeconds(RoomView.DoorCloseSeconds + 0.2f);
            Assert.IsTrue(room.DoorClosed);
            Assert.AreEqual(closed, room.hallwayLight.intensity, 0.01f);
        }

        [UnityTest]
        public IEnumerator Event_Ngamuk_dan_Happy_Hour_lalu_kembali_normal()
        {
            var room = Spawn();
            var fx = room.fx;
            yield return null;
            Assert.IsFalse(fx.siren.activeSelf, "sirene nonaktif saat start");
            Assert.IsFalse(fx.discoBall.activeSelf, "disco ball nonaktif saat start");
            var normal = fx.NeonColor(0);

            fx.SetMood(Mood.Ngamuk);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(fx.siren.activeSelf);
            var red = fx.NeonColor(0);
            Assert.Greater(red.r, red.b * 2, "neon merah saat Ngamuk");

            fx.SetMood(Mood.HappyHour);
            var rot = fx.discoBall.transform.rotation;
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(fx.siren.activeSelf);
            Assert.IsTrue(fx.discoBall.activeSelf);
            Assert.Greater(Quaternion.Angle(rot, fx.discoBall.transform.rotation), 10f, "disco ball berputar");
            Assert.IsNotNull(fx.confetti);
            Assert.IsTrue(fx.confetti.isPlaying, "confetti");
            var gold = fx.NeonColor(0);
            Assert.Greater(gold.r, gold.b * 2, "neon emas saat Happy Hour");
            Assert.Greater(gold.g, gold.b, "neon emas saat Happy Hour");

            fx.SetMood(Mood.Normal);
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(fx.siren.activeSelf);
            Assert.IsFalse(fx.discoBall.activeSelf);
            Assert.IsFalse(fx.confetti.isEmitting);
            var back = fx.NeonColor(0);
            Assert.AreEqual(normal.r, back.r, 0.05f);
            Assert.AreEqual(normal.b, back.b, 0.05f);
        }

        [UnityTest]
        public IEnumerator Plakat_menyala_2_detik_saat_tim_draft()
        {
            var room = Spawn();
            var teams = new List<TeamInfo>();
            for (var i = 1; i <= 9; i++) teams.Add(new TeamInfo { Id = "t" + i, Name = "Tim " + i, Color = "#888888", Plaque = 10 - i });
            room.draftBoard.SetTeams(teams, null, null, null);
            Assert.AreEqual(8, room.draftBoard.PlaqueOf("t1"), "t1 → Plaque_09 (field plaque)");
            room.draftBoard.Flash("t1");
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(room.draftBoard.IsLit("t1"));
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(room.draftBoard.IsLit("t1"), "nyala 2 detik");
        }

        [UnityTest]
        public IEnumerator Wall_of_Legend_mengisi_bingkai_kosong_dan_tetap_setelah_restart()
        {
            var room = Spawn();
            room.wallOfLegend.Clear(true);
            yield return null;
            Assert.AreEqual(0, room.wallOfLegend.Count, "semua bingkai kosong saat start (contoh Frame_01/08 dikosongkan)");
            var data = new BootstrapData();
            data.Teams.Add(new TeamInfo { Id = "t1", Name = "Tim Uji", Color = "#3366CC" });
            for (var i = 0; i < 2; i++)
            {
                var legend = new LegendEntry { Id = 9000 + i, UserId = "u" + i, Name = "Legend Uji " + i, Role = "mid", Ovr = 96, Team = "t1", CreatedAt = 1000 + i };
                Assert.IsTrue(room.wallOfLegend.Add(legend, data, true));
            }
            var t = Time.realtimeSinceStartup;
            while (room.wallOfLegend.PendingRenders > 0 && Time.realtimeSinceStartup - t < 8) yield return null;
            Assert.AreEqual(0, room.wallOfLegend.FrameOf(9000), "legend pertama → Frame_01");
            Assert.AreEqual(1, room.wallOfLegend.FrameOf(9001), "legend berikutnya → bingkai kosong berikutnya");
            var tex = room.wallOfLegend.FrameTexture(0);
            Assert.IsNotNull(tex, "render kartu → Texture2D");
            Assert.AreEqual(FilterMode.Bilinear, tex.filterMode, "kartu Legend 512×768 dihaluskan");
            var dir = room.wallOfLegend.SaveDir;
            Assert.AreEqual(2, Directory.GetFiles(dir, "*.png").Length, "PNG tersimpan di " + dir);

            // "Restart": ruangan baru membaca index.txt + PNG dari disk.
            Object.Destroy(room.gameObject);
            yield return null;
            var again = Spawn();
            yield return null;
            Assert.AreEqual(2, again.wallOfLegend.Count);
            Assert.AreEqual(1, again.wallOfLegend.FrameOf(9001));
            Assert.IsNotNull(again.wallOfLegend.FrameTexture(0));
            again.wallOfLegend.Clear(true);
        }
    }
}
