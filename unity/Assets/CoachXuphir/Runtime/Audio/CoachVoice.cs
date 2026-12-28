using System;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Satu suara Coach. Menjalankan <see cref="VoiceScheduler"/>, memutar klip dari AudioLibrary,
    /// mengirim amplitudo ke CoachView (lip flap), menampilkan bubble, dan men-duck musik -8 dB.
    /// </summary>
    public sealed class CoachVoice : MonoBehaviour
    {
        public readonly VoiceScheduler Scheduler = new VoiceScheduler();

        public AudioSource source;
        public AudioSource music;
        public CoachViewBase coach;
        public AudioLibrary library;
        public Func<BootstrapData> bootstrap;

        /// <summary>Kalimat mulai: (request, teks, perkiraan durasi detik).</summary>
        public event Action<VoiceRequest, string, float> LineStarted;

        public float musicVolume = 0.35f;
        public float duckDb = -8f;

        private readonly float[] samples = new float[256];
        private float level;

        public static double Now => Time.realtimeSinceStartupAsDouble;

        private void Awake()
        {
            Scheduler.ClipLength = id => library != null ? library.Length(id) : null;
        }

        public void Say(VoiceRequest req)
        {
            var start = Scheduler.Request(req, Now);
            if (start != null) Begin(start);
        }

        public void StopAll()
        {
            Scheduler.Stop(true);
            if (source != null) source.Stop();
        }

        public void CancelTurn(int turnId)
        {
            if (Scheduler.CancelTurn(turnId) && source != null) source.Stop();
        }

        public bool IsSpeaking => Scheduler.IsSpeaking(Now);

        private void Begin(VoiceRequest req)
        {
            var line = bootstrap?.Invoke()?.Line(req.LineId);
            var text = line?.Text ?? "";
            var estimate = (float)Scheduler.LengthOf(req.LineId);
            LineStarted?.Invoke(req, text, estimate);
            if (source == null || library == null) return;
            source.Stop();
            var clip = library.Peek(req.LineId);
            if (clip != null)
            {
                Play(req, clip);
                return;
            }
            library.Get(req.LineId, c =>
            {
                // Hanya putar bila kalimat ini masih yang aktif (belum diganti/di-skip).
                if (c == null || Scheduler.Current != req) return;
                Play(req, c);
            });
        }

        private void Play(VoiceRequest req, AudioClip clip)
        {
            source.clip = clip;
            source.Play();
            Scheduler.UpdateCurrentLength(req.LineId, Now, clip.length);
        }

        private void Update()
        {
            var next = Scheduler.Tick(Now);
            if (next != null) Begin(next);

            // Lip flap dari amplitudo keluaran AudioSource.
            var target = 0f;
            if (source != null && source.isPlaying)
            {
                source.GetOutputData(samples, 0);
                var sum = 0f;
                for (var i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
                target = Mathf.Clamp01(Mathf.Sqrt(sum / samples.Length) * 9f);
            }
            level = Mathf.Lerp(level, target, 1 - Mathf.Exp(-25 * Time.deltaTime));
            if (coach != null) coach.SetTalkLevel(level);

            if (music != null)
            {
                var speaking = source != null && source.isPlaying;
                var targetVol = musicVolume * (speaking ? Mathf.Pow(10, duckDb / 20f) : 1f);
                music.volume = Mathf.MoveTowards(music.volume, targetVol, Time.deltaTime * 1.5f);
            }
        }
    }
}
