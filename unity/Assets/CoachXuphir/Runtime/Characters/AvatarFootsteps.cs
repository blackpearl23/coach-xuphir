using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Suara langkah kaki satu avatar: setiap <see cref="PlayerAnimator.FootDown"/> (kaki kiri/kanan menapak, dari fase
    /// ayunan kaki prosedural) memutar footstep_wood lewat <see cref="SfxPlayer"/>, tanpa timer tetap. Irama mengikuti
    /// animasi, jadi keluar Lesu (Rookie/Dark System) otomatis lebih lambat; volumenya −4 dB. Cooldown 0,12 dtk per avatar,
    /// pan stereo −0,3..+0,3 dari posisi X avatar di layar.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvatarFootsteps : MonoBehaviour
    {
        /// <summary>Keluar Lesu: −4 dB.</summary>
        public const float SadGainDb = -4f;
        public static readonly float SadGain = Mathf.Pow(10f, SadGainDb / 20f);
        /// <summary>Pan stereo maksimum (kiri −, kanan +).</summary>
        public const float MaxPan = 0.3f;

        // --- Statistik untuk uji/soak (statis: semua avatar) ---
        /// <summary>FootDown yang diterima.</summary>
        public static int Steps { get; private set; }
        /// <summary>Langkah yang benar-benar berbunyi.</summary>
        public static int Played { get; private set; }
        /// <summary>FootDown saat avatar duduk atau diam (harus 0).</summary>
        public static int WhileSeated { get; private set; }
        /// <summary>FootDown saat animasi tidak sedang berjalan (kaki tidak sinkron, harus 0).</summary>
        public static int OutOfSync { get; private set; }
        /// <summary>Keterlambatan terbesar bunyi dari saat kaki tepat di titik terendah (detik; ≤ 1 frame).</summary>
        public static float MaxLag { get; private set; }
        public static float LastPan { get; private set; }
        public static float LastGain { get; private set; }

        public static void ResetStats()
        {
            Steps = Played = WhileSeated = OutOfSync = 0;
            MaxLag = 0f;
        }

        public PlayerAnimator animator;
        private static int nextKey;
        private int key = -1;
        /// <summary>Langkah berbunyi dari avatar ini (uji Double Scout: keduanya terdengar).</summary>
        public int PlayedHere { get; private set; }
        /// <summary>FootDown avatar ini.</summary>
        public int StepsHere { get; private set; }
        /// <summary>Gain langkah terakhir avatar ini (Lesu = −4 dB).</summary>
        public float LastGainHere { get; private set; } = 1f;

        /// <summary>Pasang pada avatar (sekali, saat pool membuat avatar).</summary>
        public static AvatarFootsteps Attach(Component view)
        {
            if (view == null) return null;
            var anim = view.GetComponentInChildren<PlayerAnimator>(true);
            if (anim == null) return null;
            var f = anim.GetComponent<AvatarFootsteps>();
            if (f == null) f = anim.gameObject.AddComponent<AvatarFootsteps>();
            f.Bind(anim);
            return f;
        }

        private void Awake()
        {
            if (animator == null) animator = GetComponent<PlayerAnimator>();
            Bind(animator);
        }

        private void Bind(PlayerAnimator a)
        {
            if (animator != null) animator.FootDown -= OnFootDown;
            animator = a;
            if (key < 0) key = nextKey++;
            if (animator != null && isActiveAndEnabled)
            {
                animator.FootDown -= OnFootDown;
                animator.FootDown += OnFootDown;
            }
        }

        private void OnEnable()
        {
            if (animator == null) return;
            animator.FootDown -= OnFootDown;
            animator.FootDown += OnFootDown;
        }

        private void OnDisable()
        {
            if (animator != null) animator.FootDown -= OnFootDown;
        }

        private void OnFootDown(PlayerAnimator a, bool left)
        {
            Steps++;
            StepsHere++;
            if (a.Sit >= 0.1f || a.MoveSpeed <= 0.05f) WhileSeated++;
            if (!a.WalkingPose) OutOfSync++;
            // Sinkron: fase sudah lewat kelipatan π sejauh berapa detik (harus ≤ satu frame).
            var rate = a.MoveSpeed / Mathf.Max(0.05f, a.stride) * Mathf.PI;
            if (rate > 0f) MaxLag = Mathf.Max(MaxLag, Mathf.Repeat(a.WalkPhase, Mathf.PI) / rate);
            var gain = a.State == PlayerState.Lesu ? SadGain : 1f;
            var pan = PanFor(transform.position);
            LastPan = pan;
            LastGain = gain;
            LastGainHere = gain;
            if (SfxPlayer.TryPlayFrom(SfxId.FootstepWood, key, gain, pan))
            {
                Played++;
                PlayedHere++;
            }
        }

        /// <summary>Pan dari posisi X di layar: kiri layar −0,3, tengah 0, kanan +0,3.</summary>
        public static float PanFor(Vector3 world)
        {
            var cam = Camera.main;
            if (cam == null) return 0f;
            var v = cam.WorldToViewportPoint(world);
            if (v.z <= 0f) return 0f;
            return PanFromViewport(v.x);
        }

        public static float PanFromViewport(float x) => Mathf.Clamp((x - 0.5f) * 2f * MaxPan, -MaxPan, MaxPan);
    }
}
