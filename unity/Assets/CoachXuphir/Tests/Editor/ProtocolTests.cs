using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CoachXuphir.Core;
using NUnit.Framework;

namespace CoachXuphir.Tests
{
    // Protokol WebSocket diuji dengan pesan asli dari Game Server
    // (Fixtures/display-messages.json, dibuat oleh packages/server/scripts/display-fixture.ts).
    public class ProtocolTests
    {
        private static readonly string[] AllTypes =
        {
            "turn.start", "card.reveal", "turn.result", "turn.skip", "queue.update", "leaderboard.update", "legend.add",
            "energy.update", "event.start", "event.end", "fx.gift", "coach.say", "session.start", "session.end", "audio.volume",
            "lines.update",
        };

        private static string FixturePath([CallerFilePath] string here = "")
            => Path.Combine(Path.GetDirectoryName(here) ?? ".", "Fixtures", "display-messages.json");

        internal static List<string> FixtureMessages()
        {
            var root = Json.Parse(File.ReadAllText(FixturePath())).AsObj();
            return root.Arr("messages").Select(m => Json.Serialize(m)).ToList();
        }

        private static List<DisplayMessage> Parsed() => FixtureMessages().Select(Protocol.Parse).ToList();

        [Test]
        public void Fixture_mencakup_semua_tipe_pesan()
        {
            var types = Parsed().Select(m => m.Type).Distinct().ToList();
            CollectionAssert.IsSubsetOf(AllTypes, types);
        }

        [Test]
        public void Audio_volume_dari_operator_panel()
        {
            var v = Parsed().OfType<AudioVolumeMsg>().ToList();
            Assert.IsTrue(v.Any(m => Math.Abs(m.Sfx - 0.6f) < 1e-4 && Math.Abs(m.Voice - 1f) < 1e-4), "slider SFX 0,6");
            var clamp = (AudioVolumeMsg)Protocol.Parse("{\"type\":\"audio.volume\",\"voice\":2,\"sfx\":-1,\"music\":0.5}");
            Assert.AreEqual(1f, clamp.Voice);
            Assert.AreEqual(0f, clamp.Sfx);
            Assert.AreEqual(0.5f, clamp.Music, 1e-4);
        }

        [Test]
        public void Reload_kalimat_dan_salam_akhir_musim()
        {
            var lu = Parsed().OfType<LinesUpdateMsg>().Single();
            Assert.AreEqual(3, lu.Lines.Count);
            foreach (var l in lu.Lines.Values)
            {
                Assert.IsNotEmpty(l.Category, l.Id);
                StringAssert.StartsWith("audio/", l.Audio, l.Id);
            }
            var season = Parsed().OfType<CoachSayMsg>().Single(m => m.Reason == "season");
            StringAssert.StartsWith("event.musimbaru.end.", season.LineId);
            var manual = (LinesUpdateMsg)Protocol.Parse("{\"type\":\"lines.update\",\"lines\":[{\"id\":\"a\",\"category\":\"idle\",\"text\":\"t\",\"audio\":\"audio/a.wav\"},{\"text\":\"tanpa id\"}]}");
            Assert.AreEqual(1, manual.Lines.Count);
            Assert.AreEqual("audio/a.wav", manual.Lines["a"].Audio);
        }

        [Test]
        public void Semua_pesan_server_terbaca()
        {
            foreach (var m in Parsed())
                Assert.IsNotInstanceOf<UnknownMessage>(m, m.Type);
        }

        [Test]
        public void Turn_start_berisi_pemain_dan_intro()
        {
            var ts = Parsed().OfType<TurnStartMsg>().First();
            Assert.Greater(ts.TurnId, 0);
            Assert.AreEqual(30000, ts.DurationMs);
            var p = ts.Players[0];
            Assert.IsNotEmpty(p.UserId);
            Assert.IsNotEmpty(p.Name);
            CollectionAssert.Contains(new[] { "jungle", "roam", "gold", "exp", "mid" }, p.Role);
            StringAssert.StartsWith("intro.", p.IntroLineId);
            // avatarUrl dari server diabaikan: kartu dan nametag memakai avatar blocky pemain.
        }

        [Test]
        public void Double_scout_dua_pemain()
        {
            var split = Parsed().OfType<TurnStartMsg>().First(m => m.Split);
            Assert.AreEqual(2, split.Players.Count);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, split.Players.Select(p => p.Slot));
        }

        [Test]
        public void Card_reveal_enam_stat_ovr_tier_signature()
        {
            foreach (var cr in Parsed().OfType<CardRevealMsg>())
            foreach (var c in cr.Cards)
            {
                CollectionAssert.AreEqual(new[] { "mekanik", "makro", "rotasi", "teamfight", "mental", "heropool" }, c.Stats.Select(s => s.Key));
                foreach (var s in c.Stats) Assert.That(s.Value, Is.InRange(30, 99));
                Assert.That(c.Ovr, Is.InRange(30, 99));
                Assert.IsNotNull(c.Tier);
                Assert.IsNotNull(c.Signature);
                Assert.AreEqual(c.Stats.Max(s => s.Value), c.Signature.Value);
                Assert.AreEqual(c.Signature.Value, c.Stat(c.Signature.Stat));
            }
        }

        [Test]
        public void Turn_result_dan_legend()
        {
            var msgs = Parsed();
            var legendCard = msgs.OfType<CardRevealMsg>().SelectMany(m => m.Cards.Select(c => (m.TurnId, c))).First(x => x.c.Tier == "legend");
            var result = msgs.OfType<TurnResultMsg>().First(m => m.TurnId == legendCard.TurnId).Results.First(r => r.Slot == legendCard.c.Slot);
            Assert.AreEqual("bidding", result.Outcome);
            Assert.That(result.Contenders.Count, Is.InRange(2, 3));
            CollectionAssert.Contains(result.Contenders, result.Team);
            StringAssert.StartsWith("react.legend", result.ReactLineId);

            var legend = msgs.OfType<LegendAddMsg>().First().Legend;
            Assert.Greater(legend.Id, 0);
            Assert.AreEqual(6, legend.Stats.Count);
            Assert.That(legend.Ovr, Is.InRange(95, 99));
        }

