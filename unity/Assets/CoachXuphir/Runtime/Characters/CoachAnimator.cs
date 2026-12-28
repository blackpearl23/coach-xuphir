using System;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>State animasi procedural Coach (model blocky, tanpa Animator).</summary>
    public enum CoachState
    {
        Idle,
        Bicara,
        Kaget,
        TepukTangan,
        Geleng,
        Facepalm,
        Menunjuk,
        Heboh,
        DudukSantai,
    }

    public enum CoachBone
    {
        Body,
        Head,
        ArmUpperL,
        ArmLowerL,
        ArmUpperR,
        ArmLowerR,
        LegL,
        LegR,
    }

    /// <summary>Durasi, amplitudo, dan kecepatan satu state; bisa disetel di Inspector.</summary>
    [Serializable]
    public sealed class CoachStateTuning
    {
        public CoachState state;
        [Tooltip("Detik. 0 = berulang sampai diganti. State sekali jalan kembali ke Idle/DudukSantai setelahnya.")]
        [Min(0)] public float duration;
        [Tooltip("Pengali sudut gerakan.")]
        [Range(0, 2)] public float amplitude = 1;
        [Tooltip("Pengali kecepatan gerakan berulang (napas, tepuk, geleng).")]
        [Range(0.2f, 3)] public float speed = 1;

        public CoachStateTuning() { }

        public CoachStateTuning(CoachState state, float duration)
        {
            this.state = state;
            this.duration = duration;
        }
    }

    /// <summary>
    /// Animasi procedural dengan memutar localRotation tulang model blocky (transform hierarchy, bukan
    /// skinned mesh): body, head, arm_upper/lower_L/R, leg_L/R. Setiap state menghasilkan pose (sudut Euler
    /// per tulang relatif pose awal + geser root); pergantian state di-crossfade, lalu overlay menoleh,
    /// condong, angguk, dan anggukan bicara ditambahkan di atasnya.
    ///
    /// Sumbu (ruang Unity, model menghadap +Z, _L di -X): X negatif = lengan/kaki ke depan,
    /// X positif pada kepala/badan = menunduk/condong ke depan, Y kepala = menoleh.
    /// Sudut facepalm dan tepuk tangan dihitung dengan forward kinematics dari ukuran model
    /// (bahu ±0,34; lengan atas 0,275; lengan bawah 0,28).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoachAnimator : MonoBehaviour
    {
        public static readonly string[] BoneNames =
            { "body", "head", "arm_upper_L", "arm_lower_L", "arm_upper_R", "arm_lower_R", "leg_L", "leg_R" };

        [Header("Tulang (diisi otomatis dari nama bila kosong)")]
        public Transform root;
        public Transform body;
        public Transform head;
        public Transform armUpperL;
        public Transform armLowerL;
        public Transform armUpperR;
        public Transform armLowerR;
        public Transform legL;
        public Transform legR;

        [Header("Umum")]
        [Tooltip("Lama crossfade antar pose (detik).")]
        [Range(0.05f, 0.6f)] public float crossfade = 0.2f;
        [Tooltip("Duduk di kursi: kaki ke depan, root turun sebesar seatDrop.")]
        public bool seated = true;
        [Tooltip("Turunnya pinggul saat duduk (m). Pinggul model 0,65 m; dudukan kursi 0,55 m.")]
        public float seatDrop = 0.09f;
        [Tooltip("Batas menoleh kiri/kanan (derajat).")]
        [Range(0, 90)] public float maxLookYaw = 70;
        [Tooltip("Kecepatan kepala mengikuti target tengok.")]
        [Range(1, 20)] public float lookSpeed = 6;
        [Tooltip("Sudut condong badan ke depan saat menatap kartu.")]
        [Range(0, 30)] public float leanAngle = 12;
        [Tooltip("Sudut angguk kecil (Prospect/Rising Star).")]
        [Range(0, 25)] public float nodAngle = 10;
        [Tooltip("Bicara: kembali ke Idle setelah suara diam sekian detik.")]
        [Range(0.2f, 5)] public float silenceToRest = 1.0f;

        [Header("State")]
        public CoachStateTuning[] states = DefaultTunings();

        public CoachState State { get; private set; } = CoachState.Idle;
        public float StateTime { get; private set; }
        /// <summary>State berulang yang dituju setelah state sekali jalan selesai.</summary>
        public CoachState RestState { get; private set; } = CoachState.Idle;
        public bool BonesReady => Bones[0] != null && Bones[1] != null;

        private readonly Transform[] boneArray = new Transform[8];
        private readonly Quaternion[] bind = new Quaternion[8];
        private Vector3 rootBind;
        private bool bound;

        private Pose from = Pose.Zero();
        private Pose last = Pose.Zero();
        private float fadeT = 1;
        private float talk;
        private float silentFor;
        private Vector3? lookTarget;
        private float lookYaw, lookPitch;
        private float lean, leanTarget;
        private float nodT = -1;
        private float noiseSeed;

        /// <summary>Pose: sudut Euler per tulang (relatif pose awal) + geser root.</summary>
        public struct Pose
        {
            public Vector3[] Euler;
            public Vector3 Root;

            public static Pose Zero() => new Pose { Euler = new Vector3[8], Root = Vector3.zero };

            public Pose Copy()
            {
                var p = new Pose { Euler = new Vector3[8], Root = Root };
                Array.Copy(Euler, p.Euler, 8);
                return p;
            }
        }

        public static CoachStateTuning[] DefaultTunings() => new[]
        {
            new CoachStateTuning(CoachState.Idle, 0),
            new CoachStateTuning(CoachState.Bicara, 0),
            new CoachStateTuning(CoachState.Kaget, 1.6f),
            new CoachStateTuning(CoachState.TepukTangan, 2.4f),
            new CoachStateTuning(CoachState.Geleng, 1.8f),
            new CoachStateTuning(CoachState.Facepalm, 2.6f),
            new CoachStateTuning(CoachState.Menunjuk, 2.0f),
            new CoachStateTuning(CoachState.Heboh, 3.4f),
            new CoachStateTuning(CoachState.DudukSantai, 0),
        };

        public Transform[] Bones
        {
            get
            {
                boneArray[0] = body; boneArray[1] = head;
                boneArray[2] = armUpperL; boneArray[3] = armLowerL;
                boneArray[4] = armUpperR; boneArray[5] = armLowerR;
                boneArray[6] = legL; boneArray[7] = legR;
                return boneArray;
            }
        }

        public CoachStateTuning Tuning(CoachState s)
        {
            if (states != null)
                foreach (var t in states)
                    if (t != null && t.state == s) return t;
            foreach (var t in DefaultTunings())
                if (t.state == s) return t;
            return new CoachStateTuning(s, 0);
        }

        /// <summary>Cari tulang berdasarkan nama (root, body, head, arm_upper_L, ...). Mengembalikan nama yang tidak ketemu.</summary>
        public string FindBones()
        {
            var missing = "";
            Transform Find(string n)
            {
                var t = FindDeep(transform, n);
                if (t == null) missing += (missing.Length > 0 ? ", " : "") + n;
                return t;
            }
            if (body == null) body = Find("body");
            // glTFast menggabungkan node akar tunggal ("root") ke objek hasil impor: pakai induk body.
            if (root == null) root = FindDeep(transform, "root") ?? (body != null && body.parent != null ? body.parent : Find("root"));
            if (head == null) head = Find("head");
            if (armUpperL == null) armUpperL = Find("arm_upper_L");
            if (armLowerL == null) armLowerL = Find("arm_lower_L");
            if (armUpperR == null) armUpperR = Find("arm_upper_R");
            if (armLowerR == null) armLowerR = Find("arm_lower_R");
            if (legL == null) legL = Find("leg_L");
            if (legR == null) legR = Find("leg_R");
            return missing;
        }

        public static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (c.name == name) return c;
                var d = FindDeep(c, name);
                if (d != null) return d;
            }
            return null;
        }

        private void Awake()
        {
            noiseSeed = UnityEngine.Random.Range(0f, 100f);
            Bind();
        }

        private void Bind()
        {
            if (bound) return;
            var missing = FindBones();
            if (missing.Length > 0) Debug.LogWarning($"[CoachXuphir] CoachAnimator: tulang tidak ditemukan: {missing}", this);
            var b = Bones;
            for (var i = 0; i < 8; i++) bind[i] = b[i] != null ? b[i].localRotation : Quaternion.identity;
            if (root != null) rootBind = root.localPosition;
            bound = true;
        }

        // --- API ----------------------------------------------------------------------------------

        public void Play(CoachState state, bool restart = true)
        {
            if (!restart && state == State) return;
            if (Tuning(state).duration <= 0 && state != CoachState.Bicara) RestState = state;
            from = last.Copy();
            fadeT = 0;
            State = state;
            StateTime = 0;
            silentFor = 0;
        }

        /// <summary>0..1 dari amplitudo suara (untuk anggukan saat bicara).</summary>
        public void SetTalkLevel(float level) => talk = Mathf.Clamp01(level);

        public void LookAt(Vector3? worldTarget) => lookTarget = worldTarget;

        public void Lean(float amount) => leanTarget = Mathf.Clamp01(amount);

        public void Nod() => nodT = 0;

        /// <summary>Terapkan pose state pada waktu tertentu tanpa crossfade/overlay (test, lembar pose).</summary>
        public void Sample(CoachState state, float time)
        {
            Bind();
            var t = Tuning(state);
            last = Evaluate(state, time, t.amplitude, t.speed, t.duration);
            Apply(last);
        }

        // --- Loop ---------------------------------------------------------------------------------

        private void LateUpdate()
        {
            if (!bound) Bind();
            var dt = Time.deltaTime;
            StateTime += dt;
            var tuning = Tuning(State);

            if (tuning.duration > 0 && StateTime >= tuning.duration) Play(RestState);
            else if (State == CoachState.Bicara)
            {
                silentFor = talk < 0.05f ? silentFor + dt : 0;
                if (StateTime > 0.6f && silentFor > silenceToRest) Play(RestState == CoachState.Bicara ? CoachState.Idle : RestState);
            }
            tuning = Tuning(State);

            var target = Evaluate(State, StateTime, tuning.amplitude, tuning.speed, tuning.duration);
            fadeT += dt;
            var w = crossfade <= 0 ? 1 : Smooth01(fadeT / crossfade);
            var pose = w >= 1 ? target : Blend(from, target, w);

            AddOverlays(ref pose, dt);
            last = pose;
            Apply(pose);
        }

        private void AddOverlays(ref Pose p, float dt)
        {
            // Menoleh: arah target di ruang root, kepala 70%, badan 30%.
            float yaw = 0, pitch = 0;
            if (lookTarget.HasValue && root != null && head != null)
            {
                var local = root.InverseTransformPoint(lookTarget.Value) - root.InverseTransformPoint(head.position);
                var flat = new Vector2(local.x, local.z);
                if (flat.sqrMagnitude > 1e-4f)
                {
                    yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxLookYaw, maxLookYaw);
                    pitch = Mathf.Clamp(-Mathf.Atan2(local.y, flat.magnitude) * Mathf.Rad2Deg, -25, 25);
                }
            }
            var k = 1 - Mathf.Exp(-lookSpeed * dt);
            lookYaw = Mathf.Lerp(lookYaw, yaw, k);
            lookPitch = Mathf.Lerp(lookPitch, pitch, k);
            p.Euler[(int)CoachBone.Head] += new Vector3(lookPitch * 0.8f, lookYaw * 0.7f, 0);
            p.Euler[(int)CoachBone.Body] += new Vector3(0, lookYaw * 0.3f, 0);

            // Condong ke depan menatap kartu.
            lean = Mathf.Lerp(lean, leanTarget, 1 - Mathf.Exp(-5 * dt));
            p.Euler[(int)CoachBone.Body] += new Vector3(leanAngle * lean, 0, 0);
            p.Euler[(int)CoachBone.Head] += new Vector3(leanAngle * 0.4f * lean, 0, 0);

            // Angguk kecil 2x dalam 0,8 detik.
            if (nodT >= 0)
            {
                nodT += dt;
                const float nodLen = 0.8f;
                if (nodT >= nodLen) nodT = -1;
                else p.Euler[(int)CoachBone.Head] += new Vector3(nodAngle * Mathf.Abs(Mathf.Sin(nodT / nodLen * Mathf.PI * 2)), 0, 0);
            }
        }

        // --- Pose per state -----------------------------------------------------------------------

        /// <summary>Pose sebuah state pada waktu t (detik sejak state dimulai).</summary>
        public Pose Evaluate(CoachState state, float t, float amp, float speed, float duration)
        {
            var p = Pose.Zero();
            var e = p.Euler;
            var standing = !seated;
            var ts = t * speed;

            // Dasar: duduk tegak, napas pelan, lengan bertumpu di tepi meja.
            Breath(ref p, ts, 1f * amp, 4f);
            ArmsOnDesk(e, 1);

            switch (state)
            {
                case CoachState.Idle:
                {
                    // Sesekali menoleh (noise halus, ±14°).
                    var look = (Mathf.PerlinNoise(ts * 0.18f, noiseSeed) * 2 - 1) * 14 * amp;
                    var tilt = (Mathf.PerlinNoise(noiseSeed, ts * 0.13f) * 2 - 1) * 4 * amp;
                    e[(int)CoachBone.Head] += new Vector3(tilt, look, 0);
                    break;
                }
                case CoachState.Bicara:
                {
                    // Angguk kecil mengikuti amplitudo; tangan kanan sesekali bergestur.
                    var nod = (5 * talk + 2.5f * talk * Mathf.Sin(ts * 9)) * amp;
                    e[(int)CoachBone.Head] += new Vector3(nod, 3 * Mathf.Sin(ts * 0.9f) * amp, 0);
                    var cycle = Mathf.Repeat(ts, 3.2f);
                    var g = Window(cycle, 0.4f, 1.8f, 0.35f) * amp;
                    if (g > 0)
                    {
                        Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-62, 0, 8 + 6 * Mathf.Sin(ts * 6)), g);
                        Mix(ref e[(int)CoachBone.ArmLowerR], new Vector3(-55 + 10 * Mathf.Sin(ts * 6), 0, 0), g);
                    }
                    break;
                }
                case CoachState.Kaget:
                {
                    var k = Envelope(t, duration, 0.12f, 0.35f);
                    e[(int)CoachBone.Body] += new Vector3(-8 * amp * k, 0, 0);
                    e[(int)CoachBone.Head] += new Vector3(-6 * amp * k, 0, 0);
                    p.Root += new Vector3(0, 0.01f * k, -0.03f * amp * k);
                    Mix(ref e[(int)CoachBone.ArmUpperL], new Vector3(-60 * amp, 0, -35 * amp), k);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-60 * amp, 0, 35 * amp), k);
                    Mix(ref e[(int)CoachBone.ArmLowerL], new Vector3(-50, 0, 0), k);
                    Mix(ref e[(int)CoachBone.ArmLowerR], new Vector3(-50, 0, 0), k);
                    break;
                }
                case CoachState.TepukTangan:
                {
                    // Lengan ke depan; telapak bertemu di depan dada saat sudut Z 45° (FK).
                    var k = Envelope(t, duration, 0.2f, 0.3f);
                    var clap = 0.5f - 0.5f * Mathf.Cos(ts * Mathf.PI * 2 * 2.6f); // 0 terbuka, 1 bertemu
                    var z = Mathf.Lerp(18, 45, clap) * amp;
                    Mix(ref e[(int)CoachBone.ArmUpperL], new Vector3(-55, 0, z), k);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-55, 0, -z), k);
                    Mix(ref e[(int)CoachBone.ArmLowerL], Vector3.zero, k);
                    Mix(ref e[(int)CoachBone.ArmLowerR], Vector3.zero, k);
                    e[(int)CoachBone.Head] += new Vector3(3 * clap * k, 0, 0);
                    break;
                }
                case CoachState.Geleng:
                {
                    // Tepat 3 kali geleng kiri-kanan dalam durasi state.
                    var d = duration > 0 ? duration : 1.8f;
                    var k = Envelope(t, d, 0.15f, 0.25f);
                    var yaw = 24 * amp * Mathf.Sin(Mathf.Clamp01(t / d) * Mathf.PI * 2 * 3) * k;
                    e[(int)CoachBone.Head] += new Vector3(6 * k, yaw, 0);
                    e[(int)CoachBone.Body] += new Vector3(0, -yaw * 0.12f, 0);
                    break;
                }
                case CoachState.Facepalm:
                {
                    // Tangan kanan menutup wajah, kepala menunduk (FK: tangan ±1 cm dari wajah).
                    var k = Envelope(t, duration, 0.45f, 0.45f);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-100, 0, -40), k);
                    Mix(ref e[(int)CoachBone.ArmLowerR], new Vector3(-25, 0, 0), k);
                    e[(int)CoachBone.Head] += new Vector3(18 * amp * k, 4 * Mathf.Sin(ts * 5) * k, 0);
                    e[(int)CoachBone.Body] += new Vector3(6 * amp * k, 0, 0);
                    break;
                }
                case CoachState.Menunjuk:
                {
                    // Lengan kanan lurus ke depan (kamera ada di depan Coach), sedikit menghentak di awal.
                    var k = Envelope(t, duration, 0.2f, 0.35f);
                    var jab = t < 0.7f ? 6 * Mathf.Sin(t / 0.7f * Mathf.PI * 2) : 0;
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-95 * amp - jab, 0, -4), k);
                    Mix(ref e[(int)CoachBone.ArmLowerR], Vector3.zero, k);
                    e[(int)CoachBone.Body] += new Vector3(5 * k, -6 * k, 0);
                    e[(int)CoachBone.Head] += new Vector3(-3 * k, 4 * k, 0);
                    break;
                }
                case CoachState.Heboh:
                {
                    // Berdiri dari kursi, kedua lengan ke atas, lompat kecil 2x, lalu duduk lagi.
                    var d = duration > 0 ? duration : 3.4f;
                    var stand = Smooth01(t / 0.45f) * (1 - Smooth01((t - (d - 0.6f)) / 0.55f));
                    standing = seated && stand > 0;
                    var arms = Envelope(t, d, 0.35f, 0.5f);
                    Mix(ref e[(int)CoachBone.ArmUpperL], new Vector3(-170 * amp, 0, -15 + 10 * Mathf.Sin(ts * 12)), arms);
                    Mix(ref e[(int)CoachBone.ArmUpperR], new Vector3(-170 * amp, 0, 15 - 10 * Mathf.Sin(ts * 12)), arms);
                    Mix(ref e[(int)CoachBone.ArmLowerL], Vector3.zero, arms);
                    Mix(ref e[(int)CoachBone.ArmLowerR], Vector3.zero, arms);
                    e[(int)CoachBone.Head] += new Vector3(-8 * arms, 0, 0);
                    var jumpT = (t - 0.55f) / 0.55f;
                    var jump = jumpT > 0 && jumpT < 2 ? Mathf.Abs(Mathf.Sin(jumpT * Mathf.PI)) * 0.13f * amp : 0;
                    if (seated) SeatBlend(ref p, 1 - stand);
                    p.Root += new Vector3(0, jump, 0);
                    return p;
                }
                case CoachState.DudukSantai:
                {
                    // Bersandar sedikit (sampai sandaran kursi), lengan lebih jauh di meja, kepala bergoyang pelan.
                    Breath(ref p, ts, 0.6f * amp, 5.5f);
                    e[(int)CoachBone.Body] += new Vector3(-6 * amp, 0, 0);
                    e[(int)CoachBone.Head] += new Vector3(-4 * amp, 7 * amp * Mathf.Sin(ts * 0.45f), 2 * Mathf.Sin(ts * 0.3f));
                    ArmsOnDesk(e, 0);
                    e[(int)CoachBone.ArmUpperL] = new Vector3(-45, 0, -6);
                    e[(int)CoachBone.ArmUpperR] = new Vector3(-45, 0, 6);
                    e[(int)CoachBone.ArmLowerL] = new Vector3(-40, 0, 0);
                    e[(int)CoachBone.ArmLowerR] = new Vector3(-40, 0, 0);
                    break;
                }
            }

            if (seated && !standing) SeatBlend(ref p, 1);
            return p;
        }

        private static void Breath(ref Pose p, float t, float amp, float period)
        {
            var s = Mathf.Sin(t / period * Mathf.PI * 2);
            p.Euler[(int)CoachBone.Body] += new Vector3(-0.8f * s * amp, 0, 0);
            p.Root += new Vector3(0, 0.006f * s * amp, 0);
        }

        /// <summary>Lengan bertumpu di tepi meja (FK: tangan y ≈ 0,9 m, 0,45 m di depan bahu).</summary>
        private static void ArmsOnDesk(Vector3[] e, float w)
        {
            e[(int)CoachBone.ArmUpperL] = new Vector3(-40, 0, -4) * w;
            e[(int)CoachBone.ArmUpperR] = new Vector3(-40, 0, 4) * w;
            e[(int)CoachBone.ArmLowerL] = new Vector3(-45, 0, 0) * w;
            e[(int)CoachBone.ArmLowerR] = new Vector3(-45, 0, 0) * w;
        }

        private void SeatBlend(ref Pose p, float sit)
        {
            p.Euler[(int)CoachBone.LegL] += new Vector3(-90 * sit, 0, 0);
            p.Euler[(int)CoachBone.LegR] += new Vector3(-90 * sit, 0, 0);
            p.Root += new Vector3(0, -seatDrop * sit, 0);
        }

        private void Apply(Pose p)
        {
            var b = Bones;
            for (var i = 0; i < 8; i++)
                if (b[i] != null) b[i].localRotation = bind[i] * Quaternion.Euler(p.Euler[i]);
            if (root != null) root.localPosition = rootBind + p.Root;
        }

        private static Pose Blend(Pose a, Pose b, float w)
        {
            var p = Pose.Zero();
            // Lerp Euler (bukan Slerp): semua pose ditulis di rentang -180..180, jadi ayunan besar
            // (lengan -170° saat Heboh) tetap melewati depan badan, tidak memutar lewat belakang.
            for (var i = 0; i < 8; i++) p.Euler[i] = Vector3.Lerp(a.Euler[i], b.Euler[i], w);
            p.Root = Vector3.Lerp(a.Root, b.Root, w);
            return p;
        }

        private static void Mix(ref Vector3 v, Vector3 target, float w) => v = Vector3.LerpUnclamped(v, target, w);

        public static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3 - 2 * x);
        }

        /// <summary>Naik halus di awal, turun halus di akhir durasi (durasi 0 = tidak turun).</summary>
        private static float Envelope(float t, float duration, float attack, float release)
        {
            var a = Smooth01(t / Mathf.Max(0.01f, attack));
            if (duration <= 0) return a;
            return a * (1 - Smooth01((t - (duration - release)) / Mathf.Max(0.01f, release)));
        }

        /// <summary>1 di dalam [start, end] dengan tepi halus selebar edge.</summary>
        private static float Window(float t, float start, float end, float edge) =>
            Smooth01((t - start) / edge) * (1 - Smooth01((t - (end - edge)) / edge));
    }
}
