using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CoachXuphir.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if COACH_CINEMACHINE
using Unity.Cinemachine;
#endif
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Ruang Scouting asli (Assets/Environment/scout_room.glb, 1 voxel = 5 cm, diimpor glTFast):
    /// tekstur PNG di-ekstrak (Filter Point), 72 material URP Lit dari material glTF, lalu prefab
    /// Assets/Environment/Generated/ScoutRoom.prefab dengan RoomView (jalur pemain dari marker), pintu,
    /// cahaya, Volume Bloom, efek event, Draft Board (plakat), Wall of Legend (bingkai) dan 5 shot kamera.
    /// Prefab didaftarkan di PrefabCatalog.room (menggantikan ruangan kotak placeholder).
    /// Dijalankan otomatis sekali bila prefab belum ada; ulangi dari menu Coach Xuphir → Ruangan.
    /// </summary>
    [InitializeOnLoad]
    public static class ScoutRoomSetup
    {
        public const string EnvDir = "Assets/Environment";
        public const string ModelPath = EnvDir + "/scout_room.glb";
        public const string GeneratedDir = EnvDir + "/Generated";
        public const string TexturesDir = GeneratedDir + "/Textures";
        public const string MaterialsDir = GeneratedDir + "/Materials";
        public const string PrefabPath = GeneratedDir + "/ScoutRoom.prefab";
        public const string VolumeProfilePath = GeneratedDir + "/ScoutRoomVolume.asset";

        /// <summary>Skala glTF: 1 voxel = 5 cm (skala node akar).</summary>
        public const float Voxel = 0.05f;

        // --- Koordinat -----------------------------------------------------------------------------
        // Marker glTF (meter) → Unity: (x, y, -z). glTFast membalik X, lalu Model diputar 180° Y; hasilnya kamera
        // di -Z, dinding belakang (Draft Board) di +Z, pintu di +X, Wall of Legend di -X (sama seperti placeholder).

        /// <summary>Titik glTF (meter) ke ruang prefab.</summary>
        public static Vector3 G(float x, float y, float z) => new Vector3(x, y, -z);

        /// <summary>Yaw glTF (maju = (sin, cos) di bidang x,z glTF) ke yaw Unity.</summary>
        public static Quaternion Yaw(float gltfYaw) => Quaternion.Euler(0, 180 - gltfYaw, 0);

        // Pintu: lajur digeser 6 cm dari marker supaya tubuh tidak menyerempet daun pintu yang terbuka.
        public static readonly Vector3 DoorOutside = G(2.6f, 0, 1.135f);
        public static readonly Vector3 DoorInside = G(1.8f, 0, 1.135f);

        // Kursi pemain di depan meja, kiri-kanan, menghadap Coach (seperti layout placeholder). Koordinat Unity.
        // Kedua kursi = PlayerChair dari glb (dipindah) + salinannya untuk pemain kedua Double Scout.
        public static readonly Vector3 Seat0 = new Vector3(0.8f, 0, -0.45f);
        public static readonly Vector3 Seat1 = new Vector3(-0.8f, 0, -0.45f);
        // Lorong: dari pintu ke belakang kursi, lalu maju lewat celah tengah antara kedua kursi, geser ke kursi.
        public static readonly Vector3 DoorTurn = new Vector3(1.3f, 0, -1.35f);
        public static readonly Vector3 AisleBack = new Vector3(0, 0, -1.35f);
        public static readonly Vector3 Aisle = new Vector3(0, 0, -0.45f);
        /// <summary>Kamera Wide: jarak horizontal dari kursi Coach dan tinggi (placeholder: 6,25 m; kursi voxel lebih besar).</summary>
        public const float WideDistance = 7.6f;
        public const float WideHeight = 2.0f;
        /// <summary>Naikkan bila tata letak prefab berubah: prefab lama dibuat ulang otomatis.</summary>
        public const string LayoutMarker = "Layout_v5";
        /// <summary>Tengah Draft Board (arah hadap saat selebrasi).</summary>
        public static readonly Vector3 BoardCenter = G(1.0f, 0, -2.5f);
        public static readonly Vector3 CoatStandTo = G(-1.9f, 0, 2.15f);
        public static readonly Vector3 TrashBinTo = G(-1.9f, 0, 1.28f);
        /// <summary>Papan map (node Whiteboard) diturunkan 7 voxel supaya banner motto muat di bawah neon.</summary>
        public const float WhiteboardDrop = 0.35f;
        /// <summary>Rak trofi di bawahnya ikut turun, 1 voxel lebih jauh: di glb ujung piala sudah menyentuh tepi bawah papan.</summary>
        public const float TrophyShelfDrop = 0.40f;
        public const string BannerTexturePath = "Assets/Art/Room/banner_motto.png";
        public const float BannerAspect = 2262f / 763f;
        /// <summary>Jarak banner dari permukaan dinding (anti z-fighting) dan dari bawah neon.</summary>
        public const float BannerWallOffset = 0.01f;
        public const float BannerNeonGap = 0.02f;
        public const float PlayerSeatHeight = 0.57f;
        public const float CoachSeatHeight = 0.5f;

        public static readonly (Shot shot, string name, float fov)[] Shots =
        {
            (Shot.Wide, "Wide", 50), (Shot.Door, "Door", 55), (Shot.Coach, "Coach", 40), (Shot.Card, "Card", 50), (Shot.Wall, "Wall", 50),
        };

        /// <summary>Benda padat yang tidak boleh ditembus pemain (uji tembus memakai collider-nya).</summary>
        public static readonly string[] SolidNames =
        {
            "Walls", "Desk", "CoachChair", "PlayerChair", "PlayerChair2", "DraftBoard", "Whiteboard", "TrophyShelf", "Cabinet", "CoatStand", "Jacket",
            "TrashBin", "Plant", "VelvetRope", "Post",
        };

        static ScoutRoomSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool("CoachXuphir.ScoutRoomSetup.v5", false)) return;
            if (!File.Exists(ModelPath) || (File.Exists(PrefabPath) && IsCurrentLayout())) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool("CoachXuphir.ScoutRoomSetup.v5", true);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            {
                Debug.LogWarning($"[CoachXuphir] {ModelPath} belum terimpor sebagai model (glTFast). Jalankan Coach Xuphir → Ruangan → Buat Prefab ScoutRoom.");
                return;
            }
            Debug.Log(File.Exists(PrefabPath)
                ? "[CoachXuphir] Prefab ruangan masih layout lama: membuat ulang dari scout_room.glb …"
                : "[CoachXuphir] Prefab ruangan belum ada: membuat dari scout_room.glb …");
            BuildAll();
        }

        /// <summary>Prefab sudah layout terbaru (kursi kedua di depan meja). Prefab lama dibuat ulang otomatis.</summary>
        public static bool IsCurrentLayout()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            return go != null && Find(go.transform, LayoutMarker) != null;
        }

        [MenuItem("Coach Xuphir/Ruangan/Buat Prefab ScoutRoom (dari scout_room.glb)")]
        public static void BuildAll()
        {
            var prefab = BuildPrefab();
            if (prefab != null) RegisterInCatalog(prefab);
        }

        [MenuItem("Coach Xuphir/Ruangan/Pakai Ruangan Placeholder (kotak)")]
        public static void UsePlaceholder()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            if (catalog == null) return;
            catalog.room = null;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[CoachXuphir] PrefabCatalog.room dikosongkan: ruangan kotak placeholder dipakai lagi.");
        }

        /// <summary>Untuk -batchmode -executeMethod: prefab + katalog, keluar dengan kode 1 bila gagal.</summary>
        public static void BatchSetup()
        {
            try
            {
                AssetDatabase.Refresh();
                var prefab = BuildPrefab();
                if (prefab == null) { EditorApplication.Exit(1); return; }
                RegisterInCatalog(prefab);
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void RegisterInCatalog(GameObject prefab)
        {
            CoachModelSetup.EnsureFolder(Path.GetDirectoryName(CoachModelSetup.CatalogPath)?.Replace('\\', '/'));
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CoachModelSetup.CatalogPath);
            }
            catalog.room = prefab.GetComponent<RoomView>();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CoachXuphir] PrefabCatalog.room = {PrefabPath} (ruangan kotak placeholder tidak dipakai lagi).");
        }

        // --- glb: tekstur dan material -------------------------------------------------------------

        private sealed class Glb
        {
            public IDictionary<string, object> Json;
            public byte[] Bin;

            public static Glb Read(string path)
            {
                var b = File.ReadAllBytes(path);
                if (b.Length < 20 || BitConverter.ToUInt32(b, 0) != 0x46546C67) throw new InvalidDataException(path + " bukan file glb.");
                var g = new Glb();
                var offset = 12;
                while (offset + 8 <= b.Length)
                {
                    var len = (int)BitConverter.ToUInt32(b, offset);
                    var type = BitConverter.ToUInt32(b, offset + 4);
                    if (type == 0x4E4F534A) g.Json = Core.Json.Parse(Encoding.UTF8.GetString(b, offset + 8, len)).AsObj();
                    else if (type == 0x004E4942)
                    {
                        g.Bin = new byte[len];
                        Buffer.BlockCopy(b, offset + 8, g.Bin, 0, len);
                    }
                    offset += 8 + len;
                }
                if (g.Json == null) throw new InvalidDataException(path + ": chunk JSON tidak ada.");
                return g;
            }

            public byte[] View(int index)
            {
                var v = Json.Arr("bufferViews")[index].AsObj();
                var start = v.Int("byteOffset");
                var len = v.Int("byteLength");
                var o = new byte[len];
                Buffer.BlockCopy(Bin, start, o, 0, len);
                return o;
            }
        }

        private static Color Factor(IList<object> f, Color def)
        {
            if (f == null || f.Count < 3) return def;
            float At(int i) => Convert.ToSingle(f[i]);
            // Nilai faktor di file ini = hex/255 (sRGB) dari pembuat model: dipakai apa adanya.
            return new Color(At(0), At(1), At(2), f.Count > 3 ? At(3) : 1);
        }

        /// <summary>Ekstrak gambar PNG dari glb ke Generated/Textures (Point, tanpa kompresi). Nama gambar → tekstur.</summary>
        private static Dictionary<int, Texture2D> ExtractTextures(Glb glb)
        {
            CoachModelSetup.EnsureFolder(TexturesDir);
            var images = glb.Json.Arr("images");
            var byImage = new Dictionary<int, string>();
            for (var i = 0; i < images.Count; i++)
            {
                var img = images[i].AsObj();
                var name = img.Str("name", "Image" + i);
                var path = $"{TexturesDir}/{name}.png";
                var bytes = glb.View(img.Int("bufferView"));
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
                {
                    File.WriteAllBytes(path, bytes);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                }
                byImage[i] = path;
            }
            var textures = glb.Json.Arr("textures");
            var result = new Dictionary<int, Texture2D>();
            for (var t = 0; t < textures.Count; t++)
            {
                var src = textures[t].AsObj().Int("source", -1);
                if (byImage.TryGetValue(src, out var p)) result[t] = CoachModelSetup.LoadTexture(p);
            }
            return result;
        }

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        /// <summary>Material URP Lit per material glTF (nama sama). Emission dinyalakan di semua material supaya plakat/bingkai bisa menyala lewat MPB.</summary>
        private static Dictionary<string, Material> BuildMaterials(Glb glb, Dictionary<int, Texture2D> textures)
        {
            CoachModelSetup.EnsureFolder(MaterialsDir);
            var shader = CoachModelSetup.UrpShader();
            var result = new Dictionary<string, Material>();
            foreach (var m in glb.Json.Arr("materials").Select(o => o.AsObj()))
            {
                var name = m.Str("name");
                if (string.IsNullOrEmpty(name) || result.ContainsKey(name)) continue;
                var path = $"{MaterialsDir}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader) { name = name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else if (mat.shader != shader) mat.shader = shader;

                var pbr = m.Obj("pbrMetallicRoughness");
                var color = Factor(pbr?.Arr("baseColorFactor"), Color.white);
                Texture2D baseMap = null;
                var bct = pbr?.Obj("baseColorTexture");
                if (bct != null) textures.TryGetValue(bct.Int("index", -1), out baseMap);
                mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                mat.SetTexture("_BaseMap", baseMap);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap);
                var rough = pbr != null ? (float)pbr.Num("roughnessFactor", 1) : 1f;
                mat.SetFloat("_Smoothness", Mathf.Clamp01((1 - rough) * 0.5f));
                mat.SetFloat("_Metallic", pbr != null ? (float)pbr.Num("metallicFactor", 0) : 0f);
                if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
                if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);

                var emissive = Factor(m.Arr("emissiveFactor"), Color.black);
                Texture2D emissionMap = null;
                var et = m.Obj("emissiveTexture");
                if (et != null) textures.TryGetValue(et.Int("index", -1), out emissionMap);
                if (emissionMap == null && baseMap != null && emissive.maxColorComponent > 0) emissionMap = baseMap;
                emissive.a = 1;
                // Lampu/neon sedikit di atas 1 supaya Bloom ringan menangkapnya.
                mat.SetColor(EmissionId, emissive.maxColorComponent > 0 ? emissive * 1.3f : Color.black);
                mat.SetTexture("_EmissionMap", emissionMap);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(mat);
                result[name] = mat;
            }
            return result;
        }

        private static Material EnsureSimpleMaterial(string name, Color color, bool unlit)
        {
            CoachModelSetup.EnsureFolder(MaterialsDir);
            var path = $"{MaterialsDir}/{name}.mat";
            var shader = unlit ? Shader.Find("Universal Render Pipeline/Unlit") ?? CoachModelSetup.UrpShader() : CoachModelSetup.UrpShader();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static string CleanName(string n)
        {
            if (string.IsNullOrEmpty(n)) return n;
            var i = n.IndexOf(" (Instance)", StringComparison.Ordinal);
            return i >= 0 ? n.Substring(0, i) : n;
        }

        // --- Prefab --------------------------------------------------------------------------------

        public static GameObject BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[CoachXuphir] {ModelPath} tidak bisa dimuat sebagai model. Pastikan paket com.unity.cloud.gltfast terpasang.");
                return null;
            }
            CoachModelSetup.EnsureFolder(GeneratedDir);
            var glb = Glb.Read(ModelPath);
            var textures = ExtractTextures(glb);
            var materials = BuildMaterials(glb, textures);
            AssetDatabase.SaveAssets();

            var root = new GameObject("ScoutRoom");
            try
            {
                var modelRoot = new GameObject("Model").transform;
                modelRoot.SetParent(root.transform, false);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.transform.SetParent(modelRoot, false);
                if (!OrientModel(modelRoot, inst.transform)) return null;

                var remapped = 0;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (var i = 0; i < mats.Length; i++)
                        if (mats[i] != null && materials.TryGetValue(CleanName(mats[i].name), out var m)) { mats[i] = m; remapped++; }
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.On;
                }

                var room = root.AddComponent<RoomView>();
                MoveProps(inst.transform);
                BuildAnchors(root.transform, room);
                BuildDoor(inst.transform, room);
                BuildCorridor(root.transform, inst.transform);
                BuildLights(root.transform, inst.transform, room);
                BuildVolume(root.transform);
                BuildFx(root.transform, inst.transform, room);
                BuildDraftBoard(inst.transform, room);
                BuildBanner(root.transform, inst.transform, room);
                BuildWall(root.transform, inst.transform, room, materials);
                BuildShots(root.transform, inst.transform, room);
                BuildColliders(inst.transform, room);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[CoachXuphir] Prefab ruangan dibuat: {PrefabPath} ({materials.Count} material URP, {remapped} slot material, " +
                          $"{textures.Count} tekstur Point, pintu {room.doorOpenAngle:0}°).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        public static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var f = Find(c, name);
                if (f != null) return f;
            }
            return null;
        }

        private static Transform Need(Transform root, string name)
        {
            var t = Find(root, name);
            if (t == null) throw new InvalidDataException($"scout_room.glb: node '{name}' tidak ditemukan.");
            return t;
        }

        /// <summary>Pilih orientasi Model sehingga marker jatuh di (x, y, -z) glTF. Cek dua marker yang tidak segaris.</summary>
        private static bool OrientModel(Transform modelRoot, Transform inst)
        {
            var outside = Need(inst, "Marker_DoorOutside");
            var wide = Need(inst, "Camera_Wide_Pos");
            var wantA = G(2.6f, 0, 1.2f);
            var wantB = G(0, 2.1f, 7.5f);
            foreach (var yaw in new[] { 180f, 0f })
            foreach (var sx in new[] { 1f, -1f })
            {
                modelRoot.localRotation = Quaternion.Euler(0, yaw, 0);
                modelRoot.localScale = new Vector3(sx, 1, 1);
                if (Vector3.Distance(outside.position, wantA) < 0.05f && Vector3.Distance(wide.position, wantB) < 0.05f)
                {
                    if (sx < 0) Debug.LogWarning("[CoachXuphir] Ruangan perlu skala X -1 (importer tidak membalik X).");
                    return true;
                }
            }
            Debug.LogError($"[CoachXuphir] Orientasi scout_room.glb tidak dikenali (DoorOutside di {outside.position}, Camera_Wide_Pos di {wide.position}).");
            return false;
        }

        /// <summary>Gantungan jas dan tempat sampah digeser keluar lajur pemain; kursi pemain dipindah ke depan meja.</summary>
        private static void MoveProps(Transform inst)
        {
            // Papan map turun (override di prefab; scout_room.glb tidak diubah). Rak trofi + piala di bawahnya ikut turun.
            Need(inst, "Whiteboard").position += Vector3.down * WhiteboardDrop;
            Need(inst, "TrophyShelf").position += Vector3.down * TrophyShelfDrop;

            var coat = Need(inst, "CoatStand");
            coat.position = CoatStandTo;
            coat.rotation = Quaternion.Euler(0, 180, 0) * coat.rotation;
            var bin = Need(inst, "TrashBin");
            bin.position = TrashBinTo;

            // Kursi pemain ke depan meja menghadap Coach (kiri-kanan), salinannya untuk pemain kedua.
            var coach = Need(inst, "Marker_CoachSeat").position;
            var chair = Need(inst, "PlayerChair");
            var marker = Need(chair, "Marker_PlayerSeat");
            var chair2 = Object.Instantiate(chair.gameObject, chair.parent).transform;
            chair2.name = "PlayerChair2";
            Need(chair2, "Marker_PlayerSeat").name = "Marker_PlayerSeat2";
            PlaceChair(chair, marker, Seat0, coach);
            PlaceChair(chair2, Need(chair2, "Marker_PlayerSeat2"), Seat1, coach);

            // Shot Wide lebih dekat: 7,6 m dari Coach, FOV 50 (marker glb: 9 m, FOV 70). Lebar terlihat ±4 m di meja.
            Need(inst, "Camera_Wide_Pos").position = new Vector3(coach.x, WideHeight, coach.z - WideDistance);
            Need(inst, "Camera_Wide_Target").position = new Vector3(coach.x, 1.35f, coach.z - 0.85f);

            // Kartu dan kamera Card ke tengah (lorong antara kedua kursi): di x marker asli (0,6 m) terhalang kursi kanan.
            foreach (var n in new[] { "Marker_CardReveal", "Camera_Card_Pos", "Camera_Card_Target" })
            {
                var t = Need(inst, n);
                t.position = new Vector3(coach.x, t.position.y, t.position.z);
            }
        }

        private static Transform Anchor(Transform parent, string name, Vector3 pos, Quaternion? rot = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
            return t;
        }

        private static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0, p.z);

        private static Quaternion LookFlat(Vector3 d)
        {
            d.y = 0;
            return d.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(d) : Quaternion.identity;
        }

        private static Quaternion Facing(Transform t) => LookFlat(t.forward);

        /// <summary>Putar (yaw) dan geser kursi sehingga markernya tepat di <paramref name="seat"/> menghadap <paramref name="look"/>.</summary>
        private static void PlaceChair(Transform chair, Transform marker, Vector3 seat, Vector3 look)
        {
            var f = marker.forward;
            f.y = 0;
            var want = look - seat;
            want.y = 0;
            chair.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(f, want, Vector3.up), Vector3.up) * chair.rotation;
            var off = marker.position - chair.position;
            chair.position = new Vector3(seat.x - off.x, chair.position.y, seat.z - off.z);
        }

        private static void BuildAnchors(Transform root, RoomView room)
        {
            var a = new GameObject("Anchors").transform;
            a.SetParent(root, false);
            var inst = root.Find("Model");

            Anchor(a, LayoutMarker, Vector3.zero);
            room.outsidePoint = Anchor(a, "DoorOutside", DoorOutside);
            room.insidePoint = Anchor(a, "DoorInside", DoorInside);
            var turn = Anchor(a, "Route_DoorTurn", DoorTurn);
            var back = Anchor(a, "Route_AisleBack", AisleBack);
            var aisle = Anchor(a, "Route_Aisle", Aisle);
            room.routes = new[]
            {
                new RoomView.Route { points = new[] { room.insidePoint, turn, back, aisle } },
                new RoomView.Route { points = new[] { room.insidePoint, turn, back, aisle } },
            };
            // Titik duduk = Marker_PlayerSeat (ikut kursinya yang sudah dipindah di MoveProps).
            var m0 = Need(inst, "Marker_PlayerSeat");
            var m1 = Need(inst, "Marker_PlayerSeat2");
            room.seats = new[]
            {
                Anchor(a, "Seat0_PlayerSeat", Flat(m0.position), Facing(m0)),
                Anchor(a, "Seat1_DoubleScout", Flat(m1.position), Facing(m1)),
            };
            room.standingSeats = new[] { false, false };
            room.approachPoints = new[] { aisle, aisle };
            room.playerSeatHeight = PlayerSeatHeight;
            room.coachSeatHeight = CoachSeatHeight;
            // Selebrasi: berdiri di depan kursi menghadap Draft Board (lorong ke Marker_DraftBoardStand terlalu sempit).
            room.boardSideSpots = new[]
            {
                Anchor(a, "Celebrate0", Flat(m0.position), LookFlat(BoardCenter - m0.position)),
                Anchor(a, "Celebrate1", Flat(m1.position), LookFlat(BoardCenter - m1.position)),
            };
            room.boardApproachPoints = new Transform[0];
            room.exitApproachPoints = new Transform[0];
            room.standSpots = new Transform[0];

            // Coach: marker kursi; prefab Coach menggeser modelnya 0,30 m ke belakang (z lokal), jadi titiknya 0,30 m di depan kursi.
            var seat = Find(inst, "Marker_CoachSeat");
            var seatPos = seat != null ? seat.position : G(0, 0.5f, -1.45f);
            room.coachSpot = Anchor(a, "CoachSpot", new Vector3(seatPos.x, 0, seatPos.z + CoachModelSetup.ModelOffset.z), Quaternion.Euler(0, 180, 0));

            // Kartu di Marker_CardReveal, menghadap kamera Card (sumbu +Z kartu menjauhi penonton).
            var card = Find(inst, "Marker_CardReveal");
            var cardPos = card != null ? card.position : G(0.6f, 1.7f, -0.1f);
            var cardCam = Find(inst, "Camera_Card_Pos");
            var away = cardCam != null ? cardPos - cardCam.position : Vector3.forward;
            away.y = 0;
            var cardRot = Quaternion.LookRotation(away.sqrMagnitude > 1e-4f ? away : Vector3.forward);
            room.cardAnchor = Anchor(a, "CardReveal", cardPos, cardRot);
            room.cardSplitAnchors = new[]
            {
                Anchor(a, "CardSplit0", cardPos + cardRot * new Vector3(0.34f, 0, 0), cardRot),
                Anchor(a, "CardSplit1", cardPos + cardRot * new Vector3(-0.34f, 0, 0), cardRot),
            };
            // Kartu hasil draft: di atas meja sisi kiri, tidak menutupi Coach di shot Wide.
            room.cardResultAnchor = Anchor(a, "CardResult", G(-0.75f, 1.65f, 0f), Quaternion.Euler(0, -12, 0));
        }

        private static void BuildDoor(Transform inst, RoomView room)
        {
            var leaf = Need(inst, "DoorLeaf");
            room.doorPivot = leaf;
            var r = leaf.GetComponentInChildren<Renderer>();
            var closed = leaf.localRotation;
            float CenterX(float angle)
            {
                leaf.localRotation = closed * Quaternion.Euler(0, angle, 0);
                return r != null ? r.bounds.center.x : 0;
            }
            // Ujung bebas daun pintu harus berayun ke dalam ruangan (ke arah x kecil), bukan menembus dinding lorong.
            var plus = CenterX(80);
            var minus = CenterX(-80);
            leaf.localRotation = closed;
            room.doorOpenAngle = plus < minus ? 80 : -80;
        }

        // --- Lorong di luar pintu ----------------------------------------------------------------------

        /// <summary>Lorong di luar pintu (koordinat glTF meter): dinding ruangan sisi luar x 2,4, lorong 2 m ke x 4,4.</summary>
        public const float CorridorNear = 2.4f, CorridorFar = 4.4f, CorridorMinZ = -2.2f, CorridorMaxZ = 4.6f, CorridorHeight = 2.6f;
        public static readonly Vector3 CorridorLamp = G(3.4f, CorridorHeight - 0.05f, 1.135f);

        /// <summary>
        /// glb menaruh blok "Hallway" padat (30 cm, oranye menyala) tepat di balik kusen, dan Marker_DoorOutside ada di
        /// dalamnya, sehingga pemain terlihat keluar dari tembok. Blok itu dibuang dari mesh Door, lalu dibangun lorong
        /// sungguhan: lantai, dua dinding, dinding seberang, plafon, plint, lampu, poster, dan tanaman.
        /// </summary>
        private static void BuildCorridor(Transform root, Transform inst)
        {
            RemoveSubmeshes(Need(inst, "Door"), "Hallway");

            var c = new GameObject("Corridor").transform;
            c.SetParent(root, false);
            var wall = EnsureSimpleMaterial("CorridorWall", new Color(0.80f, 0.73f, 0.62f), false);
            var floor = EnsureSimpleMaterial("CorridorFloor", new Color(0.56f, 0.36f, 0.21f), false);
            var ceil = EnsureSimpleMaterial("CorridorCeiling", new Color(0.86f, 0.84f, 0.80f), false);
            var trim = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Baseboard.mat") ?? floor;
            var paper = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Paper.mat") ?? ceil;
            var frame = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/DoorFrame.mat") ?? trim;
            var poster = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Board.mat") ?? trim;
            var bulb = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Bulb.mat") ?? paper;

            const float t = 0.1f;
            float x0 = CorridorNear, x1 = CorridorFar, z0 = CorridorMinZ, z1 = CorridorMaxZ, h = CorridorHeight;
            float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, w = x1 - x0, len = z1 - z0;
            Box(c, "CorridorFloor", floor, cx, -t / 2, cz, w + 2 * t, t, len + 2 * t);
            Box(c, "CorridorCeiling", ceil, cx, h + t / 2, cz, w + 2 * t, t, len + 2 * t);
            Box(c, "CorridorWallFar", wall, x1 + t / 2, h / 2, cz, t, h, len);
            Box(c, "CorridorWallEndA", wall, cx, h / 2, z0 - t / 2, w, h, t);
            Box(c, "CorridorWallEndB", wall, cx, h / 2, z1 + t / 2, w, h, t);
            // Sisi dekat: dinding ruangan sudah berlubang pintu; panel tipis di luar menutup sisa dinding di atas dan
            // samping kusen (z 0,6–1,8, tinggi 2,3) supaya lorong tidak melihat bagian luar dinding ruangan yang gelap.
            const float dz0 = 0.6f, dz1 = 1.8f, dh = 2.3f;
            Box(c, "CorridorWallNearA", wall, x0 + t / 2, h / 2, (z0 + dz0) / 2, t, h, dz0 - z0);
            Box(c, "CorridorWallNearB", wall, x0 + t / 2, h / 2, (dz1 + z1) / 2, t, h, z1 - dz1);
            Box(c, "CorridorWallNearTop", wall, x0 + t / 2, (dh + h) / 2, (dz0 + dz1) / 2, t, h - dh, dz1 - dz0);
            Box(c, "CorridorBaseboardFar", trim, x1 - 0.02f, 0.06f, cz, 0.04f, 0.12f, len);
            Box(c, "CorridorBaseboardNearA", trim, x0 + t + 0.02f, 0.06f, (z0 + dz0) / 2, 0.04f, 0.12f, dz0 - z0);
            Box(c, "CorridorBaseboardNearB", trim, x0 + t + 0.02f, 0.06f, (dz1 + z1) / 2, 0.04f, 0.12f, z1 - dz1);
            // Lampu plafon dan poster di dinding seberang, terlihat lewat pintu dari shot Door.
            Box(c, "CorridorLampBase", frame, CorridorLamp.x, h - 0.02f, -CorridorLamp.z, 0.4f, 0.04f, 0.4f);
            Box(c, "CorridorLamp", bulb, CorridorLamp.x, h - 0.06f, -CorridorLamp.z, 0.3f, 0.05f, 0.3f).shadowCastingMode = ShadowCastingMode.Off;
            Box(c, "CorridorPosterFrame", frame, x1 - 0.03f, 1.45f, 1.2f, 0.04f, 0.8f, 0.62f);
            Box(c, "CorridorPoster", poster, x1 - 0.055f, 1.45f, 1.2f, 0.02f, 0.7f, 0.52f);
            Box(c, "CorridorPosterStripe", paper, x1 - 0.07f, 1.6f, 1.2f, 0.01f, 0.08f, 0.4f);
            var plant = Find(inst, "Plant");
            if (plant != null)
            {
                // Salin di bawah induk aslinya dulu supaya skala voxel (0,05) ikut, baru pindah ke Corridor.
                var copy = Object.Instantiate(plant.gameObject, plant.parent).transform;
                copy.SetParent(c, true);
                copy.name = "CorridorPlant";
                copy.position = G(x1 - 0.3f, 0, 2.3f);
                foreach (var col in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            }
        }

        private static Renderer Box(Transform parent, string name, Material mat, float x, float y, float z, float sx, float sy, float sz)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = G(x, y, z);
            go.transform.localScale = new Vector3(sx, sy, sz);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            return r;
        }

        /// <summary>Kosongkan submesh bermaterial <paramref name="material"/> (mesh disalin ke Generated/Meshes).</summary>
        private static void RemoveSubmeshes(Transform node, string material)
        {
            foreach (var r in node.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform != node && r.transform.parent != node) continue; // bukan DoorLeaf dsb.
                var mats = r.sharedMaterials;
                var idx = Enumerable.Range(0, mats.Length).Where(i => mats[i] != null && CleanName(mats[i].name) == material).ToList();
                if (idx.Count == 0) continue;
                if (idx.Count == mats.Length) { r.gameObject.SetActive(false); continue; }
                var mf = r.GetComponent<MeshFilter>();
                var dir = GeneratedDir + "/Meshes";
                CoachModelSetup.EnsureFolder(dir);
                var path = $"{dir}/{node.name}_{r.name}.asset";
                var mesh = Object.Instantiate(mf.sharedMesh);
                mesh.name = $"{node.name} (tanpa {material})";
                foreach (var i in idx) mesh.SetTriangles(Array.Empty<int>(), i);
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                mf.sharedMesh = mesh;
            }
        }

        private static Light AddLight(Transform parent, string name, LightType type, Vector3 pos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        private static void BuildLights(Transform root, Transform inst, RoomView room)
        {
            var lights = new GameObject("Lights").transform;
            lights.SetParent(root, false);
            var desk = Find(inst, "Light_Desk");
            var deskLight = AddLight(lights, "Light_Desk (Point hangat)", LightType.Point, desk != null ? desk.position : G(-0.55f, 1.3f, -0.7f),
                new Color(1f, 0.74f, 0.45f), 2.2f, 3.2f);
            deskLight.shadows = LightShadows.Soft;
            // Lampu lorong di bawah lampu plafon lorong (bukan di marker glb, yang ada di dalam blok Hallway lama).
            room.hallwayLight = AddLight(lights, "Light_Hallway", LightType.Point, CorridorLamp + Vector3.down * 0.15f,
                new Color(1f, 0.85f, 0.65f), 0.6f, 3.4f);
            room.hallwayClosedIntensity = 0.5f;
            room.hallwayOpenIntensity = 2.4f;
            var ceil = Find(inst, "Light_Ceiling");
            AddLight(lights, "Light_Ceiling", LightType.Point, ceil != null ? ceil.position : G(0, 3, 0), new Color(0.55f, 0.62f, 1f), 0.9f, 7f);

            // Spot Light di tiap lampu sorot Wall of Legend, diarahkan ke kolom bingkai di bawahnya.
            for (var i = 1; i <= 4; i++)
            {
                var spot = Find(inst, $"Spotlight_{i:00}");
                if (spot == null) continue;
                var sr = spot.GetComponentInChildren<Renderer>();
                var from = sr != null ? sr.bounds.center : spot.position;
                var column = new List<Vector3>();
                for (var row = 0; row < 3; row++)
                {
                    var f = Find(inst, $"Frame_{row * 4 + i:00}");
                    if (f != null) column.Add(Bounds(f).center);
                }
                var aim = column.Count > 0 ? column.Aggregate(Vector3.zero, (s, v) => s + v) / column.Count : from + Vector3.down;
                var l = AddLight(spot, "SpotLight", LightType.Spot, from + (aim - from).normalized * 0.08f, new Color(1f, 0.9f, 0.7f), 3.2f, 4f);
                l.transform.rotation = Quaternion.LookRotation(aim - from);
                l.spotAngle = 62;
                l.innerSpotAngle = 30;
            }
        }

        private static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static void BuildVolume(Transform root)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            if (!profile.TryGet<Bloom>(out var bloom))
            {
                bloom = profile.Add<Bloom>(true);
                bloom.name = "Bloom";
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }
            bloom.active = true;
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false);
            EditorUtility.SetDirty(bloom);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PostProcess (Bloom)");
            go.transform.SetParent(root, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 10;
            v.sharedProfile = profile;
        }

        private static void BuildFx(Transform root, Transform inst, RoomView room)
        {
            var fx = root.gameObject.AddComponent<ScoutRoomFx>();
            room.fx = fx;
            fx.neon = new[] { "Neon_Back", "Neon_Left", "Neon_Right" }
                .Select(n => Find(inst, n)?.GetComponent<Renderer>()).Where(r => r != null).ToArray();
            fx.neonNormal = new Color[0];

            var siren = Need(inst, "Siren_CoachNgamuk");
            fx.siren = siren.gameObject;
            fx.sirenLamp = siren.GetComponent<Renderer>();
            fx.sirenMaterialIndex = -1;
            if (fx.sirenLamp != null)
            {
                var mats = fx.sirenLamp.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name == "SirenRed") fx.sirenMaterialIndex = i;
            }
            var sb = Bounds(siren);
            fx.sirenLight = AddLight(siren, "SirenLight", LightType.Point, sb.center + Vector3.back * 0.3f, new Color(1f, 0.15f, 0.1f), 3f, 5f);

            var disco = Need(inst, "DiscoBall_HappyHour");
            fx.discoBall = disco.gameObject;
            var db = Bounds(disco);
            fx.discoLight = AddLight(disco, "DiscoLight", LightType.Point, db.center + Vector3.down * 0.3f, new Color(1f, 0.8f, 0.35f), 1.2f, 5f);
            // Confetti dibuat saat runtime (ScoutRoomFx.CreateConfetti) di sekitar disco ball.
            fx.confetti = null;
            siren.gameObject.SetActive(false);
            disco.gameObject.SetActive(false);
        }

        private static void BuildDraftBoard(Transform inst, RoomView room)
        {
            var boardNode = Need(inst, "DraftBoard");
            var board = boardNode.gameObject.AddComponent<DraftBoardView>();
            room.draftBoard = board;
            var logoMat = EnsureSimpleMaterial("PlaqueLogo", Color.white, true);
            var list = new List<DraftBoardView.Plaque>();
            for (var i = 1; i <= 9; i++)
            {
                var p = Find(boardNode, $"Plaque_{i:00}");
                if (p == null) continue;
                var body = p.GetComponent<Renderer>();
                var bulb = Find(p, "Bulb")?.GetComponent<Renderer>();
                var anchor = Find(p, "LogoAnchor");
                var pb = body != null ? body.bounds : new Bounds(p.position, Vector3.one * 0.4f);
                var size = Mathf.Min(pb.size.x, pb.size.y) * 0.55f;
                // Quad logo menempel di muka plakat (menghadap -Z = ke kamera), awalnya tersembunyi.
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Logo";
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.transform.SetParent(anchor != null ? anchor : p, false);
                var at = anchor != null ? anchor.position : pb.center;
                quad.transform.SetPositionAndRotation(new Vector3(at.x, at.y, pb.min.z - 0.004f), Quaternion.identity);
                quad.transform.localScale = Vector3.one;
                quad.transform.localScale = new Vector3(size / quad.transform.lossyScale.x, size / quad.transform.lossyScale.y, 1);
                var qr = quad.GetComponent<Renderer>();
                qr.sharedMaterial = logoMat;
                qr.shadowCastingMode = ShadowCastingMode.Off;
                quad.SetActive(false);
                list.Add(new DraftBoardView.Plaque { root = p, body = body, bulb = bulb, logoAnchor = anchor, logo = qr });
            }
            board.plaques = list.ToArray();
            board.slotsRoot = boardNode;
        }

        private static void BuildWall(Transform root, Transform inst, RoomView room, Dictionary<string, Material> materials)
        {
            var wallNode = Need(inst, "WallOfLegend");
            var wall = wallNode.gameObject.AddComponent<WallOfLegendView>();
            room.wallOfLegend = wall;
            var pictureMat = EnsureSimpleMaterial("LegendPicture", Color.white, false);
            var pictures = new List<Renderer>();
            var borders = new List<Renderer>();
            var samples = new List<Renderer>();
            var center = Vector3.zero;
            for (var i = 1; i <= 12; i++)
            {
                var f = Find(wallNode, $"Frame_{i:00}");
                if (f == null) continue;
                // glTFast memecah primitif bertekstur (Portrait01/02) jadi anak "Picture_mesh_1": ambil semua renderer Picture.
                var pic = Find(f, "Picture");
                borders.Add(f.GetComponent<Renderer>());
                var pb = pic != null ? Bounds(pic) : Bounds(f);
                center += pb.center;
                if (pic != null)
                    foreach (var r in pic.GetComponentsInChildren<Renderer>())
                        if (r.sharedMaterials.Any(m => m != null && m.name.StartsWith("Portrait", StringComparison.Ordinal))) samples.Add(r);
                // Quad kartu di depan Picture, menghadap ke tengah ruangan (+X).
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "LegendCard";
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.transform.SetParent(f, false);
                quad.transform.SetPositionAndRotation(new Vector3(pb.max.x + 0.004f, pb.center.y, pb.center.z), Quaternion.LookRotation(Vector3.left));
                quad.transform.localScale = Vector3.one;
                var ls = quad.transform.lossyScale;
                quad.transform.localScale = new Vector3(pb.size.z * 0.98f / ls.x, pb.size.y * 0.98f / ls.y, 1);
                var qr = quad.GetComponent<Renderer>();
                qr.sharedMaterial = pictureMat;
                qr.shadowCastingMode = ShadowCastingMode.Off;
                pictures.Add(qr);
            }
            wall.pictures = pictures.ToArray();
            wall.borders = borders.ToArray();
            wall.samplePhotos = samples.ToArray();
            wall.emptyPictureMaterial = materials.TryGetValue("PictureEmpty", out var empty) ? empty : null;
            wall.hideEmptyPictures = true;
            wall.renderSize = new Vector2Int(300, 440);
            // Akar bingkai: di tengah dinding, maju (+Z lokal) menembus dinding supaya kamera cadangan berdiri di depannya.
            var fr = Anchor(root.Find("Anchors"), "WallOfLegendFocus", pictures.Count > 0 ? center / pictures.Count : wallNode.position, Quaternion.LookRotation(Vector3.left));
            wall.framesRoot = fr;
        }

        private static void BuildShots(Transform root, Transform inst, RoomView room)
        {
            var rigs = new List<ShotRig>();
            var cams = new GameObject("Cameras").transform;
            cams.SetParent(root, false);
            foreach (var (shot, name, fov) in Shots)
            {
                var pos = Need(inst, $"Camera_{name}_Pos");
                var target = Need(inst, $"Camera_{name}_Target");
                var rot = Quaternion.LookRotation(target.position - pos.position);
                var pose = Anchor(cams, "Shot" + name, pos.position, rot);
                var rig = new ShotRig { shot = shot, position = pos, target = target, fov = fov };
#if COACH_CINEMACHINE
                var go = new GameObject("CM_" + name);
                go.transform.SetParent(cams, false);
                go.transform.SetPositionAndRotation(pos.position, rot);
                var vc = go.AddComponent<CinemachineCamera>();
                go.AddComponent<CinemachineHardLookAt>();
                vc.LookAt = target;
                vc.Priority = 0;
                var lens = vc.Lens;
                lens.FieldOfView = fov;
                lens.NearClipPlane = 0.05f;
                lens.FarClipPlane = 60;
                vc.Lens = lens;
                rig.virtualCamera = vc;
#endif
                rigs.Add(rig);
                switch (shot)
                {
                    case Shot.Wide: room.shotWide = pose; break;
                    case Shot.Door: room.shotDoor = pose; break;
                    case Shot.Coach: room.shotCoach = pose; break;
                    case Shot.Wall: room.shotWall = pose; break;
                }
            }
            room.shotRigs = rigs.ToArray();
        }

        /// <summary>MeshCollider statis di benda padat (untuk uji tembus; tidak dipakai gameplay).</summary>
        /// <summary>
        /// Banner motto (banner_motto.png, rantai ±16% atas) di atas papan map: Quad selebar papan, rasio 2262:763,
        /// 0,01 m di depan dinding belakang, ujung atas rantai tergantung 2 cm di bawah garis neon ungu.
        /// Poros di titik gantung atas (ayunan Z ±0,5°). Material URP Unlit + Alpha Clipping 0,5 (opaque, bukan Transparent).
        /// </summary>
        private static void BuildBanner(Transform root, Transform inst, RoomView room)
        {
            if (AssetDatabase.IsValidFolder(RoomArtImportRules.Folder.TrimEnd('/'))) RoomArtImportRules.ReimportAll();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(BannerTexturePath);
            if (tex == null)
            {
                Debug.LogWarning($"[CoachXuphir] {BannerTexturePath} tidak ada: Banner_Motto dilewati.");
                return;
            }
            var board = Bounds(Need(inst, "Whiteboard"));
            var neon = Bounds(Need(inst, "Neon_Back"));
            var width = board.size.x;
            var height = width / BannerAspect;
            var top = neon.min.y - BannerNeonGap;
            // Permukaan dinding belakang = sisi belakang papan (menempel dinding), banner sedikit di depannya.
            var wallZ = board.max.z;
            var pivot = new GameObject("Banner_Motto").transform;
            pivot.SetParent(root, false);
            pivot.position = new Vector3(board.center.x, top, wallZ - BannerWallOffset);
            pivot.rotation = Quaternion.identity;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Quad";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(pivot, false);
            quad.transform.localPosition = new Vector3(0, -height / 2f, 0);
            quad.transform.localScale = new Vector3(width, height, 1);
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = BannerMaterial(tex);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            room.banner = pivot.gameObject.AddComponent<BannerSway>();
            if (top - height < board.max.y)
                Debug.LogWarning($"[CoachXuphir] Banner_Motto ({top - height:0.00}–{top:0.00} m) menimpa papan map (atas {board.max.y:0.00} m).");
        }

        public const string BannerMaterialName = "BannerMotto";

        private static Material BannerMaterial(Texture2D tex)
        {
            CoachModelSetup.EnsureFolder(MaterialsDir);
            var path = $"{MaterialsDir}/{BannerMaterialName}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = BannerMaterialName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            // Opaque + Alpha Clipping: tidak ada urutan render transparan.
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_SrcBlend", 1f);
            mat.SetFloat("_DstBlend", 0f);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Cull", 2f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BuildColliders(Transform inst, RoomView room)
        {
            var list = new List<Collider>();
            void Visit(Transform t)
            {
                var solid = SolidNames.Contains(t.name) || t.name.StartsWith("Post_", StringComparison.Ordinal)
                            || SolidNames.Any(n => t.name.StartsWith(n + "_mesh_", StringComparison.Ordinal));
                if (solid && t.GetComponent<MeshFilter>() != null)
                {
                    var mc = t.GetComponent<MeshCollider>();
                    if (mc == null) mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = t.GetComponent<MeshFilter>().sharedMesh;
                    list.Add(mc);
                }
                foreach (Transform c in t) Visit(c);
            }
            Visit(inst);
            room.solids = list.ToArray();
        }
    }
}
