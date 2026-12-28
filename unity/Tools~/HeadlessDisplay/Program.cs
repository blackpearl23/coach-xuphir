// Klien display tanpa grafis: kode Core yang sama dengan Unity (DisplayConnection, Protocol,
// TurnSequencer) tersambung ke Game Server sungguhan, dengan presenter tiruan yang "sibuk" selama
// animasi reveal dan hasil seperti TurnPresenter. Dipakai untuk menguji protokol, balasan turn.done,
// dan panjang giliran (durasi config ± 1 detik) tanpa membuka Unity.
//
//   npm run sim:1h -- --realtime --minutes 12          (terminal 1, PORT bawaan 7420)
//   dotnet run --project unity/Tools~/HeadlessDisplay -- --minutes 12
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using CoachXuphir.Core;

var server = Arg("--server") ?? "http://127.0.0.1:7420";
var minutes = double.Parse(Arg("--minutes") ?? "60", System.Globalization.CultureInfo.InvariantCulture);
var clock = Stopwatch.StartNew();
double Now() => clock.Elapsed.TotalSeconds;

var presenter = new SimPresenter(Now);
var conn = new DisplayConnection(server);
var doneAt = new Dictionary<int, double>();
var startAt = new Dictionary<int, double>();
var seq = new TurnSequencer(presenter, id =>
{
    conn.SendTurnDone(id);
    doneAt[id] = Now();
});
var types = new SortedDictionary<string, int>();
var unknown = 0;
var connects = 0;
var disconnects = 0;
var errors = new List<string>();
var audioChecked = false;
var audioOk = 0;
var lastStart = double.NaN;
var gaps = new List<double>();
var skipped = new HashSet<int>();
var splitTurns = 0;
var legends = 0;
var lastReport = 0.0;

Console.WriteLine($"Headless display → {conn.WsUri} selama {minutes} menit");
conn.Start();
while (Now() < minutes * 60)
{
    while (conn.TryDequeue(out var e))
    {
        var now = Now();
        switch (e.Kind)
        {
            case ConnectionEventKind.Bootstrap:
                seq.Timing = e.Bootstrap.Turn;
                if (!audioChecked)
                {
                    audioChecked = true;
                    audioOk = CheckAudio(conn, e.Bootstrap);
                    Console.WriteLine($"Bootstrap: {e.Bootstrap.Teams.Count} tim, {e.Bootstrap.Lines.Count} kalimat, audio contoh OK {audioOk}/5");
                }
                break;
            case ConnectionEventKind.Connected:
                connects++;
                Console.WriteLine($"[{now,7:0.0}] tersambung");
                break;
            case ConnectionEventKind.Disconnected:
                disconnects++;
                seq.OnDisconnected();
                Console.WriteLine($"[{now,7:0.0}] putus");
                break;
            case ConnectionEventKind.Error:
                if (connects > 0) errors.Add(e.Text);
                break;
            case ConnectionEventKind.Message:
                var m = e.Message;
                types[m.Type] = types.TryGetValue(m.Type, out var n) ? n + 1 : 1;
                if (m is UnknownMessage) unknown++;
                switch (m)
                {
                    case TurnStartMsg ts:
                        if (!double.IsNaN(lastStart)) gaps.Add(now - lastStart);
                        lastStart = now;
                        startAt[ts.TurnId] = now;
                        if (ts.Split) splitTurns++;
                        seq.OnTurnStart(ts, now);
                        break;
                    case CardRevealMsg cr: seq.OnCardReveal(cr, now); break;
                    case TurnResultMsg tr: seq.OnTurnResult(tr, now); break;
                    case TurnSkipMsg sk:
                        skipped.Add(sk.TurnId);
                        seq.OnTurnSkip(sk.TurnId);
                        break;
                    case LegendAddMsg: legends++; break;
                }
                break;
        }
    }
    seq.Tick(Now());
    if (Now() - lastReport >= 60)
    {
        lastReport = Now();
        Console.WriteLine($"[{Now(),7:0.0}] giliran {startAt.Count}, turn.done {seq.DoneSent} (dipaksa {seq.ForcedDone}), pesan {conn.MessagesReceived}");
    }
    Thread.Sleep(16); // ~60 fps seperti Unity
}

