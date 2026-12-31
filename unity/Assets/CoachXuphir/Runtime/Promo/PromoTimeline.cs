using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Isi docs/vt/vt5/vt5_timeline.json. Semua waktu detik absolut sejak frame pertama video.
    /// Satu hook (A/B/C) mengganti shot pembuka; shot sisanya sama untuk semua hook.
    /// </summary>
    public sealed class PromoTimeline
    {
        public sealed class Shot
        {
            public int N;
            public float Start, End;
            public IDictionary<string, object> Camera;
            public readonly List<TextItem> Texts = new List<TextItem>();
            public readonly List<Cue> Voices = new List<Cue>();
            public readonly List<Cue> Sfx = new List<Cue>();
            public readonly List<IDictionary<string, object>> Actions = new List<IDictionary<string, object>>();
            public IDictionary<string, object> Label, Comment, Badge, Cta;
            public readonly List<TextItem> Stamps = new List<TextItem>();
            public string CameraMarker => Camera?.Str("marker") ?? "Wide";
            public string CameraMove => Camera?.Str("move") ?? "cut";
        }

        public sealed class TextItem
        {
            public float At, Until;
            public List<string> Lines = new List<string>();
            public List<float> LineTimes = new List<float>();
            public string Style = "big";
            public bool Paragraph;
        }

        public sealed class Cue
        {
            public string Id;
            public float At;
            public float GainDb;
        }

        public sealed class Voice
        {
            public string Id, Speaker, File, Text;
        }

        public sealed class MusicPoint
        {
            public float At, GainDb, Fade;
        }

        public sealed class CardSpec
        {
            public string Tier;
            public int Ovr;
            public string Signature;
            public List<KeyValuePair<string, int>> Stats = new List<KeyValuePair<string, int>>();
        }

        public string Hook = "A";
        public string HookLabel;
        public int Fps = 30;
        public float Duration = 60;
        public int Width = 1080, Height = 1920;
        public float SafeTop = 0.15f, SafeBottom = 0.20f, SafeRight = 0.12f, SafeLeft = 0f;
        public float SafeMarginPx = 24;

        public string Username, UserId, Role = "exp", Avatar = "exp_a", Avatar2 = "exp_b", Team = "dewi", TeamLabel = "AKADEMI";
        public readonly Dictionary<string, CardSpec> Cards = new Dictionary<string, CardSpec>();

        public float TargetLufs = -14, PeakDb = -1, VoiceGainDb, SfxGainDb = -4, MusicGainDb = -9, DuckDb = -8, DuckAttack = 0.06f, DuckRelease = 0.35f;
        public string MusicFile;
        public readonly List<MusicPoint> MusicPoints = new List<MusicPoint>();
        public readonly List<string> FootstepFiles = new List<string>();
        public float FootstepGainDb = -6;

        public readonly Dictionary<string, Voice> Voices = new Dictionary<string, Voice>();
        public readonly Dictionary<string, string> SfxFiles = new Dictionary<string, string>();
        public readonly Dictionary<string, Color> SpeakerColors = new Dictionary<string, Color>();
        public readonly Dictionary<string, string> SpeakerLabels = new Dictionary<string, string>();
        public float SubtitleHold = 0.25f;

        public readonly List<Shot> Shots = new List<Shot>();
        public IReadOnlyList<string> HookIds => hookIds;
        private readonly List<string> hookIds = new List<string>();

        /// <summary>Folder repo (yang berisi docs/, assets/, unity/); semua path file di JSON relatif terhadap ini.</summary>
        public string RepoRoot;

        public static string DefaultRepoRoot()
        {
            var env = Environment.GetEnvironmentVariable("XUPHIR_REPO");
            if (!string.IsNullOrEmpty(env)) return env;
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        }

        public static string DefaultPath(string repoRoot) => Path.Combine(repoRoot, "docs", "vt", "vt5", "vt5_timeline.json");

        public string Resolve(string relative) => relative == null ? null : Path.GetFullPath(Path.Combine(RepoRoot, relative));

        public static PromoTimeline Load(string path, string hook, string repoRoot)
        {
            var o = Json.Parse(File.ReadAllText(path)).AsObj() ?? throw new FormatException("timeline bukan objek JSON");
            var t = new PromoTimeline { RepoRoot = repoRoot, Hook = string.IsNullOrEmpty(hook) ? "A" : hook.ToUpperInvariant() };
            t.Fps = o.Int("fps", 30);
            t.Duration = (float)o.Num("duration", 60);
            t.Width = o.Int("width", 1080);
            t.Height = o.Int("height", 1920);
            var safe = o.Obj("safeArea");
            if (safe != null)
            {
                t.SafeTop = (float)safe.Num("top", 0.15);
                t.SafeBottom = (float)safe.Num("bottom", 0.2);
                t.SafeRight = (float)safe.Num("right", 0.12);
                t.SafeLeft = (float)safe.Num("left", 0);
                t.SafeMarginPx = (float)safe.Num("marginPx", 24);
            }

            var data = o.Obj("data");
            if (data != null)
            {
                t.Username = data.Str("username", "penonton");
                t.UserId = data.Str("userId", "promo-user");
                t.Role = data.Str("role", "exp");
                t.Avatar = data.Str("avatar", "exp_a");
                t.Avatar2 = data.Str("avatar2", "exp_b");
                t.Team = data.Str("team", "dewi");
                t.TeamLabel = data.Str("teamLabel", "");
                var cards = data.Obj("cards");
                if (cards != null)
                    foreach (var kv in cards)
                    {
                        var c = kv.Value.AsObj();
                        if (c == null) continue;
                        var spec = new CardSpec { Tier = c.Str("tier", "rookie"), Ovr = c.Int("ovr"), Signature = c.Str("signature") };
                        var stats = c.Obj("stats");
                        if (stats != null)
                            foreach (var s in stats) spec.Stats.Add(new KeyValuePair<string, int>(s.Key, Convert.ToInt32(s.Value, CultureInfo.InvariantCulture)));
                        t.Cards[kv.Key] = spec;
                    }
            }

            var audio = o.Obj("audio");
            if (audio != null)
            {
                t.TargetLufs = (float)audio.Num("targetLufs", -14);
                t.PeakDb = (float)audio.Num("peakDb", -1);
                t.VoiceGainDb = (float)audio.Num("voiceGainDb", 0);
                t.SfxGainDb = (float)audio.Num("sfxGainDb", -4);
                t.MusicGainDb = (float)audio.Num("musicGainDb", -9);
                t.DuckDb = (float)audio.Num("duckDb", -8);
                t.DuckAttack = (float)audio.Num("duckAttack", 0.06);
                t.DuckRelease = (float)audio.Num("duckRelease", 0.35);
                var fs = audio.Obj("footstep");
                if (fs != null)
                {
                    foreach (var f in fs.Arr("files")) if (f is string s) t.FootstepFiles.Add(s);
                    t.FootstepGainDb = (float)fs.Num("gainDb", -6);
                }
                var music = audio.Obj("music");
                if (music != null)
                {
                    t.MusicFile = music.Str("file");
                    foreach (var p in music.Arr("points"))
                    {
                        var d = p.AsObj();
                        if (d == null) continue;
                        t.MusicPoints.Add(new MusicPoint { At = (float)d.Num("at"), GainDb = (float)d.Num("gainDb"), Fade = (float)d.Num("fade") });
                    }
                    t.MusicPoints.Sort((a, b) => a.At.CompareTo(b.At));
                }
            }

            var voices = o.Obj("voices");
            if (voices != null)
                foreach (var kv in voices)
                {
                    var d = kv.Value.AsObj();
                    if (d == null) continue;
                    t.Voices[kv.Key] = new Voice { Id = kv.Key, Speaker = d.Str("speaker", "coach"), File = d.Str("file"), Text = d.Str("text", "") };
                }
            var sfx = o.Obj("sfx");
            if (sfx != null)
                foreach (var kv in sfx)
                    if (kv.Value is string s) t.SfxFiles[kv.Key] = s;

            var subs = o.Obj("subtitles");
            if (subs != null)
            {
                var colors = subs.Obj("colors");
                if (colors != null)
                    foreach (var kv in colors)
                        if (kv.Value is string hex) t.SpeakerColors[kv.Key] = Palette.Hex(hex, Color.white);
                var labels = subs.Obj("speakerLabels");
                if (labels != null)
                    foreach (var kv in labels)
                        if (kv.Value is string s) t.SpeakerLabels[kv.Key] = s;
                t.SubtitleHold = (float)subs.Num("holdAfter", 0.25);
            }

            var hooks = o.Obj("hooks");
            if (hooks != null)
            {
                foreach (var kv in hooks) t.hookIds.Add(kv.Key);
                var h = hooks.Obj(t.Hook) ?? throw new FormatException($"hook \"{t.Hook}\" tidak ada di timeline");
                t.HookLabel = h.Str("label", t.Hook);
                foreach (var s in h.Arr("shots")) t.Shots.Add(ParseShot(s.AsObj()));
            }
            foreach (var s in o.Arr("shots")) t.Shots.Add(ParseShot(s.AsObj()));
            t.Shots.Sort((a, b) => a.Start.CompareTo(b.Start));
            return t;
        }

        private static Shot ParseShot(IDictionary<string, object> d)
        {
            var s = new Shot
            {
                N = d.Int("n"),
                Start = (float)d.Num("start"),
                End = (float)d.Num("end"),
                Camera = d.Obj("camera"),
                Label = d.Obj("label"),
                Comment = d.Obj("comment"),
                Badge = d.Obj("badge"),
                Cta = d.Obj("cta"),
            };
            foreach (var x in d.Arr("text"))
            {
                var t = x.AsObj();
                if (t == null) continue;
                var item = new TextItem { At = (float)t.Num("at", s.Start), Until = (float)t.Num("until", s.End), Style = t.Str("style", "big") };
                if (t.Str("text") != null)
                {
                    item.Lines.Add(t.Str("text"));
                    item.Paragraph = true;
                }
                foreach (var l in t.Arr("lines")) if (l is string ls) item.Lines.Add(ls);
                foreach (var lt in t.Arr("lineTimes")) item.LineTimes.Add(Convert.ToSingle(lt, CultureInfo.InvariantCulture));
                s.Texts.Add(item);
            }
            foreach (var x in d.Arr("stamps"))
            {
                var t = x.AsObj();
                if (t == null) continue;
                var item = new TextItem { At = (float)t.Num("at", s.Start), Until = (float)t.Num("until", s.End) };
                item.Lines.Add(t.Str("text", ""));
                s.Stamps.Add(item);
            }
            foreach (var x in d.Arr("voice")) s.Voices.Add(ParseCue(x.AsObj()));
            foreach (var x in d.Arr("sfx")) s.Sfx.Add(ParseCue(x.AsObj()));
            foreach (var x in d.Arr("actions"))
                if (x.AsObj() != null) s.Actions.Add(x.AsObj());
            return s;
        }

        private static Cue ParseCue(IDictionary<string, object> d) => d == null
            ? new Cue()
            : new Cue { Id = d.Str("id"), At = (float)d.Num("at"), GainDb = (float)d.Num("gainDb") };

        /// <summary>Shot yang berjalan di detik t.</summary>
        public Shot ShotAt(float t)
        {
            Shot last = null;
            foreach (var s in Shots)
            {
                if (t >= s.Start) last = s;
                else break;
            }
            return last ?? (Shots.Count > 0 ? Shots[0] : null);
        }

        public Color SpeakerColor(string speaker) => speaker != null && SpeakerColors.TryGetValue(speaker, out var c) ? c : Color.white;

        public string SpeakerLabel(string speaker) => speaker != null && SpeakerLabels.TryGetValue(speaker, out var s) ? s : speaker?.ToUpperInvariant();

        public IEnumerable<(Cue cue, Voice voice)> AllVoices()
        {
            foreach (var s in Shots)
                foreach (var v in s.Voices)
                    if (v.Id != null && Voices.TryGetValue(v.Id, out var info)) yield return (v, info);
        }

        /// <summary>Semua aksi semua shot, urut waktu (aksi dengan waktu sama tetap urut tulis).</summary>
        public List<IDictionary<string, object>> AllActions()
        {
            var list = new List<(float at, int order, IDictionary<string, object> a)>();
            var n = 0;
            foreach (var s in Shots)
                foreach (var a in s.Actions) list.Add(((float)a.Num("at", s.Start), n++, a));
            list.Sort((x, y) => x.at != y.at ? x.at.CompareTo(y.at) : x.order.CompareTo(y.order));
            var res = new List<IDictionary<string, object>>();
            foreach (var x in list) res.Add(x.a);
            return res;
        }

        public CardData Card(string key)
        {
            if (key == null || !Cards.TryGetValue(key, out var spec)) return null;
            var c = new CardData { UserId = UserId, Role = Role, Ovr = spec.Ovr, Tier = spec.Tier };
            foreach (var s in spec.Stats) c.Stats.Add(s);
            if (spec.Signature != null)
                c.Signature = new Signature { Stat = spec.Signature, Value = c.Stat(spec.Signature), Label = spec.Signature };
            return c;
        }
    }
}
