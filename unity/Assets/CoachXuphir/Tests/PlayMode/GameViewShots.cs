using System;
using System.Collections;
using System.IO;
using CoachXuphir.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>
    /// Screenshot "Game view" 1080×1920 lengkap dengan HUD (Wide, Coach, Card) dari scene sungguhan yang tersambung
    /// ke Game Server (TOP 3 dan ANTRIAN terisi). Hanya jalan bila XUPHIR_SHOT_DIR diisi; nama file diawali
    /// XUPHIR_SHOT_NAME (mis. "sebelum" / "sesudah").
    /// HUD normalnya Screen Space Overlay (tidak ikut ke RenderTexture): selama capture dipindah ke Screen Space Camera.
    /// </summary>
    public class GameViewShots
    {
        [UnityTest]
        [Timeout(int.MaxValue)]
        public IEnumerator Capture_Wide_Coach_Card_dengan_HUD()
        {
            var dir = Environment.GetEnvironmentVariable("XUPHIR_SHOT_DIR");
            if (string.IsNullOrEmpty(dir))
            {
                Assert.Ignore("XUPHIR_SHOT_DIR tidak diisi.");
                yield break;
            }
            var prefix = Environment.GetEnvironmentVariable("XUPHIR_SHOT_NAME") ?? "shot";
            Directory.CreateDirectory(dir);

            var root = Object.FindAnyObjectByType<GameRoot>();
            if (root == null) root = new GameObject("CoachXuphir").AddComponent<GameRoot>();
            var t0 = Time.realtimeSinceStartup;
            while (root.Connection.State != ConnectionState.Connected && Time.realtimeSinceStartup - t0 < 20) yield return null;
            // Beri waktu HUD terisi (leaderboard, antrean) dan satu giliran berjalan.
            var settle = float.TryParse(Environment.GetEnvironmentVariable("XUPHIR_SHOT_WAIT"), out var w) ? w : 25f;
            yield return new WaitForSecondsRealtime(settle);

            var director = Object.FindAnyObjectByType<CameraDirector>();
            Assert.IsNotNull(director, "CameraDirector");
            var cam = director.cam;
            var canvas = root.Hud.GetComponent<Canvas>();
            var rt = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var prevMode = canvas.renderMode;
            var prevTarget = cam.targetTexture;
            var prevRect = cam.rect;
            // Letterbox 9:16 mengikuti layar batchmode (bukan 9:16): matikan, RT sudah 1080×1920.
            var letterbox = cam.GetComponent<AspectLetterbox>();
            if (letterbox != null) letterbox.enabled = false;
            try
            {
                cam.rect = new Rect(0, 0, 1, 1);
                cam.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.2f);
                foreach (var shot in new[] { Shot.Wide, Shot.Coach, Shot.Card })
                {
                    director.Cut(shot, 0f);
                    for (var i = 0; i < 8; i++) yield return null;
                    director.Cut(shot, 0f);
                    yield return null;
                    yield return null; // RT sudah dirender frame sebelumnya (WaitForEndOfFrame tidak jalan di batchmode)
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    var path = Path.Combine(dir, $"{prefix}_{shot.ToString().ToLowerInvariant()}.png");
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.Destroy(tex);
                    Debug.Log($"[shot] {path}");
                }
            }
            finally
            {
                canvas.renderMode = prevMode;
                cam.targetTexture = prevTarget;
                cam.rect = prevRect;
                if (letterbox != null) letterbox.enabled = true;
                rt.Release();
                Object.Destroy(rt);
            }
        }
    }
}
