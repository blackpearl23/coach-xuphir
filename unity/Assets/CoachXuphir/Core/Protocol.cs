using System;
using System.Collections.Generic;

namespace CoachXuphir.Core
{
    // Model pesan WebSocket server -> Unity. Sumber kebenarannya: packages/shared/src/index.ts
    // (ServerToDisplay / DisplayToServer). Field yang tidak dikenal diabaikan, termasuk avatarUrl: gambar di kartu,
    // nametag, dan Wall of Legend memakai avatar blocky pemain, bukan foto profil TikTok.

    public abstract class DisplayMessage
    {
        public string Type;
    }

    public sealed class UnknownMessage : DisplayMessage { }

    public sealed class TurnPlayer
    {
        public int Slot;
        public string UserId;
        public string Name;
        public string Role;
        public string RequestedRole;
        /// <summary>2 = Langsung, 1 = Priority, 0 = Normal.</summary>
        public int Lane;
        public string IntroLineId;
    }

    public sealed class TurnStartMsg : DisplayMessage
    {
        public int TurnId;
        public bool Split;
        public double DurationMs;
        public List<TurnPlayer> Players = new List<TurnPlayer>();
    }

    public sealed class Signature
    {
        public string Stat;
        public int Value;
        public string Label;
    }

    public sealed class CardData
    {
        public int Slot;
        public string UserId;
        public string Role;
        /// <summary>id stat -> nilai 30..99, urutan sesuai pesan.</summary>
        public List<KeyValuePair<string, int>> Stats = new List<KeyValuePair<string, int>>();
        public int Ovr;
        public string Tier;
        public Signature Signature;
        public bool Boosted;
        public double GiftBoost;
        public double EventBoost;
        public string StatLineId;

        public int Stat(string id)
        {
            foreach (var kv in Stats) if (kv.Key == id) return kv.Value;
            return 0;
        }
    }

    public sealed class CardRevealMsg : DisplayMessage
    {
        public int TurnId;
        public List<CardData> Cards = new List<CardData>();
    }

    public sealed class TurnResultData
    {
        public int Slot;
        public string UserId;
        /// <summary>poke | fail | academy | trial | bench | starter | bidding</summary>
        public string Outcome;
        public string Team;
        public List<string> Contenders = new List<string>();
        public string Text;
        public string TargetTeam;
        public bool TargetRejected;
        public string ReactLineId;
        public string TeamLineId;
        public string RejectLineId;
        public string RivalLineId;
    }

    public sealed class TurnResultMsg : DisplayMessage
    {
        public int TurnId;
        public List<TurnResultData> Results = new List<TurnResultData>();
    }

    public sealed class TurnSkipMsg : DisplayMessage
    {
        public int TurnId;
    }

    public sealed class QueueItem
    {
        public string Id;
        public string UserId;
        public string Name;
        public string Role;
        public string Team;
        public int Lane;
    }

    public sealed class QueueUpdateMsg : DisplayMessage
    {
        public int Length;
        public List<QueueItem> Top = new List<QueueItem>();
    }

    public sealed class LeaderEntry
    {
        public string UserId;
        public string Name;
        public string Role;
        public int Ovr;
        public string Tier;
    }

    public sealed class LeaderboardMsg : DisplayMessage
    {
        public List<LeaderEntry> Top3 = new List<LeaderEntry>();
    }

    public sealed class LegendEntry
    {
        public long Id;
        public string UserId;
        public string Name;
        public string Role;
        public List<KeyValuePair<string, int>> Stats = new List<KeyValuePair<string, int>>();
        public int Ovr;
        public string Team;
        public string SessionId;
        public long CreatedAt;
    }

    public sealed class LegendAddMsg : DisplayMessage
    {
        public LegendEntry Legend;
    }

    public sealed class EnergyMsg : DisplayMessage
    {
        /// <summary>0..100.</summary>
        public int Percent;
    }

    /// <summary>Volume grup mixer dari Operator Panel (0..1, dikalikan level dasar mixer).</summary>
    public sealed class AudioVolumeMsg : DisplayMessage
    {
        public float Voice = 1, Sfx = 1, Music = 1;
    }

