using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoachXuphir.Core;
using CoachXuphir.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>Ruang Scouting asli (scout_room.glb → ScoutRoom.prefab): material, marker, pintu, kamera, plakat, bingkai, jalur.</summary>
    public class ScoutRoomTests
    {
        private RoomView prefab;
        private RoomView room;

        [SetUp]
        public void SetUp()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(ScoutRoomSetup.PrefabPath);
            Assert.IsNotNull(go, $"{ScoutRoomSetup.PrefabPath} belum ada (menu Coach Xuphir → Ruangan → Buat Prefab ScoutRoom)");
            prefab = go.GetComponent<RoomView>();
            Assert.IsNotNull(prefab, "RoomView di prefab ruangan");
            room = ((GameObject)PrefabUtility.InstantiatePrefab(go)).GetComponent<RoomView>();
            room.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            if (room != null) Object.DestroyImmediate(room.gameObject);
        }

        private Transform Node(string name)
        {
            var t = ScoutRoomSetup.Find(room.transform, name);
            Assert.IsNotNull(t, "node " + name);
            return t;
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [Test]
        public void Prefab_terdaftar_di_katalog_menggantikan_placeholder()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            Assert.IsNotNull(catalog);
            Assert.AreSame(prefab, catalog.room, "PrefabCatalog.room harus ScoutRoom.prefab");
        }

        [Test]
        public void Material_URP_dan_tekstur_Point()
        {
            var n = 0;
            foreach (var r in room.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, $"material kosong di {r.name}");
                    StringAssert.StartsWith("Universal Render Pipeline/", m.shader.name, $"{r.name}: {m.name}");
                    n++;
                }
            }
            Assert.Greater(n, 100);
            var pngs = Directory.GetFiles(ScoutRoomSetup.TexturesDir, "*.png");
            Assert.AreEqual(4, pngs.Length, "WhiteboardTex, MonitorTex, Portrait01, Portrait02");
            foreach (var p in pngs)
            {
                var path = p.Replace('\\', '/');
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.IsNotNull(t, path);
                Assert.AreEqual(FilterMode.Point, t.filterMode, path);
                Assert.IsFalse(((TextureImporter)AssetImporter.GetAtPath(path)).mipmapEnabled, path);
            }
            var whiteboard = AssetDatabase.LoadAssetAtPath<Material>(ScoutRoomSetup.MaterialsDir + "/WhiteboardTex.mat");
            Assert.IsNotNull(whiteboard.GetTexture("_BaseMap"), "WhiteboardTex memakai tekstur glb");
        }

        private static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        [Test]
        public void Papan_map_dan_rak_trofi_turun_tanpa_saling_tembus()
        {
            var board = BoundsOf(Node("Whiteboard"));
            // glb: papan 1,61–2,65 m; turun 0,35 m.
            Assert.AreEqual(1.61f - ScoutRoomSetup.WhiteboardDrop, board.min.y, 0.02f, "tepi bawah papan");
            Assert.AreEqual(2.65f - ScoutRoomSetup.WhiteboardDrop, board.max.y, 0.02f, "tepi atas papan");
            var shelfNode = Node("TrophyShelf");
            var own = shelfNode.GetComponent<Renderer>();
            var shelf = own != null ? own.bounds : BoundsOf(shelfNode);
            var trophy = BoundsOf(Node("Trophy"));
            Assert.AreEqual(1.40f - ScoutRoomSetup.TrophyShelfDrop, shelf.max.y, 0.06f, "rak trofi ikut turun");
            Assert.Less(trophy.max.y, board.min.y - 0.01f, "ujung piala di bawah papan");
            Assert.Greater(shelf.min.y, 0.5f, "rak tetap di dinding, jauh di atas lantai");
            // Tidak ada benda padat lain (meja, kursi, kabinet, DraftBoard) yang beririsan dengan papan, rak, atau piala.
            foreach (var name in new[] { "Desk", "CoachChair", "PlayerChair", "PlayerChair2", "DraftBoard", "Cabinet" })
            {
                var other = BoundsOf(Node(name));
                foreach (var (label, b) in new[] { ("papan", board), ("rak", shelf), ("piala", trophy) })
                    Assert.IsFalse(b.Intersects(other), $"{label} menembus {name}");
            }
        }

        [Test]
        public void DraftBoard_tidak_berubah()
        {
            // Transform DraftBoard sama persis dengan node di scout_room.glb.
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ScoutRoomSetup.ModelPath);
            var src = ScoutRoomSetup.Find(model.transform, "DraftBoard");
            var db = Node("DraftBoard");
            Assert.AreEqual(src.localPosition, db.localPosition, "posisi DraftBoard");
            Assert.AreEqual(src.localRotation, db.localRotation, "rotasi DraftBoard");
            Assert.AreEqual(src.localScale, db.localScale, "skala DraftBoard");
        }

        [Test]
        public void Banner_motto_di_atas_papan_rasio_gambar_di_bawah_neon()
        {
            Assert.IsNotNull(room.banner, "RoomView.banner");
            var banner = room.banner.transform;
            Assert.AreEqual("Banner_Motto", banner.name);
            var quad = banner.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(quad);
            var b = quad.bounds;
            var board = BoundsOf(Node("Whiteboard"));
            var neon = BoundsOf(Node("Neon_Back"));
            Assert.AreEqual(board.size.x, b.size.x, 0.01f, "lebar = lebar papan");
            Assert.AreEqual(2262f / 763f, b.size.x / b.size.y, 0.01f, "rasio 2262:763, tidak gepeng");
            Assert.AreEqual(board.center.x, b.center.x, 0.01f, "tepat di atas papan");
            Assert.Less(b.max.y, neon.min.y, "tidak menembus neon");
            Assert.AreEqual(neon.min.y - ScoutRoomSetup.BannerNeonGap, b.max.y, 0.005f, "rantai tergantung tepat di bawah neon");
            Assert.Greater(b.min.y, board.max.y, "tidak menimpa papan");
            // Menempel dinding belakang (sisi belakang papan), 1 cm di depannya.
            Assert.AreEqual(board.max.z - ScoutRoomSetup.BannerWallOffset, b.center.z, 0.002f, "0,01 m di depan dinding");
            Assert.IsNull(quad.GetComponent<Collider>(), "banner tidak menghalangi jalur");
            // Ayunan ±0,5° berporos di atas: sudut tetap di bawah neon dan tidak keluar dari bidang dinding.
            var reach = b.size.x / 2f * Mathf.Sin(0.5f * Mathf.Deg2Rad);
            Assert.Less(b.max.y + reach, neon.min.y, "ayunan tidak menyentuh neon");
            Assert.AreEqual(0.5f, room.banner.amplitude, 1e-4);
            Assert.AreEqual(4f, room.banner.period, 1e-4);
        }

        [Test]
        public void Material_BannerMotto_unlit_alpha_clip_bukan_transparan()
        {
            var mat = room.banner.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(ScoutRoomSetup.BannerMaterialName, mat.name);
            Assert.AreEqual("Universal Render Pipeline/Unlit", mat.shader.name);
            Assert.AreEqual(1f, mat.GetFloat("_AlphaClip"));
            Assert.AreEqual(0.5f, mat.GetFloat("_Cutoff"), 1e-4);
            Assert.AreEqual(0f, mat.GetFloat("_Surface"), "Opaque, bukan Transparent");
            Assert.IsTrue(mat.IsKeywordEnabled("_ALPHATEST_ON"));
            Assert.AreEqual((int)UnityEngine.Rendering.RenderQueue.AlphaTest, mat.renderQueue);
            Assert.AreEqual(AssetDatabase.LoadAssetAtPath<Texture2D>(ScoutRoomSetup.BannerTexturePath), mat.GetTexture("_BaseMap"));
        }

        [Test]
        public void Tekstur_banner_diimport_sesuai_setelan()
        {
            var t = (TextureImporter)AssetImporter.GetAtPath(ScoutRoomSetup.BannerTexturePath);
            Assert.IsNotNull(t, ScoutRoomSetup.BannerTexturePath);
            Assert.AreEqual(TextureImporterType.Default, t.textureType);
            Assert.IsTrue(t.alphaIsTransparency);
            Assert.AreEqual(2048, t.maxTextureSize);
            Assert.AreEqual(TextureImporterCompression.CompressedHQ, t.textureCompression);
            Assert.AreEqual(FilterMode.Bilinear, t.filterMode);
            Assert.IsTrue(t.mipmapEnabled);
            Assert.AreEqual(TextureWrapMode.Clamp, t.wrapMode);
        }

        [Test]
        public void Skala_voxel_5_cm_dan_marker_di_tempatnya()
        {
            // Meja 46 voxel lebar = 2,3 m.
            var desk = Node("Desk").GetComponent<Renderer>().bounds;
            Assert.AreEqual(2.3f, desk.size.x, 0.06f, "lebar meja");
            Assert.Less(Flat(room.insidePoint.position, Node("Marker_DoorInside").position), 0.1f);
            Assert.Less(Flat(room.outsidePoint.position, Node("Marker_DoorOutside").position), 0.1f);
            Assert.Less(Flat(room.Seat(0), Node("Marker_PlayerSeat").position), 0.01f, "pemain di Marker_PlayerSeat");
            Assert.Less(Flat(room.Seat(1), Node("Marker_PlayerSeat2").position), 0.01f, "pemain kedua di kursi salinan");
            // Kedua kursi di depan meja (antara kamera dan meja), kiri-kanan, menghadap Coach.
            var coachSeat = Node("Marker_CoachSeat").position;
            var deskFront = Node("Desk").GetComponent<Renderer>().bounds.min.z;
            for (var s = 0; s < 2; s++)
            {
                Assert.Less(room.Seat(s).z, deskFront, $"kursi {s} di depan meja");
                var toCoach = coachSeat - room.Seat(s);
                toCoach.y = 0;
                Assert.Less(Vector3.Angle(room.SeatFacing(s) * Vector3.forward, toCoach), 3f, $"kursi {s} menghadap Coach");
            }
            Assert.Greater(room.Seat(0).x, coachSeat.x + 0.5f);
            Assert.Less(room.Seat(1).x, coachSeat.x - 0.5f);
            Assert.Less(Vector3.Distance(room.cardAnchor.position, Node("Marker_CardReveal").position), 0.01f, "kartu di Marker_CardReveal");
            // Coach: model di prefab Coach digeser 0,30 m ke belakang → pinggul tepat di Marker_CoachSeat.
            var hip = room.coachSpot.TransformPoint(CoachModelSetup.ModelOffset);
            Assert.Less(Flat(hip, Node("Marker_CoachSeat").position), 0.05f, "Coach di Marker_CoachSeat");
            Assert.AreEqual(0.5f, room.coachSeatHeight, 0.01f);
            Assert.AreEqual(0.57f, room.playerSeatHeight, 0.01f);
            Assert.IsTrue(room.UsesRoutes);
            Assert.IsFalse(room.IsStandingSeat(0));
            Assert.IsFalse(room.IsStandingSeat(1), "pemain kedua Double Scout duduk");
        }

        [Test]
        public void Jalur_keluar_sama_dengan_masuk_terbalik()
        {
            for (var slot = 0; slot < 2; slot++)
            {
                var enter = room.EnterPath(slot, out var gf, out var gt);
                var exit = room.ExitPath(slot, false, out var xf, out var xt);
                Assert.AreEqual(0, gf);
                Assert.AreEqual(enter.Count - 2, gt, "gerbang pintu sampai titik dekat kursi");
                // Masuk: route + kursi. Keluar: route terbalik + luar pintu.
                var route = enter.Take(enter.Count - 1).ToList();
                route.Reverse();
                CollectionAssert.AreEqual(route, exit.Take(exit.Count - 1).ToList(), $"slot {slot}");
                Assert.AreEqual(room.outsidePoint.position, exit[exit.Count - 1]);
                Assert.AreEqual(0, xf);
                Assert.AreEqual(exit.Count - 1, xt);
            }
        }

        [Test]
        public void Pintu_DoorLeaf_80_derajat_berayun_ke_dalam()
        {
            Assert.AreEqual("DoorLeaf", room.doorPivot.name);
            Assert.AreEqual(80f, Mathf.Abs(room.doorOpenAngle), 0.01f);
            var leaf = room.doorPivot.GetComponent<Renderer>().bounds.center;
            var closed = room.doorPivot.localRotation;
            room.doorPivot.localRotation = closed * Quaternion.Euler(0, room.doorOpenAngle, 0);
            var open = room.doorPivot.GetComponent<Renderer>().bounds.center;
            room.doorPivot.localRotation = closed;
            Assert.Less(open.x, leaf.x - 0.3f, "daun pintu terbuka ke dalam ruangan");
            Assert.IsNotNull(room.hallwayLight, "Light_Hallway");
            Assert.Greater(room.hallwayOpenIntensity, room.hallwayClosedIntensity, "lorong lebih terang saat pintu terbuka");
        }

        [Test]
        public void Lorong_sungguhan_di_balik_pintu_tanpa_blok_Hallway()
        {
            // Blok "Hallway" padat dari glb (tempat pemain dulu muncul seperti dari tembok) harus hilang.
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
            {
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length && mesh != null && i < mesh.subMeshCount; i++)
                    if (mats[i] != null && mats[i].name == "Hallway")
                        Assert.AreEqual(0, mesh.GetSubMesh(i).indexCount, $"{r.name}: blok Hallway masih digambar");
            }

            var corridor = Node("Corridor");
            var floor = Node("CorridorFloor").GetComponent<Renderer>().bounds;
            foreach (var p in new[] { room.outsidePoint.position })
            {
                Assert.IsTrue(p.x > floor.min.x && p.x < floor.max.x && p.z > floor.min.z && p.z < floor.max.z, "titik luar pintu berdiri di lantai lorong");
                for (var y = 0.2f; y < 1.9f; y += 0.2f)
                {
                    var q = new Vector3(p.x, y, p.z);
                    foreach (var r in corridor.GetComponentsInChildren<Renderer>())
                        Assert.IsFalse(r.bounds.Contains(q), $"{r.name} menghalangi pemain di luar pintu");
                }
            }
            // Pemain di luar pintu terlihat di depan dinding seberang, ada jarak lega (bukan menempel tembok).
            var far = Node("CorridorWallFar").GetComponent<Renderer>().bounds;
            Assert.Greater(far.min.x - room.outsidePoint.position.x, 1.2f, "jarak ke dinding seberang lorong");
            Assert.Less(Vector3.Distance(room.hallwayLight.transform.position, ScoutRoomSetup.CorridorLamp), 0.3f, "lampu lorong di lampu plafon lorong");
        }

        [Test]
        public void Lima_shot_dari_marker_kamera()
        {
            Assert.AreEqual(5, room.shotRigs.Length);
            foreach (var (shot, name, fov) in ScoutRoomSetup.Shots)
            {
                var rig = room.Rig(shot);
                Assert.IsNotNull(rig, shot.ToString());
                Assert.AreEqual($"Camera_{name}_Pos", rig.position.name);
                Assert.AreEqual($"Camera_{name}_Target", rig.target.name);
                Assert.AreEqual(fov, rig.fov, 0.01f);
                Assert.IsNotNull(rig.virtualCamera, $"CinemachineCamera untuk {shot} (paket com.unity.cinemachine terpasang?)");
                Assert.AreEqual("CinemachineCamera", rig.virtualCamera.GetType().Name);
            }
            Assert.AreEqual(50f, room.Rig(Shot.Wide).fov, 0.01f, "Wide = shot utama, FOV 50 (sedekat layout awal)");
            var coachSeat = Node("Marker_CoachSeat").position;
            Assert.AreEqual(ScoutRoomSetup.WideDistance, coachSeat.z - room.Rig(Shot.Wide).position.position.z, 0.05f, "jarak kamera Wide ke Coach");
        }

        [Test]
        public void Cahaya_meja_sorot_dan_bloom()
        {
            var lights = room.GetComponentsInChildren<Light>(true);
            Assert.IsTrue(lights.Any(l => l.type == LightType.Point && l.name.StartsWith("Light_Desk") && l.color.r > l.color.b), "Point Light hangat di Light_Desk");
            Assert.AreEqual(4, lights.Count(l => l.type == LightType.Spot), "Spot Light di Spotlight_01..04");
            var volume = room.GetComponentInChildren<UnityEngine.Rendering.Volume>();
            Assert.IsNotNull(volume, "URP Volume");
            Assert.IsTrue(volume.sharedProfile.Has<UnityEngine.Rendering.Universal.Bloom>(), "Bloom");
            Assert.IsNotNull(room.fx);
            Assert.Greater(room.fx.ambientNormal.grayscale, 0.4f, "ruangan terang");
            Assert.Greater(room.fx.keyIntensity, 1f, "matahari dari belakang kamera");
            Assert.Greater(Vector3.Dot(Quaternion.Euler(room.fx.sunEuler) * Vector3.forward, Vector3.forward), 0.5f, "matahari menyinari ke arah dinding belakang (+Z)");
        }

        [Test]
        public void Plakat_Draft_Board_dan_mapping_teams_json()
        {
            var board = room.draftBoard;
            Assert.AreEqual(9, board.plaques.Length);
            for (var i = 0; i < 9; i++)
            {
                var p = board.plaques[i];
                Assert.AreEqual($"Plaque_{i + 1:00}", p.root.name);
                Assert.IsNotNull(p.body);
                Assert.AreEqual("Bulb", p.bulb.name);
                Assert.AreEqual("LogoAnchor", p.logoAnchor.name);
                Assert.IsNotNull(p.logo, "quad logo di LogoAnchor");
                Assert.IsFalse(p.logo.gameObject.activeSelf, "logo tersembunyi sampai logo tim dimuat");
            }
            Assert.AreEqual(2f, board.plaqueFlashSeconds, 0.01f);

            // Field plaque dipakai bila unik; dobel/kosong → plakat bebas berikutnya.
            var teams = new List<TeamInfo>
            {
                new TeamInfo { Id = "a", Plaque = 3 }, new TeamInfo { Id = "b", Plaque = 3 }, new TeamInfo { Id = "c", Plaque = 0 },
                new TeamInfo { Id = "d", Plaque = 1 },
            };
            CollectionAssert.AreEqual(new[] { 2, 1, 3, 0 }, DraftBoardView.MapPlaques(teams, 9));

            // config/teams.json: tiap tim punya plakat 1..9 yang unik.
            var json = Json.Parse(File.ReadAllText(TeamsJson())).AsObj();
            var plaques = json.Arr("teams").Select(t => t.AsObj().Int("plaque")).ToList();
            Assert.AreEqual(9, plaques.Count);
            CollectionAssert.AllItemsAreUnique(plaques);
            Assert.IsTrue(plaques.All(p => p >= 1 && p <= 9));
        }

        /// <summary>config/teams.json di repo: naik dari folder proyek Unity, atau env XUPHIR_REPO (proyek salinan).</summary>
        private static string TeamsJson()
        {
            var repo = System.Environment.GetEnvironmentVariable("XUPHIR_REPO");
            if (!string.IsNullOrEmpty(repo) && File.Exists(Path.Combine(repo, "config/teams.json"))) return Path.Combine(repo, "config/teams.json");
            var dir = new DirectoryInfo(Application.dataPath);
            for (; dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "config/teams.json"))) return Path.Combine(dir.FullName, "config/teams.json");
            Assert.Ignore("config/teams.json tidak ditemukan (set XUPHIR_REPO)");
            return null;
        }

        [Test]
        public void Wall_of_Legend_12_bingkai_dan_contoh_foto_dikosongkan()
        {
            var wall = room.wallOfLegend;
            Assert.AreEqual(12, wall.pictures.Length);
            Assert.AreEqual(12, wall.borders.Length);
            Assert.AreEqual(2, wall.samplePhotos.Length, "contoh foto Frame_01 dan Frame_08");
            CollectionAssert.AreEquivalent(new[] { "Frame_01", "Frame_08" },
                wall.samplePhotos.Select(r => r.transform.parent.name == "Picture" ? r.transform.parent.parent.name : r.transform.parent.name));
            Assert.IsNotNull(wall.emptyPictureMaterial);
            Assert.AreEqual("PictureEmpty", wall.emptyPictureMaterial.name);
            for (var i = 0; i < 12; i++)
                Assert.AreEqual($"Frame_{i + 1:00}", wall.borders[i].name);
        }

        [Test]
        public void Sirene_dan_disco_ball_nonaktif_saat_start()
        {
            Assert.IsFalse(room.fx.siren.activeSelf);
            Assert.IsFalse(room.fx.discoBall.activeSelf);
            Assert.AreEqual("Siren_CoachNgamuk", room.fx.siren.name);
            Assert.AreEqual("DiscoBall_HappyHour", room.fx.discoBall.name);
            Assert.AreEqual("SirenRed", room.fx.sirenLamp.sharedMaterials[room.fx.sirenMaterialIndex].name);
            Assert.AreEqual(3, room.fx.neon.Length, "Neon_Back, Neon_Left, Neon_Right");
        }

        // --- Jalur pemain tidak menembus meja/kursi/dinding ---------------------------------------------

        /// <summary>Kotak tubuh avatar (kaki, badan+lengan, kepala), dikurangi toleransi 3 cm.</summary>
        public static readonly (float y0, float y1, float halfWidth, float halfDepth)[] Body =
        {
            (0.05f, 0.66f, 0.22f, 0.17f), (0.68f, 1.26f, 0.39f, 0.19f), (1.29f, 1.92f, 0.25f, 0.22f),
        };

        /// <summary>Collider padat yang ditembus kotak tubuh di posisi/arah ini (kosong = bebas).</summary>
        public static List<string> Hits(RoomView room, Vector3 pos, Quaternion facing, bool ignoreChair)
        {
            var solids = new HashSet<Collider>(room.solids);
            var hits = new List<string>();
            foreach (var (y0, y1, hw, hd) in Body)
            {
                var center = pos + Vector3.up * ((y0 + y1) / 2);
                foreach (var c in Physics.OverlapBox(center, new Vector3(hw, (y1 - y0) / 2, hd), facing))
                {
                    if (!solids.Contains(c)) continue;
                    if (ignoreChair && c.name.StartsWith("PlayerChair")) continue;
                    hits.Add($"{c.name} di {pos} (lapis {y0:0.00}-{y1:0.00})");
                }
            }
            return hits;
        }

        /// <summary>Jalan sepanjang jalur seperti AvatarController: arah hadap memakai <see cref="AvatarController.TurnOnPath"/>.</summary>
        private static void Walk(RoomView room, List<string> fails, string label, Vector3 from, Quaternion startFacing, IList<Vector3> path,
            Quaternion? finalFacing, System.Func<int, bool> chairOk)
        {
            var prev = from;
            var current = startFacing;
            for (var s = 0; s < path.Count; s++)
            {
                var to = path[s];
                var dir = to - prev;
                dir.y = 0;
                if (dir.sqrMagnitude < 1e-4f) { prev = to; continue; }
                var look = Quaternion.LookRotation(dir);
                var len = dir.magnitude;
                var steps = Mathf.CeilToInt(len / 0.04f);
                Quaternion? zone = null;
                for (var i = 0; i <= steps; i++)
                {
                    var seg = len * i / steps;
                    // Di luar zona putar, avatar sudah (hampir) menghadap arah jalan.
                    current = AvatarController.TurnOnPath(s == 0, s == path.Count - 1, seg, len, startFacing, look, finalFacing, ref zone, look);
                    fails.AddRange(Hits(room, Vector3.Lerp(prev, to, i / (float)steps), current, chairOk(s)).Select(h => $"{label} segmen {s}: {h}"));
                }
                prev = to;
            }
        }

        [Test]
        public void Jalur_masuk_keluar_dan_selebrasi_bebas_tabrakan()
        {
            Assert.Greater(room.solids.Length, 8, "collider dinding/meja/kursi");
            var fails = new List<string>();
            for (var slot = 0; slot < 2; slot++)
            {
                var enter = room.EnterPath(slot, out _, out var gateTo);
                // Segmen terakhir (masuk ke kursi) boleh menyentuh PlayerChair: avatar duduk di atasnya.
                var last = enter.Count - 1;
                Walk(room, fails, $"masuk slot {slot}", room.outsidePoint.position, Quaternion.LookRotation(Vector3.left), enter, room.SeatFacing(slot), s => s == last);
                // Segmen pertama keluar (bangkit dari kursi) juga boleh menyentuh PlayerChair.
                var exit = room.ExitPath(slot, false, out _, out _);
                Walk(room, fails, $"keluar slot {slot}", room.Seat(slot), room.SeatFacing(slot), exit, null, s => s == 0);
                var board = room.BoardPath(slot, out var facing);
                Assert.IsNotNull(board, "titik selebrasi slot " + slot);
                Walk(room, fails, $"selebrasi slot {slot}", room.Seat(slot), room.SeatFacing(slot), board, facing, s => s == 0);
                // Selebrasi = berdiri di depan kursinya sendiri menghadap Draft Board (kursi itu boleh tersentuh).
                fails.AddRange(Hits(room, board[board.Count - 1], facing, true).Select(h => $"selebrasi slot {slot} berdiri: {h}"));
                var fromBoard = room.ExitPath(slot, true, out _, out _);
                Walk(room, fails, $"keluar dari selebrasi slot {slot}", board[board.Count - 1], facing, fromBoard, null, s => s == 0);
            }
            // Duduk di kedua kursi (kursinya sendiri boleh disentuh).
            for (var slot = 0; slot < 2; slot++)
                fails.AddRange(Hits(room, room.Seat(slot), room.SeatFacing(slot), true).Select(h => $"di kursi {slot}: {h}"));
            Assert.IsEmpty(fails, string.Join("\n", fails.Take(20)));
        }
    }
}
