using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Avatar placeholder: kapsul abu-abu dengan pita jersey warna role. Animasi prosedural:
    /// jalan (memantul), duduk (turun), gugup (gemetar), selebrasi (lompat), lesu (membungkuk).
    /// </summary>
    public sealed class PlaceholderAvatarView : PlayerAvatarViewBase
    {
        public Transform visual;
        public Renderer jersey;

        private Vector3 visualBase;
        private float t;
        private float speed;
        private float phase;

        /// <summary>Seberapa jauh badan turun saat duduk (meter).</summary>
        public float sitDrop = 0.28f;

        // Start, bukan Awake: PlaceholderFactory mengisi field setelah AddComponent.
        private void Start()
        {
            if (visual != null) visualBase = visual.localPosition;
            phase = Random.value * 10f;
        }

        public override void SetJersey(Color color)
        {
            if (jersey != null) jersey.sharedMaterial = Mats.Lit(color);
        }

        public override void Play(AvatarGesture gesture)
        {
            if (Current == gesture) return;
            Current = gesture;
            t = 0;
        }

        public override void SetMoveSpeed(float metersPerSecond) => speed = metersPerSecond;

        public override void ResetForPool()
        {
            base.ResetForPool();
            if (visual == null) return;
            visual.localPosition = visualBase;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
        }

        private void Update()
        {
            if (visual == null) return;
            t += Time.deltaTime;
            var pos = visualBase;
            var rot = Quaternion.identity;
            var scale = Vector3.one;
            switch (Current)
            {
                case AvatarGesture.Idle:
                    pos.y += Mathf.Sin(Time.time * 2.3f + phase) * 0.01f;
                    break;
                case AvatarGesture.Walk:
                    pos.y += Mathf.Abs(Mathf.Sin(t * Mathf.Lerp(6f, 11f, Mathf.Clamp01(speed / 2f)))) * 0.07f;
                    rot = Quaternion.Euler(0, 0, Mathf.Sin(t * 8f) * 4f);
                    break;
                case AvatarGesture.Sit:
                    pos.y -= sitDrop;
                    break;
                case AvatarGesture.Nervous:
                    pos.y -= sitDrop;
                    pos.x += Mathf.Sin(t * 37f) * 0.008f;
                    rot = Quaternion.Euler(Mathf.Sin(t * 3f) * 3f, Mathf.Sin(t * 2.2f) * 10f, 0);
                    break;
                case AvatarGesture.Celebrate:
                    pos.y += Mathf.Abs(Mathf.Sin(t * 8f)) * 0.3f;
                    rot = Quaternion.Euler(0, t * 360f, 0);
                    break;
                case AvatarGesture.Surprised:
                    pos.y -= sitDrop;
                    pos.z -= 0.05f;
                    rot = Quaternion.Euler(-10, 0, 0);
                    break;
                case AvatarGesture.Sad:
                    rot = Quaternion.Euler(22, 0, 0);
                    scale = new Vector3(1.04f, 0.9f, 1.04f);
                    break;
            }
            var k = 1 - Mathf.Exp(-14 * Time.deltaTime);
            visual.localPosition = Vector3.Lerp(visual.localPosition, pos, k);
            visual.localRotation = Current == AvatarGesture.Celebrate ? rot : Quaternion.Slerp(visual.localRotation, rot, k);
            visual.localScale = Vector3.Lerp(visual.localScale, scale, k);
        }
    }
}
