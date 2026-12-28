using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Material placeholder. Shader sendiri (Resources/CoachXuphir/Shaders) supaya tidak bergantung
    /// pada varian shader URP yang bisa ter-strip saat build. Material dibagi per warna sehingga
    /// tool editor bisa menyimpannya sebagai aset prefab.
    /// </summary>
    public static class Mats
    {
        public static readonly int ColorId = Shader.PropertyToID("_Color");
        public static readonly int EmissionId = Shader.PropertyToID("_Emission");
        public static readonly int LightDirId = Shader.PropertyToID("_XuphirLightDir");
        public static readonly int LightColorId = Shader.PropertyToID("_XuphirLightColor");
        public static readonly int AmbientId = Shader.PropertyToID("_XuphirAmbient");

        private static Shader lit;
        private static Shader particle;
        private static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        private static Texture2D softDot;

        public static Shader LitShader
        {
            get
            {
                if (lit == null)
                {
                    lit = Resources.Load<Shader>("CoachXuphir/Shaders/PlaceholderLit");
                    if (lit == null) lit = Shader.Find("CoachXuphir/PlaceholderLit");
                    if (lit == null) lit = Shader.Find("Universal Render Pipeline/Unlit");
                }
                return lit;
            }
        }

        public static Shader ParticleShader
        {
            get
            {
                if (particle == null)
                {
                    particle = Resources.Load<Shader>("CoachXuphir/Shaders/Particle");
                    if (particle == null) particle = Shader.Find("CoachXuphir/Particle");
                }
                return particle;
            }
        }

        /// <summary>Material bersama untuk satu warna (dan emisi).</summary>
        public static Material Lit(Color color, Color emission = default, string name = null)
        {
            var key = ColorUtility.ToHtmlStringRGBA(color) + "/" + ColorUtility.ToHtmlStringRGBA(emission);
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(LitShader) { name = name ?? "Placeholder_" + ColorUtility.ToHtmlStringRGB(color) };
            m.SetColor(ColorId, color);
            m.SetColor(EmissionId, emission);
            cache[key] = m;
            return m;
        }

        /// <summary>Material milik satu objek (misal frame kartu yang warnanya dianimasikan).</summary>
        public static Material LitInstance(Color color, string name)
        {
            var m = new Material(LitShader) { name = name };
            m.SetColor(ColorId, color);
            m.SetColor(EmissionId, Color.black);
            return m;
        }

        public static Material Particle()
        {
            var m = new Material(ParticleShader) { name = "Placeholder_Particle" };
            m.mainTexture = SoftDot;
            return m;
        }

        /// <summary>Tekstur titik lembut 64x64 untuk partikel.</summary>
        public static Texture2D SoftDot
        {
            get
            {
                if (softDot != null) return softDot;
                const int n = 64;
                softDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var dx = (x + 0.5f) / n * 2 - 1;
                    var dy = (y + 0.5f) / n * 2 - 1;
                    var a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
                }
                softDot.SetPixels32(px);
                softDot.Apply();
                return softDot;
            }
        }

        /// <summary>Ubah warna/emisi satu renderer tanpa membuat material baru.</summary>
        public static void Tint(Renderer r, Color? color = null, Color? emission = null)
        {
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            if (color.HasValue) block.SetColor(ColorId, color.Value);
            if (emission.HasValue) block.SetColor(EmissionId, emission.Value);
            r.SetPropertyBlock(block);
        }

        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Color color, Color emission = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                // Tool editor juga membangun placeholder di edit mode (untuk disimpan sebagai prefab).
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Lit(color, emission);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }
    }
}
