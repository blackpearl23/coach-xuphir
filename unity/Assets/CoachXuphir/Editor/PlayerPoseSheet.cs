using System;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Render gambar cek avatar pemain tanpa Play: barisan 10 avatar, setiap state PlayerAnimator, keempat
    /// ekspresi, dan ruangan dengan Coach + 2 pemain duduk. PNG di Temp/PlayerPoseSheet (atau -poseSheetOut).
    /// Batch: Unity -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.PlayerPoseSheet.Batch
    /// </summary>
    public static class PlayerPoseSheet
    {
        [MenuItem("Coach Xuphir/Avatar Pemain/Render Lembar Pose (Temp/PlayerPoseSheet)")]
        public static void RenderMenu()
        {
            var dir = Render(Path.GetFullPath("Temp/PlayerPoseSheet"));
            if (dir != null) EditorUtility.RevealInFinder(dir);
        }

        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-poseSheetOut");
                var outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Temp/PlayerPoseSheet");
                EditorApplication.Exit(Render(outDir) != null ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static BlockyPlayerView Spawn(AvatarCatalog.Entry e, Transform parent)
        {
            var view = (BlockyPlayerView)PrefabUtility.InstantiatePrefab(e.prefab, parent);
            if (view == null) throw new InvalidOperationException($"prefab {e.id} tidak bisa diinstansiasi ({(e.prefab == null ? "null" : e.prefab.name)})");
            var go = view.gameObject;
            if (view.animator == null) view.animator = go.GetComponent<PlayerAnimator>();
            if (view.face == null) view.face = go.GetComponentInChildren<PlayerFace>();
            view.face.normal = e.faceNormal;
            view.face.senang = e.faceSenang;
            view.face.kecewa = e.faceKecewa;
            view.face.kaget = e.faceKaget;
            view.face.SetExpression(PlayerExpression.Normal);
            return view;
        }

        public static string Render(string outDir)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(PlayerModelSetup.CatalogPath);
            if (catalog == null || catalog.avatars.Count == 0)
            {
                Debug.LogError("[CoachXuphir] AvatarCatalog belum ada; jalankan Coach Xuphir/Avatar Pemain/Buat Prefab + AvatarCatalog dulu.");
                return null;
            }
            Directory.CreateDirectory(outDir);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            var previous = EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Scene baru membongkar aset yang tidak dipakai: muat ulang katalog sesudahnya.
            catalog = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(PlayerModelSetup.CatalogPath);

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(40, 160, 0);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Ink;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60;
            var rig = new GameObject("Rig").AddComponent<LightingRig>();
            rig.key = key;
            rig.cam = cam;
            rig.ApplyNow();
            var written = new List<string>();
            var stage = new GameObject("Stage").transform;

            // 1) Barisan semua avatar (Idle), kamera dari depan (+Z menghadap kamera).
            var tiles = new List<Texture2D>();
            foreach (var e in catalog.avatars)
            {
                var v = Spawn(e, stage);
                v.animator.Sample(PlayerState.Idle, 1f);
                CoachPoseSheet.Place(cam, new Vector3(0.9f, 1.4f, 3.4f), new Vector3(0, 1.0f, 0), 38);
                tiles.Add(CoachPoseSheet.Shot(cam, 240, 360, $"{e.id} ({e.role})"));
                Object.DestroyImmediate(v.gameObject);
            }
            written.Add(CoachPoseSheet.SaveGrid(tiles, 5, Path.Combine(outDir, "lineup.png")));

            // 2) State animasi avatar pertama; kursi kecil untuk state duduk.
            tiles.Clear();
            var seat = Mats.Primitive(PrimitiveType.Cube, "Seat", stage, new Vector3(0, PlaceholderFactory.PlayerSeatTop - 0.05f, -0.05f), new Vector3(0.55f, 0.1f, 0.5f), Palette.Hex("#3A4A6B"));
            var first = Spawn(catalog.avatars[0], stage);
            var poses = new (PlayerState state, float t, float speed, PlayerExpression face)[]
            {
                (PlayerState.Idle, 1.0f, 0, PlayerExpression.Normal),
                (PlayerState.JalanMasuk, 0.2f, 1.4f, PlayerExpression.Normal),
                (PlayerState.Duduk, 2.0f, 0, PlayerExpression.Normal),
                (PlayerState.GugupMenunggu, 1.3f, 0, PlayerExpression.Normal),
                (PlayerState.Selebrasi, 0.3f, 0, PlayerExpression.Senang),
                (PlayerState.Lesu, 1.6f, 0, PlayerExpression.Kecewa),
                (PlayerState.Kaget, 0.5f, 0, PlayerExpression.Kaget),
            };
            foreach (var (state, t, speed, face) in poses)
            {
                first.animator.Sample(state, t, speed);
                first.face.SetExpression(face);
                seat.SetActive(PlayerAnimator.IsSeated(state));
                CoachPoseSheet.Place(cam, new Vector3(2.1f, 1.5f, 2.6f), new Vector3(0, 0.95f, 0), 40);
                tiles.Add(CoachPoseSheet.Shot(cam, 300, 360, state.ToString()));
            }
            written.Add(CoachPoseSheet.SaveGrid(tiles, 4, Path.Combine(outDir, "states.png")));
            seat.SetActive(false);

            // 3) Ekspresi close-up untuk dua avatar.
            tiles.Clear();
            first.animator.Sample(PlayerState.Idle, 0);
            var second = Spawn(catalog.avatars[Mathf.Min(5, catalog.avatars.Count - 1)], stage);
            second.transform.position = new Vector3(5, 0, 0);
            second.animator.Sample(PlayerState.Idle, 0);
            foreach (var v in new[] { first, second })
            foreach (PlayerExpression x in Enum.GetValues(typeof(PlayerExpression)))
            {
                v.face.SetExpression(x);
                var head = v.animator.head.position + new Vector3(0, 0.25f, 0);
                CoachPoseSheet.Place(cam, head + new Vector3(0, 0.1f, 1.3f), head, 28);
                tiles.Add(CoachPoseSheet.Shot(cam, 220, 220, $"{v.AvatarId} {x}"));
            }
            written.Add(CoachPoseSheet.SaveGrid(tiles, 4, Path.Combine(outDir, "faces.png")));
            Object.DestroyImmediate(stage.gameObject);

            // 4) Ruangan placeholder: Coach + 2 pemain duduk di kursi, dari kamera produksi.
            var room = PlaceholderFactory.BuildRoom();
            var coachPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoachModelSetup.PrefabPath);
            if (coachPrefab != null)
            {
                var coach = ((GameObject)PrefabUtility.InstantiatePrefab(coachPrefab)).GetComponent<BlockyCoachView>();
                coach.transform.SetParent(room.coachSpot, false);
                coach.GetComponent<CoachAnimator>().Sample(CoachState.Idle, 1);
                coach.GetComponent<FaceController>().FindFaceMaterial();
                coach.GetComponent<FaceController>().SetExpression(CoachExpression.Normal);
            }
            for (var s = 0; s < 2 && s < room.seats.Length; s++)
            {
                var e = catalog.avatars[s == 0 ? 0 : Mathf.Min(7, catalog.avatars.Count - 1)];
                var v = Spawn(e, null);
                v.transform.SetPositionAndRotation(room.seats[s].position, room.seats[s].rotation);
                v.animator.Sample(PlayerState.GugupMenunggu, 0.7f + s);
            }
            // Satu pemain lagi berjalan masuk di jalur pintu (lajur masuk) dan satu keluar (lajur keluar).
            var walker = Spawn(catalog.avatars[2], null);
            walker.transform.SetPositionAndRotation(room.insidePoint.position, Quaternion.LookRotation(Vector3.left));
            walker.animator.Sample(PlayerState.JalanMasuk, 0.3f, 1.5f);
            if (room.exitInsidePoint != null)
            {
                var leaver = Spawn(catalog.avatars[4], null);
                leaver.transform.SetPositionAndRotation(room.exitInsidePoint.position, Quaternion.LookRotation(Vector3.right));
                leaver.animator.Sample(PlayerState.Lesu, 2f, 0.85f);
                leaver.face.SetExpression(PlayerExpression.Kecewa);
            }
            key.transform.rotation = Quaternion.Euler(50, -30, 0);
            rig.ApplyNow();
            cam.fieldOfView = 50;
            var sh = new List<Texture2D>();
            foreach (var (name, anchor) in new[] { ("wide", room.shotWide), ("door", room.shotDoor), ("coach", room.shotCoach) })
            {
                if (anchor == null) continue;
                cam.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                sh.Add(CoachPoseSheet.Shot(cam, 432, 768, name));
            }
            written.Add(CoachPoseSheet.SaveGrid(sh, 3, Path.Combine(outDir, "room.png")));

            foreach (var t in tiles) Object.DestroyImmediate(t);
            Debug.Log("[CoachXuphir] Lembar pose pemain: " + string.Join(", ", written));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            return outDir;
        }
    }
}
