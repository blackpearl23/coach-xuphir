using System.Collections.Generic;
using System.Diagnostics;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace CoachXuphir
{
    /// <summary>
    /// "Studio potret" tersembunyi jauh di bawah ruangan (layer <see cref="LayerName"/>, tidak terlihat kamera utama):
    /// kamera perspektif sempit, satu lampu lembut, latar gradasi warna tier + vignette. Avatar pemain yang sama
    /// dengan pilihan AvatarSelector (salinan per id avatar, dibuat sekali) dipasang dengan pose potret (badan miring
    /// 15°, kepala menghadap kamera) lalu dirender SEKALI ke RenderTexture.
    /// <para>RenderTexture: 2 potret 512² + 2 kepala 128² (satu per slot kartu: kartu yang tampil + kartu berikutnya /
    /// kartu kedua Double Scout), dibuat sekali dan dipakai ulang. Render hanya dipanggil saat isi berubah
    /// (avatar, tier, ekspresi), tidak setiap frame.</para>
    /// </summary>
    public sealed class AvatarPortraitRenderer : MonoBehaviour
    {
        public const string LayerName = "Portrait";
        public const int Slots = 2;
        public const int PortraitSize = 512;
        public const int HeadSize = 128;

        [Tooltip("Posisi studio, jauh dari ruangan.")]
        public Vector3 studioPosition = new Vector3(0, -300, 0);
        [Tooltip("Badan diputar sekian derajat; kepala diputar balik supaya tetap menghadap kamera.")]
        [Range(0, 45)] public float bodyYaw = 15;
        [Tooltip("Tinggi kepala dibanding tinggi gambar potret.")]
        [Range(0.3f, 0.9f)] public float headFraction = 0.6f;
        [Tooltip("Puncak kepala di sekian tinggi gambar dari bawah (kepala di tengah atas).")]
        [Range(0.6f, 1f)] public float headTop = 0.93f;
        [Tooltip("Tinggi kepala dibanding gambar crop kepala (Slot_photo).")]
        [Range(0.4f, 1f)] public float headCropFraction = 0.84f;
        [Range(5, 40)] public float fieldOfView = 16;
        public Color studioAmbient = new Color(0.55f, 0.55f, 0.58f);
        public Color keyColor = new Color(1f, 0.96f, 0.9f);
        public float keyIntensity = 2.2f;

        public static int Layer
        {
            get
            {
                if (layer < 0)
                {
                    layer = LayerMask.NameToLayer(LayerName);
                    if (layer < 0)
                    {
                        layer = 31;
                        Debug.LogWarning($"[CoachXuphir] Layer '{LayerName}' belum ada di Tags and Layers; potret memakai layer 31.");
                    }
                }
                return layer;
            }
        }
        public static int Mask => 1 << Layer;

        /// <summary>Tanpa GPU (-nographics, uji batch): pose dan framing tetap dihitung, render GPU dilewati.</summary>
        public static bool Headless => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        private static int layer = -1;

        /// <summary>Jumlah render sejak start (potret + kepala).</summary>
        public int RenderCount { get; private set; }
        /// <summary>Render potret 512² sejak <see cref="BeginTurn"/>.</summary>
        public int TurnRenders { get; private set; }
        /// <summary>Render potret terbanyak dalam satu giliran.</summary>
        public int MaxTurnRenders { get; private set; }
        /// <summary>Waktu CPU render terakhir/terlama (ms).</summary>
        public float LastMs { get; private set; }
        public float MaxMs { get; private set; }
        /// <summary>RenderTexture yang pernah dibuat (tetap 4 setelah start).</summary>
        public int AllocatedTextures { get; private set; }
        /// <summary>Render potret terbanyak untuk satu kartu dalam satu giliran (target ≤ 3).</summary>
        public int MaxCardRenders { get; private set; }
        private readonly int[] slotRenders = new int[Slots];

        private AvatarCatalog catalog;
        private List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, PlayerAvatarViewBase> avatars = new Dictionary<string, PlayerAvatarViewBase>();
        private readonly Dictionary<string, Texture2D> backdrops = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, string> recentAvatar = new Dictionary<string, string>();
        private readonly RenderTexture[] portraits = new RenderTexture[Slots];
        private readonly RenderTexture[] heads = new RenderTexture[Slots];
        private readonly string[] slotUser = new string[Slots];
        private readonly string[] slotKey = new string[Slots];
        private Transform studio;
        private Camera cam;
        private Light key;
        private Material backdrop;
        private Transform backdropRoot;
        private bool ready;

        /// <summary>Studio baru (anak <paramref name="parent"/>, boleh null).</summary>
        public static AvatarPortraitRenderer Create(Transform parent, AvatarCatalog catalog)
        {
            var go = new GameObject("PortraitStudio");
            if (parent != null) go.transform.SetParent(parent, false);
            var r = go.AddComponent<AvatarPortraitRenderer>();
            r.Init(catalog);
            return r;
        }

        public void Init(AvatarCatalog avatarCatalog)
        {
            catalog = avatarCatalog;
            pairs = catalog != null ? catalog.Pairs() : new List<KeyValuePair<string, string>>();
            if (ready) return;
            ready = true;
            studio = transform;
            studio.position = studioPosition;
            studio.rotation = Quaternion.identity;
            gameObject.layer = Layer;

            var camGo = new GameObject("PortraitCamera");
            camGo.layer = Layer;
            camGo.transform.SetParent(studio, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false; // hanya dirender manual
            cam.cullingMask = Mask;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = fieldOfView;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 20;
            cam.allowHDR = false;
            cam.allowMSAA = true;

            // Lampu lembut dari depan-atas-kiri. Point light (bukan directional) supaya tidak bersaing jadi main light
            // ruangan; dinyalakan hanya selama render.
            var keyGo = new GameObject("PortraitKey");
            keyGo.layer = Layer;
            keyGo.transform.SetParent(studio, false);
            keyGo.transform.localPosition = new Vector3(0.9f, 2.6f, 2.4f);
            key = keyGo.AddComponent<Light>();
            key.type = LightType.Point;
            key.range = 8;
            key.color = keyColor;
            key.intensity = keyIntensity;
            key.shadows = LightShadows.None;
            key.cullingMask = Mask;
            key.enabled = false;

            // Latar: quad dengan shader UI/Default (selalu ada di build, tanpa cull, tanpa cahaya), gradasi + vignette per tier.
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Backdrop";
            quad.layer = Layer;
            var col = quad.GetComponent<Collider>();
            if (col != null) Kill(col);
            quad.transform.SetParent(studio, false);
            backdropRoot = quad.transform;
            backdrop = new Material(Shader.Find("UI/Default")) { name = "PortraitBackdrop" };
            var qr = quad.GetComponent<MeshRenderer>();
            qr.sharedMaterial = backdrop;
            qr.shadowCastingMode = ShadowCastingMode.Off;
            qr.receiveShadows = false;

            for (var i = 0; i < Slots; i++)
            {
                portraits[i] = NewTexture($"Portrait{i}", PortraitSize);
                heads[i] = NewTexture($"PortraitHead{i}", HeadSize);
            }
        }

        private RenderTexture NewTexture(string name, int size)
        {
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = name,
                antiAliasing = 2,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            if (!Headless) rt.Create();
            AllocatedTextures++;
            return rt;
        }

        /// <summary>
        /// Buat semua salinan avatar dan render sekali (kompilasi shader, upload mesh) saat start, supaya render
        /// pertama di tengah giliran tidak tersendat. Statistik waktu direset sesudahnya.
        /// </summary>
        public void Warmup()
        {
            if (!ready) Init(catalog);
            if (catalog == null) return;
            var expressions = (PlayerExpression[])System.Enum.GetValues(typeof(PlayerExpression));
            int i = 0;
            foreach (var e in catalog.avatars)
            {
                if (e == null || Avatar(e.id) == null) continue;
                // Putar tier dan ekspresi supaya semua backdrop + tekstur wajah sudah ter-upload sebelum giliran pertama.
                var tier = CardTierStyle.Tiers[i % CardTierStyle.Tiers.Length];
                RenderInto(portraits[i % Slots], e.id, expressions[i % expressions.Length], tier, false);
                RenderInto(heads[i % Slots], e.id, PlayerExpression.Normal, tier, true);
                i++;
            }
            for (; i < CardTierStyle.Tiers.Length; i++)
                SetBackdrop(CardTierStyle.Tiers[i]);
            for (var k = 0; k < Slots; k++) Invalidate(k);
            RenderCount = 0;
            LastMs = MaxMs = 0;
        }

        public RenderTexture PortraitTexture(int slot) => portraits[Mathf.Clamp(slot, 0, Slots - 1)];
        public RenderTexture HeadTexture(int slot) => heads[Mathf.Clamp(slot, 0, Slots - 1)];

        /// <summary>userId yang potretnya sedang ada di slot (null = kosong).</summary>
        public string SlotUser(int slot) => slotUser[Mathf.Clamp(slot, 0, Slots - 1)];

        /// <summary>Awal giliran: hitungan render per giliran dimulai dari nol.</summary>
        public void BeginTurn()
        {
            TurnRenders = 0;
            for (var k = 0; k < Slots; k++) slotRenders[k] = 0;
        }

        /// <summary>Avatar untuk penonton: yang terakhir benar-benar dipakai di ruangan, atau pilihan AvatarSelector.</summary>
        public string AvatarFor(string userId, string role)
        {
            if (userId != null && recentAvatar.TryGetValue(userId, out var id)) return id;
            var choice = AvatarSelector.Pick(userId, AvatarSelector.EffectiveRole(role), pairs);
            return choice.Id;
        }

        /// <summary>Catat avatar yang dipakai pool untuk penonton ini (dipakai lagi untuk kartu Wall of Legend).</summary>
        public void Remember(string userId, string avatarId)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(avatarId)) return;
            if (recentAvatar.Count > 256) recentAvatar.Clear();
            recentAvatar[userId] = avatarId;
        }

        /// <summary>
        /// Render potret 512² ke RenderTexture slot. Tidak merender ulang bila avatar, ekspresi, dan tier sama dengan
        /// isi slot saat ini. Mengembalikan tekstur slot (null bila avatar tidak ada di katalog).
        /// </summary>
        public RenderTexture RenderPortrait(int slot, string avatarId, PlayerExpression expression, string tier, string userId = null)
        {
            slot = Mathf.Clamp(slot, 0, Slots - 1);
            var k = $"{avatarId}|{expression}|{tier}";
            if (slotKey[slot] == k) return portraits[slot];
            if (!RenderInto(portraits[slot], avatarId, expression, tier, false)) return null;
            slotKey[slot] = k;
            slotUser[slot] = userId;
            TurnRenders++;
            MaxTurnRenders = Mathf.Max(MaxTurnRenders, TurnRenders);
            MaxCardRenders = Mathf.Max(MaxCardRenders, ++slotRenders[slot]);
            return portraits[slot];
        }

        /// <summary>Crop kepala 128² (Slot_photo), sekali per giliran.</summary>
        public RenderTexture RenderHead(int slot, string avatarId, string tier)
        {
            slot = Mathf.Clamp(slot, 0, Slots - 1);
            return RenderInto(heads[slot], avatarId, PlayerExpression.Normal, tier, true) ? heads[slot] : null;
        }

        /// <summary>Kosongkan kunci slot (render berikutnya pasti dijalankan).</summary>
        public void Invalidate(int slot)
        {
            slot = Mathf.Clamp(slot, 0, Slots - 1);
            slotKey[slot] = null;
            slotUser[slot] = null;
        }

        /// <summary>Render ke tekstur sembarang (uji, Wall of Legend). Tidak mengubah isi slot.</summary>
        public bool RenderInto(RenderTexture target, string avatarId, PlayerExpression expression, string tier, bool headOnly)
        {
            if (!ready) Init(catalog);
            var view = Avatar(avatarId);
            if (view == null || target == null) return false;
            var sw = Stopwatch.StartNew();
            view.gameObject.SetActive(true);
            try
            {
                Pose(view, expression);
                if (!Frame(view, headOnly, out _)) return false;
                SetBackdrop(tier);
                if (!Headless) Submit(target);
            }
            finally
            {
                view.gameObject.SetActive(false);
            }
            sw.Stop();
            LastMs = (float)sw.Elapsed.TotalMilliseconds;
            MaxMs = Mathf.Max(MaxMs, LastMs);
            RenderCount++;
            if (LastMs > 25f)
                Debug.Log($"[CoachXuphir] Potret {avatarId} ({expression}, {tier}{(headOnly ? ", kepala" : "")}) lambat: {LastMs:0.0} ms.");
            return true;
        }

        /// <summary>Untuk uji: posisikan avatar + kamera, lalu kembalikan kotak kepala di viewport (0..1).</summary>
        public bool FrameForTest(string avatarId, bool headOnly, out Rect headViewport)
        {
            if (!ready) Init(catalog);
            headViewport = default;
            var view = Avatar(avatarId);
            if (view == null) return false;
            view.gameObject.SetActive(true);
            try
            {
                Pose(view, PlayerExpression.Normal);
                return Frame(view, headOnly, out headViewport);
            }
            finally
            {
                view.gameObject.SetActive(false);
            }
        }

        /// <summary>Salin isi RenderTexture ke Texture2D (untuk PNG). Pemanggil menghancurkan hasilnya.</summary>
        public static Texture2D ReadBack(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        // ------------------------------------------------------------------------------------------

        private PlayerAvatarViewBase Avatar(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (avatars.TryGetValue(id, out var v) && v != null) return v;
            var e = catalog != null ? catalog.Find(id) : null;
            if (e == null || e.prefab == null) return null;
            v = Instantiate(e.prefab, studio);
            v.name = "Portrait_" + id;
            if (v is BlockyPlayerView blocky && blocky.face != null)
            {
                if (e.faceNormal != null) blocky.face.normal = e.faceNormal;
                if (e.faceSenang != null) blocky.face.senang = e.faceSenang;
                if (e.faceKecewa != null) blocky.face.kecewa = e.faceKecewa;
                if (e.faceKaget != null) blocky.face.kaget = e.faceKaget;
            }
            // Salinan studio tidak bergerak sendiri: pose diatur tepat sebelum render.
            foreach (var b in v.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(b is PlayerFace)) b.enabled = false;
            foreach (var t in v.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var r in v.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            v.transform.localPosition = Vector3.zero;
            v.gameObject.SetActive(false);
            avatars[id] = v;
            return v;
        }

        private void Pose(PlayerAvatarViewBase view, PlayerExpression expression)
        {
            var t = view.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            if (view is BlockyPlayerView blocky)
            {
                if (blocky.animator != null)
                {
                    blocky.animator.Sample(PlayerState.Idle, 0);
                    // Badan miring, kepala menghadap kamera (kamera di +Z, menatap -Z; avatar menghadap +Z).
                    t.localRotation = Quaternion.Euler(0, bodyYaw, 0);
                    var head = blocky.animator.head;
                    if (head != null) head.rotation = Quaternion.Euler(0, -bodyYaw, 0) * head.rotation;
                }
                if (blocky.face != null) blocky.face.SetExpression(expression);
            }
        }

        /// <summary>Kamera membingkai kepala: tinggi kepala = headFraction gambar, puncak kepala di headTop.</summary>
        private bool Frame(PlayerAvatarViewBase view, bool headOnly, out Rect headViewport)
        {
            headViewport = default;
            if (!HeadBounds(view, out var hb)) return false;
            var fraction = headOnly ? headCropFraction : headFraction;
            var visible = hb.size.y / fraction;
            cam.fieldOfView = fieldOfView;
            cam.aspect = 1;
            var dist = visible / (2f * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad));
            var centerY = headOnly ? hb.center.y : hb.max.y - (headTop - 0.5f) * visible;
            // Jarak diukur ke muka depan kepala supaya proporsi di gambar sesuai.
            var front = hb.max.z;
            cam.transform.position = new Vector3(hb.center.x, centerY, front + dist);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            // Latar di belakang avatar, memenuhi pandangan.
            var backZ = hb.min.z - 0.8f;
            var span = 2f * (cam.transform.position.z - backZ) * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.1f;
            backdropRoot.position = new Vector3(hb.center.x, centerY, backZ);
            // Quad menghadap -Z; kamera melihat dari sisi +Z (UI/Default tanpa cull, gradasi simetris kiri-kanan).
            backdropRoot.rotation = Quaternion.identity;
            backdropRoot.localScale = Vector3.one * span;
            var min = cam.WorldToViewportPoint(new Vector3(hb.min.x, hb.min.y, front));
            var max = cam.WorldToViewportPoint(new Vector3(hb.max.x, hb.max.y, front));
            headViewport = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
            return true;
        }

        /// <summary>Kotak semua renderer di bawah tulang kepala (rambut, wajah, topi).</summary>
        public static bool HeadBounds(PlayerAvatarViewBase view, out Bounds bounds)
        {
            bounds = default;
            Transform head = null;
            if (view is BlockyPlayerView blocky && blocky.animator != null) head = blocky.animator.head;
            if (head == null)
                foreach (var t in view.GetComponentsInChildren<Transform>(true))
                    if (t.name == "head") { head = t; break; }
            if (head == null) return false;
            var any = false;
            foreach (var r in head.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        private void SetBackdrop(string tier)
        {
            var key = tier ?? "";
            if (!backdrops.TryGetValue(key, out var tex) || tex == null)
            {
                tex = BuildBackdrop(CardTierStyle.For(tier));
                backdrops[key] = tex;
            }
            backdrop.mainTexture = tex;
            var style = CardTierStyle.For(tier);
            cam.backgroundColor = style.portraitBottom;
        }

        /// <summary>Gradasi vertikal atas → bawah dengan vignette (64², bilinear).</summary>
        public static Texture2D BuildBackdrop(CardTierStyle style)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "PortraitBg_" + style.tier, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var v = y / (n - 1f);
                var c = Color.Lerp(style.portraitBottom, style.portraitTop, Mathf.SmoothStep(0, 1, v));
                var dx = x / (n - 1f) - 0.5f;
                var dy = v - 0.55f;
                var d = Mathf.Sqrt(dx * dx + dy * dy) / 0.72f;
                c *= 1f - style.vignette * Mathf.SmoothStep(0.35f, 1f, d);
                c.a = 1;
                px[y * n + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private readonly List<Light> muted = new List<Light>();

        /// <summary>
        /// Render satu kali. Lampu directional ruangan dimatikan dan ambient diganti netral selama render ini saja,
        /// supaya potret sama di semua mood (Ngamuk merah, Happy Hour emas) dan cahaya studio tidak masuk ruangan.
        /// </summary>
        private void Submit(RenderTexture target)
        {
            muted.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l != key && l.enabled && l.type == LightType.Directional)
                {
                    l.enabled = false;
                    muted.Add(l);
                }
            var ambientMode = RenderSettings.ambientMode;
            var ambient = RenderSettings.ambientLight;
            var probe = RenderSettings.ambientProbe;
            var fog = RenderSettings.fog;
            key.enabled = true;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = studioAmbient;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(studioAmbient.linear);
            RenderSettings.ambientProbe = sh;
            RenderSettings.fog = false;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else
                {
                    cam.targetTexture = target;
                    cam.Render();
                    cam.targetTexture = null;
                }
            }
            finally
            {
                key.enabled = false;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambient;
                RenderSettings.ambientProbe = probe;
                RenderSettings.fog = fog;
                foreach (var l in muted) if (l != null) l.enabled = true;
                muted.Clear();
            }
        }

        private void OnDestroy()
        {
            foreach (var rt in portraits) if (rt != null) { rt.Release(); Kill(rt); }
            foreach (var rt in heads) if (rt != null) { rt.Release(); Kill(rt); }
            foreach (var t in backdrops.Values) if (t != null) Kill(t);
            if (backdrop != null) Kill(backdrop);
        }

        private static void Kill(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
