using UnityEngine;

namespace CoachXuphir
{
    /// <summary>Konfeti gift. Skala mengikuti ukuran efek dari gifts.json (small / medium / big).</summary>
    public sealed class GiftFx : MonoBehaviour
    {
        public Camera cam;
        private ParticleSystem confetti;

        private void Awake()
        {
            var go = new GameObject("Confetti");
            go.transform.SetParent(transform, false);
            confetti = go.AddComponent<ParticleSystem>();
            confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = confetti.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1500;
            main.startColor = new ParticleSystem.MinMaxGradient(Palette.Accent, Palette.Hex("#3DD8C8"));
            var emission = confetti.emission;
            emission.rateOverTime = 0;
            var shape = confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35;
            shape.radius = 0.3f;
            var rot = confetti.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.Particle();
        }

        public void Burst(string size)
        {
            if (cam == null || confetti == null) return;
            var count = size == "big" ? 320 : size == "medium" ? 130 : 45;
            var t = confetti.transform;
            // Dari bawah tengah layar, menyembur ke atas di depan kamera.
            t.position = cam.transform.position + cam.transform.forward * 2.2f - cam.transform.up * 1.1f;
            t.rotation = Quaternion.LookRotation(cam.transform.up, -cam.transform.forward);
            var main = confetti.main;
            main.startColor = size == "big"
                ? new ParticleSystem.MinMaxGradient(Palette.TierAccent("legend"), Palette.Hex("#FF5DA2"))
                : new ParticleSystem.MinMaxGradient(Palette.Accent, Palette.Hex("#3DD8C8"));
            confetti.Emit(count);
        }
    }
}