var lengths = doneAt.Where(kv => startAt.ContainsKey(kv.Key)).Select(kv => kv.Value - startAt[kv.Key]).ToList();
var target = seq.Timing.DurationMs / 1000.0;
var outside = lengths.Count(x => x < target - 1 || x > target + 1);
Console.WriteLine("\n=== Ringkasan headless display ===");
Console.WriteLine($"Koneksi: {connects}x tersambung, {disconnects}x putus, error jaringan {errors.Count}");
Console.WriteLine($"Pesan: {conn.MessagesReceived} masuk, {conn.MessagesSent} keluar (turn.done), tidak dikenal {unknown}");
Console.WriteLine("Per tipe: " + string.Join(", ", types.Select(kv => $"{kv.Key} {kv.Value}")));
Console.WriteLine($"Giliran: {startAt.Count} mulai, {seq.DoneSent} dibalas turn.done, {skipped.Count} di-skip, {splitTurns} Double Scout, {legends} legend.add");
if (lengths.Count > 0)
    Console.WriteLine($"turn.start → turn.done: min {lengths.Min():0.00} dtk, rata-rata {lengths.Average():0.00}, maks {lengths.Max():0.00}, di luar {target:0.#}±1: {outside}, dipaksa deadline: {seq.ForcedDone}");
if (gaps.Count > 0)
    Console.WriteLine($"Jarak antar turn.start (termasuk antrean kosong/skip): min {gaps.Min():0.00} dtk, median {gaps.OrderBy(x => x).ElementAt(gaps.Count / 2):0.00}");
var ok = connects >= 1 && disconnects == 0 && unknown == 0 && seq.ForcedDone == 0 && outside == 0 && seq.DoneSent > 0 && audioOk == 5;
Console.WriteLine(ok ? "HASIL: LULUS" : "HASIL: GAGAL");
conn.Dispose();
return ok ? 0 : 1;

string Arg(string name)
{
    var a = Environment.GetCommandLineArgs();
    var i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
}

static int CheckAudio(DisplayConnection conn, BootstrapData b)
{
    using var http = new HttpClient();
    var ok = 0;
    foreach (var line in b.Lines.Values.Where(l => l.Audio != null).Take(5))
    {
        try
        {
            var bytes = http.GetByteArrayAsync(conn.Asset(b.AssetsBase, line.Audio)).Result;
            if (bytes.Length > 44 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F') ok++;
        }
        catch (Exception e)
        {
            Console.WriteLine($"audio {line.Id} gagal: {e.GetBaseException().Message}");
        }
    }
    return ok;
}

/// <summary>Meniru TurnPresenter: sibuk selama animasi reveal (90% segmen) dan hasil (85% segmen).</summary>
internal sealed class SimPresenter : ITurnPresenter
{
    private readonly Func<double> now;
    private double busyUntil = double.NegativeInfinity;

    public SimPresenter(Func<double> now) => this.now = now;

    public bool IsBusy => now() < busyUntil;
    public void BeginTurn(TurnStartMsg msg, TurnTimeline tl) { }
    public void Intro(TurnStartMsg msg, TurnTimeline tl) { }
    public void Reveal(CardRevealMsg msg, TurnTimeline tl) => busyUntil = now() + tl.RevealLength * 0.9;
    public void Result(TurnResultMsg msg, TurnTimeline tl) => busyUntil = now() + tl.OutroLength * 0.85;
    public void Finish(int turnId) => busyUntil = double.NegativeInfinity;
    public void Abort(int turnId) => busyUntil = double.NegativeInfinity;
}
