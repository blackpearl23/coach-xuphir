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

        // Titik jalur yang sudah dicek bebas tabrakan (kotak tubuh 0,50/0,84/0,56 m) terhadap mesh ruangan.
        public static readonly Vector3 DoorOutside = G(2.6f, 0, 1.135f);
        public static readonly Vector3 DoorInside = G(1.8f, 0, 1.135f);
        public static readonly Vector3 WalkMid = G(1.68f, 0, 0.75f);
        public static readonly Vector3 SeatApproach = G(1.5f, 0, 0.55f);
        public static readonly Vector3 Seat0 = G(1.46f, 0, -0.04f);
        public const float Seat0Yaw = -75;
        public static readonly Vector3 Celebrate0 = G(1.5f, 0, 0.6f);
        public const float Celebrate0Yaw = 190;
        public static readonly Vector3 Front1 = G(1.0f, 0, 1.1f);
        public static readonly Vector3 Front2 = G(-0.6f, 0, 1.1f);
        public static readonly Vector3 Seat1 = G(-0.97f, 0, 0.57f);
        public const float Seat1Yaw = 150;
        public const float Seat1BoardYaw = 147;
        public static readonly Vector3 CoatStandTo = G(-1.9f, 0, 2.15f);
        public static readonly Vector3 TrashBinTo = G(-1.9f, 0, 1.28f);
        public const float PlayerSeatHeight = 0.57f;
        public const float CoachSeatHeight = 0.5f;

        public static readonly (Shot shot, string name, float fov)[] Shots =
        {
            (Shot.Wide, "Wide", 70), (Shot.Door, "Door", 55), (Shot.Coach, "Coach", 40), (Shot.Card, "Card", 50), (Shot.Wall, "Wall", 50),
        };

        /// <summary>Benda padat yang tidak boleh ditembus pemain (uji tembus memakai collider-nya).</summary>
        public static readonly string[] SolidNames =
        {
            "Walls", "Desk", "CoachChair", "PlayerChair", "DraftBoard", "Whiteboard", "TrophyShelf", "Cabinet", "CoatStand", "Jacket",
            "TrashBin", "Plant", "VelvetRope", "Post",
        };

        static ScoutRoomSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool("CoachXuphir.ScoutRoomSetup.v1", false)) return;
            if (File.Exists(PrefabPath) || !File.Exists(ModelPath)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool("CoachXuphir.ScoutRoomSetup.v1", true);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            {
                Debug.LogWarning($"[CoachXuphir] {ModelPath} belum terimpor sebagai model (glTFast). Jalankan Coach Xuphir → Ruangan → Buat Prefab ScoutRoom.");
                return;
            }
            Debug.Log("[CoachXuphir] Prefab ruangan belum ada: membuat dari scout_room.glb …");
            BuildAll();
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
                BuildLights(root.transform, inst.transform, room);
                BuildVolume(root.transform);
                BuildFx(root.transform, inst.transform, room);
                BuildDraftBoard(inst.transform, room);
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

        /// <summary>Gantungan jas dan tempat sampah digeser keluar lajur pemain (lorong pintu → kursi terlalu sempit).</summary>
        private static void MoveProps(Transform inst)
        {
            var coat = Need(inst, "CoatStand");
            coat.position = CoatStandTo;
            coat.rotation = Quaternion.Euler(0, 180, 0) * coat.rotation;
            var bin = Need(inst, "TrashBin");
            bin.position = TrashBinTo;
        }

        private static Transform Anchor(Transform parent, string name, Vector3 pos, Quaternion? rot = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
            return t;
        }

        private static void BuildAnchors(Transform root, RoomView room)
        {
            var a = new GameObject("Anchors").transform;
            a.SetParent(root, false);
            var inst = root.Find("Model");

            room.outsidePoint = Anchor(a, "DoorOutside", DoorOutside);
            room.insidePoint = Anchor(a, "DoorInside", DoorInside);
            var mid0 = Anchor(a, "Route0_WalkMid", WalkMid);
            var app0 = Anchor(a, "Route0_SeatApproach", SeatApproach);
            var mid1 = Anchor(a, "Route1_WalkMid", WalkMid);
            var f1 = Anchor(a, "Route1_Front1", Front1);
            var f2 = Anchor(a, "Route1_Front2", Front2);
            room.routes = new[]
            {
                new RoomView.Route { points = new[] { room.insidePoint, mid0, app0 } },
                new RoomView.Route { points = new[] { room.insidePoint, mid1, f1, f2 } },
            };
            room.seats = new[] { Anchor(a, "Seat0_PlayerSeat", Seat0, Yaw(Seat0Yaw)), Anchor(a, "Seat1_DoubleScout", Seat1, Yaw(Seat1Yaw)) };
            room.standingSeats = new[] { false, true };
            room.approachPoints = new[] { app0, f2 };
            room.playerSeatHeight = PlayerSeatHeight;
            room.coachSeatHeight = CoachSeatHeight;
            // Selebrasi: berdiri di depan kursi menghadap Draft Board (lorong ke Marker_DraftBoardStand terlalu sempit).
            room.boardSideSpots = new[]
            {
                Anchor(a, "Celebrate0", Celebrate0, Yaw(Celebrate0Yaw)),
                Anchor(a, "Celebrate1", Seat1, Yaw(Seat1BoardYaw)),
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
            var hall = Find(inst, "Light_Hallway");
            room.hallwayLight = AddLight(lights, "Light_Hallway", LightType.Point, hall != null ? hall.position : G(2.5f, 1.5f, 1.2f),
                new Color(1f, 0.77f, 0.47f), 0.6f, 3.2f);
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
