using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Efek ruangan asli (scout_room.glb) per mood event:
    /// normal = neon ungu/biru; Coach Ngamuk = neon merah + Siren_CoachNgamuk berkedip;
    /// Happy Hour = neon emas + DiscoBall_HappyHour berputar + confetti turun.
    /// Sirene dan disco ball nonaktif saat start; semuanya kembali normal saat event selesai.
    /// Warna neon lewat emission (HDR) supaya kena Bloom di Volume URP.
    /// </summary>
    public sealed class ScoutRoomFx : MonoBehaviour
    {
        [Header("Neon (emission)")]
        public Renderer[] neon = new Renderer[0];
        [Tooltip("Warna normal per renderer neon (urutan sama dengan 'neon'). Kosong = warna emission material.")]
        public Color[] neonNormal = new Color[0];
        public Color neonNgamuk = new Color(1f, 0.12f, 0.1f);
        public Color neonHappyHour = new Color(1f, 0.78f, 0.25f);
        [Tooltip("Pengali emission (HDR) supaya Bloom menyala.")]
        public float neonIntensity = 2.4f;

        [Header("Coach Ngamuk")]
        public GameObject siren;
        public Renderer sirenLamp;
        public Light sirenLight;
        [Tooltip("Indeks sub-material lampu sirene (SirenRed) pada sirenLamp; -1 = semua.")]
        public int sirenMaterialIndex = -1;
        public float sirenHz = 2.2f;

        [Header("Happy Hour")]
        public GameObject discoBall;
        public float discoDegreesPerSecond = 70;
        public Light discoLight;
        public ParticleSystem confetti;

        [Header("Cahaya ruangan (LightingRig)")]
        [Tooltip("Ambient: ruangan terang seperti siang hari.")]
        public Color ambientNormal = new Color(0.62f, 0.62f, 0.66f);
        [Tooltip("Matahari dari jendela besar di belakang kamera (directional light kunci).")]
        public Color keyNormal = new Color(1f, 0.93f, 0.8f);
        public float keyIntensity = 1.5f;
        [Tooltip("Arah matahari: dari sisi kamera (-Z) ke dinding belakang, sedikit dari atas kanan.")]
        public Vector3 sunEuler = new Vector3(32, -12, 0);
        [Tooltip("Seberapa kuat warna mood (Ngamuk merah, Happy Hour emas) mewarnai matahari dan ambient.")]
        [Range(0, 1)] public float moodTint = 0.55f;

        private Mood mood = Mood.Normal;
        private float blend = 1;
        private Color[] from = new Color[0];
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public Mood Current => mood;

        private void Awake() => Init();

        private bool ready;

        private void Init()
        {
            ready = true;
            block = new MaterialPropertyBlock();
            if (confetti == null && discoBall != null) confetti = CreateConfetti(transform, discoBall.transform.position);
            if (neonNormal == null || neonNormal.Length != neon.Length)
            {
                neonNormal = new Color[neon.Length];
                for (var i = 0; i < neon.Length; i++)
                    neonNormal[i] = neon[i] != null && neon[i].sharedMaterial != null && neon[i].sharedMaterial.HasProperty(EmissionId)
                        ? neon[i].sharedMaterial.GetColor(EmissionId)
                        : Color.white;
            }
            from = new Color[neon.Length];
            for (var i = 0; i < neon.Length; i++) from[i] = neonNormal[i];
            if (siren != null) siren.SetActive(false);
            if (discoBall != null) discoBall.SetActive(false);
            if (confetti != null) confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ApplyNeon(1);
        }

        public void SetMood(Mood next)
        {
            if (!ready) Init();
            if (next == mood) return;
            for (var i = 0; i < neon.Length; i++) from[i] = Target(i, mood, blend, from[i]);
            mood = next;
            blend = 0;
            if (siren != null) siren.SetActive(mood == Mood.Ngamuk);
            if (discoBall != null) discoBall.SetActive(mood == Mood.HappyHour);
            if (confetti != null)
            {
                if (mood == Mood.HappyHour) confetti.Play(true);
                else confetti.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private Color Goal(int i, Mood m)
        {
            switch (m)
            {
                case Mood.Ngamuk: return neonNgamuk;
                case Mood.HappyHour: return neonHappyHour;
                default: return neonNormal[i];
            }
        }

        private Color Target(int i, Mood m, float k, Color start) => Color.Lerp(start, Goal(i, m), k);

        private void Update()
        {
            if (blend < 1) blend = Mathf.Min(1, blend + Time.deltaTime / 0.6f);
            ApplyNeon(blend);

            if (mood == Mood.Ngamuk && siren != null)
            {
                var on = Mathf.Repeat(Time.time * sirenHz, 1f) < 0.5f;
                if (sirenLamp != null)
                {
                    var c = on ? neonNgamuk * 4f : neonNgamuk * 0.2f;
                    if (sirenMaterialIndex >= 0)
                    {
                        sirenLamp.GetPropertyBlock(block, sirenMaterialIndex);
                        block.SetColor(EmissionId, c);
                        sirenLamp.SetPropertyBlock(block, sirenMaterialIndex);
                    }
                    else
                    {
                        sirenLamp.GetPropertyBlock(block);
                        block.SetColor(EmissionId, c);
                        sirenLamp.SetPropertyBlock(block);
                    }
                }
                if (sirenLight != null) sirenLight.enabled = on;
            }
            if (mood == Mood.HappyHour && discoBall != null)
            {
                discoBall.transform.Rotate(0, discoDegreesPerSecond * Time.deltaTime, 0, Space.Self);
                if (discoLight != null) discoLight.intensity = 1.2f + 0.4f * Mathf.Sin(Time.time * 5f);
            }
        }

        private void ApplyNeon(float k)
        {
            var pulse = mood == Mood.Ngamuk ? 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * sirenHz)) : 1f;
            for (var i = 0; i < neon.Length; i++)
            {
                if (neon[i] == null) continue;
                var c = Target(i, mood, Smooth(k), from[i]) * neonIntensity * pulse;
                neon[i].GetPropertyBlock(block);
                block.SetColor(EmissionId, c);
                neon[i].SetPropertyBlock(block);
            }
        }

        /// <summary>Confetti sederhana (kotak kecil warna-warni) yang turun dari langit-langit di sekitar disco ball.</summary>
        public static ParticleSystem CreateConfetti(Transform parent, Vector3 at)
        {
            var go = new GameObject("Confetti_HappyHour");
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * 0.2f;
            go.transform.rotation = Quaternion.Euler(90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = 3.2f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.05f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = 0.12f;
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var colors = new ParticleSystem.MinMaxGradient(Gradient4()) { mode = ParticleSystemGradientMode.RandomColor };
            main.startColor = colors;
            var emission = ps.emission;
            emission.rateOverTime = 90;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(3.6f, 3.2f, 0.05f);
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null) r.sharedMaterial = new Material(shader) { name = "Confetti" };
            return ps;
        }

        private static Gradient Gradient4()
        {
            var g = new Gradient { mode = GradientMode.Fixed };
            g.SetKeys(new[]
            {
                new GradientColorKey(new Color(1f, 0.8f, 0.2f), 0.25f),
                new GradientColorKey(new Color(1f, 0.3f, 0.55f), 0.5f),
                new GradientColorKey(new Color(0.3f, 0.8f, 1f), 0.75f),
                new GradientColorKey(new Color(0.5f, 1f, 0.4f), 1f),
            }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        private static float Smooth(float t) => t * t * (3 - 2 * t);

        /// <summary>Warna emission neon saat ini (dipakai test).</summary>
        public Color NeonColor(int i)
        {
            if (i < 0 || i >= neon.Length || neon[i] == null) return Color.black;
            neon[i].GetPropertyBlock(block ?? (block = new MaterialPropertyBlock()));
            return block.GetColor(EmissionId);
        }
    }
}
