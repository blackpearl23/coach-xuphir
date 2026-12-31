using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Ayunan sangat halus banner motto: rotasi Z (sejajar dinding, jadi tidak menembus dinding) ±0,5° dengan periode 4 dtk,
    /// berporos di titik gantung atas. Dimatikan lewat config.yaml <c>room.bannerSway: false</c> (dikirim di bootstrap).
    /// </summary>
    public sealed class BannerSway : MonoBehaviour
    {
        [Range(0f, 3f)] public float amplitude = 0.5f;
        [Range(0.5f, 20f)] public float period = 4f;

        private Quaternion rest;
        private bool hasRest;

        /// <summary>Sudut Z saat ini (derajat), untuk uji.</summary>
        public float Angle { get; private set; }

        private void Awake() => CaptureRest();

        private void CaptureRest()
        {
            if (hasRest) return;
            rest = transform.localRotation;
            hasRest = true;
        }

        private void Update()
        {
            CaptureRest();
            Angle = amplitude * Mathf.Sin(Time.time * (2f * Mathf.PI / Mathf.Max(0.1f, period)));
            transform.localRotation = rest * Quaternion.Euler(0f, 0f, Angle);
        }

        private void OnDisable()
        {
            if (!hasRest) return;
            Angle = 0f;
            transform.localRotation = rest;
        }

        /// <summary>Hidup/mati dari config.yaml (room.bannerSway).</summary>
        public void SetSway(bool on)
        {
            if (enabled != on) enabled = on;
        }
    }
}
