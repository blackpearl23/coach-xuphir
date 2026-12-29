using CoachXuphir.Core;
using System;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>State animasi procedural avatar pemain.</summary>
    public enum PlayerState
    {
        /// <summary>Berdiri, napas pelan.</summary>
        Idle,
        /// <summary>Jalan (masuk atau keluar): langkah kaki + ayunan lengan berlawanan, mengikuti kecepatan.</summary>
        JalanMasuk,
        /// <summary>Duduk di kursi depan meja Coach, tangan di paha.</summary>
        Duduk,
        /// <summary>Duduk, satu kaki goyang, tangan gelisah, kepala menoleh sesekali.</summary>
        GugupMenunggu,
        /// <summary>Berdiri, kedua tangan ke atas, lompat kecil; tangan tetap di atas saat berjalan.</summary>
        Selebrasi,
        /// <summary>Berdiri pelan, kepala menunduk, bahu turun; jalan lebih lambat.</summary>
        Lesu,
        /// <summary>Kedua lengan naik setengah, badan mundur sedikit (sekali jalan, lalu kembali).</summary>
        Kaget,
    }

    [Serializable]
    public sealed class PlayerStateTuning
    {
        public PlayerState state;
        [Tooltip("Detik. 0 = berulang sampai diganti. State sekali jalan (Kaget) kembali ke state sebelumnya.")]
        [Min(0)] public float duration;
        [Tooltip("Pengali sudut/tinggi gerakan.")]
        [Range(0, 2)] public float amplitude = 1;
        [Tooltip("Pengali kecepatan gerakan berulang.")]
        [Range(0.2f, 3)] public float speed = 1;

        public PlayerStateTuning() { }

        public PlayerStateTuning(PlayerState state, float duration)
        {
            this.state = state;
            this.duration = duration;
        }
    }

    /// <summary>
    /// Animasi procedural avatar pemain, tulang sama dengan Coach (lihat <see cref="BlockyAnimator"/>).
    /// Posisi di ruangan diatur AvatarController; animator ini memutar tulang. Jalan adalah overlay yang
    /// mengikuti <see cref="MoveSpeed"/>, jadi Selebrasi dan Lesu tetap terlihat saat berjalan ke Draft Board
    /// atau ke pintu. Duduk/berdiri memakai bobot tersendiri (lebih lambat untuk Lesu).
    /// Ukuran model: bahu ±0,335, lengan atas 0,25, lengan bawah 0,25, kaki 0,65.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAnimator : BlockyAnimator
    {
        [Header("Jalan")]
        [Tooltip("Panjang satu langkah (m): menentukan irama langkah dari kecepatan.")]
        [Range(0.2f, 1.2f)] public float stride = 0.55f;
        /// <summary>Jumlah kaki menapak (uji; SFX footstep_wood).</summary>
        public int Footsteps { get; private set; }
        /// <summary>
        /// Kaki kiri (true) atau kanan (false) menapak: dihitung dari fase ayunan kaki prosedural saat kaki melewati titik
        /// terendahnya (kaki tegak lurus, sin fase = 0). Hanya saat berjalan (JalanMasuk/keluar), tidak saat duduk/diam.
        /// <see cref="AvatarFootsteps"/> memutar footstep_wood dari sini.
        /// </summary>
        public event System.Action<PlayerAnimator, bool> FootDown;
        /// <summary>Kaki terakhir yang menapak (true = kiri).</summary>
        public bool LastFootLeft { get; private set; }
        /// <summary>Fase ayunan kaki sekarang (radian; kaki menapak di kelipatan π).</summary>
        public float WalkPhase => walkPhase;
        /// <summary>Animasi langkah sedang tampil (berjalan, berdiri, bobot jalan &gt; 0,5).</summary>
        public bool WalkingPose => MoveSpeed > 0.05f && walkWeight > 0.5f && sit < 0.1f;
        private int lastStep;
        [Tooltip("Ayunan kaki (derajat).")]
        [Range(0, 60)] public float legSwing = 28;
        [Tooltip("Ayunan lengan berlawanan dengan kaki (derajat).")]
        [Range(0, 60)] public float armSwing = 24;
        [Tooltip("Naik-turun badan per langkah (m).")]
        [Range(0, 0.1f)] public float walkBob = 0.03f;

        [Header("Duduk / berdiri")]
        [Tooltip("Lama duduk atau berdiri biasa (detik).")]
        [Range(0.1f, 2)] public float sitSeconds = 0.6f;
        [Tooltip("Lama berdiri saat Lesu (pelan).")]
        [Range(0.1f, 3)] public float sadStandSeconds = 1.4f;
        [Tooltip("Tinggi lompat kecil Selebrasi (m).")]
        [Range(0, 0.4f)] public float jumpHeight = 0.12f;

        [Header("State")]
        public PlayerStateTuning[] states = DefaultTunings();

        public PlayerState State { get; private set; } = PlayerState.Idle;
        public float StateTime { get; private set; }
        /// <summary>State berulang yang dituju setelah state sekali jalan selesai.</summary>
        public PlayerState RestState { get; private set; } = PlayerState.Idle;
        /// <summary>Kecepatan jalan (m/s), diisi AvatarController.</summary>
        public float MoveSpeed { get; set; }
        /// <summary>0 berdiri … 1 duduk.</summary>
        public float Sit => sit;
        /// <summary>Tidak ada kursi (Double Scout di ruangan asli): Duduk/GugupMenunggu dimainkan sambil berdiri.</summary>
        public bool Standing { get; set; }

        private float sit;
        private float walkPhase;
        private float walkWeight;
        private float noiseSeed;

        public static PlayerStateTuning[] DefaultTunings() => new[]
        {
            new PlayerStateTuning(PlayerState.Idle, 0),
            new PlayerStateTuning(PlayerState.JalanMasuk, 0),
            new PlayerStateTuning(PlayerState.Duduk, 0),
            new PlayerStateTuning(PlayerState.GugupMenunggu, 0),
            new PlayerStateTuning(PlayerState.Selebrasi, 0),
            new PlayerStateTuning(PlayerState.Lesu, 0),
            new PlayerStateTuning(PlayerState.Kaget, 1.2f),
        };

        public PlayerStateTuning Tuning(PlayerState s)
        {
            if (states != null)
                foreach (var t in states)
                    if (t != null && t.state == s) return t;
            foreach (var t in DefaultTunings())
                if (t.state == s) return t;
            return new PlayerStateTuning(s, 0);
        }

        public static bool IsSeated(PlayerState s) => s == PlayerState.Duduk || s == PlayerState.GugupMenunggu;

        protected override void Awake()
        {
            noiseSeed = UnityEngine.Random.Range(0f, 100f);
            base.Awake();
        }

        // --- API ----------------------------------------------------------------------------------

        public void Play(PlayerState state, bool restart = true)
        {
            if (!restart && state == State) return;
            if (Tuning(state).duration <= 0) RestState = state;
            BeginFade();
            State = state;
            StateTime = 0;
        }

        /// <summary>Kembali ke awal (pool): berdiri, Idle, tidak berjalan.</summary>
        public void ResetAll()
        {
            State = PlayerState.Idle;
            RestState = PlayerState.Idle;
            StateTime = 0;
            MoveSpeed = 0;
            sit = 0;
            Standing = false;
            walkWeight = 0;
            walkPhase = 0;
            lastStep = 0;
            ResetPose();
        }

        /// <summary>Terapkan pose state pada waktu tertentu tanpa crossfade (test, lembar pose).</summary>
        public void Sample(PlayerState state, float time, float moveSpeed = 0)
        {
            Bind();
            var t = Tuning(state);
            sit = SitTarget(state);
            walkWeight = moveSpeed > 0.05f ? 1 : 0;
            walkPhase = time * moveSpeed / Mathf.Max(0.05f, stride) * Mathf.PI;
            lastStep = Mathf.FloorToInt(walkPhase / Mathf.PI);
            var p = Evaluate(state, time, t.amplitude, t.speed, t.duration);
            AddLocomotion(ref p, state);
            Commit(p);
        }

        // --- Loop ---------------------------------------------------------------------------------

        private void LateUpdate()
        {
            Bind();
            var dt = Time.deltaTime;
            StateTime += dt;
            var tuning = Tuning(State);
            if (tuning.duration > 0 && StateTime >= tuning.duration)
            {
                Play(RestState);
                tuning = Tuning(State);
            }

            // Duduk/berdiri: bobot sendiri supaya tidak ikut crossfade 0,2 detik.
            var target = SitTarget(State);
            var seconds = target < sit && State == PlayerState.Lesu ? sadStandSeconds : sitSeconds;
            sit = Mathf.MoveTowards(sit, target, dt / Mathf.Max(0.05f, seconds));

            var moving = MoveSpeed > 0.05f;
            walkWeight = Mathf.MoveTowards(walkWeight, moving ? 1 : 0, dt * 6);
            walkPhase += dt * MoveSpeed / Mathf.Max(0.05f, stride) * Mathf.PI;
            // Kaki menapak tiap setengah siklus, saat ayunan melewati nol (kaki tegak = titik terendah kaki):
            // langkah genap kaki kiri, ganjil kaki kanan. Irama mengikuti MoveSpeed/stride, jadi Lesu lebih lambat.
            var step = Mathf.FloorToInt(walkPhase / Mathf.PI);
            if (step != lastStep)
            {
                lastStep = step;
                if (WalkingPose)
                {
                    Footsteps++;
                    LastFootLeft = (step & 1) == 0;
                    FootDown?.Invoke(this, LastFootLeft);
                }
            }

            var pose = Crossfaded(Evaluate(State, StateTime, tuning.amplitude, tuning.speed, tuning.duration), dt);
            AddLocomotion(ref pose, State);
            Commit(pose);
        }

        private float SitTarget(PlayerState s)
        {
            if (Standing) return 0;
            if (IsSeated(s)) return 1;
            // Kaget tidak berdiri: tetap pada posisi state sebelumnya.
            if (s == PlayerState.Kaget) return IsSeated(RestState) ? 1 : 0;
            return 0;
        }

        private void Lap(Vector3[] e)
        {
            if (Standing) ArmsHang(e);
            else HandsOnLap(e);
        }

        /// <summary>Duduk (kaki ke depan, pinggul turun) dan langkah jalan di atas pose state.</summary>
        private void AddLocomotion(ref Pose p, PlayerState state)
        {
            var e = p.Euler;
            var s = Smooth01(sit);
            SeatBlend(ref p, s);

            var w = walkWeight * (1 - s);
            if (w <= 0.001f) return;
            var sad = state == PlayerState.Lesu;
            var swing = Mathf.Sin(walkPhase);
            var legs = legSwing * (sad ? 0.6f : 1) * w;
            e[(int)CoachBone.LegL] += new Vector3(-legs * swing, 0, 0);
            e[(int)CoachBone.LegR] += new Vector3(legs * swing, 0, 0);
            // Lengan berlawanan dengan kaki; Selebrasi tetap mengangkat tangan.
            if (state != PlayerState.Selebrasi)
            {
                var arms = armSwing * (sad ? 0.35f : 1) * w;
                e[(int)CoachBone.ArmUpperL] += new Vector3(arms * swing, 0, 0);
                e[(int)CoachBone.ArmUpperR] += new Vector3(-arms * swing, 0, 0);
                e[(int)CoachBone.ArmLowerL] += new Vector3(-8 * w, 0, 0);
                e[(int)CoachBone.ArmLowerR] += new Vector3(-8 * w, 0, 0);
            }
            e[(int)CoachBone.Body] += new Vector3(3 * w, 2 * swing * w, 0);
            p.Root += new Vector3(0, walkBob * (sad ? 0.5f : 1) * w * Mathf.Abs(Mathf.Cos(walkPhase)), 0);
        }

        // --- Pose per state -----------------------------------------------------------------------

        /// <summary>Pose sebuah state pada waktu t (tanpa duduk dan langkah jalan).</summary>
        public Pose Evaluate(PlayerState state, float t, float amp, float speed, float duration)
        {
            var p = Pose.Zero();
            var e = p.Euler;
            var ts = t * speed;
            Breath(ref p, ts, amp, 3.6f);

            switch (state)
            {
                case PlayerState.Idle:
                {
                    var look = (Mathf.PerlinNoise(ts * 0.2f, noiseSeed) * 2 - 1) * 12 * amp;
                    e[(int)CoachBone.Head] += new Vector3(0, look, 0);
                    ArmsHang(e);
                    break;
                }
                case PlayerState.JalanMasuk:
                    e[(int)CoachBone.Head] += new Vector3(3, 0, 0);
                    ArmsHang(e);
                    break;
                case PlayerState.Duduk:
                {
                    var look = (Mathf.PerlinNoise(ts * 0.15f, noiseSeed) * 2 - 1) * 8 * amp;
                    e[(int)CoachBone.Head] += new Vector3(2, look, 0);
                    Lap(e);
                    break;
                }
                case PlayerState.GugupMenunggu:
                {
                    Lap(e);
                    // Kaki kanan goyang (tumit naik-turun ~3 Hz), tangan saling gosok.
                    var tap = 0.5f + 0.5f * Mathf.Sin(ts * Mathf.PI * 2 * 3.2f);
                    e[(int)CoachBone.LegR] += new Vector3(-9 * amp * tap, 0, 0);
                    var rub = Mathf.Sin(ts * Mathf.PI * 2 * 2.1f) * 6 * amp;
                    e[(int)CoachBone.ArmLowerL] += new Vector3(rub, 0, 0);
                    e[(int)CoachBone.ArmLowerR] += new Vector3(-rub, 0, 0);
                    // Sesekali menoleh cepat ke samping (Perlin dipertajam), lalu kembali ke Coach.
                    var n = Mathf.PerlinNoise(ts * 0.35f, noiseSeed) * 2 - 1;
                    var glance = Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), 0.6f) * 26 * amp;
                    e[(int)CoachBone.Head] += new Vector3(4 + 3 * Mathf.Sin(ts * 1.3f), glance, 0);
                    e[(int)CoachBone.Body] += new Vector3(2 * Mathf.Sin(ts * 0.9f), 0, 1.5f * Mathf.Sin(ts * 1.7f));
                    break;
                }
                case PlayerState.Selebrasi:
                {
                    // Kedua tangan ke atas sambil melambai, kepala mendongak, 2 lompatan kecil di awal.
                    var arms = Smooth01(t / 0.3f);
                    var wave = 10 * Mathf.Sin(ts * 11);
                    Mix(ref e[(int)CoachBone.ArmUpperL], new Vector3(-165 * amp, 0, -14 + wave), arms);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-165 * amp, 0, 14 - wave), arms);
                    Mix(ref e[(int)CoachBone.ArmLowerL], new Vector3(-10, 0, 0), arms);
                    Mix(ref e[(int)CoachBone.ArmLowerR], new Vector3(-10, 0, 0), arms);
                    e[(int)CoachBone.Head] += new Vector3(-10 * arms, 0, 0);
                    var jt = (t - 0.4f) / 0.5f;
                    if (jt > 0 && jt < 2) p.Root += new Vector3(0, Mathf.Abs(Mathf.Sin(jt * Mathf.PI)) * jumpHeight * amp, 0);
                    break;
                }
                case PlayerState.Lesu:
                {
                    // Badan membungkuk, kepala menunduk, bahu turun (lengan menggantung ke dalam).
                    var k = Smooth01(t / 0.8f);
                    e[(int)CoachBone.Body] += new Vector3(12 * amp * k, 0, 0);
                    e[(int)CoachBone.Head] += new Vector3(24 * amp * k, 3 * Mathf.Sin(ts * 0.7f) * k, 0);
                    e[(int)CoachBone.ArmUpperL] = new Vector3(-6 * k, 0, 4 * k);
                    e[(int)CoachBone.ArmUpperR] = new Vector3(-6 * k, 0, -4 * k);
                    e[(int)CoachBone.ArmLowerL] = new Vector3(-4 * k, 0, 0);
                    e[(int)CoachBone.ArmLowerR] = new Vector3(-4 * k, 0, 0);
                    p.Root += new Vector3(0, -0.025f * amp * k, 0);
                    break;
                }
                case PlayerState.Kaget:
                {
                    if (IsSeated(RestState) && !Standing) HandsOnLap(e);
                    else ArmsHang(e);
                    var k = Envelope(t, duration, 0.12f, 0.3f);
                    e[(int)CoachBone.Body] += new Vector3(-9 * amp * k, 0, 0);
                    e[(int)CoachBone.Head] += new Vector3(-7 * amp * k, 0, 0);
                    p.Root += new Vector3(0, 0.01f * k, -0.04f * amp * k);
                    Mix(ref e[(int)CoachBone.ArmUpperL], new Vector3(-60 * amp, 0, -35 * amp), k);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-60 * amp, 0, 35 * amp), k);
                    Mix(ref e[(int)CoachBone.ArmLowerL], new Vector3(-50, 0, 0), k);
                    Mix(ref e[(int)CoachBone.ArmLowerR], new Vector3(-50, 0, 0), k);
                    break;
                }
            }
            return p;
        }

        private static void ArmsHang(Vector3[] e)
        {
            e[(int)CoachBone.ArmUpperL] = new Vector3(0, 0, -3);
            e[(int)CoachBone.ArmUpperR] = new Vector3(0, 0, 3);
        }

        /// <summary>Tangan bertumpu di paha saat duduk (FK: lengan hampir lurus, 30° ke depan).</summary>
        private static void HandsOnLap(Vector3[] e)
        {
            e[(int)CoachBone.ArmUpperL] = new Vector3(-30, 0, -3);
            e[(int)CoachBone.ArmUpperR] = new Vector3(-30, 0, 3);
            e[(int)CoachBone.ArmLowerL] = new Vector3(-10, 0, 0);
            e[(int)CoachBone.ArmLowerR] = new Vector3(-10, 0, 0);
        }
    }
}
