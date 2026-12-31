using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Audio video promo dicampur per sampel sebelum rekaman dimulai: suara, SFX, langkah kaki, dan musik
    /// diletakkan tepat di detik timeline, musik di-duck saat ada orang bicara, lalu loudness diukur (ITU-R
    /// BS.1770, gating EBU R128) dan dinormalkan ke target LUFS dengan limiter puncak. Hasilnya satu AudioClip
    /// stereo 48 kHz yang diputar sejak frame pertama, jadi tidak ada kalimat yang terlambat.
    /// </summary>
    public sealed class PromoAudioMix
    {
        public const int Rate = 48000;

        public sealed class Event
        {
            public string Kind; // voice | sfx | footstep
            public string Id;
            public string File;
            public float At;
            public float GainDb;
            public string Speaker;
            public float Length;
        }

        private sealed class Pcm
        {
            public float[] L, R;
            public float Seconds => L.Length / (float)Rate;
        }

        public readonly List<Event> Events = new List<Event>();
        public string MusicFile;
        public List<PromoTimeline.MusicPoint> MusicPoints = new List<PromoTimeline.MusicPoint>();
        public float Duration = 60;
        public float TargetLufs = -14, PeakDb = -1, VoiceGainDb, SfxGainDb, MusicGainDb, DuckDb = -8, DuckAttack = 0.06f, DuckRelease = 0.35f;

        public float[] Interleaved { get; private set; }
        public float MeasuredLufs { get; private set; }
        public float PeakDbfs { get; private set; }
        public float AppliedGainDb { get; private set; }
        public readonly List<string> Errors = new List<string>();

        private readonly Dictionary<string, Pcm> cache = new Dictionary<string, Pcm>();
        // Selubung bicara per pembicara (100 Hz) untuk gerak mulut Coach.
        private readonly Dictionary<string, float[]> talk = new Dictionary<string, float[]>();
        private const int TalkRate = 100;

        public float Length(string file) => file != null && cache.TryGetValue(file, out var p) ? p.Seconds : 0;

        /// <summary>Muat semua file (WAV/MP3/OGG) yang dipakai event dan musik.</summary>
        public IEnumerator Load()
        {
            var files = new HashSet<string>();
            foreach (var e in Events) if (e.File != null) files.Add(e.File);
            if (MusicFile != null) files.Add(MusicFile);
            foreach (var f in files)
            {
                if (cache.ContainsKey(f)) continue;
                if (!File.Exists(f))
                {
                    Errors.Add("audio tidak ditemukan: " + f);
                    continue;
                }
                var type = AudioLibrary.TypeOf(f);
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(f).AbsoluteUri, type))
                {
                    ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                    ((DownloadHandlerAudioClip)req.downloadHandler).compressed = false;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Errors.Add($"audio gagal dibaca: {f} ({req.error})");
                        continue;
                    }
                    var clip = DownloadHandlerAudioClip.GetContent(req);
                    if (clip == null || clip.samples == 0)
                    {
                        Errors.Add("audio kosong: " + f);
                        continue;
                    }
                    while (clip.loadState == AudioDataLoadState.Loading) yield return null;
                    cache[f] = ToPcm(clip);
                    UnityEngine.Object.Destroy(clip);
                }
            }
            foreach (var e in Events) e.Length = Length(e.File);
        }

        private static Pcm ToPcm(AudioClip clip)
        {
            var ch = clip.channels;
            var raw = new float[clip.samples * ch];
            clip.GetData(raw, 0);
            var srcN = clip.samples;
            var n = (int)Math.Round(srcN * (double)Rate / clip.frequency);
            var p = new Pcm { L = new float[n], R = new float[n] };
            var step = clip.frequency / (double)Rate;
            for (var i = 0; i < n; i++)
            {
                var pos = i * step;
                var i0 = (int)pos;
                var f = (float)(pos - i0);
                var i1 = Math.Min(i0 + 1, srcN - 1);
                if (i0 >= srcN) i0 = srcN - 1;
                var l0 = raw[i0 * ch];
                var l1 = raw[i1 * ch];
                var r0 = ch > 1 ? raw[i0 * ch + 1] : l0;
                var r1 = ch > 1 ? raw[i1 * ch + 1] : l1;
                p.L[i] = l0 + (l1 - l0) * f;
                p.R[i] = r0 + (r1 - r0) * f;
            }
            return p;
        }

        public static float Db(float db) => db <= -79f ? 0f : Mathf.Pow(10f, db / 20f);

        /// <summary>Campur semua event + musik, normalkan loudness. Panggil setelah <see cref="Load"/>.</summary>
        public void Build()
        {
            var n = (int)Math.Round(Duration * Rate);
            var voiceL = new float[n];
            var voiceR = new float[n];
            var otherL = new float[n];
            var otherR = new float[n];
            var duckTarget = new float[n / 10 + 2]; // 4,8 kHz kontrol

            foreach (var e in Events)
            {
                if (e.File == null || !cache.TryGetValue(e.File, out var pcm)) continue;
                var start = (int)Math.Round(e.At * Rate);
                var isVoice = e.Kind == "voice";
                var g = Db(e.GainDb + (isVoice ? VoiceGainDb : SfxGainDb));
                var dl = isVoice ? voiceL : otherL;
                var dr = isVoice ? voiceR : otherR;
                for (var i = 0; i < pcm.L.Length; i++)
                {
                    var j = start + i;
                    if (j < 0) continue;
                    if (j >= n) break;
                    dl[j] += pcm.L[i] * g;
                    dr[j] += pcm.R[i] * g;
                }
                if (isVoice)
                {
                    for (var k = Math.Max(0, start / 10); k < Math.Min(duckTarget.Length, (start + pcm.L.Length) / 10); k++) duckTarget[k] = 1;
                    AddTalk(e.Speaker, e.At, pcm);
                }
            }

            // Musik: loop dari sampel 0 (detik 60 = detik 0 lagi), dikali selubung titik + ducking.
            var musL = new float[n];
            var musR = new float[n];
            if (MusicFile != null && cache.TryGetValue(MusicFile, out var music) && music.L.Length > 0)
            {
                var duck = SmoothDuck(duckTarget);
                var baseGain = Db(MusicGainDb);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)Rate;
                    var env = Db(EnvelopeDb(t)) * Db(DuckDb * duck[i / 10]);
                    var m = i % music.L.Length;
                    musL[i] = music.L[m] * baseGain * env;
                    musR[i] = music.R[m] * baseGain * env;
                }
            }
            else if (MusicFile != null) Errors.Add("musik tidak dimuat: " + MusicFile);

            var L = new float[n];
            var R = new float[n];
            for (var i = 0; i < n; i++)
            {
                L[i] = voiceL[i] + otherL[i] + musL[i];
                R[i] = voiceR[i] + otherR[i] + musR[i];
            }

            // Normalisasi loudness + limiter, diulang supaya hasil akhir (setelah limiter) tepat di target.
            var ceiling = Db(PeakDb - 0.5f); // ruang untuk true peak / AAC
            var totalGain = 0f;
            var outL = L;
            var outR = R;
            for (var pass = 0; pass < 4; pass++)
            {
                var lufs = Loudness(outL, outR);
                if (float.IsNegativeInfinity(lufs)) break;
                var delta = TargetLufs - lufs;
                if (pass > 0 && Math.Abs(delta) < 0.05f) break;
                totalGain += delta;
                var g = Db(totalGain);
                outL = new float[n];
                outR = new float[n];
                for (var i = 0; i < n; i++)
                {
                    outL[i] = L[i] * g;
                    outR[i] = R[i] * g;
                }
                Limit(outL, outR, ceiling);
            }
            AppliedGainDb = totalGain;
            MeasuredLufs = Loudness(outL, outR);
            var peak = 0f;
            for (var i = 0; i < n; i++) peak = Math.Max(peak, Math.Max(Math.Abs(outL[i]), Math.Abs(outR[i])));
            PeakDbfs = 20f * Mathf.Log10(Mathf.Max(1e-9f, peak));

            Interleaved = new float[n * 2];
            for (var i = 0; i < n; i++)
            {
                Interleaved[i * 2] = outL[i];
                Interleaved[i * 2 + 1] = outR[i];
            }
        }

        /// <summary>Gain musik (dB) di detik t dari titik timeline: tiap titik bergerak linear dari nilai sebelumnya selama fade.</summary>
        public float EnvelopeDb(float t)
        {
            var value = 0f;
            foreach (var p in MusicPoints)
            {
                if (t < p.At) break;
                var k = p.Fade <= 0 ? 1f : Mathf.Clamp01((t - p.At) / p.Fade);
                value = Mathf.Lerp(value, p.GainDb, k);
            }
            return value;
        }

        private float[] SmoothDuck(float[] target)
        {
            var dt = 10f / Rate;
            var a = 1 - Mathf.Exp(-dt / Mathf.Max(0.001f, DuckAttack / 3f));
            var r = 1 - Mathf.Exp(-dt / Mathf.Max(0.001f, DuckRelease / 3f));
            var outv = new float[target.Length];
            // Mulai turun sedikit sebelum suara (lookahead = attack) supaya kata pertama sudah bersih.
            var look = Mathf.RoundToInt(DuckAttack / dt);
            var v = 0f;
            for (var i = 0; i < target.Length; i++)
            {
                var want = 0f;
                for (var k = i; k <= Math.Min(target.Length - 1, i + look); k++) want = Math.Max(want, target[k]);
                v += (want > v ? a : r) * (want - v);
                outv[i] = v;
            }
            return outv;
        }

        private void AddTalk(string speaker, float at, Pcm pcm)
        {
            if (speaker == null) return;
            if (!talk.TryGetValue(speaker, out var env))
            {
                env = new float[(int)(Duration * TalkRate) + 2];
                talk[speaker] = env;
            }
            var win = Rate / TalkRate;
            var peak = 1e-6f;
            var frames = pcm.L.Length / win;
            var rms = new float[frames];
            for (var f = 0; f < frames; f++)
            {
                double s = 0;
                for (var i = 0; i < win; i++)
                {
                    var x = pcm.L[f * win + i];
                    s += x * x;
                }
                rms[f] = (float)Math.Sqrt(s / win);
                peak = Math.Max(peak, rms[f]);
            }
            var start = Mathf.RoundToInt(at * TalkRate);
            for (var f = 0; f < frames; f++)
            {
                var j = start + f;
                if (j < 0 || j >= env.Length) continue;
                env[j] = Math.Max(env[j], Mathf.Clamp01(rms[f] / peak * 1.4f));
            }
        }

        /// <summary>Level bicara 0..1 seorang pembicara pada detik t (untuk gerak mulut).</summary>
        public float TalkLevel(string speaker, float t)
        {
            if (speaker == null || !talk.TryGetValue(speaker, out var env)) return 0;
            var i = Mathf.FloorToInt(t * TalkRate);
            return i >= 0 && i < env.Length ? env[i] : 0;
        }

        // ---- Loudness (ITU-R BS.1770-4, 48 kHz) ---------------------------------------------------

        public static float Loudness(float[] l, float[] r)
        {
            var kl = KWeight(l);
            var kr = KWeight(r);
            var block = (int)(0.4 * Rate);
            var hop = (int)(0.1 * Rate);
            var powers = new List<double>();
            for (var s = 0; s + block <= kl.Length; s += hop)
            {
                double sum = 0;
                for (var i = s; i < s + block; i++) sum += kl[i] * kl[i] + kr[i] * kr[i];
                powers.Add(sum / block);
            }
            if (powers.Count == 0) return float.NegativeInfinity;
            double Lufs(double p) => -0.691 + 10 * Math.Log10(Math.Max(1e-12, p));
            var abs = new List<double>();
            foreach (var p in powers) if (Lufs(p) > -70) abs.Add(p);
            if (abs.Count == 0) return float.NegativeInfinity;
            double mean = 0;
            foreach (var p in abs) mean += p;
            mean /= abs.Count;
            var relGate = Lufs(mean) - 10;
            double sum2 = 0;
            var count = 0;
            foreach (var p in abs)
                if (Lufs(p) > relGate)
                {
                    sum2 += p;
                    count++;
                }
            return count == 0 ? float.NegativeInfinity : (float)Lufs(sum2 / count);
        }

        private static float[] KWeight(float[] x)
        {
            // Koefisien K-weighting untuk 48 kHz (BS.1770): high-shelf lalu high-pass.
            var y = Biquad(x, 1.53512485958697, -2.69169618940638, 1.19839281085285, -1.69065929318241, 0.73248077421585);
            return Biquad(y, 1.0, -2.0, 1.0, -1.99004745483398, 0.99007225036621);
        }

        private static float[] Biquad(float[] x, double b0, double b1, double b2, double a1, double a2)
        {
            var y = new float[x.Length];
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (var i = 0; i < x.Length; i++)
            {
                var v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = x[i];
                y2 = y1;
                y1 = v;
                y[i] = (float)v;
            }
            return y;
        }

        /// <summary>Limiter lookahead 3 ms, release 80 ms: tidak ada sampel di atas ceiling.</summary>
        private static void Limit(float[] l, float[] r, float ceiling)
        {
            var n = l.Length;
            var need = new float[n];
            var any = false;
            for (var i = 0; i < n; i++)
            {
                var p = Math.Max(Math.Abs(l[i]), Math.Abs(r[i]));
                need[i] = p > ceiling ? ceiling / p : 1f;
                if (need[i] < 1f) any = true;
            }
            if (!any) return;
            var look = (int)(0.003 * Rate);
            // Minimum bergeser ke depan (lookahead) supaya gain sudah turun sebelum puncak.
            var minAhead = new float[n];
            var dq = new LinkedList<int>();
            for (var i = n - 1; i >= 0; i--)
            {
                while (dq.Count > 0 && need[dq.Last.Value] >= need[i]) dq.RemoveLast();
                dq.AddLast(i);
                while (dq.First.Value > i + look) dq.RemoveFirst();
                minAhead[i] = need[dq.First.Value];
            }
            var rel = 1 - Mathf.Exp(-1f / (0.08f * Rate));
            var g = 1f;
            for (var i = 0; i < n; i++)
            {
                var want = minAhead[i];
                g = want < g ? want : g + (want - g) * rel;
                l[i] *= g;
                r[i] *= g;
                // pengaman akhir: tidak boleh melebihi ceiling sama sekali
                if (l[i] > ceiling) l[i] = ceiling;
                else if (l[i] < -ceiling) l[i] = -ceiling;
                if (r[i] > ceiling) r[i] = ceiling;
                else if (r[i] < -ceiling) r[i] = -ceiling;
            }
        }

        public AudioClip ToClip(string name = "vt5_mix")
        {
            var frames = Interleaved.Length / 2;
            var clip = AudioClip.Create(name, frames, 2, Rate, false);
            clip.SetData(Interleaved, 0);
            return clip;
        }

        public void WriteWav(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                var data = Interleaved.Length * 2;
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(36 + data);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)2);
                w.Write(Rate);
                w.Write(Rate * 4);
                w.Write((short)4);
                w.Write((short)16);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(data);
                foreach (var s in Interleaved) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
            }
        }
    }
}
