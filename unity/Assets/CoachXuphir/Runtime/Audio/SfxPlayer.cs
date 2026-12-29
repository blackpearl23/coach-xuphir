using System;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.Audio;

namespace CoachXuphir
{
    /// <summary>
    /// Pemutar efek suara (singleton). 12 AudioSource 2D dibuat sekali di Awake, semua ke grup mixer SFX; tidak ada
    /// AudioSource baru saat runtime dan tidak ada alokasi per Play (lookup id lewat Dictionary, jadwal di array tetap).
    /// Cooldown per id mencegah tick menumpuk; bila semua sumber sibuk, yang paling lama berbunyi dipakai ulang.
    /// Id tanpa klip (placeholder pintu/langkah kaki) dilewati diam-diam.
    /// </summary>
    public sealed class SfxPlayer : MonoBehaviour
    {
        public const int PoolSize = 12;
        private const int MaxScheduled = 96;

        public static SfxPlayer Instance { get; private set; }

        /// <summary>Putar bila SfxPlayer ada (dipanggil dari animasi pintu/langkah kaki tanpa referensi langsung).</summary>
        public static void TryPlay(string id, float gain = 1f)
        {
            if (Instance != null) Instance.Play(id, gain);
        }

        /// <summary>
        /// Putar dari sumber tertentu (mis. satu avatar): cooldown dihitung per <paramref name="sourceKey"/> bila entri
        /// menandai cooldownPerSource, dan <paramref name="pan"/> −1..1 mengatur posisi stereo.
        /// </summary>
        public static bool TryPlayFrom(string id, int sourceKey, float gain = 1f, float pan = 0f) =>
            Instance != null && Instance.PlayFrom(id, sourceKey, gain, pan);

        /// <summary>Putar bila id ini tidak sedang berbunyi (pintu dipicu ulang sebelum selesai: suara tidak diulang).</summary>
        public static bool TryPlayIfIdle(string id, float gain = 1f) =>
            Instance != null && Instance.Playing(id) == 0 && Instance.Play(id, gain);

        public SfxLibrary library;
        public AudioMixerGroup group;
        /// <summary>Coach sedang bicara (untuk ducking dari kode bila mixer tidak men-duck).</summary>
        public Func<bool> voiceActive;

        private struct Scheduled
        {
            public int Entry;
            public float Time;
            public float Gain;
        }

        private const int NoSource = int.MinValue;

        private readonly Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);
        private SfxLibrary.Entry[] entries = Array.Empty<SfxLibrary.Entry>();
        private float[] lastPlay = Array.Empty<float>();
        private int[] lastClip = Array.Empty<int>();
        /// <summary>Cooldown per (entri, sumber): kunci = entri &lt;&lt; 32 | sumber. Kapasitas awal cukup, tidak tumbuh saat main.</summary>
        private readonly Dictionary<long, float> lastPlayFrom = new Dictionary<long, float>(64);
        private AudioSource[] sources;
        private int[] sourceEntry;
        private float[] sourceStart;
        private float[] sourceBase;
        private readonly Scheduled[] scheduled = new Scheduled[MaxScheduled];
        private int scheduledCount;
        private readonly float[] meterBuf = new float[256];
        private float duck = 1f;
        private bool codeDuck;
        private bool codeBase;

        // --- Statistik (overlay F1, test soak) ---
        public int PlayCount { get; private set; }
        public int SkippedCooldown { get; private set; }
        public int SkippedEmpty { get; private set; }
        public int Stolen { get; private set; }
        public int Active { get; private set; }
        public int MaxActive { get; private set; }
        public int SourceCount => sources != null ? sources.Length : 0;
        /// <summary>Setiap suara yang benar-benar diputar: (id, Time.time). Untuk uji sinkron; tanpa pendengar tidak ada biaya.</summary>
        public event Action<string, float> Played;
        /// <summary>Id terakhir yang diputar (CoachTest, debug).</summary>
        public string LastId { get; private set; }

        private void Awake() => EnsureInit();

