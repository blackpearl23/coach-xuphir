"""Finishing video promo VT 5 setelah direkam Unity Recorder.

Untuk tiap hook:
  1. Cari offset frame rekaman mentah: hard cut di video (ffmpeg scdet) dicocokkan dengan awal shot di
     timeline, lalu potong tepat 1800 frame (60,0 detik @30 fps) mulai detik 0.
  2. Gabungkan audio mix deterministik dari Unity (VT5_hook?_mix.wav, ditulis PromoAudioMix) sebagai AAC.
  3. Cek: durasi, resolusi 9:16, cut di video vs timeline, selisih audio MP4 vs mix (korelasi silang),
     loudness integrated + true peak (ffmpeg ebur128), kesinambungan loop musik.
  4. Contact sheet 15 frame (tengah tiap shot, bernomor) dari hook A.

Pakai:  python vt5_finish.py --raw <folder rekaman mentah> --out recordings/vt5 [--hooks A,B,C]
Butuh ffmpeg/ffprobe (env FFMPEG / FFPROBE, atau di PATH).
"""
import argparse
import array
import json
import os
import re
import shutil
import subprocess
import sys

FPS = 30
FRAMES = 1800


def tool(name):
    env = os.environ.get(name.upper())
    if env:
        return env
    found = shutil.which(name)
    if found:
        return found
    winget = os.path.expandvars(r"%LOCALAPPDATA%\Microsoft\WinGet\Packages")
    if os.path.isdir(winget):
        for root, _, files in os.walk(winget):
            if name + ".exe" in files:
                return os.path.join(root, name + ".exe")
    sys.exit(f"{name} tidak ditemukan")


FFMPEG = tool("ffmpeg")
FFPROBE = tool("ffprobe")


def run(args, capture=True):
    r = subprocess.run(args, capture_output=capture, text=True, encoding="utf-8", errors="replace")
    if r.returncode != 0:
        sys.exit("gagal: " + " ".join(args) + "\n" + (r.stderr or "")[-2000:])
    return r


def probe(path):
    r = run([FFPROBE, "-v", "error", "-show_streams", "-show_format", "-of", "json", path])
    return json.loads(r.stdout)


def frame_count(path):
    r = run([FFPROBE, "-v", "error", "-count_packets", "-select_streams", "v:0", "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", path])
    return int(r.stdout.strip())


