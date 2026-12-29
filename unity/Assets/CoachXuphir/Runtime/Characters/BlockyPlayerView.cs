using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Avatar pemain blocky (Assets/Characters/Players/*): menghubungkan <see cref="PlayerAnimator"/> dan
    /// <see cref="PlayerFace"/> ke kontrak <see cref="PlayerAvatarViewBase"/> yang dipakai giliran.
    /// Jersey sudah ada di tekstur atlas per role, jadi <see cref="SetJersey"/> tidak mewarnai ulang.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockyPlayerView : PlayerAvatarViewBase
    {
        public string avatarId;
        public string role;
        public PlayerAnimator animator;
        public PlayerFace face;
        [Tooltip("Legend: lama Kaget sebelum Selebrasi (detik).")]
        [Range(0.2f, 3)] public float surprisedSeconds = 1.2f;

        private float pendingGestureAt = -1;
        private AvatarGesture pendingGesture;
        private float pendingFaceAt = -1;
        private PlayerExpression pendingFace;
        private float pendingFaceFor;

        public override string AvatarId => string.IsNullOrEmpty(avatarId) ? name : avatarId;
        public override bool HasFace => face != null;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<PlayerAnimator>();
            if (face == null) face = GetComponentInChildren<PlayerFace>();
        }

        public static PlayerState StateFor(AvatarGesture g)
        {
            switch (g)
            {
                case AvatarGesture.Walk: return PlayerState.JalanMasuk;
                case AvatarGesture.Sit: return PlayerState.Duduk;
                case AvatarGesture.Nervous: return PlayerState.GugupMenunggu;
                case AvatarGesture.Celebrate: return PlayerState.Selebrasi;
                case AvatarGesture.Sad: return PlayerState.Lesu;
                case AvatarGesture.Surprised: return PlayerState.Kaget;
                default: return PlayerState.Idle;
            }
        }

        public override void SetJersey(Color color) { }

        public override void SetSeatHeight(float seatTop)
        {
            if (animator != null) animator.SetSeatTop(seatTop);
        }

        public override void SetStanding(bool standing)
        {
            if (animator != null) animator.Standing = standing;
        }

        public override void Play(AvatarGesture gesture)
        {
            pendingGestureAt = -1;
            PlayNow(gesture);
        }

        private void PlayNow(AvatarGesture gesture)
        {
            Current = gesture;
            if (animator != null) animator.Play(StateFor(gesture), restart: gesture == AvatarGesture.Surprised);
        }

        public override void SetMoveSpeed(float metersPerSecond)
        {
            if (animator != null) animator.MoveSpeed = metersPerSecond;
        }

        public override void SetExpression(PlayerExpression expression, float seconds = 0)
        {
            pendingFaceAt = -1;
            if (face != null) face.SetExpression(expression, seconds);
        }

        public override void React(PlayerReaction r)
        {
            if (face != null)
            {
                face.SetExpression(r.Expression);
                pendingFaceAt = r.Then.HasValue ? Time.time + (float)r.ThenAfterSeconds : -1;
                if (r.Then.HasValue)
                {
                    pendingFace = r.Then.Value;
                    pendingFaceFor = (float)r.ThenForSeconds;
                }
            }
            if (r.SurprisedFirst)
            {
                PlayNow(AvatarGesture.Surprised);
                pendingGestureAt = Time.time + surprisedSeconds;
                pendingGesture = AvatarGesture.Celebrate;
            }
            else
            {
                pendingGestureAt = -1;
                if (r.Exit == PlayerExit.Selebrasi) PlayNow(AvatarGesture.Celebrate);
                else if (r.Exit == PlayerExit.Lesu) PlayNow(AvatarGesture.Sad);
            }
        }

        public override void ResetForPool()
        {
            pendingGestureAt = -1;
            pendingFaceAt = -1;
            Current = AvatarGesture.Idle;
            if (animator != null) animator.ResetAll();
            if (face != null) face.ResetExpression();
        }

        private void Update()
        {
            if (pendingGestureAt >= 0 && Time.time >= pendingGestureAt)
            {
                pendingGestureAt = -1;
                PlayNow(pendingGesture);
            }
            if (pendingFaceAt >= 0 && Time.time >= pendingFaceAt)
            {
                pendingFaceAt = -1;
                if (face != null) face.SetExpression(pendingFace, pendingFaceFor);
            }
        }
    }
}
