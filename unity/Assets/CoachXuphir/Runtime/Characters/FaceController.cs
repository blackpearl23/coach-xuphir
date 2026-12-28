using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Wajah Coach: mengganti tekstur material "CoachFace" (faces/face_*.png, 20×20 px) sesuai ekspresi,
    /// lip flap dari amplitudo AudioSource, dan kedipan acak. Versi mata tertutup dibuat di kode dengan
    /// menimpa piksel mata (lihat <see cref="MakeBlink"/>), jadi tidak butuh gambar tambahan.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FaceController : MonoBehaviour
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [Header("Tekstur ekspresi")]
        public Texture2D normal;
        public Texture2D bicara;
        public Texture2D kaget;
        public Texture2D senang;
        public Texture2D kecewa;
        public Texture2D marah;

        [Header("Material wajah")]
        [Tooltip("Renderer kepala. Kosong = cari renderer yang punya material bernama CoachFace.")]
        public Renderer faceRenderer;
        [Tooltip("Indeks material CoachFace di renderer itu; -1 = cari dari nama.")]
        public int faceMaterialIndex = -1;

        [Header("Lip flap")]
        [Tooltip("Suara Coach. Kosong = pakai level dari SetTalkLevel.")]
        public AudioSource source;
        [Tooltip("Mulut terbuka saat level (RMS × gain) melewati ambang ini.")]
        [Range(0.005f, 0.5f)] public float threshold = 0.05f;
        [Tooltip("Mulut menutup lagi di bawah ambang × faktor ini (histeresis, mencegah kedip-kedip).")]
        [Range(0.2f, 1f)] public float closeFactor = 0.6f;
        [Range(0.5f, 20f)] public float gain = 4f;
        [Tooltip("Waktu naik level (detik).")]
        [Range(0f, 0.3f)] public float attack = 0.02f;
        [Tooltip("Waktu turun level (detik).")]
        [Range(0f, 0.5f)] public float release = 0.09f;
        [Tooltip("Lama minimum satu posisi mulut (detik).")]
        [Range(0f, 0.3f)] public float minFlap = 0.07f;

        [Header("Kedip")]
        public bool blink = true;
        [Tooltip("Jeda acak antar kedip (detik).")]
        public Vector2 blinkInterval = new Vector2(2.5f, 6f);
        [Range(0.03f, 0.4f)] public float blinkDuration = 0.1f;
        [Tooltip("Area mata kiri, piksel dari kiri atas tekstur 20×20.")]
        public RectInt eyeLeft = new RectInt(4, 9, 4, 4);
        [Tooltip("Area mata kanan, piksel dari kiri atas tekstur 20×20.")]
        public RectInt eyeRight = new RectInt(12, 9, 4, 4);

        public CoachExpression Base { get; private set; } = CoachExpression.Normal;
        public CoachExpression Active { get; private set; } = CoachExpression.Normal;
        public CoachExpression Shown { get; private set; } = CoachExpression.Normal;
        public bool MouthOpen { get; private set; }
        public bool Blinking { get; private set; }
        /// <summary>Level suara 0..1 setelah smoothing.</summary>
        public float Level { get; private set; }

        private readonly float[] samples = new float[256];
        private readonly Dictionary<Texture2D, Texture2D> blinkCache = new Dictionary<Texture2D, Texture2D>();
        private MaterialPropertyBlock block;
        private float externalLevel;
        private float temporaryUntil = -1;
        private float flapHold;
        private float nextBlink;
        private float blinkUntil;
        private Texture current;
        private bool warnedMissing;

        public Texture2D TextureFor(CoachExpression e)
        {
            switch (e)
            {
                case CoachExpression.Bicara: return bicara;
                case CoachExpression.Kaget: return kaget;
                case CoachExpression.Senang: return senang;
                case CoachExpression.Kecewa: return kecewa;
                case CoachExpression.Marah: return marah;
                default: return normal;
            }
        }

        public bool AllTexturesAssigned
        {
            get
            {
                foreach (CoachExpression e in System.Enum.GetValues(typeof(CoachExpression)))
                    if (TextureFor(e) == null) return false;
                return true;
            }
        }

        /// <summary>Ekspresi sementara; seconds ≤ 0 = sampai diganti. Setelah habis kembali ke ekspresi dasar.</summary>
        public void SetExpression(CoachExpression e, float seconds = 0)
        {
            Active = e;
            temporaryUntil = seconds > 0 ? Time.time + seconds : -1;
            Refresh(true);
        }

        /// <summary>Ekspresi dasar (Normal, atau Marah selama Coach Ngamuk).</summary>
        public void SetBaseExpression(CoachExpression e)
        {
            var old = Base;
            Base = e;
            // Sedang menampilkan ekspresi dasar → ikut berganti. Ekspresi sementara kembali ke dasar baru saat habis.
            if (Active == old && temporaryUntil < 0) Active = e;
            Refresh(true);
        }

        /// <summary>Level 0..1 dari luar (dipakai bila <see cref="source"/> kosong).</summary>
        public void SetTalkLevel(float level) => externalLevel = Mathf.Clamp01(level);

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            FindFaceMaterial();
            ScheduleBlink();
        }

        private void OnEnable() => Refresh(true);

        /// <summary>Cari renderer dan indeks material bernama CoachFace bila belum diisi.</summary>
        public bool FindFaceMaterial()
        {
            if (faceRenderer != null && faceMaterialIndex >= 0) return true;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.Contains("CoachFace")) continue;
                    faceRenderer = r;
                    faceMaterialIndex = i;
                    return true;
                }
            }
            return false;
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            if (temporaryUntil > 0 && Time.time >= temporaryUntil)
            {
                temporaryUntil = -1;
                Active = Base;
            }

            // Level suara: RMS keluaran AudioSource (atau level dari luar), dihaluskan attack/release.
            var raw = externalLevel;
            if (source != null)
            {
                raw = 0;
                if (source.isPlaying)
                {
                    source.GetOutputData(samples, 0);
                    var sum = 0f;
                    for (var i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
                    raw = Mathf.Clamp01(Mathf.Sqrt(sum / samples.Length) * gain);
                }
            }
            var tau = raw > Level ? attack : release;
            Level = tau <= 0 ? raw : Mathf.Lerp(Level, raw, 1 - Mathf.Exp(-dt / tau));

            // Mulut: buka di atas ambang, tutup di bawah ambang × closeFactor, tahan minimal minFlap.
            flapHold -= dt;
            if (flapHold <= 0)
            {
                var open = MouthOpen ? Level > threshold * closeFactor : Level > threshold;
                if (open != MouthOpen)
                {
                    MouthOpen = open;
                    flapHold = minFlap;
                }
            }

            if (blink)
            {
                if (!Blinking && Time.time >= nextBlink)
                {
                    Blinking = true;
                    blinkUntil = Time.time + blinkDuration;
                }
                else if (Blinking && Time.time >= blinkUntil)
                {
                    Blinking = false;
                    ScheduleBlink();
                }
            }
            else Blinking = false;

            Refresh(false);
        }

        private void ScheduleBlink() =>
            nextBlink = Time.time + Random.Range(Mathf.Min(blinkInterval.x, blinkInterval.y), Mathf.Max(blinkInterval.x, blinkInterval.y));

        private void Refresh(bool force)
        {
            Shown = MouthOpen && Active != CoachExpression.Bicara ? CoachExpression.Bicara : Active;
            var tex = (Texture)TextureFor(Shown);
            if (tex == null)
            {
                if (!warnedMissing) Debug.LogWarning($"[CoachXuphir] FaceController: tekstur {Shown} kosong", this);
                warnedMissing = true;
                return;
            }
            if (Blinking)
            {
                var b = BlinkTexture((Texture2D)tex);
                if (b != null) tex = b;
            }
            if (!force && tex == current) return;
            current = tex;
            if (faceRenderer == null && !FindFaceMaterial()) return;
            if (block == null) block = new MaterialPropertyBlock();
            faceRenderer.GetPropertyBlock(block, faceMaterialIndex);
            block.SetTexture(BaseMapId, tex);
            block.SetTexture(MainTexId, tex);
            faceRenderer.SetPropertyBlock(block, faceMaterialIndex);
        }

        /// <summary>Tekstur yang sedang ditampilkan (untuk test dan overlay debug).</summary>
        public Texture CurrentTexture => current;

        private Texture2D BlinkTexture(Texture2D src)
        {
            if (src == null) return null;
            if (blinkCache.TryGetValue(src, out var t)) return t;
            t = MakeBlink(src, eyeLeft, eyeRight);
            blinkCache[src] = t;
            return t;
        }

        /// <summary>
        /// Versi mata tertutup: di area mata, piksel gelap dan putih diganti warna kulit, lalu satu garis gelap
        /// digambar di baris terbawah mata. Baris teratas area hanya menghapus piksel putih (bagian atas mata
        /// melotot); piksel gelap di baris itu milik alis. Warna lain (air mata) dibiarkan.
        /// </summary>
        public static Texture2D MakeBlink(Texture2D src, RectInt left, RectInt right)
        {
            var px = ReadPixels(src);
            if (px == null) return null;
            var w = src.width;
            var h = src.height;
            var skin = MostCommon(px);
            var line = new Color32(28, 24, 24, 255);
            foreach (var eye in new[] { left, right })
            {
                int minX = int.MaxValue, maxX = int.MinValue, bottom = -1;
                for (var y = eye.yMin; y < eye.yMax; y++)
                for (var x = eye.xMin; x < eye.xMax; x++)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    var i = (h - 1 - y) * w + x; // y dari atas → baris Unity dari bawah
                    var c = px[i];
                    var dark = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 80;
                    var white = Mathf.Min(c.r, Mathf.Min(c.g, c.b)) > 230;
                    if (!(white || dark && y > eye.yMin)) continue;
                    px[i] = skin;
                    minX = Mathf.Min(minX, x);
                    maxX = Mathf.Max(maxX, x);
                    bottom = Mathf.Max(bottom, y);
                }
                if (bottom < 0) continue;
                for (var x = minX; x <= maxX; x++) px[(h - 1 - bottom) * w + x] = line;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = src.name + "_kedip",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>Piksel tekstur; tekstur tanpa Read/Write dibaca lewat RenderTexture.</summary>
        public static Color32[] ReadPixels(Texture2D src)
        {
            if (src == null) return null;
            if (src.isReadable) return src.GetPixels32();
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var tmp = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
                tmp.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
                tmp.Apply();
                var px = tmp.GetPixels32();
                DestroyImmediate(tmp);
                return px;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Color32 MostCommon(Color32[] px)
        {
            var counts = new Dictionary<int, int>();
            var best = 0;
            var bestCount = 0;
            for (var i = 0; i < px.Length; i++)
            {
                var c = px[i];
                var key = c.r << 16 | c.g << 8 | c.b;
                counts.TryGetValue(key, out var n);
                counts[key] = ++n;
                if (n > bestCount) { bestCount = n; best = i; }
            }
            return px[best];
        }

        private void OnDestroy()
        {
            foreach (var t in blinkCache.Values) if (t != null) Destroy(t);
            blinkCache.Clear();
        }
    }
}
