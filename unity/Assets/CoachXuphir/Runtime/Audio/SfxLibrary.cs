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
            public AudioClip clip;
            [Range(0f, 2f)] public float volume = 1f;
            [Tooltip("Pitch acak ± nilai ini (0 = tetap).")]
            [Range(0f, 0.5f)] public float pitchRange;
            [Tooltip("Jeda minimum antar putar id yang sama (detik), supaya tidak menumpuk.")]
            [Range(0f, 2f)] public float cooldown;
            [Tooltip("Klip belum ada (akan menyusul): boleh kosong, Play dilewati tanpa error.")]
            public bool placeholder;
        }

        public List<Entry> entries = new List<Entry>();
        [Tooltip("Mixer men-duck SFX/Music lewat sidechain Duck Volume. Mati = SfxPlayer/CoachVoice men-duck dari kode.")]
        public bool mixerDucks;

        public Entry Find(string id)
        {
            foreach (var e in entries)
                if (e != null && e.id == id) return e;
            return null;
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
                    cooldown = 0.08f;
                    volume = 0.6f;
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
