using System;
using System.IO;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Pengaturan klien display. Urutan prioritas (yang belakang menimpa):
    /// bawaan → display.json → variabel lingkungan XUPHIR_SERVER → argumen baris perintah.
    /// display.json dicari di folder exe (build) atau folder project unity/ (editor).
    /// </summary>
    [Serializable]
    public sealed class ClientSettings
    {
        public string server = "http://127.0.0.1:7420";
        public int targetFps = 60;
        public bool showDebug;
        /// <summary>Paksa jendela 1080×1920 walau lebih tinggi dari layar.</summary>
        public bool nativeWindow;
        /// <summary>Volume awal grup mixer 0..1 (sebelum Operator Panel mengirim audio.volume).</summary>
        public float voiceVolume = 1f;
        public float sfxVolume = 1f;
        public float musicVolume = 1f;
        /// <summary>Tulis tipe setiap pesan server ke Console ("WS ← queue.update"). Matikan dengan -quietLog.</summary>
        public bool logMessages = true;

        public static string FilePath => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "display.json");

        public static ClientSettings Load()
        {
            var s = new ClientSettings();
            try
            {
                if (File.Exists(FilePath)) s.Apply(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[settings] display.json tidak bisa dibaca: {e.Message}");
            }
            var env = Environment.GetEnvironmentVariable("XUPHIR_SERVER");
            if (!string.IsNullOrWhiteSpace(env)) s.server = env.Trim();
            s.ApplyArgs(Environment.GetCommandLineArgs());
            return s;
        }

        public void Apply(string json)
        {
            var o = Json.Parse(json).AsObj();
            if (o == null) return;
            server = o.Str("server", server);
            targetFps = o.Int("targetFps", targetFps);
            showDebug = o.Bool("showDebug", showDebug);
            nativeWindow = o.Bool("nativeWindow", nativeWindow);
            voiceVolume = (float)o.Num("voiceVolume", voiceVolume);
            sfxVolume = (float)o.Num("sfxVolume", sfxVolume);
            musicVolume = (float)o.Num("musicVolume", musicVolume);
            logMessages = o.Bool("logMessages", logMessages);
        }

        public void ApplyArgs(string[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                var a = args[i];
                // -gameServer juga aman di Unity Editor (Editor memakai -server sendiri untuk cluster rendering).
                if ((a == "-server" || a == "--server" || a == "-gameServer" || a == "--gameServer") && i + 1 < args.Length) server = args[++i];
                else if (a == "-debug" || a == "--debug") showDebug = true;
                else if (a == "-native" || a == "--native") nativeWindow = true;
                else if (a == "-quietLog" || a == "--quietLog") logMessages = false;
                else if ((a == "-fps" || a == "--fps") && i + 1 < args.Length && int.TryParse(args[++i], out var fps)) targetFps = fps;
            }
        }
    }
}
