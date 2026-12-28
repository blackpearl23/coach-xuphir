using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Coach placeholder: kapsul biru dengan mata, mulut (lip flap), dan dua lengan.
    /// Semua 9 gestur dianimasikan secara prosedural. Bagian tubuh dibuat oleh PlaceholderFactory.
    /// </summary>
    public sealed class PlaceholderCoachView : CoachViewBase
    {
        public Transform body;
        public Transform mouth;
        public Transform armLeft;
        public Transform armRight;
        public Transform eyeLeft;
        public Transform eyeRight;

        private Vector3 bodyBase;
        private Vector3 mouthBase;
        private Vector3 eyeBase;
        private float gestureTime;
        private float talk;

        // Start, bukan Awake: PlaceholderFactory mengisi field setelah AddComponent.
        private void Start()
        {
            if (body != null) bodyBase = body.localPosition;
            if (mouth != null) mouthBase = mouth.localScale;
            if (eyeLeft != null) eyeBase = eyeLeft.localScale;
        }

        public override void Play(CoachGesture gesture)
        {
            Current = gesture;
            gestureTime = 0;
        }

        public override void SetTalkLevel(float level) => talk = Mathf.Clamp01(level);

        private void Update()
        {
            gestureTime += Time.deltaTime;
            var t = gestureTime;
            var pos = bodyBase;
            var rot = Quaternion.identity;
            var armL = Quaternion.Euler(0, 0, 8);
            var armR = Quaternion.Euler(0, 0, -8);
            var eyes = 1f;
            var breathe = Mathf.Sin(Time.time * 2.1f) * 0.012f;

            switch (Current)
            {
                case CoachGesture.Idle:
                    pos.y += breathe;
                    break;
                case CoachGesture.Talk:
                    pos.y += breathe + talk * 0.02f;
                    rot = Quaternion.Euler(Mathf.Sin(t * 3f) * 2f, Mathf.Sin(t * 1.7f) * 6f, 0);
                    armR = Quaternion.Euler(-30 - Mathf.Sin(t * 5f) * 15f, 0, -15);
                    break;
                case CoachGesture.Surprised:
                {
                    var k = Mathf.Clamp01(t / 0.25f);
                    pos.y += Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI) * 0.18f;
                    eyes = 1 + 0.7f * k;
                    armL = Quaternion.Euler(0, 0, 8 + 120 * k);
                    armR = Quaternion.Euler(0, 0, -8 - 120 * k);
                    if (t > 1.6f) Current = CoachGesture.Idle;
                    break;
                }
                case CoachGesture.Clap:
                {
                    var c = Mathf.Abs(Mathf.Sin(t * 9f));
                    armL = Quaternion.Euler(-70, 0, 8 - 50 * c);
                    armR = Quaternion.Euler(-70, 0, -8 + 50 * c);
                    pos.y += breathe;
                    if (t > 2.4f) Current = CoachGesture.Idle;
                    break;
                }
                case CoachGesture.ShakeHead:
                    rot = Quaternion.Euler(0, Mathf.Sin(t * 10f) * 18f * Mathf.Clamp01(1.6f - t), 0);
                    if (t > 1.6f) Current = CoachGesture.Idle;
                    break;
                case CoachGesture.Facepalm:
                {
                    var k = Ease.OutCubic(t / 0.4f);
                    rot = Quaternion.Euler(14 * k, 0, 0);
                    armR = Quaternion.Euler(-150 * k, 0, -8 + 25 * k);
                    if (t > 2.2f) Current = CoachGesture.Idle;
                    break;
                }
                case CoachGesture.PointCamera:
                {
                    var k = Ease.OutBack(t / 0.35f);
                    armR = Quaternion.Euler(-90 * k, 0, -8);
                    rot = Quaternion.Euler(-4 * k, 0, 0);
                    if (t > 1.8f) Current = CoachGesture.Talk;
                    break;
                }
                case CoachGesture.StandHype:
                    pos.y += Mathf.Abs(Mathf.Sin(t * 7f)) * 0.28f;
                    rot = Quaternion.Euler(0, Mathf.Sin(t * 4f) * 25f, 0);
                    armL = Quaternion.Euler(0, 0, 150 + Mathf.Sin(t * 14f) * 20f);
                    armR = Quaternion.Euler(0, 0, -150 - Mathf.Sin(t * 14f) * 20f);
                    eyes = 1.5f;
                    if (t > 4f) Current = CoachGesture.Idle;
                    break;
                case CoachGesture.SitRelaxed:
                    pos.y -= 0.08f;
                    rot = Quaternion.Euler(-12, 0, 0);
                    armL = Quaternion.Euler(0, 0, 35);
                    armR = Quaternion.Euler(0, 0, -35);
                    break;
            }

            if (body != null)
            {
                body.localPosition = Vector3.Lerp(body.localPosition, pos, 1 - Mathf.Exp(-18 * Time.deltaTime));
                body.localRotation = Quaternion.Slerp(body.localRotation, rot, 1 - Mathf.Exp(-12 * Time.deltaTime));
            }
            if (armLeft != null) armLeft.localRotation = Quaternion.Slerp(armLeft.localRotation, armL, 1 - Mathf.Exp(-16 * Time.deltaTime));
            if (armRight != null) armRight.localRotation = Quaternion.Slerp(armRight.localRotation, armR, 1 - Mathf.Exp(-16 * Time.deltaTime));
            if (mouth != null)
            {
                var open = Mathf.Lerp(0.15f, 1f, talk);
                mouth.localScale = new Vector3(mouthBase.x, mouthBase.y * open, mouthBase.z);
            }
            if (eyeLeft != null) eyeLeft.localScale = eyeBase * eyes;
            if (eyeRight != null) eyeRight.localScale = eyeBase * eyes;
        }
    }
}
