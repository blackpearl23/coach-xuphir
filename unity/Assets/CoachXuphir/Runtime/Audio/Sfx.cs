using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    public enum SfxKind
    {
        Door,
        CardFlip,
        StatTick,
        OvrHit,
        LegendHit,
        Stamp,
        GiftSmall,
        GiftMedium,
        GiftBig,
        Fail,
    }

    /// <summary>
    /// Efek suara sintetis (tanpa file aset) sebagai placeholder. Ganti dengan klip sungguhan lewat
    /// <see cref="Override"/> bila sound designer sudah menyiapkan file.
    /// </summary>
    public sealed class Sfx : MonoBehaviour
    {
        private const int Rate = 48000;
        private readonly Dictionary<SfxKind, AudioClip> clips = new Dictionary<SfxKind, AudioClip>();
        private AudioSource source;
        public float volume = 0.5f;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
        }

        public void Override(SfxKind kind, AudioClip clip) => clips[kind] = clip;

        public void Play(SfxKind kind, float gain = 1f)
        {
            if (!clips.TryGetValue(kind, out var clip) || clip == null) clips[kind] = clip = Make(kind);
            source.PlayOneShot(clip, volume * gain);
        }

        private static AudioClip Make(SfxKind kind)
        {
            switch (kind)
            {
                case SfxKind.Door: return Synth(kind, 0.35f, (t, d) => Noise(t) * 0.25f * Env(t, d, 0.01f) + Sine(90, t) * 0.4f * Env(t, d, 0.005f));
                case SfxKind.CardFlip: return Synth(kind, 0.4f, (t, d) => Noise(t) * 0.35f * Mathf.Sin(Mathf.PI * t / d) * (0.5f + 0.5f * Mathf.Sin(t * 60)));
                case SfxKind.StatTick: return Synth(kind, 0.07f, (t, d) => Sine(1320, t) * 0.35f * Env(t, d, 0.002f));
                case SfxKind.OvrHit: return Synth(kind, 0.6f, (t, d) => (Sine(220, t) + Sine(330, t) * 0.6f + Sine(440, t) * 0.4f) * 0.3f * Env(t, d, 0.005f));
                case SfxKind.LegendHit: return Synth(kind, 1.6f, (t, d) => (Sine(261.6f, t) + Sine(329.6f, t) + Sine(392f, t) + Sine(523.2f, t) * 0.7f) * 0.2f * Env(t, d, 0.02f));
                case SfxKind.Stamp: return Synth(kind, 0.25f, (t, d) => (Noise(t) * 0.4f + Sine(70, t) * 0.8f) * Env(t, d, 0.002f));
                case SfxKind.GiftSmall: return Arp(kind, new[] { 880f, 1320f }, 0.08f);
                case SfxKind.GiftMedium: return Arp(kind, new[] { 660f, 880f, 1100f, 1320f }, 0.07f);
                case SfxKind.GiftBig: return Arp(kind, new[] { 523f, 659f, 784f, 1047f, 1319f, 1568f }, 0.08f);
                case SfxKind.Fail: return Synth(kind, 0.7f, (t, d) => Sine(Mathf.Lerp(300, 120, t / d), t) * 0.4f * Env(t, d, 0.01f));
                default: return Synth(kind, 0.1f, (t, d) => 0);
            }
        }

        private static float Sine(float hz, float t) => Mathf.Sin(2 * Mathf.PI * hz * t);

        private static float Noise(float t)
        {
            var x = Mathf.Sin(t * 12345.678f) * 43758.5453f;
            return (x - Mathf.Floor(x)) * 2 - 1;
        }

        private static float Env(float t, float d, float attack) => Mathf.Clamp01(t / attack) * Mathf.Pow(1 - Mathf.Clamp01(t / d), 2);

        private static AudioClip Arp(SfxKind kind, float[] notes, float step)
        {
            var d = step * notes.Length + 0.35f;
            return Synth(kind, d, (t, dur) =>
            {
                var v = 0f;
                for (var i = 0; i < notes.Length; i++)
                {
                    var lt = t - i * step;
                    if (lt < 0) continue;
                    v += Sine(notes[i], lt) * Env(lt, 0.4f, 0.004f) * 0.3f;
                }
                return v;
            });
        }

        private static AudioClip Synth(SfxKind kind, float seconds, System.Func<float, float, float> f)
        {
            var n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (var i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate, seconds), -1, 1);
            var clip = AudioClip.Create("sfx_" + kind, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
