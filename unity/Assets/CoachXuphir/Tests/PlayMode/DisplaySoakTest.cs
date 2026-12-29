using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using CoachXuphir.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>
    /// Uji Play mode: GameRoot tersambung ke Game Server sungguhan selama beberapa menit. Gagal bila ada
    /// error/exception di Console, koneksi putus, turn.done terlambat, Coach tidak bereaksi pada giliran, giliran tanpa
    /// avatar masuk/keluar, lebih dari 2 avatar aktif bersamaan, avatar menembus benda padat ruangan (dinding/meja/kursi,
    /// RoomView.solids), atau pintu dibiarkan terbuka setelah pemain lewat.
    /// Hanya jalan bila XUPHIR_SOAK_MINUTES diisi (butuh server): jalankan `npm run sim:1h -- --realtime`, lalu
    ///   XUPHIR_SOAK_MINUTES=5 Unity -batchmode -projectPath unity -runTests -testPlatform PlayMode -gameServer http://127.0.0.1:7420
    ///   (bukan -server: opsi itu dipakai Unity Editor sendiri)
    /// </summary>
    public class DisplaySoakTest
    {
        /// <summary>Kotak tubuh avatar (kaki, badan+lengan, kepala) dikurangi toleransi 3 cm; sama dengan ScoutRoomTests.</summary>
        private static readonly (float y0, float y1, float hw, float hd)[] Body =
        {
            (0.05f, 0.66f, 0.22f, 0.17f), (0.68f, 1.26f, 0.39f, 0.19f), (1.29f, 1.92f, 0.25f, 0.22f),
        };

        private static string Penetration(RoomView room, HashSet<Collider> solids, AvatarController a)
        {
            var pos = a.transform.position;
            // Duduk/bangkit di kursi (sampai 0,65 m, langkah pertama menjauh): tubuh memang di atas/menyentuh PlayerChair.
            var flat = new Vector3(pos.x, 0, pos.z);
            var nearSeat = false;
            for (var s = 0; s < room.seats.Length; s++)
                if (Vector3.Distance(flat, new Vector3(room.Seat(s).x, 0, room.Seat(s).z)) < 0.65f) nearSeat = true;
            foreach (var (y0, y1, hw, hd) in Body)
                foreach (var c in Physics.OverlapBox(pos + Vector3.up * ((y0 + y1) / 2), new Vector3(hw, (y1 - y0) / 2, hd), a.transform.rotation))
                {
                    if (!solids.Contains(c) || (nearSeat && c.name.StartsWith("PlayerChair"))) continue;
                    return $"{a.View.AvatarId} menembus {c.name} di {pos} (lapis {y0:0.00}-{y1:0.00}, {a.View.Current})";
                }
            return null;
        }

        [UnityTest]
        [Timeout(int.MaxValue)]
        public IEnumerator Simulator_menggerakkan_Unity_dan_Coach_bereaksi_setiap_giliran()
        {
            var env = Environment.GetEnvironmentVariable("XUPHIR_SOAK_MINUTES");
            if (string.IsNullOrEmpty(env) || !float.TryParse(env, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var minutes))
            {
                Assert.Ignore("XUPHIR_SOAK_MINUTES tidak diisi (uji ini butuh Game Server yang sedang jalan).");
                yield break;
            }

            var root = Object.FindAnyObjectByType<GameRoot>();
            if (root == null) root = new GameObject("CoachXuphir").AddComponent<GameRoot>();
            var log = new StringBuilder();
            var warnings = 0;
            var avatarLogs = 0;
            void OnLog(string msg, string stack, LogType type)
            {
                if (type == LogType.Warning && msg.Contains("[CoachXuphir]")) warnings++;
                if (msg.StartsWith("[CoachXuphir] Avatar giliran")) avatarLogs++;
            }
            Application.logMessageReceived += OnLog;
            try
            {
                // Tunggu tersambung dan sesi aktif.
                var t0 = Time.realtimeSinceStartup;
                while (root.Connection.State != ConnectionState.Connected && Time.realtimeSinceStartup - t0 < 20) yield return null;
                Assert.AreEqual(ConnectionState.Connected, root.Connection.State, $"tidak tersambung ke {root.Connection.WsUri}");
                var reconnectsAtStart = root.Connection.Reconnects;

                var presenter = root.Presenter;
                var coach = presenter.coach;
                var blocky = coach as BlockyCoachView;
                Debug.Log($"[soak] tersambung {root.Connection.WsUri}; Coach = {coach.GetType().Name}; {minutes} menit");

                var pool = root.Avatars;
                var stage = root.Stage;
                Debug.Log($"[soak] pool avatar {pool.Capacity} ({(pool.UsesCatalog ? "AvatarCatalog" : "placeholder")}), maks {pool.maxActive} aktif");
                var maxActive = 0;
                var exitedAtStart = stage.Exited;
                var forcedAtStart = pool.Forced;
                var results = new List<(int turn, string tier, bool reacted, string seen, int seated)>();
                int? watchedTurn = null;
                var lastPhase = TurnPhase.None;
                var resultSeenAt = 0f;
                var reactionsBefore = presenter.ReactionCount;
                AvatarFootsteps.ResetStats();
                var heldAtStart = stage.HeldAtDoor;
                var frames = 0;
                var slowFrames = 0;
                var soakStart = Time.realtimeSinceStartup;
                var seen = "";
                var room = stage.room;
                Assert.IsTrue(room.UsesRoutes, "ruangan asli (ScoutRoom.prefab) dipakai, bukan placeholder");
                var solids = new HashSet<Collider>(room.solids);
                Assert.Greater(solids.Count, 8, "collider benda padat ruangan");
                var penetrations = new List<string>();
                var penetrationFrames = 0;
                var doorOpens = 0;
                var doorWasOpen = false;
                var doorIdleOpen = 0f;
                var doorStuck = 0;
                var maxDoorIdle = 0f;
                var legendsAtStart = room.wallOfLegend.Count;
                var end = Time.realtimeSinceStartup + minutes * 60f;
                var nextReport = Time.realtimeSinceStartup + 60f;

                while (Time.realtimeSinceStartup < end)
                {
                    maxActive = Mathf.Max(maxActive, pool.ActiveCount);
                    frames++;
                    if (Time.unscaledDeltaTime > 1f / 30f) slowFrames++;

                    // Tidak menembus meja/kursi/dinding.
                    foreach (var a in pool.ActiveControllers())
                    {
                        if (a == null || !a.gameObject.activeInHierarchy) continue;
                        var hit = Penetration(room, solids, a);
                        if (hit == null) continue;
                        penetrationFrames++;
                        if (penetrations.Count < 15) penetrations.Add($"{Time.realtimeSinceStartup:0.0}s {hit}");
                    }

                    // Pintu selalu tertutup lagi: terbuka tanpa ada yang memakai gerbang / di ambang pintu > 6 dtk = macet.
                    if (room.DoorOpen && !doorWasOpen) doorOpens++;
                    doorWasOpen = room.DoorOpen;
                    var nearDoor = false;
                    foreach (var a in pool.ActiveControllers())
                    {
                        if (a == null) continue;
                        var p = a.transform.position;
                        if (Vector3.Distance(p, room.insidePoint.position) < 1.5f || Vector3.Distance(p, room.outsidePoint.position) < 1.5f) nearDoor = true;
                    }
                    if (room.DoorOpen && !room.Gate.Busy && !nearDoor)
                    {
                        doorIdleOpen += Time.unscaledDeltaTime;
                        maxDoorIdle = Mathf.Max(maxDoorIdle, doorIdleOpen);
                        if (doorIdleOpen > 6f && doorIdleOpen - Time.unscaledDeltaTime <= 6f) doorStuck++;
                    }
                    else doorIdleOpen = 0;

                    var phase = root.Sequencer.Phase;
                    if (phase == TurnPhase.Result && lastPhase != TurnPhase.Result)
                    {
                        watchedTurn = root.Sequencer.ActiveTurnId;
                        resultSeenAt = Time.realtimeSinceStartup;
                        seen = "";
                    }
                    if (watchedTurn.HasValue)
                    {
                        if (blocky != null && blocky.animator != null)
                        {
                            var s = $"{blocky.animator.State}/{blocky.face.Active}";
                            if (!seen.Contains(s)) seen += (seen.Length > 0 ? " " : "") + s;
                        }
                        if (Time.realtimeSinceStartup - resultSeenAt > 1.2f)
                        {
                            // Reaksi dipanggil, dan animator masuk state selain istirahat (Prospect/Rising: Bicara + angguk).
                            var reacted = presenter.ReactionCount > reactionsBefore;
                            reactionsBefore = presenter.ReactionCount;
                            if (blocky != null)
                            {
                                var moved = false;
                                foreach (var token in seen.Split(' '))
                                    if (token.Length > 0 && !token.StartsWith("Idle/") && !token.StartsWith("DudukSantai/")) moved = true;
                                reacted &= moved;
                            }
                            // Avatar giliran ini sudah duduk (atau sudah mulai keluar setelah bereaksi).
                            var a0 = stage.Avatar(0);
                            var seated = a0 != null ? 1 : stage.Exited + pool.Forced > exitedAtStart + forcedAtStart ? 1 : 0;
                            results.Add((watchedTurn.Value, presenter.LastReactionTier, reacted, seen, seated));
                            Debug.Log($"[soak] giliran {watchedTurn} tier {presenter.LastReactionTier}: {(reacted ? "bereaksi" : "TIDAK bereaksi")} ({seen}); " +
                                      $"avatar {(a0 != null ? a0.View.AvatarId + " " + a0.View.Current : "-")}, aktif {pool.ActiveCount}, keluar {stage.Exited - exitedAtStart}");
                            watchedTurn = null;
                        }
                    }
                    lastPhase = phase;
                    if (Time.realtimeSinceStartup >= nextReport)
                    {
                        nextReport += 60f;
                        Debug.Log($"[soak] {results.Count} giliran, turn.done {root.Sequencer.DoneSent}, dipaksa {root.Sequencer.ForcedDone}, " +
                                  $"avatar masuk {stage.Entered} keluar {stage.Exited - exitedAtStart} (dipercepat {pool.Forced - forcedAtStart}), aktif maks {maxActive}, " +
                                  $"fps {1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime):0}");
                    }
                    yield return null;
                }

                // Setelah soak: pintu tertutup lagi dalam 8 dtk begitu tidak ada yang lewat.
                var closeWait = Time.realtimeSinceStartup + 8f;
                while (!room.DoorClosed && Time.realtimeSinceStartup < closeWait) yield return null;
                var wall = room.wallOfLegend;
                var renderWait = Time.realtimeSinceStartup + 6f;
                while (wall.PendingRenders > 0 && Time.realtimeSinceStartup < renderWait) yield return null;
                var savedPngs = System.IO.Directory.Exists(wall.SaveDir) ? System.IO.Directory.GetFiles(wall.SaveDir, "*.png").Length : 0;
                Debug.Log($"[soak] ruangan: tembus {penetrationFrames} frame, pintu dibuka {doorOpens}x, macet {doorStuck}, terbuka tanpa pemakai maks {maxDoorIdle:0.0} dtk, " +
                          $"tertutup di akhir {room.DoorClosed}; Wall of Legend {legendsAtStart} → {wall.Count} (PNG di {wall.SaveDir}: {savedPngs})" +
                          (penetrations.Count > 0 ? "\n  " + string.Join("\n  ", penetrations) : ""));

                foreach (var r in results) log.AppendLine($"  #{r.turn} {r.tier}: {(r.reacted ? "ok" : "GAGAL")} {r.seen}{(r.seated > 0 ? "" : " TANPA AVATAR")}");
                var exited = stage.Exited - exitedAtStart + pool.Forced - forcedAtStart;
                Debug.Log($"[soak] ringkasan: {results.Count} giliran, turn.done {root.Sequencer.DoneSent}, dipaksa {root.Sequencer.ForcedDone}, " +
                          $"reconnect {root.Connection.Reconnects - reconnectsAtStart}, warning {warnings}; avatar masuk {stage.Entered}, keluar {exited} " +
                          $"(dipercepat {pool.Forced - forcedAtStart}), log pilihan {avatarLogs}, aktif maks {maxActive} (pool {pool.MaxActiveSeen})\n{log}");

                var portraits = presenter.portraits;
                Assert.IsNotNull(portraits, "AvatarPortraitRenderer terpasang");
                Debug.Log($"[soak] potret avatar: total {portraits.RenderCount}, maks {portraits.MaxTurnRenders}x/giliran ({portraits.MaxCardRenders}x/kartu), " +
                          $"terakhir {portraits.LastMs:0.0} ms, maks {portraits.MaxMs:0.0} ms, RT {portraits.AllocatedTextures}");
                var sfxPlayer = SfxPlayer.Instance;
                Assert.IsNotNull(sfxPlayer, "SfxPlayer terpasang");
                var avgFps = frames / Mathf.Max(1f, Time.realtimeSinceStartup - soakStart);
                Debug.Log($"[soak] langkah kaki: FootDown {AvatarFootsteps.Steps}, berbunyi {AvatarFootsteps.Played}, saat duduk/diam {AvatarFootsteps.WhileSeated}, " +
                          $"tidak sinkron {AvatarFootsteps.OutOfSync}, telat maks {AvatarFootsteps.MaxLag * 1000f:0} ms; menunggu pintu {stage.HeldAtDoor - heldAtStart} frame; " +
                          $"fps rata-rata {avgFps:0.0}, frame > 33 ms {slowFrames}/{frames}");
                Debug.Log($"[soak] SFX: diputar {sfxPlayer.PlayCount}, aktif maks {sfxPlayer.MaxActive}/{sfxPlayer.SourceCount}, cooldown {sfxPlayer.SkippedCooldown}, " +
                          $"placeholder/kosong {sfxPlayer.SkippedEmpty}, dicuri {sfxPlayer.Stolen}; mixer {(AudioMix.Mixer != null ? "ya" : "tidak")}, " +
                          $"vol V/S/M {AudioMix.Voice:0.00}/{AudioMix.Sfx:0.00}/{AudioMix.Music:0.00}");
                Assert.GreaterOrEqual(results.Count, Mathf.FloorToInt(minutes * 60 / 30f) - 2, "giliran terlalu sedikit");
                Assert.AreEqual(reconnectsAtStart, root.Connection.Reconnects, "koneksi sempat putus");
                Assert.AreEqual(0, root.Sequencer.ForcedDone, "turn.done dipaksa deadline");
                Assert.GreaterOrEqual(root.Sequencer.DoneSent, results.Count - 1);
                CollectionAssert.IsEmpty(results.FindAll(r => !r.reacted), "Coach tidak bereaksi:\n" + log);
                CollectionAssert.IsEmpty(results.FindAll(r => r.seated == 0), "giliran tanpa avatar:\n" + log);
                Assert.LessOrEqual(maxActive, 2, "lebih dari 2 avatar aktif");
                Assert.LessOrEqual(pool.MaxActiveSeen, 2, "lebih dari 2 avatar aktif (pool)");
                Assert.GreaterOrEqual(stage.Entered, results.Count, "avatar masuk tiap giliran");
                Assert.GreaterOrEqual(exited, results.Count - 1, "avatar keluar tiap giliran");
                Assert.GreaterOrEqual(avatarLogs, results.Count, "pilihan avatar dicatat di Console");
                Assert.AreEqual(0, penetrationFrames, "avatar menembus meja/kursi/dinding:\n" + string.Join("\n", penetrations));
                Assert.Greater(doorOpens, 0, "pintu tidak pernah dibuka");
                Assert.AreEqual(0, doorStuck, $"pintu dibiarkan terbuka setelah pemain lewat (maks {maxDoorIdle:0.0} dtk)");
                Assert.IsTrue(room.DoorClosed, "pintu tertutup lagi di akhir");
                Assert.AreEqual(wall.Count, savedPngs, "setiap bingkai Wall of Legend tersimpan sebagai PNG");
                Assert.LessOrEqual(portraits.MaxCardRenders, 3, "lebih dari 3 render potret untuk satu kartu dalam satu giliran");
                Assert.LessOrEqual(portraits.MaxTurnRenders, 3 * AvatarPortraitRenderer.Slots, "render potret per giliran");
                Assert.AreEqual(2 * AvatarPortraitRenderer.Slots, portraits.AllocatedTextures, "pool RenderTexture potret tetap");
                Assert.Greater(sfxPlayer.PlayCount, results.Count * 10, "SFX reveal diputar tiap giliran");
                Assert.Greater(AvatarFootsteps.Played, results.Count * 4, "langkah kaki berbunyi tiap giliran (masuk dan keluar)");
                Assert.AreEqual(0, AvatarFootsteps.WhileSeated, "bunyi langkah saat duduk/diam");
                Assert.AreEqual(0, AvatarFootsteps.OutOfSync, "bunyi langkah tidak sinkron dengan kaki");
                Assert.LessOrEqual(AvatarFootsteps.MaxLag, 0.1f, "bunyi langkah telat dari kaki menapak");
                Assert.GreaterOrEqual(avgFps, 55f, "fps rata-rata turun di bawah 60");
                Assert.AreEqual(SfxPlayer.PoolSize, sfxPlayer.SourceCount, "pool AudioSource tetap 12");
                Assert.AreEqual(0, sfxPlayer.Stolen, "suara bertumpuk melebihi pool 12");
                Assert.LessOrEqual(sfxPlayer.MaxActive, 10, "terlalu banyak SFX berbunyi bersamaan");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }
    }
}
