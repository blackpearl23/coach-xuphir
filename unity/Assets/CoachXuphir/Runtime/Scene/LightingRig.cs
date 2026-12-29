using UnityEngine;

namespace CoachXuphir
{
    public enum Mood
    {
        Normal,
        HappyHour,
        Ngamuk,
    }

    /// <summary>
    /// Lampu ambient sesuai event (PRD): normal hangat, Coach Ngamuk merah, Happy Hour emas.
    /// Mengatur directional light scene (untuk model asli dengan material URP) dan variabel global
    /// shader placeholder.
    /// </summary>
    public sealed class LightingRig : MonoBehaviour
    {
        public Light key;
        public Camera cam;
        public float keyIntensity = 1.15f;
        [Tooltip("Ruangan asli: ambient gelap kebiruan + neon/sirene/disco ikut mood.")]
        public ScoutRoomFx roomFx;

        private Mood mood = Mood.Normal;
        private Color lightColor;
        private Color ambient;

        public Mood Current => mood;

        private void Start() => ApplyNow();

        /// <summary>Terapkan warna mood sekarang tanpa transisi (juga dipakai render editor).</summary>
        public void ApplyNow()
        {
            // Ambient datar: material URP model asli ikut warna mood (Ngamuk merah, Happy Hour emas).
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            Target(out lightColor, out ambient);
            Apply(1);
        }

        public void SetMood(Mood next)
        {
            mood = next;
            if (roomFx != null) roomFx.SetMood(next);
        }

        /// <summary>Pakai ambient/lampu kunci ruangan asli.</summary>
        public void UseRoom(ScoutRoomFx fx)
        {
            roomFx = fx;
            if (fx != null)
            {
                keyIntensity = fx.keyIntensity;
                if (key != null)
                {
                    key.transform.rotation = Quaternion.Euler(fx.sunEuler);
                    key.shadows = LightShadows.Soft;
                    key.shadowStrength = 0.65f;
                }
            }
            ApplyNow();
        }

        private void Target(out Color lc, out Color amb)
        {
            if (roomFx != null)
            {
                // Ruangan asli terang (matahari dari jendela di belakang kamera); mood mewarnai matahari dan ambient.
                var tint = roomFx.moodTint;
                switch (mood)
                {
                    case Mood.Ngamuk:
                        lc = Color.Lerp(roomFx.keyNormal, Palette.AmbientNgamuk, tint);
                        amb = Color.Lerp(roomFx.ambientNormal, Palette.AmbientNgamuk * 0.45f, tint);
                        return;
                    case Mood.HappyHour:
                        lc = Color.Lerp(roomFx.keyNormal, Palette.AmbientHappyHour, tint);
                        amb = Color.Lerp(roomFx.ambientNormal, Palette.AmbientHappyHour * 0.5f, tint);
                        return;
                    default:
                        lc = roomFx.keyNormal;
                        amb = roomFx.ambientNormal;
                        return;
                }
            }
            switch (mood)
            {
                case Mood.Ngamuk:
                    lc = Palette.AmbientNgamuk;
                    amb = Palette.AmbientNgamuk * 0.32f;
                    break;
                case Mood.HappyHour:
                    lc = Palette.AmbientHappyHour;
                    amb = Palette.AmbientHappyHour * 0.4f;
                    break;
                default:
                    lc = Palette.AmbientNormal;
                    amb = new Color(0.36f, 0.33f, 0.3f);
                    break;
            }
        }

        private void Update() => Apply(1 - Mathf.Exp(-2.5f * Time.deltaTime));

        private void Apply(float k)
        {
            Target(out var lc, out var amb);
            lightColor = Color.Lerp(lightColor, lc, k);
            ambient = Color.Lerp(ambient, amb, k);
            var flicker = mood == Mood.Ngamuk ? 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 6f, 0.3f) : 1f;
            var dir = key != null ? key.transform.forward : new Vector3(-0.3f, -0.8f, 0.5f).normalized;
            Shader.SetGlobalVector(Mats.LightDirId, dir);
            Shader.SetGlobalColor(Mats.LightColorId, lightColor * keyIntensity * flicker);
            Shader.SetGlobalColor(Mats.AmbientId, ambient);
            if (key != null)
            {
                key.color = lightColor;
                key.intensity = keyIntensity * flicker;
            }
            RenderSettings.ambientLight = ambient;
            if (cam != null) cam.backgroundColor = Color.Lerp(Palette.Ink, lightColor, 0.08f);
        }
    }
}
