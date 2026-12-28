using System;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Jendela vertikal 1080×1920 untuk ditangkap LIVE Studio (Game/Window capture). Bila layar laptop
    /// lebih pendek, jendela diperkecil dengan rasio tetap 9:16 (atau pakai -native untuk tetap 1080×1920).
    /// Argumen Unity -screen-width/-screen-height tetap dihormati.
    /// </summary>
    public static class ScreenSetup
    {
        public const int Width = 1080;
        public const int Height = 1920;

        public static void Apply(ClientSettings s)
        {
            if (Application.isEditor) return;
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-screen-height") >= 0 || Array.IndexOf(args, "-screen-width") >= 0) return;
            var (w, h) = WindowSize(Screen.currentResolution.height, s.nativeWindow);
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
        }

        /// <summary>Ukuran jendela 9:16 yang muat di layar setinggi <paramref name="displayHeight"/>.</summary>
        public static (int w, int h) WindowSize(int displayHeight, bool native)
        {
            if (native || displayHeight <= 0) return (Width, Height);
            // Sisakan ruang untuk taskbar dan judul jendela.
            var h = Mathf.Min(Height, displayHeight - 90);
            h = Mathf.Max(640, h - h % 16);
            return (h * 9 / 16, h);
        }
    }

    /// <summary>
    /// Letterbox kamera ke 9:16 bila jendela (misal Game view di editor) punya rasio lain, supaya
    /// komposisi sama persis dengan hasil siaran. HUD memakai bingkai 1080×1920 yang sama.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class AspectLetterbox : MonoBehaviour
    {
        private Camera cam;
        private int lastW;
        private int lastH;

        private void Awake() => cam = GetComponent<Camera>();

        private void Update()
        {
            if (Screen.width == lastW && Screen.height == lastH) return;
            lastW = Screen.width;
            lastH = Screen.height;
            const float target = ScreenSetup.Width / (float)ScreenSetup.Height;
            var aspect = lastH > 0 ? lastW / (float)lastH : target;
            if (Mathf.Abs(aspect - target) < 0.005f)
            {
                cam.rect = new Rect(0, 0, 1, 1);
            }
            else if (aspect > target)
            {
                var w = target / aspect;
                cam.rect = new Rect((1 - w) / 2, 0, w, 1);
            }
            else
            {
                var h = aspect / target;
                cam.rect = new Rect(0, (1 - h) / 2, 1, h);
            }
        }
    }
}