    public sealed class EventStartMsg : DisplayMessage
    {
        public string Name;
        /// <summary>null = manual tanpa durasi (Musim Baru).</summary>
        public double? DurationMs;
        public string LineId;
    }

    public sealed class EventEndMsg : DisplayMessage
    {
        public string Name;
        public string LineId;
    }

    public sealed class FxGiftMsg : DisplayMessage
    {
        public string Name;
        public int Coins;
        /// <summary>small | medium | big</summary>
        public string Size;
    }

    public sealed class CoachSayMsg : DisplayMessage
    {
        public string LineId;
        /// <summary>idle | gift | limit | season</summary>
        public string Reason;
    }

    /// <summary>Operator menekan "Reload kalimat": daftar kalimat lengkap yang baru.</summary>
    public sealed class LinesUpdateMsg : DisplayMessage
    {
        public Dictionary<string, LineInfo> Lines = new Dictionary<string, LineInfo>();
    }

    public sealed class SessionMsg : DisplayMessage
    {
        public string SessionId;
        public bool Started;
    }

    public static class Protocol
    {
        /// <summary>Parse satu pesan server. Melempar FormatException bila bukan JSON objek.</summary>
        public static DisplayMessage Parse(string json)
        {
            var o = Json.Parse(json).AsObj() ?? throw new FormatException("pesan bukan objek JSON");
            var type = o.Str("type") ?? "";
            DisplayMessage msg;
            switch (type)
            {
                case "turn.start":
                    var ts = new TurnStartMsg { TurnId = o.Int("turnId"), Split = o.Bool("split"), DurationMs = o.Num("durationMs", 30000) };
                    foreach (var p in o.Arr("players")) ts.Players.Add(ParsePlayer(p.AsObj()));
                    msg = ts;
                    break;
                case "card.reveal":
                    var cr = new CardRevealMsg { TurnId = o.Int("turnId") };
                    foreach (var c in o.Arr("cards")) cr.Cards.Add(ParseCard(c.AsObj()));
                    msg = cr;
                    break;
                case "turn.result":
                    var tr = new TurnResultMsg { TurnId = o.Int("turnId") };
                    foreach (var r in o.Arr("results")) tr.Results.Add(ParseResult(r.AsObj()));
                    msg = tr;
                    break;
                case "turn.skip":
                    msg = new TurnSkipMsg { TurnId = o.Int("turnId") };
                    break;
                case "queue.update":
                    var q = new QueueUpdateMsg { Length = o.Int("length") };
                    foreach (var it in o.Arr("top"))
                    {
                        var d = it.AsObj();
                        q.Top.Add(new QueueItem
                        {
                            Id = d.Str("id"),
                            UserId = d.Str("userId"),
                            Name = d.Str("name", ""),
                            Role = d.Str("role", "scout"),
                            Team = d.Str("team"),
                            Lane = d.Int("lane"),
                        });
                    }
                    msg = q;
                    break;
                case "leaderboard.update":
                    var lb = new LeaderboardMsg();
                    foreach (var it in o.Arr("top3"))
                    {
                        var d = it.AsObj();
                        lb.Top3.Add(new LeaderEntry { UserId = d.Str("userId"), Name = d.Str("name", ""), Role = d.Str("role"), Ovr = d.Int("ovr"), Tier = d.Str("tier") });
                    }
                    msg = lb;
                    break;
                case "legend.add":
                    var l = o.Obj("legend");
                    msg = new LegendAddMsg
                    {
                        Legend = l == null ? null : new LegendEntry
                        {
                            Id = l.Long("id"),
                            UserId = l.Str("userId"),
                            Name = l.Str("name", ""),
                            Role = l.Str("role"),
                            Stats = ParseStats(l.Obj("stats")),
                            Ovr = l.Int("ovr"),
                            Team = l.Str("team"),
                            SessionId = l.Str("sessionId"),
                            CreatedAt = l.Long("createdAt"),
                        },
                    };
                    break;
                case "energy.update":
                    msg = new EnergyMsg { Percent = Math.Max(0, Math.Min(100, o.Int("percent"))) };
                    break;
                case "audio.volume":
                    msg = new AudioVolumeMsg { Voice = Vol(o.Num("voice", 1)), Sfx = Vol(o.Num("sfx", 1)), Music = Vol(o.Num("music", 1)) };
                    break;
                case "event.start":
                    msg = new EventStartMsg { Name = o.Str("name"), DurationMs = o.NumOrNull("durationMs"), LineId = o.Str("lineId") };
                    break;
                case "event.end":
                    msg = new EventEndMsg { Name = o.Str("name"), LineId = o.Str("lineId") };
                    break;
                case "fx.gift":
                    msg = new FxGiftMsg { Name = o.Str("name", ""), Coins = o.Int("coins"), Size = o.Str("size", "small") };
                    break;
                case "coach.say":
                    msg = new CoachSayMsg { LineId = o.Str("lineId"), Reason = o.Str("reason", "idle") };
                    break;
                case "lines.update":
                    msg = new LinesUpdateMsg { Lines = BootstrapData.ParseLines(o.Arr("lines")) };
                    break;
                case "session.start":
                case "session.end":
                    msg = new SessionMsg { SessionId = o.Str("sessionId"), Started = type == "session.start" };
                    break;
                default:
                    msg = new UnknownMessage();
                    break;
            }
            msg.Type = type;
            return msg;
        }

