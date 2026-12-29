using System;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>Tulang model blocky (Coach dan 10 avatar pemain memakai hierarki yang sama).</summary>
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

    /// <summary>
    /// Dasar animasi procedural untuk model blocky (transform hierarchy, bukan skinned mesh):
    /// root &gt; body &gt; head, arm_upper_L &gt; arm_lower_L, arm_upper_R &gt; arm_lower_R; root &gt; leg_L, leg_R.
    /// Turunan menghasilkan <see cref="Pose"/> per frame (sudut Euler per tulang relatif pose awal + geser root);
    /// kelas ini menangani pencarian tulang, crossfade antar pose, dan penerapannya.
    ///
    /// Sumbu (ruang Unity, model menghadap +Z, _L di -X): X negatif = lengan/kaki ke depan,
    /// X positif pada kepala/badan = menunduk/condong ke depan, Y kepala = menoleh.
    /// </summary>
    public abstract class BlockyAnimator : MonoBehaviour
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
        [Tooltip("Turunnya pinggul saat duduk (m), dari tinggi pinggul model (0,65 m) ke dudukan kursi.")]
        public float seatDrop = 0.09f;

        public bool BonesReady => Bones[0] != null && Bones[1] != null;

        private readonly Transform[] boneArray = new Transform[8];
        private readonly Quaternion[] bind = new Quaternion[8];
        private Vector3 rootBind;
        private float hipRest;
        private bool bound;

        private Pose from = Pose.Zero();
        private Pose last = Pose.Zero();
        private float fadeT = 1;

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

        protected virtual void Awake() => Bind();

        protected void Bind()
        {
            if (bound) return;
            var missing = FindBones();
            if (missing.Length > 0) Debug.LogWarning($"[CoachXuphir] {GetType().Name}: tulang tidak ditemukan: {missing}", this);
            var b = Bones;
            for (var i = 0; i < 8; i++) bind[i] = b[i] != null ? b[i].localRotation : Quaternion.identity;
            if (root != null) rootBind = root.localPosition;
            hipRest = legL != null ? transform.InverseTransformPoint(legL.position).y : 0;
            bound = true;
        }

        /// <summary>Tinggi pangkal kaki dari dasar objek pada pose awal (m).</summary>
        public float HipHeight
        {
            get
            {
                if (!bound) Bind();
                return hipRest;
            }
        }

        /// <summary>Pinggul turun ke dudukan setinggi <paramref name="seatTop"/> (m dari lantai) saat duduk.</summary>
        public void SetSeatTop(float seatTop)
        {
            if (seatTop <= 0 || HipHeight <= 0) return;
            seatDrop = Mathf.Max(0, HipHeight - seatTop);
        }

        // --- Crossfade ----------------------------------------------------------------------------

        /// <summary>Mulai crossfade dari pose terakhir ke pose state baru.</summary>
        protected void BeginFade()
        {
            from = last.Copy();
            fadeT = 0;
        }

        /// <summary>Campur pose target dengan pose awal crossfade (Smooth01 selama <see cref="crossfade"/> detik).</summary>
        protected Pose Crossfaded(Pose target, float dt)
        {
            fadeT += dt;
            var w = crossfade <= 0 ? 1 : Smooth01(fadeT / crossfade);
            return w >= 1 ? target : Blend(from, target, w);
        }

        /// <summary>Simpan sebagai pose terakhir dan terapkan ke tulang.</summary>
        protected void Commit(Pose p)
        {
            if (!bound) Bind();
            last = p;
            var b = Bones;
            for (var i = 0; i < 8; i++)
                if (b[i] != null) b[i].localRotation = bind[i] * Quaternion.Euler(p.Euler[i]);
            if (root != null) root.localPosition = rootBind + p.Root;
        }

        /// <summary>Kembalikan semua tulang ke pose awal model (dipakai saat avatar kembali ke pool).</summary>
        public void ResetPose()
        {
            if (!bound) Bind();
            from = Pose.Zero();
            fadeT = 1;
            Commit(Pose.Zero());
        }

        // --- Utilitas pose ------------------------------------------------------------------------

        /// <summary>Kaki ke depan 90° dan root turun <see cref="seatDrop"/>, ditimbang <paramref name="sit"/> 0..1.</summary>
        protected void SeatBlend(ref Pose p, float sit)
        {
            p.Euler[(int)CoachBone.LegL] += new Vector3(-90 * sit, 0, 0);
            p.Euler[(int)CoachBone.LegR] += new Vector3(-90 * sit, 0, 0);
            p.Root += new Vector3(0, -seatDrop * sit, 0);
        }

        protected static void Breath(ref Pose p, float t, float amp, float period)
        {
            var s = Mathf.Sin(t / period * Mathf.PI * 2);
            p.Euler[(int)CoachBone.Body] += new Vector3(-0.8f * s * amp, 0, 0);
            p.Root += new Vector3(0, 0.006f * s * amp, 0);
        }

        public static Pose Blend(Pose a, Pose b, float w)
        {
            var p = Pose.Zero();
            // Lerp Euler (bukan Slerp): semua pose ditulis di rentang -180..180, jadi ayunan besar
            // (lengan -170° saat Heboh) tetap melewati depan badan, tidak memutar lewat belakang.
            for (var i = 0; i < 8; i++) p.Euler[i] = Vector3.Lerp(a.Euler[i], b.Euler[i], w);
            p.Root = Vector3.Lerp(a.Root, b.Root, w);
            return p;
        }

        protected static void Mix(ref Vector3 v, Vector3 target, float w) => v = Vector3.LerpUnclamped(v, target, w);

        public static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3 - 2 * x);
        }

        /// <summary>Naik halus di awal, turun halus di akhir durasi (durasi 0 = tidak turun).</summary>
        public static float Envelope(float t, float duration, float attack, float release)
        {
            var a = Smooth01(t / Mathf.Max(0.01f, attack));
            if (duration <= 0) return a;
            return a * (1 - Smooth01((t - (duration - release)) / Mathf.Max(0.01f, release)));
        }

        /// <summary>1 di dalam [start, end] dengan tepi halus selebar edge.</summary>
        public static float Window(float t, float start, float end, float edge) =>
            Smooth01((t - start) / edge) * (1 - Smooth01((t - (end - edge)) / edge));
    }
}
