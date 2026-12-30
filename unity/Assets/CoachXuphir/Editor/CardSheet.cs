using System;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Render gambar cek kartu tanpa Play: ketujuh tier dengan potret avatar, potret 10 avatar (512²) + crop kepala
    /// (128²), ekspresi, dan kartu Wall of Legend 512×768. PNG di Temp/CardSheet (atau -cardSheetOut).
    /// Batch: Unity -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.CardSheet.Batch
    /// </summary>
    public static class CardSheet
    {
        [MenuItem("Coach Xuphir/Kartu/Render Lembar Kartu (Temp/CardSheet)")]
        public static void RenderMenu()
        {
            var dir = Render(Path.GetFullPath("Temp/CardSheet"));
            if (dir != null) EditorUtility.RevealInFinder(dir);
        }

        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-cardSheetOut");
                var outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Temp/CardSheet");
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
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardSetup.PrefabPath);
            var catalog = AvatarCatalog.Load();
            if (prefab == null || catalog == null || catalog.avatars.Count == 0)
            {
                Debug.LogError("[CoachXuphir] Lembar kartu: PlayerCard.prefab / AvatarCatalog belum ada.");
                return null;
            }
            Directory.CreateDirectory(outDir);
            var junk = new List<Object>();
            try
            {
                var studio = AvatarPortraitRenderer.Create(null, catalog);
                junk.Add(studio.gameObject);
                studio.Warmup();
                var data = BootstrapData.Defaults();
                data.Teams.Add(new TeamInfo { Id = "epos", Name = "EPOS", Color = "#2F6BFF" });

                // 1. Ketujuh tier, avatar berbeda tiap kartu, ekspresi akhir reveal (PlayerReactions).
                var cardGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                junk.Add(cardGo);
                cardGo.transform.position = new Vector3(0, 50, 0);
                var card = cardGo.GetComponent<PlayerCardView>();
                card.Build();
                card.portraits = studio;
                var camGo = new GameObject("CardSheetCam");
                junk.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false;
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.1f, 0.1f, 0.13f);
                cam.cullingMask = ~AvatarPortraitRenderer.Mask;
                var tiles = new List<Texture2D>();
                var rng = new System.Random(7);
                for (var t = 0; t < CardTierStyle.Tiers.Length; t++)
                {
                    var tier = CardTierStyle.Tiers[t];
                    var e = catalog.avatars[(t * 3) % catalog.avatars.Count];
                    var range = data.Tiers.Find(x => x.Id == tier);
                    var ovr = range != null ? (range.OvrMin + range.OvrMax) / 2 : 70;
                    var stats = new List<KeyValuePair<string, int>>();
                    foreach (var id in PlayerCardView.StatOrder) stats.Add(new KeyValuePair<string, int>(id, Mathf.Clamp(ovr + rng.Next(-9, 10), 30, 99)));
                    card.Prepare(new TurnPlayer { Slot = 0, UserId = "sheet" + t, Name = t == 2 ? "NamaPanjangSekaliBanget" : "Pemain " + e.id, Role = e.role }, data);
                    card.SetAvatar(e.id);
                    card.ShowInstant(t == 2 ? "NamaPanjangSekaliBanget" : "Pemain " + e.id, e.role, tier, ovr, stats, data, "rotasi", t >= 4 ? "epos" : null,
                        PlayerReactions.ForTier(tier).Expression);
                    var b = card.ActiveLayout.front.GetComponentInChildren<Renderer>().bounds;
                    cam.aspect = 2f / 3f;
                    cam.orthographicSize = Mathf.Max(b.size.y, b.size.x / cam.aspect) / 2f * 1.04f;
                    cam.transform.position = b.center + Vector3.back * 1.5f;
                    cam.transform.rotation = Quaternion.LookRotation(Vector3.forward);
                    Canvas.ForceUpdateCanvases();
                    tiles.Add(CoachPoseSheet.Shot(cam, 400, 600, tier));
                }
                var written = new List<string> { CoachPoseSheet.SaveGrid(tiles, 7, Path.Combine(outDir, "cards.png")) };

                // 2. Potret 10 avatar (normal) dan crop kepala, semua tier latar "pro".
                var portraits = new List<Texture2D>();
                var heads = new List<Texture2D>();
                var rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var rh = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                junk.Add(rt);
                junk.Add(rh);
                foreach (var e in catalog.avatars)
                {
                    studio.RenderInto(rt, e.id, PlayerExpression.Normal, "pro", false);
                    portraits.Add(Downscale(AvatarPortraitRenderer.ReadBack(rt), 256));
                    studio.RenderInto(rh, e.id, PlayerExpression.Normal, "rising", true);
                    heads.Add(Upscale(AvatarPortraitRenderer.ReadBack(rh), 256));
                }
                written.Add(CoachPoseSheet.SaveGrid(portraits, 5, Path.Combine(outDir, "portraits.png")));
                written.Add(CoachPoseSheet.SaveGrid(heads, 5, Path.Combine(outDir, "heads.png")));

                // 3. Ekspresi × tier untuk satu avatar.
                var grid = new List<Texture2D>();
                foreach (PlayerExpression x in Enum.GetValues(typeof(PlayerExpression)))
                    foreach (var tier in CardTierStyle.Tiers)
                    {
                        studio.RenderInto(rt, catalog.avatars[0].id, x, tier, false);
                        grid.Add(Downscale(AvatarPortraitRenderer.ReadBack(rt), 160));
                    }
                written.Add(CoachPoseSheet.SaveGrid(grid, 7, Path.Combine(outDir, "expressions.png")));

                // 4. Kartu Wall of Legend.
                var legendRenderer = LegendCardRenderer.Create(null, prefab.GetComponent<PlayerCardView>(), studio);
                junk.Add(legendRenderer.gameObject);
                var legend = new LegendEntry { Id = 1, UserId = "sheet-legend", Name = "Legenda Uji", Role = "mid", Ovr = 97, Team = "epos" };
                foreach (var id in PlayerCardView.StatOrder) legend.Stats.Add(new KeyValuePair<string, int>(id, 90 + rng.Next(0, 10)));
                var wall = legendRenderer.Render(legend, data);
                var path = Path.Combine(outDir, "legend_wall.png");
                File.WriteAllBytes(path, wall.EncodeToPNG());
                Object.DestroyImmediate(wall);
                written.Add(path);

                Debug.Log($"[CoachXuphir] Lembar kartu: {string.Join(", ", written)} (potret terakhir {studio.LastMs:0.0} ms, maks {studio.MaxMs:0.0} ms).");
                return outDir;
            }
            finally
            {
                foreach (var o in junk) if (o != null) Object.DestroyImmediate(o);
            }
        }

        private static Texture2D Downscale(Texture2D src, int size)
        {
            var dst = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                dst.SetPixel(x, y, src.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size));
            dst.Apply();
            Object.DestroyImmediate(src);
            return dst;
        }

        private static Texture2D Upscale(Texture2D src, int size)
        {
            var dst = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                dst.SetPixel(x, y, src.GetPixel(x * src.width / size, y * src.height / size));
            dst.Apply();
            Object.DestroyImmediate(src);
            return dst;
        }
    }
}
