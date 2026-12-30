using System;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Render gambar cek tanpa Play: setiap state animasi Coach (di meja + kursi), setiap ekspresi, dan shot
    /// kamera ruangan (wide, close-up Coach). Hasil PNG di folder Temp/CoachPoseSheet (atau -poseSheetOut).
    /// Batch: Unity -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.CoachPoseSheet.Batch
    /// </summary>
    public static class CoachPoseSheet
    {
        private const int Cell = 360;

        [MenuItem("Coach Xuphir/Model Coach/Render Lembar Pose (Temp/CoachPoseSheet)")]
        public static void RenderMenu()
        {
            var dir = Render(Path.GetFullPath("Temp/CoachPoseSheet"));
            if (dir != null) EditorUtility.RevealInFinder(dir);
        }

        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-poseSheetOut");
                var outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Temp/CoachPoseSheet");
                EditorApplication.Exit(Render(outDir) != null ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static string Render(string outDir)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoachModelSetup.PrefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[CoachXuphir] {CoachModelSetup.PrefabPath} belum ada; jalankan Buat Prefab CoachXuphir dulu.");
                return null;
            }
            Directory.CreateDirectory(outDir);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            var previous = EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Ink;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60;
            var rig = new GameObject("Rig").AddComponent<LightingRig>();
            rig.key = key;
            rig.cam = cam;

            var written = new List<string>();

            // 1) Lembar state: Coach di meja + kursi, kamera 3/4 depan.
            key.transform.rotation = Quaternion.Euler(40, 160, 0);
            rig.ApplyNow();
            var stage = new GameObject("Stage").transform;
            Mats.Primitive(PrimitiveType.Cube, "DeskTop", stage, new Vector3(0, 0.78f, 0.9f), new Vector3(2.0f, 0.06f, 0.85f), Palette.Hex("#7A5638"));
            Mats.Primitive(PrimitiveType.Cube, "Seat", stage, new Vector3(0, 0.5f, -0.15f), new Vector3(0.6f, 0.1f, 0.55f), Palette.Hex("#8B1E2D"));
            Mats.Primitive(PrimitiveType.Cube, "Back", stage, new Vector3(0, 1.15f, -0.4f), new Vector3(0.62f, 1.2f, 0.1f), Palette.Hex("#8B1E2D"));
            var coachGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            coachGo.transform.position = -CoachModelSetup.ModelOffset;
            var anim = coachGo.GetComponent<CoachAnimator>();
            var face = coachGo.GetComponent<FaceController>();
            face.FindFaceMaterial();

            var poses = new (CoachState state, float t, CoachExpression face)[]
            {
                (CoachState.Idle, 1.0f, CoachExpression.Normal),
                (CoachState.Bicara, 1.0f, CoachExpression.Bicara),
                (CoachState.Kaget, 0.8f, CoachExpression.Kaget),
                (CoachState.TepukTangan, 0.58f, CoachExpression.Senang),
                (CoachState.Geleng, 0.15f, CoachExpression.Kecewa),
                (CoachState.Facepalm, 1.3f, CoachExpression.Marah),
                (CoachState.Menunjuk, 1.0f, CoachExpression.Kaget),
                (CoachState.Heboh, 0.82f, CoachExpression.Senang),
                (CoachState.DudukSantai, 2.0f, CoachExpression.Normal),
            };
            var tiles = new List<Texture2D>();
            foreach (var (state, t, expr) in poses)
            {
                anim.Sample(state, t);
                face.SetExpression(expr);
                Place(cam, new Vector3(1.1f, 1.55f, 2.6f), new Vector3(0, 1.0f, 0.1f), 42);
                tiles.Add(Shot(cam, Cell, Cell, $"{state}"));
            }
            written.Add(SaveGrid(tiles, 3, Path.Combine(outDir, "states.png")));

            // 2) Ekspresi close-up (wajah dari depan), termasuk versi kedip.
            tiles.Clear();
            anim.Sample(CoachState.Idle, 0);
            foreach (CoachExpression e in Enum.GetValues(typeof(CoachExpression)))
            {
                face.SetExpression(e);
                Place(cam, new Vector3(0, 1.45f, 1.5f), anim.head.position + new Vector3(0, 0.28f, 0), 28);
                tiles.Add(Shot(cam, 240, 240, e.ToString()));
                var blink = FaceController.MakeBlink(face.TextureFor(e), face.eyeLeft, face.eyeRight);
                tiles.Add(Upscale(blink, 240, e + " kedip"));
            }
            written.Add(SaveGrid(tiles, 4, Path.Combine(outDir, "faces.png")));

            // 3) Ruangan placeholder + Coach asli dari kamera produksi (wide dan close-up).
            Object.DestroyImmediate(stage.gameObject);
            Object.DestroyImmediate(coachGo);
            var room = PlaceholderFactory.BuildRoom();
            var coach = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<BlockyCoachView>();
            coach.transform.SetParent(room.coachSpot, false);
            coach.GetComponent<CoachAnimator>().Sample(CoachState.Idle, 1);
            coach.GetComponent<FaceController>().FindFaceMaterial();
            coach.GetComponent<FaceController>().SetExpression(CoachExpression.Normal);
            key.transform.rotation = Quaternion.Euler(50, -30, 0);
            rig.ApplyNow();
            cam.fieldOfView = 50;
            var sh = new List<Texture2D>();
            foreach (var (name, anchor) in new[] { ("wide", room.shotWide), ("coach", room.shotCoach), ("door", room.shotDoor) })
            {
                if (anchor == null) continue;
                cam.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                if (name == "coach" && coach.Head != null)
                    cam.transform.rotation = Quaternion.LookRotation(coach.Head.position + CameraDirector.DefaultCoachFocusOffset - anchor.position);
                var tex = Shot(cam, 432, 768, name);
                // Garis zona HUD yang bisa menutupi 3D: banner hasil draft (kuning) dan bubble dialog (cyan).
                Zones(tex, HudLayout.Banner, new Color(1f, 0.8f, 0.2f));
                Zones(tex, HudLayout.Bubble, new Color(0f, 0.9f, 1f));
                sh.Add(tex);
            }
            written.Add(SaveGrid(sh, 3, Path.Combine(outDir, "room.png")));

            foreach (var t in tiles) Object.DestroyImmediate(t);
            Debug.Log("[CoachXuphir] Lembar pose: " + string.Join(", ", written));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            return outDir;
        }

        /// <summary>Gambar garis tepi zona HUD (px 1080×1920, kiri atas) di atas render.</summary>
        internal static void Zones(Texture2D tex, Zone z, Color c)
        {
            var sx = tex.width / HudLayout.Width;
            var sy = tex.height / HudLayout.Height;
            int x0 = Mathf.RoundToInt(z.X * sx), x1 = Mathf.RoundToInt(z.Right * sx) - 1;
            int y0 = tex.height - 1 - Mathf.RoundToInt(z.Y * sy), y1 = tex.height - Mathf.RoundToInt(z.Bottom * sy);
            for (var x = x0; x <= x1; x++)
            for (var t = 0; t < 2; t++) { tex.SetPixel(x, y0 - t, c); tex.SetPixel(x, y1 + t, c); }
            for (var y = y1; y <= y0; y++)
            for (var t = 0; t < 2; t++) { tex.SetPixel(x0 + t, y, c); tex.SetPixel(x1 - t, y, c); }
            tex.Apply();
        }

        internal static void Place(Camera cam, Vector3 pos, Vector3 target, float fov)
        {
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
        }

        internal static Texture2D Shot(Camera cam, int w, int h, string label)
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
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { name = label };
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

        private static Texture2D Upscale(Texture2D src, int size, string label)
        {
            var dst = new Texture2D(size, size, TextureFormat.RGB24, false) { name = label };
            var px = src.GetPixels32();
            var o = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                o[y * size + x] = px[(y * src.height / size) * src.width + x * src.width / size];
            dst.SetPixels32(o);
            dst.Apply();
            return dst;
        }

        internal static string SaveGrid(List<Texture2D> tiles, int columns, string path)
        {
            if (tiles.Count == 0) return null;
            int tw = tiles[0].width, th = tiles[0].height;
            var rows = (tiles.Count + columns - 1) / columns;
            var sheet = new Texture2D(columns * tw, rows * th, TextureFormat.RGB24, false);
            var fill = new Color32[sheet.width * sheet.height];
            for (var i = 0; i < fill.Length; i++) fill[i] = new Color32(20, 20, 24, 255);
            sheet.SetPixels32(fill);
            for (var i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                var x = (i % columns) * tw;
                var y = (rows - 1 - i / columns) * th;
                sheet.SetPixels(x, y, Mathf.Min(tw, t.width), Mathf.Min(th, t.height), t.GetPixels(0, 0, Mathf.Min(tw, t.width), Mathf.Min(th, t.height)));
            }
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return path;
        }
    }
}
