using System;
using System.Collections.Generic;

namespace CoachXuphir.Core
{
    public sealed class TeamInfo
    {
        public string Id;
        public string Name;
        /// <summary>Hex "#RRGGBB".</summary>
        public string Color;
        public string Rival;
        /// <summary>Path relatif ke folder aset server, atau null (placeholder).</summary>
        public string Logo;
        /// <summary>Nomor plakat Draft Board di ruangan (1..9, field <c>plaque</c> di teams.json); 0 = otomatis.</summary>
        public int Plaque;
    }

    public sealed class LabeledId
    {
        public string Id;
        public string Label;
        public LabeledId(string id, string label) { Id = id; Label = label; }
    }

    public sealed class TierInfo
    {
        public string Id;
        public string Label;
        public int OvrMin;
        public int OvrMax;
    }

    public sealed class LineInfo
    {
        public string Id;
        public string Category;
        public string Text;
        /// <summary>Relatif ke assetsBase, misal "audio/intro_jungle_01.wav".</summary>
        public string Audio;
    }

    /// <summary>Titik timeline giliran dari config.yaml (milidetik).</summary>
    public sealed class TurnTiming
    {
        // Sama dengan config/config.yaml; dipakai sampai bootstrap dari server diterima.
        public double DurationMs = 30000;
        /// <summary>0 = tidak dikirim server: pakai 1/4 durasi.</summary>
        public double IntroAtMs = 5500;
        public double RevealAtMs = 13500;
        public double ResultAtMs = 21000;
        public double DoneTimeoutMs = 45000;
    }

    /// <summary>Data statis dari GET /api/display/bootstrap.</summary>
    public sealed class BootstrapData
    {
        public List<TeamInfo> Teams = new List<TeamInfo>();
        public List<TierInfo> Tiers = new List<TierInfo>();
        public List<LabeledId> Roles = new List<LabeledId>();
        public List<LabeledId> Stats = new List<LabeledId>();
        public List<LabeledId> Events = new List<LabeledId>();
        public TurnTiming Turn = new TurnTiming();
        public string AssetsBase = "/media/";
        /// <summary>config.yaml room.bannerSway: banner motto di atas papan map berayun halus.</summary>
        public bool BannerSway = true;
        public Dictionary<string, LineInfo> Lines = new Dictionary<string, LineInfo>();

        public TeamInfo Team(string id)
        {
            if (id == null) return null;
            foreach (var t in Teams) if (t.Id == id) return t;
            return null;
        }

        public string TeamName(string id) => Team(id)?.Name ?? id?.ToUpperInvariant() ?? "";

        public string Label(List<LabeledId> list, string id)
        {
            if (id == null) return "";
            foreach (var x in list) if (x.Id == id) return x.Label;
            return id;
        }

        public string RoleLabel(string id) => id == "scout" ? "Scout" : Label(Roles, id);
        public string StatLabel(string id) => Label(Stats, id);
        public string EventLabel(string id) => Label(Events, id);

        public string TierLabel(string id)
        {
            foreach (var t in Tiers) if (t.Id == id) return t.Label;
            return id ?? "";
        }

        public LineInfo Line(string id) => id != null && Lines.TryGetValue(id, out var l) ? l : null;