        /// <summary>Buat pool (sekali). Dipanggil Awake; uji Edit Mode memanggilnya langsung.</summary>
        public void EnsureInit()
        {
            if (sources != null) return;
            // Yang pertama menjadi Instance (TryPlay dari pintu/langkah kaki); pemutar lain tetap berfungsi sendiri (uji).
            if (Instance == null) Instance = this;
            sources = new AudioSource[PoolSize];
            sourceEntry = new int[PoolSize];
            sourceStart = new float[PoolSize];
            sourceBase = new float[PoolSize];
            for (var i = 0; i < PoolSize; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0;
                s.loop = false;
                s.dopplerLevel = 0;
                sources[i] = s;
                sourceEntry[i] = -1;
            }
            if (library == null) library = SfxLibrary.Load();
            if (group == null) group = AudioMix.Group(AudioMix.SfxGroup);
            Configure(library, group);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Pakai library + grup mixer (dipanggil lagi bila asetnya diganti).</summary>
        public void Configure(SfxLibrary lib, AudioMixerGroup mixerGroup)
        {
            library = lib;
            group = mixerGroup;
            index.Clear();
            var list = lib != null ? lib.entries : null;
            var n = list != null ? list.Count : 0;
            entries = new SfxLibrary.Entry[n];
            lastPlay = new float[n];
            lastClip = new int[n];
            lastPlayFrom.Clear();
            for (var i = 0; i < n; i++)
            {
                entries[i] = list[i];
                lastPlay[i] = -999f;
                lastClip[i] = -1;
                if (list[i] != null && !string.IsNullOrEmpty(list[i].id) && !index.ContainsKey(list[i].id)) index[list[i].id] = i;
            }
            if (sources != null)
                foreach (var s in sources) s.outputAudioMixerGroup = group;
            codeBase = group == null;
            codeDuck = group == null || lib == null || !lib.mixerDucks;
        }

        public bool Has(string id) => id != null && index.TryGetValue(id, out var i) && entries[i] != null && entries[i].ClipCount > 0;

        /// <summary>Panjang klip (klip pertama bila banyak); 0 bila kosong.</summary>
        public float ClipLength(string id)
        {
            if (id == null || !index.TryGetValue(id, out var i) || entries[i] == null) return 0f;
            var c = entries[i].First;
            return c != null ? c.length : 0f;
        }

        /// <summary>Indeks klip terakhir yang dipilih untuk id ini (−1 bila belum pernah). Untuk uji acak tanpa ulang.</summary>
        public int LastClipIndex(string id) => id != null && index.TryGetValue(id, out var i) ? lastClip[i] : -1;

        /// <summary>Putar sekarang. False bila id tidak ada, klip kosong, atau masih cooldown.</summary>
        public bool Play(string id, float gain = 1f)
        {
            if (id == null || sources == null || !index.TryGetValue(id, out var e)) return false;
            return PlayEntry(e, gain, NoSource, 0f);
        }

        /// <summary>Putar dari sumber <paramref name="sourceKey"/> (cooldown per sumber bila entri memintanya) dengan pan stereo.</summary>
        public bool PlayFrom(string id, int sourceKey, float gain = 1f, float pan = 0f)
        {
            if (id == null || sources == null || !index.TryGetValue(id, out var e)) return false;
            return PlayEntry(e, gain, sourceKey, pan);
        }

        /// <summary>Putar setelah <paramref name="delay"/> detik (antrean tetap, tanpa coroutine).</summary>
        public void PlayAt(string id, float delay, float gain = 1f)
        {
            if (id == null || !index.TryGetValue(id, out var e)) return;
            if (delay <= 0f)
            {
                PlayEntry(e, gain, NoSource, 0f);
                return;
            }
            if (scheduledCount >= MaxScheduled) return;
            scheduled[scheduledCount++] = new Scheduled { Entry = e, Time = Time.time + delay, Gain = gain };
        }

        /// <summary>Hentikan semua suara id ini (termasuk yang masih terjadwal).</summary>
        public void Stop(string id)
        {
            if (id == null || sources == null || !index.TryGetValue(id, out var e)) return;
            for (var i = 0; i < sources.Length; i++)
                if (sourceEntry[i] == e && sources[i].isPlaying)
                {
                    sources[i].Stop();
                    sourceEntry[i] = -1;
                }
            for (var i = scheduledCount - 1; i >= 0; i--)
                if (scheduled[i].Entry == e) scheduled[i] = scheduled[--scheduledCount];
        }

        public void StopAll()
        {
            scheduledCount = 0;
            if (sources == null) return;
            for (var i = 0; i < sources.Length; i++)
            {
                sources[i].Stop();
                sourceEntry[i] = -1;
            }
        }

        /// <summary>Berapa sumber sedang memutar id ini.</summary>
        public int Playing(string id)
        {
            if (id == null || sources == null || !index.TryGetValue(id, out var e)) return 0;
            var n = 0;
            for (var i = 0; i < sources.Length; i++)
                if (sourceEntry[i] == e && sources[i].isPlaying) n++;
            return n;
        }

        private bool PlayEntry(int e, float gain, int sourceKey, float pan)
        {
            var entry = entries[e];
            var count = entry != null ? entry.ClipCount : 0;
            if (count == 0)
            {
                // Placeholder (mis. door_close yang belum ada filenya): dilewati tanpa error.
                SkippedEmpty++;
                return false;
            }
            var now = Time.time;
            if (entry.cooldown > 0f)
            {
                if (entry.cooldownPerSource && sourceKey != NoSource)
                {
                    var key = ((long)e << 32) | (uint)sourceKey;
                    if (lastPlayFrom.TryGetValue(key, out var t) && now - t < entry.cooldown)
                    {
                        SkippedCooldown++;
                        return false;
                    }
                    lastPlayFrom[key] = now;
                }
                else
                {
                    if (now - lastPlay[e] < entry.cooldown)
                    {
                        SkippedCooldown++;
                        return false;
                    }
                }
            }
            lastPlay[e] = now;
            var pick = SfxLibrary.PickNext(count, lastClip[e], UnityEngine.Random.value);
            lastClip[e] = pick;
            var slot = FreeSource();
            var s = sources[slot];
            s.Stop();
            s.clip = entry.ClipAt(pick);
            s.pitch = entry.pitchRange > 0f ? 1f + UnityEngine.Random.Range(-entry.pitchRange, entry.pitchRange) : 1f;
            s.panStereo = Mathf.Clamp(pan, -1f, 1f);
            var vary = entry.volumeRandom > 0f ? 1f - UnityEngine.Random.Range(0f, entry.volumeRandom) : 1f;
            sourceBase[slot] = entry.volume * vary * gain;
            s.volume = sourceBase[slot] * CodeGain();
            s.Play();
            sourceEntry[slot] = e;
            sourceStart[slot] = now;
            PlayCount++;
            LastId = entry.id;
            Played?.Invoke(entry.id, now);
            return true;
        }

        private int FreeSource()
        {
            var oldest = 0;
            var oldestStart = float.MaxValue;
            for (var i = 0; i < sources.Length; i++)
            {
                if (!sources[i].isPlaying) return i;
                if (sourceStart[i] < oldestStart)
                {
                    oldestStart = sourceStart[i];
                    oldest = i;
                }
            }
            Stolen++;
            return oldest;
        }

        /// <summary>Gain dari kode: level dasar SFX + slider bila tidak ada mixer, ducking bila mixer tidak men-duck.</summary>
        private float CodeGain()
        {
            var g = codeDuck ? duck : 1f;
            if (codeBase) g *= Mathf.Pow(10f, AudioMix.SfxBaseDb / 20f) * AudioMix.Sfx;
            return g;
        }

        private void Update()
        {
            var now = Time.time;
            for (var i = scheduledCount - 1; i >= 0; i--)
            {
                if (scheduled[i].Time > now) continue;
                var s = scheduled[i];
                scheduled[i] = scheduled[--scheduledCount];
                PlayEntry(s.Entry, s.Gain, NoSource, 0f);
            }

            if (codeDuck)
            {
                var speaking = voiceActive != null && voiceActive();
                var target = speaking ? Mathf.Pow(10f, AudioMix.SfxDuckDb / 20f) : 1f;
                var rate = speaking ? AudioMix.DuckAttack : AudioMix.DuckRelease;
                duck = Mathf.MoveTowards(duck, target, Time.unscaledDeltaTime / Mathf.Max(0.001f, rate) * (1f - Mathf.Pow(10f, AudioMix.SfxDuckDb / 20f)));
            }

            var active = 0;
            if (sources != null)
            {
                var g = CodeGain();
                for (var i = 0; i < sources.Length; i++)
                {
                    if (!sources[i].isPlaying)
                    {
                        sourceEntry[i] = -1;
                        continue;
                    }
                    active++;
                    sources[i].volume = sourceBase[i] * g;
                }
            }
            Active = active;
            if (active > MaxActive) MaxActive = active;
        }

        /// <summary>Level RMS (dB) semua sumber SFX saat ini, sebelum mixer (meter CoachTest).</summary>
        public float LevelDb()
        {
            if (sources == null) return -80f;
            var sum = 0f;
            var n = 0;
            for (var i = 0; i < sources.Length; i++)
            {
                if (!sources[i].isPlaying) continue;
                sources[i].GetOutputData(meterBuf, 0);
                for (var j = 0; j < meterBuf.Length; j++) sum += meterBuf[j] * meterBuf[j];
                n++;
            }
            if (n == 0) return -80f;
            return AudioMix.ToDb(Mathf.Sqrt(sum / meterBuf.Length));
        }

        public void ResetStats()
        {
            PlayCount = SkippedCooldown = SkippedEmpty = Stolen = MaxActive = 0;
        }
    }
}
