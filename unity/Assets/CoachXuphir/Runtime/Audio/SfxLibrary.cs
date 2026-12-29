using System;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Daftar efek suara: id = nama file tanpa "sfx_" (mis. "card_spin", "reveal_legend"). Dibuat/dilengkapi otomatis
    /// oleh menu Coach Xuphir → Audio → Siapkan SFX + Mixer dari <c>Assets/Audio/SFX/sfx/</c>; nilai yang sudah disetel
    /// di Inspector tidak ditimpa. Id placeholder (pintu, langkah kaki) boleh tanpa klip.
    /// </summary>
    [CreateAssetMenu(menuName = "Coach Xuphir/SFX Library", fileName = "SfxLibrary")]
    public sealed class SfxLibrary : ScriptableObject
    {
        public const string ResourcePath = "CoachXuphir/SfxLibrary";

        [Serializable]
        public sealed class Entry
        {
            public string id;
            [Tooltip("Satu atau lebih klip. Lebih dari satu: dipilih acak, tidak pernah sama dua kali berturut-turut.")]
            public List<AudioClip> clips = new List<AudioClip>();
            [Tooltip("Lama (satu klip); dipindah ke clips oleh menu Coach Xuphir → Audio.")]
            [HideInInspector] public AudioClip clip;
            [Range(0f, 2f)] public float volume = 1f;
            [Tooltip("Volume acak: dikali [1 − nilai ini, 1] (footstep 0,15 = 0,85..1,0).")]
            [Range(0f, 0.9f)] public float volumeRandom;
            [Tooltip("Pitch acak ± nilai ini (0 = tetap).")]
            [Range(0f, 0.5f)] public float pitchRange;
            [Tooltip("Jeda minimum antar putar id yang sama (detik), supaya tidak menumpuk.")]
            [Range(0f, 2f)] public float cooldown;
            [Tooltip("Cooldown dihitung per sumber (per avatar), bukan global: Double Scout tetap terdengar dua langkah.")]
            public bool cooldownPerSource;
            [Tooltip("Klip belum ada (akan menyusul): boleh kosong, Play dilewati tanpa error.")]
            public bool placeholder;

            public int ClipCount
            {
                get
                {
                    var n = 0;
                    if (clips != null)
                        foreach (var c in clips) if (c != null) n++;
                    return n > 0 ? n : clip != null ? 1 : 0;
                }
            }

            /// <summary>Klip ke-i di antara klip yang terisi (null dilewati).</summary>
            public AudioClip ClipAt(int i)
            {
                if (clips != null)
                    foreach (var c in clips)
                    {
                        if (c == null) continue;
                        if (i-- == 0) return c;
                    }
                return clips == null || clips.Count == 0 || clip != null ? clip : null;
            }

            /// <summary>Klip pertama (atau null).</summary>
            public AudioClip First => ClipAt(0);
        }

        /// <summary>
        /// Indeks klip berikutnya dari <paramref name="count"/> klip, acak tapi tidak sama dengan <paramref name="last"/>.
        /// <paramref name="r01"/> = angka acak [0, 1).
        /// </summary>
        public static int PickNext(int count, int last, float r01)
        {
            if (count <= 1) return 0;
            r01 = Mathf.Clamp(r01, 0f, 0.99999f);
            if (last < 0 || last >= count) return (int)(r01 * count);
            // Pilih dari count−1 sisanya, lalu lompati indeks terakhir.
            var i = (int)(r01 * (count - 1));
            return i >= last ? i + 1 : i;
        }

        /// <summary>Versi isi library (naik bila nilai bawaan berubah dan perlu diterapkan ke aset lama).</summary>
        public const int CurrentVersion = 2;
        [HideInInspector] public int version;

        public List<Entry> entries = new List<Entry>();
        [Tooltip("Mixer men-duck SFX/Music lewat sidechain Duck Volume. Mati = SfxPlayer/CoachVoice men-duck dari kode.")]
        public bool mixerDucks;

        public Entry Find(string id)
        {
            foreach (var e in entries)
                if (e != null && e.id == id) return e;
            return null;
        }

        /// <summary>Entri baru dengan nilai awal untuk id ini.</summary>
        public static Entry NewEntry(string id)
        {
            var e = new Entry { id = id };
            ApplyDefaults(e);
            return e;
        }

        /// <summary>Tulis nilai awal id ini ke entri (volume, acak, cooldown). Klip tidak disentuh.</summary>
        public static void ApplyDefaults(Entry e)
        {
            Defaults(e.id, out e.volume, out e.pitchRange, out e.cooldown);
            e.volumeRandom = 0f;
            e.cooldownPerSource = false;
            if (e.id == SfxId.FootstepWood)
            {
                // Pitch 0,94–1,06, volume 0,85–1,0, cooldown 0,12 dtk per avatar (Double Scout: dua langkah tetap terdengar).
                e.volumeRandom = 0.15f;
                e.cooldownPerSource = true;
            }
        }

        /// <summary>Nilai awal per id (dipakai saat membuat entri baru).</summary>
        public static void Defaults(string id, out float volume, out float pitchRange, out float cooldown)
        {
            volume = 1f;
            pitchRange = 0f;
            cooldown = 0f;
            switch (id)
            {
                case SfxId.OvrCounterTick:
                    pitchRange = 0.08f;
                    cooldown = 0.03f;
                    break;
                case SfxId.StatTick:
                case SfxId.StatTickHigh:
                    pitchRange = 0.04f;
                    cooldown = 0.05f;
                    break;
                case SfxId.FootstepWood:
                    pitchRange = 0.06f;
                    cooldown = 0.12f;
                    volume = 1f;
                    break;
                case SfxId.DoorOpen:
                    volume = 0.9f;
                    break;
                case SfxId.GiftSmall:
                    cooldown = 0.12f;
                    break;
                case SfxId.GiftBig:
                case SfxId.EnergyFull:
                    cooldown = 0.4f;
                    break;
            }
        }

        private static SfxLibrary cached;

        public static SfxLibrary Load()
        {
            if (cached == null) cached = Resources.Load<SfxLibrary>(ResourcePath);
            return cached;
        }
    }
}
