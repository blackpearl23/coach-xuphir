using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Coach Xuphir model blocky (Assets/Characters/coach_xuphir.glb): menerjemahkan perintah giliran
    /// (CoachViewBase) ke <see cref="CoachAnimator"/> (pose tulang) dan <see cref="FaceController"/> (ekspresi).
    /// Prefab dibuat dengan menu Coach Xuphir → Model Coach → Buat Prefab CoachXuphir.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockyCoachView : CoachViewBase
    {
        public CoachAnimator animator;
        public FaceController face;

        [Tooltip("Lama ekspresi bawaan gestur (Kaget, Geleng, dst.) bila tidak diatur oleh reaksi tier.")]
        [Range(0.5f, 5)] public float gestureFaceSeconds = 2.2f;

        private CoachExpression? pendingThen;
        private float pendingAt;
        private float pendingHold;

        public override bool HasFace => face != null;

        public static CoachState StateFor(CoachGesture g)
        {
            switch (g)
            {
                case CoachGesture.Talk: return CoachState.Bicara;
                case CoachGesture.Surprised: return CoachState.Kaget;
                case CoachGesture.Clap: return CoachState.TepukTangan;
                case CoachGesture.ShakeHead: return CoachState.Geleng;
                case CoachGesture.Facepalm: return CoachState.Facepalm;
                case CoachGesture.PointCamera: return CoachState.Menunjuk;
                case CoachGesture.StandHype: return CoachState.Heboh;
                case CoachGesture.SitRelaxed: return CoachState.DudukSantai;
                default: return CoachState.Idle;
            }
        }

        /// <summary>Ekspresi bawaan sebuah gestur; null = biarkan ekspresi sekarang.</summary>
        public static CoachExpression? FaceFor(CoachGesture g)
        {
            switch (g)
            {
                case CoachGesture.Surprised: return CoachExpression.Kaget;
                case CoachGesture.ShakeHead: return CoachExpression.Kecewa;
                case CoachGesture.Facepalm: return CoachExpression.Kecewa;
                case CoachGesture.Clap: return CoachExpression.Senang;
                case CoachGesture.StandHype: return CoachExpression.Senang;
                default: return null;
            }
        }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<CoachAnimator>();
            if (face == null) face = GetComponentInChildren<FaceController>();
            if (headAnchor == null && animator != null)
            {
                animator.FindBones();
                if (animator.head != null)
                {
                    var a = new GameObject("HeadAnchor").transform;
                    a.SetParent(animator.head, false);
                    a.localPosition = new Vector3(0, 0.32f, 0.1f);
                    headAnchor = a;
                }
            }
        }

        public override void Play(CoachGesture gesture)
        {
            Current = gesture;
            pendingThen = null;
            if (animator != null) animator.Play(StateFor(gesture));
            var f = FaceFor(gesture);
            if (f.HasValue && face != null)
            {
                var len = animator != null ? animator.Tuning(StateFor(gesture)).duration : 0;
                face.SetExpression(f.Value, len > 0 ? len + 0.3f : gestureFaceSeconds);
            }
        }

        public override void React(CoachReaction r)
        {
            Play(r.Gesture);
            if (r.Nod && animator != null) animator.Nod();
            if (face == null) return;
            var len = animator != null ? animator.Tuning(StateFor(r.Gesture)).duration : 0;
            var hold = Mathf.Max(gestureFaceSeconds, len + 0.5f);
            if (r.Then.HasValue)
            {
                face.SetExpression(r.Expression, 0);
                pendingThen = r.Then.Value;
                pendingAt = Time.time + (float)r.ThenAfterSeconds;
                pendingHold = Mathf.Max(0.5f, hold - (float)r.ThenAfterSeconds);
            }
            else
            {
                face.SetExpression(r.Expression, hold);
            }
        }

        private void Update()
        {
            if (pendingThen.HasValue && Time.time >= pendingAt)
            {
                face.SetExpression(pendingThen.Value, pendingHold);
                pendingThen = null;
            }
            // Gestur sekali jalan sudah selesai → laporkan state yang sebenarnya (Idle/DudukSantai).
            if (animator != null && Current != CoachGesture.Idle && Current != CoachGesture.SitRelaxed && Current != CoachGesture.Talk)
            {
                if (animator.State == CoachState.Idle) Current = CoachGesture.Idle;
                else if (animator.State == CoachState.DudukSantai) Current = CoachGesture.SitRelaxed;
            }
            if (Current == CoachGesture.Talk && animator != null && animator.State != CoachState.Bicara)
                Current = animator.State == CoachState.DudukSantai ? CoachGesture.SitRelaxed : CoachGesture.Idle;
        }

        public override void SetTalkLevel(float level)
        {
            if (animator != null) animator.SetTalkLevel(level);
            if (face != null) face.SetTalkLevel(level);
        }

        public override void SetExpression(CoachExpression expression, float seconds = 0)
        {
            pendingThen = null;
            if (face != null) face.SetExpression(expression, seconds);
        }

        public override void ResetExpression()
        {
            pendingThen = null;
            if (face != null) face.SetExpression(face.Base, 0);
        }

        public override void SetBaseExpression(CoachExpression expression)
        {
            if (face != null) face.SetBaseExpression(expression);
        }

        public override void LookAt(Vector3? worldTarget)
        {
            if (animator != null) animator.LookAt(worldTarget);
        }

        public override void Lean(float amount)
        {
            if (animator != null) animator.Lean(amount);
        }

        public override void Nod()
        {
            if (animator != null) animator.Nod();
        }

        public override void SetSeatHeight(float seatTop)
        {
            if (animator != null) animator.SetSeatTop(seatTop);
        }

        public override void SetVoiceSource(AudioSource source)
        {
            if (face != null) face.source = source;
        }
    }
}
