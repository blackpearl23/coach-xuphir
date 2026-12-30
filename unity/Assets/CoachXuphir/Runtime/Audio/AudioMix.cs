using UnityEngine;
using UnityEngine.Audio;

namespace CoachXuphir
{
    /// <summary>
    /// Akses AudioMixer <c>Resources/CoachXuphir/CoachXuphirMixer</c>: Master &gt; Voice, SFX, Music. Volume grup
    /// di-expose (VoiceVolume, SfxVolume, MusicVolume) dan diisi dari slider Operator Panel: level dasar (SFX −6 dB)
    /// + 20·log10(slider). Mixer dibuat oleh menu Coach Xuphir → Audio → Siapkan SFX + Mixer.
    /// </summary>
    public static class AudioMix
    {
        public const string ResourcePath = "CoachXuphir/CoachXuphirMixer";
        public const string VoiceGroup = "Voice";
        public const string SfxGroup = "SFX";
        public const string MusicGroup = "Music";
        public const string VoiceParam = "VoiceVolume";
        public const string SfxParam = "SfxVolume";
        public const string MusicParam = "MusicVolume";

        /// <summary>Level dasar grup (dB) saat slider 100%.</summary>
        public const float VoiceBaseDb = 0f;
        public const float SfxBaseDb = -6f;
        public const float MusicBaseDb = 0f;

        /// <summary>Ducking saat Coach bicara (dB), attack/release (detik).</summary>
        public const float SfxDuckDb = -4f;
        public const float MusicDuckDb = -8f;
        public const float DuckAttack = 0.05f;
        public const float DuckRelease = 0.3f;

        private static AudioMixer mixer;
        private static bool searched;

        public static AudioMixer Mixer
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    mixer = Resources.Load<AudioMixer>(ResourcePath);
                }
                return mixer;
            }
        }

        public static AudioMixerGroup Group(string name)
        {
            var m = Mixer;
            if (m == null) return null;
            var found = m.FindMatchingGroups(name);
            foreach (var g in found)
                if (g.name == name) return g;
            return found.Length > 0 ? found[0] : null;
        }

        public static float ToDb(float linear) => linear <= 0.0001f ? -80f : 20f * Mathf.Log10(linear);

        public static float Voice { get; private set; } = 1;
        public static float Sfx { get; private set; } = 1;
        public static float Music { get; private set; } = 1;

        /// <summary>Volume slider 0..1 per grup (Operator Panel / display.json).</summary>
        public static void SetVolumes(float voice, float sfx, float music)
        {
            Voice = Mathf.Clamp01(voice);
            Sfx = Mathf.Clamp01(sfx);
            Music = Mathf.Clamp01(music);
            var m = Mixer;
            if (m == null) return;
            m.SetFloat(VoiceParam, TargetDb(VoiceParam));
            m.SetFloat(SfxParam, TargetDb(SfxParam));
            m.SetFloat(MusicParam, TargetDb(MusicParam));
        }

        /// <summary>Gain grup yang diminta slider: level dasar + 20·log10(slider), minimal −80 dB.</summary>
        public static float TargetDb(string param)
        {
            switch (param)
            {
                case VoiceParam: return Mathf.Max(-80f, VoiceBaseDb + ToDb(Voice));
                case SfxParam: return Mathf.Max(-80f, SfxBaseDb + ToDb(Sfx));
                default: return Mathf.Max(-80f, MusicBaseDb + ToDb(Music));
            }
        }

        /// <summary>Gain grup sekarang (dB) dari parameter exposed; tanpa mixer = level dasar + slider.</summary>
        public static float GroupDb(string param)
        {
            var m = Mixer;
            if (m != null && m.GetFloat(param, out var db)) return db;
            switch (param)
            {
                case VoiceParam: return VoiceBaseDb + ToDb(Voice);
                case SfxParam: return SfxBaseDb + ToDb(Sfx);
                default: return MusicBaseDb + ToDb(Music);
            }
        }
    }
}
