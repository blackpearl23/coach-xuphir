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
    /// Render gambar cek Ruang Scouting tanpa Play: 5 shot kamera (Wide, Door, Coach, Card, Wall) dengan Coach,
    /// pemain duduk di Marker_PlayerSeat, pemain Double Scout berdiri, pemain di pintu terbuka, plus mood Ngamuk dan Happy Hour.
    /// Batch: Unity -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.RoomShotSheet.Batch -roomSheetOut &lt;folder&gt;
    /// </summary>
    public static class RoomShotSheet
    {
        [MenuItem("Coach Xuphir/Ruangan/Render Lembar Shot (Temp/RoomShotSheet)")]
        public static void RenderMenu()
        {
            var dir = Render(Path.GetFullPath("Temp/RoomShotSheet"));
            if (dir != null) EditorUtility.RevealInFinder(dir);
        }

        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-roomSheetOut");
                var outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Temp/RoomShotSheet");
                EditorApplication.Exit(Render(outDir) != null ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static BlockyPlayerView Spawn(AvatarCatalog.Entry e, Vector3 pos, Quaternion rot)
        {
            var view = (BlockyPlayerView)PrefabUtility.InstantiatePrefab(e.prefab);
            var go = view.gameObject;
            if (view.animator == null) view.animator = go.GetComponent<PlayerAnimator>();
            if (view.face == null) view.face = go.GetComponentInChildren<PlayerFace>();
            view.face.normal = e.faceNormal;
            view.face.senang = e.faceSenang;
            view.face.kecewa = e.faceKecewa;
            view.face.kaget = e.faceKaget;
            view.face.SetExpression(PlayerExpression.Normal);
            view.transform.SetPositionAndRotation(pos, rot);
            return view;
        }

        public static string Render(string outDir)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScoutRoomSetup.PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[CoachXuphir] ScoutRoom.prefab belum ada; jalankan Coach Xuphir → Ruangan → Buat Prefab ScoutRoom.");
                return null;
            }
            Directory.CreateDirectory(outDir);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            var previous = EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScoutRoomSetup.PrefabPath);
            var avatars = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(PlayerModelSetup.CatalogPath);
            var coachPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoachModelSetup.PrefabPath);

            var room = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<RoomView>();
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(50, -30, 0);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60;
            cam.aspect = 9f / 16f;
            RoomPostProcessing.Enable(cam, room);
            var rig = new GameObject("Rig").AddComponent<LightingRig>();
            rig.key = key;
            rig.cam = cam;
            if (room.fx != null) rig.UseRoom(room.fx);
            rig.ApplyNow();

            if (coachPrefab != null)
            {
                var coach = ((GameObject)PrefabUtility.InstantiatePrefab(coachPrefab)).GetComponent<BlockyCoachView>();
                coach.transform.SetParent(room.coachSpot, false);
                var anim = coach.GetComponent<CoachAnimator>();
                if (room.coachSeatHeight > 0) anim.SetSeatTop(room.coachSeatHeight);
                anim.Sample(CoachState.Idle, 1);
                coach.GetComponent<FaceController>().FindFaceMaterial();
                coach.GetComponent<FaceController>().SetExpression(CoachExpression.Normal);
            }
            if (avatars != null && avatars.avatars.Count >= 3)
            {
                var seated = Spawn(avatars.avatars[0], room.Seat(0), room.SeatFacing(0));
                seated.animator.SetSeatTop(room.playerSeatHeight);
                seated.animator.Sample(PlayerState.Duduk, 2f);
                var second = Spawn(avatars.avatars[1], room.Seat(1), room.SeatFacing(1));
                second.animator.SetSeatTop(room.playerSeatHeight);
                second.animator.Standing = room.IsStandingSeat(1);
                second.animator.Sample(PlayerState.GugupMenunggu, 1.2f);
                var walker = Spawn(avatars.avatars[2], room.insidePoint.position, Quaternion.LookRotation(Vector3.left));
                walker.animator.Sample(PlayerState.JalanMasuk, 0.3f, 1.5f);
            }
            if (room.doorPivot != null) room.doorPivot.localRotation *= Quaternion.Euler(0, room.doorOpenAngle, 0);
            if (room.hallwayLight != null) room.hallwayLight.intensity = room.hallwayOpenIntensity;

            var director = new GameObject("Director").AddComponent<CameraDirector>();
            director.cam = cam;
            director.room = room;
            director.useCinemachine = false;
            var written = new List<string>();
            var tiles = new List<Texture2D>();
            // Render pertama URP (shader/lampu belum siap) dibuang.
            director.ShotPose(Shot.Wide, out var p0, out var r0, out var f0);
            cam.transform.SetPositionAndRotation(p0, r0);
            cam.fieldOfView = f0;
            Object.DestroyImmediate(CoachPoseSheet.Shot(cam, 432, 768, "warmup"));
            foreach (Shot s in new[] { Shot.Wide, Shot.Door, Shot.Coach, Shot.Card, Shot.Wall })
            {
                director.ShotPose(s, out var pos, out var rot, out var fov);
                cam.transform.SetPositionAndRotation(pos, rot);
                cam.fieldOfView = fov;
                tiles.Add(CoachPoseSheet.Shot(cam, 432, 768, $"{s} fov {fov:0}"));
            }

            // Mood: sirene / disco ball aktif, neon diwarnai (tanpa Play, warna diset langsung).
            director.ShotPose(Shot.Wide, out var wp, out var wr, out var wf);
            cam.transform.SetPositionAndRotation(wp, wr);
            cam.fieldOfView = wf;
            foreach (var (mood, label) in new[] { (Mood.Ngamuk, "Ngamuk"), (Mood.HappyHour, "Happy Hour") })
            {
                var fx = room.fx;
                if (fx == null) break;
                fx.siren.SetActive(mood == Mood.Ngamuk);
                fx.discoBall.SetActive(mood == Mood.HappyHour);
                var c = mood == Mood.Ngamuk ? fx.neonNgamuk : fx.neonHappyHour;
                var block = new MaterialPropertyBlock();
                foreach (var n in fx.neon)
                {
                    n.GetPropertyBlock(block);
                    block.SetColor("_EmissionColor", c * fx.neonIntensity);
                    n.SetPropertyBlock(block);
                }
                rig.SetMood(mood);
                rig.ApplyNow();
                tiles.Add(CoachPoseSheet.Shot(cam, 432, 768, label));
            }
            written.Add(CoachPoseSheet.SaveGrid(tiles, 4, Path.Combine(outDir, "room_shots.png")));
            foreach (var t in tiles) Object.DestroyImmediate(t);
            Debug.Log("[CoachXuphir] Lembar shot ruangan: " + string.Join(", ", written));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            return outDir;
        }
    }
}