        /// <summary>Balasan Unity di akhir animasi giliran.</summary>
        public static string TurnDone(int turnId)
            => Json.Serialize(new Dictionary<string, object> { { "type", "turn.done" }, { "turnId", turnId } });

        private static float Vol(double v) => (float)Math.Max(0, Math.Min(1, double.IsNaN(v) ? 1 : v));

        private static TurnPlayer ParsePlayer(IDictionary<string, object> d) => new TurnPlayer
        {
            Slot = d.Int("slot"),
            UserId = d.Str("userId"),
            Name = d.Str("name", ""),
            Role = d.Str("role"),
            RequestedRole = d.Str("requestedRole"),
            Lane = d.Int("lane"),
            IntroLineId = d.Str("introLineId"),
        };

        private static CardData ParseCard(IDictionary<string, object> d)
        {
            var sig = d.Obj("signature");
            return new CardData
            {
                Slot = d.Int("slot"),
                UserId = d.Str("userId"),
                Role = d.Str("role"),
                Stats = ParseStats(d.Obj("stats")),
                Ovr = d.Int("ovr"),
                Tier = d.Str("tier"),
                Signature = sig == null ? null : new Signature { Stat = sig.Str("stat"), Value = sig.Int("value"), Label = sig.Str("label") },
                Boosted = d.Bool("boosted"),
                GiftBoost = d.Num("giftBoost"),
                EventBoost = d.Num("eventBoost"),
                StatLineId = d.Str("statLineId"),
            };
        }

        private static TurnResultData ParseResult(IDictionary<string, object> d)
        {
            var r = new TurnResultData
            {
                Slot = d.Int("slot"),
                UserId = d.Str("userId"),
                Outcome = d.Str("outcome"),
                Team = d.Str("team"),
                Text = d.Str("text", ""),
                TargetTeam = d.Str("targetTeam"),
                TargetRejected = d.Bool("targetRejected"),
                ReactLineId = d.Str("reactLineId"),
                TeamLineId = d.Str("teamLineId"),
                RejectLineId = d.Str("rejectLineId"),
                RivalLineId = d.Str("rivalLineId"),
            };
            foreach (var c in d.Arr("contenders")) if (c is string s) r.Contenders.Add(s);
            return r;
        }

        private static List<KeyValuePair<string, int>> ParseStats(IDictionary<string, object> d)
        {
            var list = new List<KeyValuePair<string, int>>();
            if (d == null) return list;
            foreach (var kv in d)
                if (kv.Value is double n) list.Add(new KeyValuePair<string, int>(kv.Key, (int)Math.Round(n)));
            return list;
        }
    }
}