        [Test]
        public void Queue_leaderboard_energy_event_gift_coach()
        {
            var msgs = Parsed();
            var q = msgs.OfType<QueueUpdateMsg>().First(m => m.Top.Count > 0);
            Assert.GreaterOrEqual(q.Length, q.Top.Count);
            Assert.That(q.Top[0].Lane, Is.InRange(0, 2));
            var lb = msgs.OfType<LeaderboardMsg>().First(m => m.Top3.Count > 0);
            Assert.IsNotNull(lb.Top3[0].Tier);
            Assert.That(msgs.OfType<EnergyMsg>().First().Percent, Is.InRange(0, 100));
            var ev = msgs.OfType<EventStartMsg>().ToList();
            Assert.IsTrue(ev.Any(e => e.DurationMs.HasValue && e.DurationMs > 0));
            var gift = msgs.OfType<FxGiftMsg>().First();
            CollectionAssert.Contains(new[] { "small", "medium", "big" }, gift.Size);
            Assert.Greater(gift.Coins, 0);
            CollectionAssert.IsSubsetOf(new[] { "idle", "gift", "limit" }, msgs.OfType<CoachSayMsg>().Select(c => c.Reason).Distinct());
            Assert.IsTrue(msgs.OfType<SessionMsg>().Any(s => s.Started && s.SessionId == "fixture-session"));
        }

        [Test]
        public void Musim_baru_tanpa_durasi()
        {
            var mb = Parsed().OfType<EventStartMsg>().First(e => e.Name == "musimbaru");
            Assert.IsNull(mb.DurationMs);
        }

        [Test]
        public void Turn_done_sesuai_protokol()
        {
            var o = Json.Parse(Protocol.TurnDone(42)).AsObj();
            Assert.AreEqual("turn.done", o.Str("type"));
            Assert.AreEqual(42, o.Int("turnId"));
            Assert.AreEqual(2, o.Count);
        }

        [Test]
        public void Tipe_tak_dikenal_tidak_melempar()
        {
            Assert.IsInstanceOf<UnknownMessage>(Protocol.Parse("{\"type\":\"future.thing\",\"x\":1}"));
            Assert.Throws<System.FormatException>(() => Protocol.Parse("[1,2]"));
            Assert.Throws<System.FormatException>(() => Protocol.Parse("{rusak"));
        }

        [Test]
        public void Bootstrap_terbaca()
        {
            const string json = "{\"teams\":[{\"id\":\"epos\",\"name\":\"EPOS\",\"color\":\"#B87333\",\"rival\":\"ppq\",\"logo\":null}],"
                + "\"tiers\":[{\"id\":\"legend\",\"label\":\"Legend\",\"ovrMin\":95,\"ovrMax\":99}],"
                + "\"roles\":[{\"id\":\"mid\",\"label\":\"Mid Lane\"}],\"stats\":[],\"events\":[],"
                + "\"turn\":{\"durationMs\":20000,\"revealAtMs\":9000,\"resultAtMs\":15000,\"doneTimeoutMs\":30000},"
                + "\"assetsBase\":\"/media/\",\"lines\":[{\"id\":\"intro.mid.01\",\"category\":\"intro.mid\",\"text\":\"Halo \\\"mid\\\"\",\"audio\":\"audio/intro_mid_01.wav\"}]}";
            var b = BootstrapData.Parse(json);
            Assert.AreEqual("EPOS", b.TeamName("epos"));
            Assert.IsNull(b.Team("epos").Logo);
            Assert.AreEqual("Legend", b.TierLabel("legend"));
            Assert.AreEqual("Mid Lane", b.RoleLabel("mid"));
            Assert.AreEqual("Mekanik", b.StatLabel("mekanik"), "stat kosong -> bawaan");
            Assert.AreEqual("Halo \"mid\"", b.Line("intro.mid.01").Text);
            Assert.AreEqual("audio/intro_mid_01.wav", b.Line("intro.mid.01").Audio);
            Assert.AreEqual(30000, b.Turn.DoneTimeoutMs);
            Assert.IsTrue(b.BannerSway, "tanpa room: banner berayun (bawaan)");
        }

        [Test]
        public void Bootstrap_room_bannerSway_dari_config_yaml()
        {
            Assert.IsFalse(BootstrapData.Parse("{\"room\":{\"bannerSway\":false}}").BannerSway);
            Assert.IsTrue(BootstrapData.Parse("{\"room\":{\"bannerSway\":true}}").BannerSway);
            Assert.IsTrue(BootstrapData.Parse("{\"room\":{}}").BannerSway);
        }

        [Test]
        public void Alamat_server_dinormalkan()
        {
            Assert.AreEqual("ws://127.0.0.1:7420/ws/display", new DisplayConnection("127.0.0.1:7420").WsUri.ToString());
            Assert.AreEqual("ws://192.168.1.5:7420/ws/display", new DisplayConnection("ws://192.168.1.5:7420/ws/display").WsUri.ToString());
            Assert.AreEqual("http://192.168.1.5:7420/", new DisplayConnection("ws://192.168.1.5:7420").HttpBase.ToString());
            var c = new DisplayConnection("http://localhost:7420");
            Assert.AreEqual("http://localhost:7420/media/audio/intro_mid_01.wav", c.Asset("/media/", "audio/intro_mid_01.wav").ToString());
        }
    }
}
