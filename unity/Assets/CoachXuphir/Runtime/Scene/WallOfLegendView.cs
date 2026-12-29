using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CoachXuphir
{
    /// <summary>
    /// Wall of Legend: bingkai kartu Legend, maksimal <see cref="capacity"/> terbaru (sisanya tetap di
    /// SQLite server). Saat tersambung, server mengirim ulang legend.add untuk isi dinding, jadi
    /// dinding tetap terisi setelah aplikasi direstart.
    /// </summary>
    public sealed class WallOfLegendView : MonoBehaviour
    {
        [Tooltip("Bidang dinding. Bingkai disusun di XY lokal, menghadap -Z lokal.")]
        public Transform framesRoot;
        public int capacity = 30;
        public int columns = 6;
        public Vector2 frameSize = new Vector2(0.34f, 0.48f);
        public Vector2 spacing = new Vector2(0.06f, 0.07f);

        [Header("Bingkai model (ruangan asli: Frame_01..12 > Picture). Kosong = bingkai buatan kode.")]
        public Renderer[] pictures = new Renderer[0];
        [Tooltip("Bingkai emas (Frame_NN), berkilau saat Legend baru masuk.")]
        public Renderer[] borders = new Renderer[0];
        [Tooltip("Subfolder di Application.persistentDataPath untuk PNG kartu (tetap ada setelah restart).")]
        public string saveFolder = "WallOfLegend";
        public Vector2Int renderSize = new Vector2Int(300, 440);
        public Color emptyColor = new Color(0.06f, 0.07f, 0.1f);
        [Tooltip("Quad kartu di depan Picture: disembunyikan saat bingkai kosong.")]
        public bool hideEmptyPictures = true;
        [Tooltip("Renderer contoh foto bawaan model (Picture Frame_01/Frame_08): materialnya diganti 'kosong' saat start.")]
        public Renderer[] samplePhotos = new Renderer[0];
        public Material emptyPictureMaterial;

        public bool UsesPictures => pictures != null && pictures.Length > 0;
        /// <summary>Folder simpan lengkap.</summary>
        /// <summary>Folder PNG + index.txt. Env XUPHIR_WALL_FOLDER menggantikan <see cref="saveFolder"/> (dipakai soak test supaya
        /// tidak mengisi Wall of Legend asli).</summary>
        public string SaveDir => Path.Combine(Application.persistentDataPath,
            string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("XUPHIR_WALL_FOLDER")) ? saveFolder : System.Environment.GetEnvironmentVariable("XUPHIR_WALL_FOLDER"));

        private sealed class Slot
        {
            public long Id;
            public long CreatedAt;
            public Texture2D Texture;
            public float Glow;
            public int Order;
            public string File;
        }

        private Slot[] slotsByFrame = new Slot[0];
        private int order;
        private bool loaded;
        private MaterialPropertyBlock block;
        private static Texture2D emptyTexture;
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>Indeks bingkai yang berisi legend ini, -1 bila tidak ada.</summary>
        public int FrameOf(long legendId)
        {
            for (var i = 0; i < slotsByFrame.Length; i++)
                if (slotsByFrame[i] != null && slotsByFrame[i].Id == legendId) return i;
            return -1;
        }

        /// <summary>Tekstur yang terpasang di bingkai (null = kosong).</summary>
        public Texture2D FrameTexture(int frame) => frame >= 0 && frame < slotsByFrame.Length ? slotsByFrame[frame]?.Texture : null;

        /// <summary>Jumlah render kartu yang sedang berjalan (test menunggu sampai 0).</summary>
        public int PendingRenders { get; private set; }

        private sealed class Frame
        {
            public long Id;
            public GameObject Root;
            public Renderer Border;
            public float Glow;
        }

        // Terbaru di depan.
        private readonly List<Frame> frames = new List<Frame>();
        private readonly HashSet<long> ids = new HashSet<long>();

        public int Count
        {
            get
            {
                if (!UsesPictures) return frames.Count;
                EnsureLoaded();
                var n = 0;
                foreach (var s in slotsByFrame)
                    if (s != null) n++;
                return n;
            }
        }

        /// <summary>Titik fokus kamera: bingkai terbaru (atau tengah dinding).</summary>
        public Vector3 Focus
        {
            get
            {
                if (UsesPictures)
                {
                    EnsureLoaded();
                    var best = -1;
                    for (var i = 0; i < slotsByFrame.Length; i++)
                        if (slotsByFrame[i] != null && (best < 0 || slotsByFrame[i].Order > slotsByFrame[best].Order)) best = i;
                    if (best >= 0 && pictures[best] != null) return pictures[best].bounds.center;
                    return framesRoot != null ? framesRoot.position : transform.position;
                }
                return frames.Count > 0 ? frames[0].Root.transform.position : (framesRoot != null ? framesRoot.position : transform.position);
            }
        }

        private void Awake()
        {
            if (UsesPictures) EnsureLoaded();
        }

        /// <summary>Kosongkan tampilan. <paramref name="deleteSaved"/>: hapus juga PNG yang tersimpan.</summary>
        public void Clear(bool deleteSaved = false)
        {
            foreach (var f in frames) Destroy(f.Root);
            frames.Clear();
            ids.Clear();
            if (!UsesPictures) return;
            EnsureLoaded();
            for (var i = 0; i < slotsByFrame.Length; i++)
            {
                if (slotsByFrame[i]?.Texture != null) Destroy(slotsByFrame[i].Texture);
                slotsByFrame[i] = null;
                ShowEmpty(i);
            }
            if (deleteSaved && Directory.Exists(SaveDir))
            {
                foreach (var f in Directory.GetFiles(SaveDir)) File.Delete(f);
            }
        }

        /// <returns>true bila legend ini baru ditambahkan (bukan duplikat dari sambung ulang).</returns>
        public bool Add(LegendEntry legend, BootstrapData data, ImageCache images, bool highlight)
        {
            if (UsesPictures) return AddPicture(legend, data, images, highlight);
            if (legend == null || ids.Contains(legend.Id)) return false;
            if (framesRoot == null) framesRoot = transform;
            ids.Add(legend.Id);
            var f = Build(legend, data, images);
            f.Glow = highlight ? 6f : 0f;
            frames.Insert(0, f);
            while (frames.Count > capacity)
            {
                var old = frames[frames.Count - 1];
                frames.RemoveAt(frames.Count - 1);
                ids.Remove(old.Id);
                Destroy(old.Root);
            }
            Layout();
            return true;
        }

        private void Layout()
        {
            var rows = Mathf.CeilToInt(capacity / (float)columns);
            var w = columns * frameSize.x + (columns - 1) * spacing.x;
            var h = rows * frameSize.y + (rows - 1) * spacing.y;
            for (var i = 0; i < frames.Count; i++)
            {
                var c = i % columns;
                var r = i / columns;
                var x = -w / 2 + frameSize.x / 2 + c * (frameSize.x + spacing.x);
                var y = h / 2 - frameSize.y / 2 - r * (frameSize.y + spacing.y);
                frames[i].Root.transform.localPosition = new Vector3(x, y, 0);
            }
        }

        private Frame Build(LegendEntry legend, BootstrapData data, ImageCache images)
        {
            var root = new GameObject("Legend_" + legend.Id);
            root.transform.SetParent(framesRoot, false);
            var border = Mats.Primitive(PrimitiveType.Cube, "Border", root.transform, new Vector3(0, 0, -0.005f), new Vector3(frameSize.x, frameSize.y, 0.02f), Palette.TierAccent("legend"));
            Mats.Primitive(PrimitiveType.Cube, "Inner", root.transform, new Vector3(0, 0, -0.016f), new Vector3(frameSize.x * 0.88f, frameSize.y * 0.91f, 0.004f), Palette.Tier("legend"));

            // 340x480 px → 0,001 m/px.
            var canvas = Ui.WorldCanvas(root.transform, "Card", new Vector2(300, 440), frameSize.x * 0.88f / 300f, 1);
            canvas.transform.localPosition = new Vector3(0, 0, -0.02f);
            var t = canvas.transform;
            var gold = Palette.TierAccent("legend");
            var photo = Ui.Raw(t, "Photo", 60, 20, 180, 180, Palette.Role(legend.Role) * 0.8f);
            var initial = Ui.Label(photo.transform, "Initial", 0, 0, 180, 180, Ui.Initials(legend.Name), 90, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (!string.IsNullOrEmpty(legend.AvatarUrl) && images != null)
            {
                images.Pin(legend.AvatarUrl);
                images.Get(legend.AvatarUrl, tex =>
                {
                    if (photo == null || tex == null) return;
                    photo.texture = tex;
                    photo.color = Color.white;
                    initial.enabled = false;
                });
            }
            Ui.Label(t, "Ovr", 0, 205, 300, 90, legend.Ovr.ToString(), 84, TextAnchor.MiddleCenter, gold, FontStyle.Bold);
            Ui.Label(t, "Name", 10, 292, 280, 60, Ui.Clip(legend.Name, 18), 40, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Label(t, "Role", 10, 345, 280, 40, data?.RoleLabel(legend.Role) ?? legend.Role, 30, TextAnchor.MiddleCenter, Palette.Role(legend.Role));
            var team = legend.Team != null ? data?.TeamName(legend.Team) ?? legend.Team : "";
            Ui.Label(t, "Team", 10, 385, 280, 44, team, 32, TextAnchor.MiddleCenter, Palette.Hex(data?.Team(legend.Team)?.Color, gold), FontStyle.Bold);
            return new Frame { Id = legend.Id, Root = root, Border = border.GetComponent<Renderer>() };
        }

        // --- Bingkai model ---------------------------------------------------------------------------

        private void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            block = new MaterialPropertyBlock();
            slotsByFrame = new Slot[pictures.Length];
            // Contoh foto bawaan model (Frame_01, Frame_08) dikosongkan: semua bingkai mulai kosong.
            if (emptyPictureMaterial != null)
                foreach (var r in samplePhotos)
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    for (var m = 0; m < mats.Length; m++) mats[m] = emptyPictureMaterial;
                    r.sharedMaterials = mats;
                }
            for (var i = 0; i < pictures.Length; i++) ShowEmpty(i);
            LoadSaved();
        }

        private string IndexPath => Path.Combine(SaveDir, "index.txt");

        private void LoadSaved()
        {
            try
            {
                if (!File.Exists(IndexPath)) return;
                foreach (var line in File.ReadAllLines(IndexPath))
                {
                    // frame|legendId|createdAt|order|file
                    var parts = line.Split('|');
                    if (parts.Length < 5 || !int.TryParse(parts[0], out var frame) || frame < 0 || frame >= pictures.Length) continue;
                    if (!long.TryParse(parts[1], out var id) || !long.TryParse(parts[2], out var created) || !int.TryParse(parts[3], out var ord)) continue;
                    var path = Path.Combine(SaveDir, parts[4]);
                    if (!File.Exists(path)) continue;
                    var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = parts[4] };
                    if (!tex.LoadImage(File.ReadAllBytes(path)))
                    {
                        Destroy(tex);
                        continue;
                    }
                    tex.filterMode = FilterMode.Point;
                    slotsByFrame[frame] = new Slot { Id = id, CreatedAt = created, Order = ord, Texture = tex, File = parts[4] };
                    ids.Add(id);
                    order = Mathf.Max(order, ord + 1);
                    ShowTexture(frame, tex);
                }
                Debug.Log($"[CoachXuphir] Wall of Legend: {Count} bingkai dimuat dari {SaveDir}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoachXuphir] Wall of Legend: gagal memuat {IndexPath}: {e.Message}");
            }
        }

        private void SaveIndex()
        {
            try
            {
                Directory.CreateDirectory(SaveDir);
                var lines = new List<string>();
                for (var i = 0; i < slotsByFrame.Length; i++)
                {
                    var s = slotsByFrame[i];
                    if (s != null && s.File != null) lines.Add($"{i}|{s.Id}|{s.CreatedAt}|{s.Order}|{s.File}");
                }
                File.WriteAllLines(IndexPath, lines);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoachXuphir] Wall of Legend: gagal menyimpan {IndexPath}: {e.Message}");
            }
        }

        private bool AddPicture(LegendEntry legend, BootstrapData data, ImageCache images, bool highlight)
        {
            EnsureLoaded();
            if (legend == null || pictures.Length == 0 || FrameOf(legend.Id) >= 0) return false;
            // Bingkai kosong berikutnya; kalau penuh, ganti yang paling lama, tapi legend lama yang dikirim ulang
            // server saat sambung ulang tidak boleh menggeser yang lebih baru.
            var frame = -1;
            for (var i = 0; i < slotsByFrame.Length; i++)
                if (slotsByFrame[i] == null) { frame = i; break; }
            if (frame < 0)
            {
                var oldest = 0;
                for (var i = 1; i < slotsByFrame.Length; i++)
                    if (slotsByFrame[i].Order < slotsByFrame[oldest].Order) oldest = i;
                var minCreated = long.MaxValue;
                foreach (var s in slotsByFrame) minCreated = Math.Min(minCreated, s.CreatedAt);
                if (!highlight && legend.CreatedAt != 0 && legend.CreatedAt <= minCreated) return false;
                frame = oldest;
                if (slotsByFrame[frame].Texture != null) Destroy(slotsByFrame[frame].Texture);
                ids.Remove(slotsByFrame[frame].Id);
                TryDelete(slotsByFrame[frame].File);
            }
            var slot = new Slot { Id = legend.Id, CreatedAt = legend.CreatedAt, Order = order++, Glow = highlight ? 6f : 0f };
            slotsByFrame[frame] = slot;
            ids.Add(legend.Id);
            StartCoroutine(RenderInto(frame, slot, legend, data, images));
            return true;
        }

        private void TryDelete(string file)
        {
            if (string.IsNullOrEmpty(file)) return;
            try
            {
                var p = Path.Combine(SaveDir, file);
                if (File.Exists(p)) File.Delete(p);
            }
            catch (Exception)
            {
                // Tidak fatal: file lama tertinggal.
            }
        }

        private IEnumerator RenderInto(int frame, Slot slot, LegendEntry legend, BootstrapData data, ImageCache images)
        {
            PendingRenders++;
            var stage = new GameObject("LegendCardRender");
            try
            {
                // Jauh dari ruangan; kamera ortografis sendiri merender kartu ke RenderTexture.
                stage.transform.position = new Vector3(0, -400 - frame * 3, 0);
                var px = renderSize;
                const float metersPerPx = 0.002f;
                var canvas = Ui.WorldCanvas(stage.transform, "Card", new Vector2(px.x, px.y), metersPerPx);
                var photoReady = BuildCard(canvas.transform, legend, data, images, px);
                var camGo = new GameObject("Cam");
                camGo.transform.SetParent(stage.transform, false);
                camGo.transform.localPosition = new Vector3(0, 0, -1);
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = px.y * metersPerPx / 2;
                cam.aspect = px.x / (float)px.y;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 3;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Palette.Tier("legend");
                cam.enabled = false;
                // Tunggu foto TikTok (maks 3 detik), lalu render.
                var until = Time.realtimeSinceStartup + 3f;
                while (!photoReady() && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                var tex = Capture(cam, px.x, px.y);
                tex.name = "legend_" + legend.Id;
                if (slotsByFrame[frame] != slot)
                {
                    Destroy(tex);
                    yield break;
                }
                slot.Texture = tex;
                ShowTexture(frame, tex);
                try
                {
                    Directory.CreateDirectory(SaveDir);
                    slot.File = $"legend_{legend.Id}.png";
                    File.WriteAllBytes(Path.Combine(SaveDir, slot.File), tex.EncodeToPNG());
                    SaveIndex();
                    Debug.Log($"[CoachXuphir] Wall of Legend: {legend.Name} (OVR {legend.Ovr}) → Frame_{frame + 1:00}, disimpan {slot.File}");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[CoachXuphir] Wall of Legend: gagal menyimpan kartu {legend.Id}: {e.Message}");
                }
            }
            finally
            {
                Destroy(stage);
                PendingRenders--;
            }
        }

        private static Texture2D Capture(Camera cam, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>Isi kartu Legend (foto, OVR, nama, role, tim). Mengembalikan "foto sudah siap".</summary>
        private static Func<bool> BuildCard(Transform t, LegendEntry legend, BootstrapData data, ImageCache images, Vector2Int px)
        {
            var gold = Palette.TierAccent("legend");
            var sx = px.x / 300f;
            var sy = px.y / 440f;
            Ui.Fill(t, "Border", gold);
            Ui.Fill(t, "Inner", Palette.Tier("legend"), 12 * sx);
            var photo = Ui.Raw(t, "Photo", 60 * sx, 24 * sy, 180 * sx, 180 * sx, Palette.Role(legend.Role) * 0.8f);
            var initial = Ui.Label(photo.transform, "Initial", 0, 0, 180 * sx, 180 * sx, Ui.Initials(legend.Name), (int)(90 * sx), TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            var ready = string.IsNullOrEmpty(legend.AvatarUrl) || images == null;
            if (!ready)
            {
                images.Get(legend.AvatarUrl, tex =>
                {
                    ready = true;
                    if (photo == null || tex == null) return;
                    photo.texture = tex;
                    photo.color = Color.white;
                    initial.enabled = false;
                });
            }
            Ui.Label(t, "Legend", 0, 205 * sy, px.x, 34 * sy, "LEGEND", (int)(28 * sx), TextAnchor.MiddleCenter, gold, FontStyle.Bold);
            Ui.Label(t, "Ovr", 0, 236 * sy, px.x, 80 * sy, legend.Ovr.ToString(), (int)(76 * sx), TextAnchor.MiddleCenter, gold, FontStyle.Bold);
            Ui.Label(t, "Name", 10 * sx, 316 * sy, px.x - 20 * sx, 50 * sy, Ui.Clip(legend.Name, 18), (int)(36 * sx), TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Label(t, "Role", 10 * sx, 362 * sy, px.x - 20 * sx, 34 * sy, data?.RoleLabel(legend.Role) ?? legend.Role, (int)(26 * sx), TextAnchor.MiddleCenter, Palette.Role(legend.Role));
            var team = legend.Team != null ? data?.TeamName(legend.Team) ?? legend.Team : "";
            Ui.Label(t, "Team", 10 * sx, 396 * sy, px.x - 20 * sx, 36 * sy, team, (int)(28 * sx), TextAnchor.MiddleCenter, Palette.Hex(data?.Team(legend.Team)?.Color, gold), FontStyle.Bold);
            return () => ready;
        }

        private void ShowEmpty(int frame)
        {
            var r = pictures[frame];
            if (r == null) return;
            if (hideEmptyPictures)
            {
                r.enabled = false;
                return;
            }
            if (emptyTexture == null)
            {
                emptyTexture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "LegendEmpty", filterMode = FilterMode.Point };
                var px = new Color32[4];
                for (var i = 0; i < 4; i++) px[i] = new Color32(255, 255, 255, 255);
                emptyTexture.SetPixels32(px);
                emptyTexture.Apply();
            }
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetTexture(BaseMapId, emptyTexture);
            block.SetTexture(MainTexId, emptyTexture);
            block.SetColor(BaseColorId, emptyColor);
            r.SetPropertyBlock(block);
        }

        private void ShowTexture(int frame, Texture2D tex)
        {
            var r = pictures[frame];
            if (r == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetTexture(BaseMapId, tex);
            block.SetTexture(MainTexId, tex);
            block.SetColor(BaseColorId, Color.white);
            r.SetPropertyBlock(block);
            r.enabled = true;
        }

        private void UpdatePictures()
        {
            if (block == null) block = new MaterialPropertyBlock();
            var gold = Palette.TierAccent("legend");
            for (var i = 0; i < slotsByFrame.Length && i < borders.Length; i++)
            {
                var b = borders[i];
                var s = slotsByFrame[i];
                if (b == null) continue;
                var glow = 0f;
                if (s != null && s.Glow > 0)
                {
                    s.Glow -= Time.deltaTime;
                    glow = 1.2f + 0.8f * Mathf.Sin(Time.time * 8f);
                }
                b.GetPropertyBlock(block);
                block.SetColor(EmissionColorId, gold * glow);
                b.SetPropertyBlock(block);
            }
        }

        private void Update()
        {
            if (UsesPictures)
            {
                UpdatePictures();
                return;
            }
            foreach (var f in frames)
            {
                var gold = Palette.TierAccent("legend");
                var shimmer = 0.15f + 0.1f * Mathf.Sin(Time.time * 2f + f.Id);
                var glow = shimmer;
                if (f.Glow > 0)
                {
                    f.Glow -= Time.deltaTime;
                    glow = 0.6f + 0.4f * Mathf.Sin(Time.time * 8f);
                }
                Mats.Tint(f.Border, null, gold * glow);
            }
        }
    }
}