def cuts(path, threshold=12.0):
    """Waktu hard cut (detik) dari scdet."""
    r = subprocess.run([FFMPEG, "-hide_banner", "-i", path, "-vf", f"scdet=threshold={threshold}:sc_pass=1,metadata=print:file=-", "-an", "-f", "null", "-"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    out = r.stdout + r.stderr
    times = []
    cur = None
    for line in out.splitlines():
        m = re.search(r"pts_time:([0-9.]+)", line)
        if m:
            cur = float(m.group(1))
        if "lavfi.scd.time" in line and cur is not None:
            times.append(cur)
    return sorted(set(times))


def hard_cut_times(report):
    """Awal shot yang merupakan hard cut (bukan shot pertama)."""
    return [s["start"] for s in report["shots"][1:]]


def find_offset(raw_cuts, expected):
    """Offset frame k sehingga cut_raw - k/FPS paling cocok dengan cut timeline."""
    best = None
    for k in range(-3, 90):
        err = 0.0
        hits = 0
        for e in expected:
            want = e + k / FPS
            d = min((abs(c - want) for c in raw_cuts), default=9)
            if d < 1.5 / FPS:
                hits += 1
            err += min(d, 0.5)
        score = (hits, -err)
        if best is None or score > best[0]:
            best = (score, k)
    return best[1], best[0][0]


def envelope(path, rate=1000, offset=0.0, seconds=60.0):
    r = subprocess.run([FFMPEG, "-v", "error", "-ss", str(offset), "-t", str(seconds), "-i", path, "-ac", "1", "-ar", str(rate), "-f", "s16le", "-"],
                       capture_output=True)
    a = array.array("h")
    a.frombytes(r.stdout[: len(r.stdout) // 2 * 2])
    return [abs(x) for x in a]


def xcorr_lag(a, b, max_lag):
    """Lag (sampel) di mana b paling cocok dengan a: positif = b terlambat."""
    n = min(len(a), len(b)) - 2 * max_lag
    if n <= 0:
        return 0, 0.0
    ma = sum(a[max_lag:max_lag + n]) / n
    best = (None, 0)
    for lag in range(-max_lag, max_lag + 1):
        s = 0.0
        for i in range(max_lag, max_lag + n, 2):
            s += (a[i] - ma) * b[i + lag]
        if best[0] is None or s > best[0]:
            best = (s, lag)
    return best[1], best[0]


def loudness(path):
    r = subprocess.run([FFMPEG, "-hide_banner", "-nostats", "-i", path, "-filter_complex", "ebur128=peak=true", "-f", "null", "-"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    txt = r.stderr
    i = re.findall(r"I:\s+(-?[0-9.]+) LUFS", txt)
    p = re.findall(r"Peak:\s+(-?[0-9.]+) dBFS", txt)
    return (float(i[-1]) if i else None), (float(p[-1]) if p else None)


def wav_edges(path):
    """Selisih sampel terakhir vs pertama (loop) pada skala -1..1."""
    import wave
    with wave.open(path) as w:
        ch, sw, n = w.getnchannels(), w.getsampwidth(), w.getnframes()
        first = w.readframes(1)
        w.setpos(n - 1)
        last = w.readframes(1)
    def val(b):
        if sw == 2:
            return [int.from_bytes(b[i:i + 2], "little", signed=True) / 32768 for i in range(0, len(b), 2)]
        return [0.0]
    return max(abs(x - y) for x, y in zip(val(first), val(last)))


def finish(hook, raw, out, timeline, tag_dir):
    video = os.path.join(raw, f"VT5_hook{hook}_video.mp4")
    mix = os.path.join(raw, f"VT5_hook{hook}_mix.wav")
    rep_path = os.path.join(raw, f"VT5_hook{hook}_report.json")
    if not (os.path.exists(video) and os.path.exists(mix) and os.path.exists(rep_path)):
        return {"hook": hook, "error": "rekaman mentah tidak lengkap"}
    report = json.load(open(rep_path, encoding="utf-8"))
    raw_frames = frame_count(video)
    expected = hard_cut_times(report)
    raw_cuts = cuts(video)
    k, hits = find_offset(raw_cuts, expected)
    final = os.path.join(out, f"VT5_hook{hook}.mp4")
    # k < 0: Recorder mulai menangkap |k| frame setelah detik 0 -> frame pertama diulang |k| kali.
    lead = max(0, -k)
    start = max(0, k)
    take = min(raw_frames - start, FRAMES - lead)
    pad = FRAMES - lead - take
    vf = f"trim=start_frame={start}:end_frame={start + take},setpts=PTS-STARTPTS"
    # Cadangan beberapa frame di akhir; -frames:v memotong tepat di 1800.
    vf += f",tpad=start_mode=clone:start={lead}:stop_mode=clone:stop={pad + 4}"
    vf += f",fps={FPS},format=yuv420p"
    run([FFMPEG, "-y", "-v", "error", "-i", video, "-i", mix, "-filter_complex", f"[0:v]{vf}[v];[1:a]atrim=0:60,asetpts=PTS-STARTPTS[a]",
         "-map", "[v]", "-map", "[a]", "-c:v", "libx264", "-preset", "slow", "-crf", "16", "-profile:v", "high", "-r", str(FPS),
         "-c:a", "aac", "-b:a", "256k", "-ar", "48000", "-frames:v", str(FRAMES), "-t", "60", "-movflags", "+faststart", final])

    info = probe(final)
    vs = next(s for s in info["streams"] if s["codec_type"] == "video")
    aus = next(s for s in info["streams"] if s["codec_type"] == "audio")
    final_frames = frame_count(final)
    final_cuts = cuts(final)
    cut_err = []
    for e in expected:
        d = min(final_cuts, key=lambda c: abs(c - e)) if final_cuts else None
        cut_err.append(None if d is None else round(d - e, 3))
    env_mix = envelope(mix, 1000)
    env_mp4 = envelope(final, 1000)
    lag, _ = xcorr_lag(env_mix, env_mp4, 150)
    lufs, peak = loudness(final)
    res = {
        "hook": hook,
        "file": final,
        "rawFrames": raw_frames,
        "trimStartFrame": k,
        "cutHits": f"{hits}/{len(expected)}",
        "leadFrames": lead,
        "paddedFrames": pad,
        "frames": final_frames,
        "duration": float(info["format"]["duration"]),
        "videoDuration": float(vs.get("duration", 0)),
        "audioDuration": float(aus.get("duration", 0)),
        "size": f"{vs['width']}x{vs['height']}",
        "codec": f"{vs['codec_name']} + {aus['codec_name']}",
        "fps": vs["r_frame_rate"],
        "cutErrors": cut_err,
        "audioLagMs": lag,
        "lufs": lufs,
        "truePeakDbfs": peak,
        "mixLufs": report.get("lufs"),
        "notes": report.get("notes", []),
    }
    return res


def contact_sheet(final, report, out_png):
    shots = report["shots"]
    font = "C\\:/Windows/Fonts/arialbd.ttf"
    tmp = os.path.join(os.path.dirname(out_png), "_sheet")
    os.makedirs(tmp, exist_ok=True)
    tiles = []
    for s in shots:
        mid = (s["start"] + s["end"]) / 2
        p = os.path.join(tmp, f"shot{s['n']:02d}.png")
        label = f"SHOT {s['n']}  {s['start']:.2f}-{s['end']:.2f}s"
        run([FFMPEG, "-y", "-v", "error", "-ss", f"{mid:.3f}", "-i", final, "-frames:v", "1", "-vf",
             f"scale=270:480:flags=lanczos,pad=270:520:0:40:color=black,drawtext=fontfile='{font}':text='{label}':x=8:y=12:fontsize=17:fontcolor=white", p])
        tiles.append(p)
    inputs = []
    for p in tiles:
        inputs += ["-i", p]
    n = len(tiles)
    cols = 5
    rows = (n + cols - 1) // cols
    layout = "|".join(f"{(i % cols) * 270}_{(i // cols) * 520}" for i in range(n))
    run([FFMPEG, "-y", "-v", "error", *inputs, "-filter_complex", f"{''.join(f'[{i}:v]' for i in range(n))}xstack=inputs={n}:layout={layout}:fill=black", out_png])
    shutil.rmtree(tmp, ignore_errors=True)
    return out_png


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--hooks", default="A,B,C")
    ap.add_argument("--timeline", default=None)
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    results = []
    for hook in [h.strip() for h in a.hooks.split(",") if h.strip()]:
        r = finish(hook, a.raw, a.out, a.timeline, a.raw)
        results.append(r)
        print(json.dumps(r, ensure_ascii=False, indent=2))
    first = next((r for r in results if r.get("file")), None)
    if first:
        rep = json.load(open(os.path.join(a.raw, f"VT5_hook{first['hook']}_report.json"), encoding="utf-8"))
        sheet = contact_sheet(first["file"], rep, os.path.join(a.out, "VT5_contact_sheet.png"))
        print("contact sheet:", sheet)
    music = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Promo", "VT5", "Audio", "vt5_music_loop.wav")
    if os.path.exists(music):
        print("loop musik, selisih sampel akhir->awal:", round(wav_edges(music), 4))
    json.dump(results, open(os.path.join(a.out, "VT5_checks.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=2)


if __name__ == "__main__":
    main()
