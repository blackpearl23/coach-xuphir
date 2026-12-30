using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Coach dengan model 3D asli (rig Humanoid). Tiap gestur memicu trigger Animator bernama sama
    /// dengan enum (Idle, Talk, Surprised, Clap, ShakeHead, Facepalm, PointCamera, StandHype, SitRelaxed).
    /// Lip flap: parameter float "TalkLevel" dan/atau blendshape mulut.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class AnimatorCoachView : CoachViewBase
    {
        [SerializeField] private Animator animator;
        [Tooltip("Parameter float Animator untuk lip flap (opsional).")]
        [SerializeField] private string talkParameter = "TalkLevel";
        [Tooltip("Mesh dengan blendshape mulut (opsional).")]
        [SerializeField] private SkinnedMeshRenderer mouthMesh = null;
        [SerializeField] private int mouthBlendShape = -1;

        private AnimatorParams parameters;

        protected virtual void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            parameters = new AnimatorParams(animator);
        }

        public override void Play(CoachGesture gesture)
        {
            Current = gesture;
            parameters.Trigger(gesture.ToString());
        }

        public override void SetTalkLevel(float level)
        {
            parameters.Float(talkParameter, level);
            if (mouthMesh != null && mouthBlendShape >= 0) mouthMesh.SetBlendShapeWeight(mouthBlendShape, Mathf.Clamp01(level) * 100f);
        }
    }

    /// <summary>
    /// Avatar pemain dengan model 3D asli. Trigger Animator: Idle, Walk, Sit, Nervous, Celebrate, Sad, Surprised.
    /// Float "Speed" untuk blend jalan. Jersey: warna material pada <see cref="jerseyRenderer"/>.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class AnimatorAvatarView : PlayerAvatarViewBase
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Renderer jerseyRenderer = null;
        [SerializeField] private int jerseyMaterialIndex = 0;
        [Tooltip("Nama properti warna di shader jersey (URP/Lit: _BaseColor).")]
        [SerializeField] private string jerseyColorProperty = "_BaseColor";
        [SerializeField] private string speedParameter = "Speed";

        private AnimatorParams parameters;

        protected virtual void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            parameters = new AnimatorParams(animator);
        }

        public override void SetJersey(Color color)
        {
            if (jerseyRenderer == null) return;
            var block = new MaterialPropertyBlock();
            jerseyRenderer.GetPropertyBlock(block, jerseyMaterialIndex);
            block.SetColor(jerseyColorProperty, color);
            jerseyRenderer.SetPropertyBlock(block, jerseyMaterialIndex);
        }

        public override void Play(AvatarGesture gesture)
        {
            if (Current == gesture) return;
            Current = gesture;
            parameters.Trigger(gesture.ToString());
        }

        public override void SetMoveSpeed(float metersPerSecond) => parameters.Float(speedParameter, metersPerSecond);
    }

    /// <summary>Set parameter Animator hanya bila parameter itu ada (tidak membanjiri console dengan warning).</summary>
    internal sealed class AnimatorParams
    {
        private readonly Animator animator;
        private readonly Dictionary<string, AnimatorControllerParameterType> known = new Dictionary<string, AnimatorControllerParameterType>();

        public AnimatorParams(Animator animator)
        {
            this.animator = animator;
            if (animator == null || animator.runtimeAnimatorController == null) return;
            foreach (var p in animator.parameters) known[p.name] = p.type;
        }

        public void Trigger(string name)
        {
            if (animator != null && known.TryGetValue(name, out var t) && t == AnimatorControllerParameterType.Trigger) animator.SetTrigger(name);
        }

        public void Float(string name, float value)
        {
            if (animator != null && !string.IsNullOrEmpty(name) && known.TryGetValue(name, out var t) && t == AnimatorControllerParameterType.Float)
                animator.SetFloat(name, value);
        }
    }
}