        /// <summary>Nilai bawaan (sama dengan config bawaan server) dipakai sebelum bootstrap datang.</summary>
        public static BootstrapData Defaults()
        {
            var b = new BootstrapData();
            b.Tiers.Add(new TierInfo { Id = "darksystem", Label = "Dark System", OvrMin = 30, OvrMax = 39 });
            b.Tiers.Add(new TierInfo { Id = "rookie", Label = "Rookie", OvrMin = 40, OvrMax = 59 });
            b.Tiers.Add(new TierInfo { Id = "prospect", Label = "Prospect", OvrMin = 60, OvrMax = 69 });
            b.Tiers.Add(new TierInfo { Id = "rising", Label = "Rising Star", OvrMin = 70, OvrMax = 79 });
            b.Tiers.Add(new TierInfo { Id = "pro", Label = "Pro", OvrMin = 80, OvrMax = 87 });
            b.Tiers.Add(new TierInfo { Id = "mpl", Label = "MPL Ready", OvrMin = 88, OvrMax = 94 });
            b.Tiers.Add(new TierInfo { Id = "legend", Label = "Legend", OvrMin = 95, OvrMax = 99 });
            b.Roles.Add(new LabeledId("jungle", "Jungler"));
            b.Roles.Add(new LabeledId("roam", "Roamer"));
            b.Roles.Add(new LabeledId("gold", "Gold Lane"));
            b.Roles.Add(new LabeledId("exp", "EXP Lane"));
            b.Roles.Add(new LabeledId("mid", "Mid Lane"));
            b.Stats.Add(new LabeledId("mekanik", "Mekanik"));
            b.Stats.Add(new LabeledId("makro", "Makro"));
            b.Stats.Add(new LabeledId("rotasi", "Rotasi"));
            b.Stats.Add(new LabeledId("teamfight", "Teamfight"));
            b.Stats.Add(new LabeledId("mental", "Mental"));
            b.Stats.Add(new LabeledId("heropool", "Hero Pool"));
            b.Events.Add(new LabeledId("happyhour", "Happy Hour Legend"));
            b.Events.Add(new LabeledId("ngamuk", "Coach Ngamuk"));
            b.Events.Add(new LabeledId("draftday", "Draft Day"));
            b.Events.Add(new LabeledId("double", "Double Scout"));
            b.Events.Add(new LabeledId("musimbaru", "Musim Baru"));
            return b;
        }

        public static BootstrapData Parse(string json)
        {
            var o = Json.Parse(json).AsObj() ?? throw new FormatException("bootstrap bukan objek JSON");
            var b = new BootstrapData();
            var defaults = Defaults();
            foreach (var t in o.Arr("teams"))
            {
                var d = t.AsObj();
                if (d == null) continue;
                b.Teams.Add(new TeamInfo { Id = d.Str("id"), Name = d.Str("name", d.Str("id")), Color = d.Str("color", "#888888"), Rival = d.Str("rival"), Logo = d.Str("logo"), Plaque = d.Int("plaque") });
            }
            foreach (var t in o.Arr("tiers"))
            {
                var d = t.AsObj();
                if (d == null) continue;
                b.Tiers.Add(new TierInfo { Id = d.Str("id"), Label = d.Str("label", d.Str("id")), OvrMin = d.Int("ovrMin"), OvrMax = d.Int("ovrMax") });
            }
            if (b.Tiers.Count == 0) b.Tiers = defaults.Tiers;
            b.Roles = ParseLabeled(o.Arr("roles"), defaults.Roles);
            b.Stats = ParseLabeled(o.Arr("stats"), defaults.Stats);
            b.Events = ParseLabeled(o.Arr("events"), defaults.Events);
            var turn = o.Obj("turn");
            if (turn != null)
            {
                var d = new TurnTiming();
                b.Turn.DurationMs = turn.Num("durationMs", d.DurationMs);
                b.Turn.IntroAtMs = turn.Num("introAtMs", 0);
                b.Turn.RevealAtMs = turn.Num("revealAtMs", d.RevealAtMs);
                b.Turn.ResultAtMs = turn.Num("resultAtMs", d.ResultAtMs);
                b.Turn.DoneTimeoutMs = turn.Num("doneTimeoutMs", d.DoneTimeoutMs);
            }
            b.AssetsBase = o.Str("assetsBase", "/media/");
            b.BannerSway = o.Obj("room")?.Bool("bannerSway", true) ?? true;
            b.Lines = ParseLines(o.Arr("lines"));
            return b;
        }

        /// <summary>Daftar kalimat dari bootstrap atau pesan lines.update. Entri tanpa id dilewati.</summary>
        public static Dictionary<string, LineInfo> ParseLines(IList<object> arr)
        {
            var lines = new Dictionary<string, LineInfo>();
            foreach (var l in arr)
            {
                var d = l.AsObj();
                var id = d?.Str("id");
                if (id == null) continue;
                lines[id] = new LineInfo { Id = id, Category = d.Str("category"), Text = d.Str("text", ""), Audio = d.Str("audio") };
            }
            return lines;
        }

        private static List<LabeledId> ParseLabeled(IList<object> arr, List<LabeledId> fallback)
        {
            var list = new List<LabeledId>();
            foreach (var x in arr)
            {
                var d = x.AsObj();
                if (d?.Str("id") != null) list.Add(new LabeledId(d.Str("id"), d.Str("label", d.Str("id"))));
            }
            return list.Count > 0 ? list : fallback;
        }
    }
}
