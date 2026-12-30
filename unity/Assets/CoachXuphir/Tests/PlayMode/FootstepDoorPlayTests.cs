using System.Collections;
using System.Collections.Generic;
using CoachXuphir.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>
    /// Langkah kaki dan pintu saat Play (tanpa server): footstep_wood tiap kaki menapak (sinkron dengan fase ayunan kaki,
    /// tidak saat duduk), Double Scout dua avatar sama-sama terdengar, keluar Lesu lebih lambat dan −4 dB, door_open
    /// tepat saat daun pintu mulai berputar (pintu dibuka lebih awal, avatar menunggu bila belum cukup terbuka), dan
    /// pintu yang dipicu ulang tidak mengulang suaranya.
    /// </summary>
    public class FootstepDoorPlayTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<(string id, float at, float angle, bool open)> played = new List<(string, float, float, bool)>();
        private RoomView room;
        private PlayerStage stage;
        private SfxPlayer sfx;
        private GameObject poolRoot;

        /// <summary>Langkah avatar uji ini saja (GameRoot di scene uji juga punya avatar yang bisa berjalan).</summary>
        private AvatarFootsteps[] Own() => poolRoot.GetComponentsInChildren<AvatarFootsteps>(true);

        private int OwnSteps()
        {
            var n = 0;
            foreach (var f in Own()) n += f.StepsHere;
            return n;
        }

        private int OwnPlayed()
        {
            var n = 0;
            foreach (var f in Own()) n += f.PlayedHere;
            return n;
        }

        private void OnPlayed(string id, float at) => played.Add((id, at, room != null ? Mathf.Abs(room.DoorAngle) : 0f, room != null && room.DoorOpen));

        private IEnumerator Setup()
        {
            var catalog = PrefabCatalog.Load();
            if (catalog == null || catalog.room == null || !catalog.room.UsesRoutes) Assert.Ignore("PrefabCatalog.room bukan ScoutRoom.");
            if (SfxLibrary.Load() == null || SfxLibrary.Load().Find(SfxId.FootstepWood)?.ClipCount != 11) Assert.Ignore("SfxLibrary belum berisi footstep_wood (Coach Xuphir → Audio).");

            var holder = new GameObject("Holder");
            holder.SetActive(false);
            room = Object.Instantiate(catalog.room, holder.transform);
            room.wallOfLegend.saveFolder = "WallOfLegend-PlayTest";
            room.transform.SetParent(null, false);
            Object.Destroy(holder);
            room.gameObject.SetActive(true);
            created.Add(room.gameObject);

            // SfxPlayer dipakai lewat Instance (pintu, langkah kaki): pastikan ini yang pertama.
            var go = new GameObject("SfxUji");
            created.Add(go);
            var own = go.AddComponent<SfxPlayer>();
            // Pintu dan langkah kaki memutar lewat Instance (yang pertama dibuat); dengarkan yang itu.
            sfx = SfxPlayer.Instance != null ? SfxPlayer.Instance : own;
            sfx.Played += OnPlayed;

            poolRoot = new GameObject("PlayerAvatars");
            poolRoot.transform.SetParent(room.transform, false);
            var pool = poolRoot.AddComponent<PlayerAvatarPool>();
            pool.Build(AvatarCatalog.Load(), catalog.playerAvatar, BootstrapData.Defaults);
            stage = poolRoot.AddComponent<PlayerStage>();
            stage.room = room;
            stage.pool = pool;
            AvatarFootsteps.ResetStats();
            played.Clear();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (sfx != null) sfx.Played -= OnPlayed;
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
            yield return null;
        }

        private static TurnPlayer Player(int slot) =>
            new TurnPlayer { Slot = slot, UserId = "uji-langkah-" + slot, Name = "Langkah " + slot, Role = slot == 0 ? "gold" : "mid" };

        private List<float> Steps(float from, float to)
        {
            var list = new List<float>();
            foreach (var p in played)
                if (p.id == SfxId.FootstepWood && p.at >= from && p.at <= to) list.Add(p.at);
            return list;
        }

        [UnityTest]
        public IEnumerator Double_Scout_masuk_langkah_sinkron_dua_avatar_lalu_keluar_lesu_lebih_lambat()
        {
            yield return Setup();
            Assert.IsTrue(room.DoorClosed);
            var t0 = Time.time;
            stage.BeginTurn(new[] { Player(0), Player(1) }, 4.4f, "uji ");
            var passedFraction = 1f;
            var passed = false;
            while (stage.Entered < 2 && Time.time - t0 < 15f)
            {
                // Saat avatar pertama melewati ambang, pintu harus sudah cukup terbuka.
                var a = stage.Avatar(0);
                if (!passed && a != null && room.Doorway.HasValue && a.HoldsGate)
                {
                    var d = a.transform.position - room.Doorway.Value;
                    d.y = 0;
                    if (d.magnitude < 0.1f)
                    {
                        passed = true;
                        passedFraction = room.DoorOpenFraction;
                    }
                }
                yield return null;
            }
            var tEnter = Time.time;
            Assert.AreEqual(2, stage.Entered, "dua avatar duduk");
            Assert.IsTrue(passed, "avatar lewat ambang pintu");
            Assert.GreaterOrEqual(passedFraction, 0.75f, "pintu cukup terbuka saat dilewati (avatar menunggu bila belum)");

            // door_open sekali, tepat saat daun pintu mulai berputar.
            var doors = played.FindAll(p => p.id == SfxId.DoorOpen);
            Assert.GreaterOrEqual(doors.Count, 1, "door_open berbunyi");
            Assert.Less(doors[0].angle, 2f, "suara pintu tepat saat rotasi 0→80° dimulai");
            Assert.IsTrue(doors[0].open);

            var f0 = stage.Avatar(0).View.GetComponentInChildren<AvatarFootsteps>();
            var f1 = stage.Avatar(1).View.GetComponentInChildren<AvatarFootsteps>();
            Assert.IsNotNull(f0);
            Assert.IsNotNull(f1);
            Assert.Greater(f0.PlayedHere, 2, "langkah avatar 1 terdengar");
            Assert.Greater(f1.PlayedHere, 2, "langkah avatar 2 juga terdengar (cooldown per avatar, bukan global)");
            Assert.AreEqual(0, AvatarFootsteps.WhileSeated, "tidak ada langkah saat duduk/diam");
            Assert.AreEqual(0, AvatarFootsteps.OutOfSync);
            Assert.LessOrEqual(AvatarFootsteps.MaxLag, 0.05f, "bunyi ≤ 1 frame setelah kaki di titik terendah");
            var enterSteps = Steps(t0, tEnter);
            Assert.AreEqual(OwnSteps(), OwnPlayed(), "setiap FootDown = satu footstep_wood");
            Assert.GreaterOrEqual(enterSteps.Count, OwnPlayed(), "footstep_wood tercatat di SfxPlayer");

            // Duduk: sunyi.
            var seatedSteps = OwnSteps();
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(seatedSteps, OwnSteps(), "tidak ada bunyi langkah saat duduk");

            // Keluar Lesu (Rookie/Dark System): langkah lebih jarang, −4 dB.
            var tExit = Time.time;
            var exited = stage.Exited;
            stage.ExitAll(PlayerExit.Lesu);
            while (stage.Exited < exited + 2 && Time.time - tExit < 20f) yield return null;
            Assert.AreEqual(exited + 2, stage.Exited, "keduanya keluar");
            Assert.AreEqual(AvatarFootsteps.SadGain, f0.LastGainHere, 1e-4, "langkah Lesu −4 dB");
            Assert.AreEqual(AvatarFootsteps.SadGain, f1.LastGainHere, 1e-4, "langkah Lesu −4 dB");
            Assert.Greater(OwnSteps(), seatedSteps + 4, "langkah keluar");
            Assert.AreEqual(0, AvatarFootsteps.OutOfSync);
            Assert.LessOrEqual(AvatarFootsteps.MaxLag, 0.05f);
            Assert.Greater(Steps(tExit, Time.time).Count, 2, "langkah keluar terdengar");
            Assert.LessOrEqual(Mathf.Abs(AvatarFootsteps.LastPan), AvatarFootsteps.MaxPan + 1e-4);

            // Pintu tertutup lagi.
            var tc = Time.time;
            while (!room.DoorClosed && Time.time - tc < 8f) yield return null;
            Assert.IsTrue(room.DoorClosed, "pintu tertutup setelah semua keluar");
        }

        [UnityTest]
        public IEnumerator Pintu_buka_selama_klip_dan_dipicu_ulang_tidak_mengulang_suara()
        {
            yield return Setup();
            var seconds = RoomView.DoorOpenSeconds;
            Assert.That(seconds, Is.InRange(1.0f, 2.0f), "durasi buka ±1,5 dtk = panjang klip door_open");
            Assert.IsTrue(room.DoorClosed, "pintu tertutup di awal");
            Assert.IsTrue(sfx.Has(SfxId.DoorOpen), "door_open punya klip");
            room.SetDoor(true);
            Assert.IsTrue(room.DoorOpen);
            Assert.AreEqual(1, played.FindAll(p => p.id == SfxId.DoorOpen).Count,
                $"door_open sekali (Instance {(SfxPlayer.Instance != null ? SfxPlayer.Instance.name : "null")}, didengar {sfx.name}, putar {sfx.PlayCount}, kosong {sfx.SkippedEmpty})");
            yield return new WaitForSeconds(seconds * 0.5f);
            Assert.Less(Mathf.Abs(room.DoorAngle), 80f - 0.5f, "masih berputar di tengah klip");
            Assert.Greater(Mathf.Abs(room.DoorAngle), 40f);
            // Dipicu ulang sebelum selesai: suara door_open yang masih berbunyi tidak diputar lagi.
            room.SetDoor(false);
            room.SetDoor(true);
            Assert.AreEqual(1, played.FindAll(p => p.id == SfxId.DoorOpen).Count, "door_open tidak diulang saat masih berbunyi");
            Assert.AreEqual(0, played.FindAll(p => p.id == SfxId.DoorClose).Count, "door_close kosong: dilewati");
            yield return new WaitForSeconds(seconds + 0.2f);
            Assert.AreEqual(80f, Mathf.Abs(room.DoorAngle), 0.5f);
            room.SetDoor(false);
            yield return new WaitForSeconds(RoomView.DoorCloseSeconds + 0.2f);
            Assert.IsTrue(room.DoorClosed);
            Assert.AreEqual(0, OwnSteps(), "tidak ada langkah tanpa avatar berjalan");
        }
    }
}
