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
    /// error/exception di Console, koneksi putus, turn.done terlambat, atau Coach tidak bereaksi pada giliran.
    /// Hanya jalan bila XUPHIR_SOAK_MINUTES diisi (butuh server): jalankan `npm run sim:1h -- --realtime`, lalu
    ///   XUPHIR_SOAK_MINUTES=5 Unity -batchmode -projectPath unity -runTests -testPlatform PlayMode -gameServer http://127.0.0.1:7420
    ///   (bukan -server: opsi itu dipakai Unity Editor sendiri)
    /// </summary>
    public class DisplaySoakTest
    {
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
            void OnLog(string msg, string stack, LogType type)
            {
                if (type == LogType.Warning && msg.Contains("[CoachXuphir]")) warnings++;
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

                var results = new List<(int turn, string tier, bool reacted, string seen)>();
                int? watchedTurn = null;
                var lastPhase = TurnPhase.None;
                var resultSeenAt = 0f;
                var reactionsBefore = presenter.ReactionCount;
                var seen = "";
                var end = Time.realtimeSinceStartup + minutes * 60f;
                var nextReport = Time.realtimeSinceStartup + 60f;

                while (Time.realtimeSinceStartup < end)
                {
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
                            results.Add((watchedTurn.Value, presenter.LastReactionTier, reacted, seen));
                            Debug.Log($"[soak] giliran {watchedTurn} tier {presenter.LastReactionTier}: {(reacted ? "bereaksi" : "TIDAK bereaksi")} ({seen})");
                            watchedTurn = null;
                        }
                    }
                    lastPhase = phase;
                    if (Time.realtimeSinceStartup >= nextReport)
                    {
                        nextReport += 60f;
                        Debug.Log($"[soak] {results.Count} giliran, turn.done {root.Sequencer.DoneSent}, dipaksa {root.Sequencer.ForcedDone}, fps {1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime):0}");
                    }
                    yield return null;
                }

                foreach (var r in results) log.AppendLine($"  #{r.turn} {r.tier}: {(r.reacted ? "ok" : "GAGAL")} {r.seen}");
                Debug.Log($"[soak] ringkasan: {results.Count} giliran, turn.done {root.Sequencer.DoneSent}, dipaksa {root.Sequencer.ForcedDone}, " +
                          $"reconnect {root.Connection.Reconnects - reconnectsAtStart}, warning {warnings}\n{log}");

                Assert.GreaterOrEqual(results.Count, Mathf.FloorToInt(minutes * 60 / 30f) - 2, "giliran terlalu sedikit");
                Assert.AreEqual(reconnectsAtStart, root.Connection.Reconnects, "koneksi sempat putus");
                Assert.AreEqual(0, root.Sequencer.ForcedDone, "turn.done dipaksa deadline");
                Assert.GreaterOrEqual(root.Sequencer.DoneSent, results.Count - 1);
                CollectionAssert.IsEmpty(results.FindAll(r => !r.reacted), "Coach tidak bereaksi:\n" + log);
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }
    }
}
