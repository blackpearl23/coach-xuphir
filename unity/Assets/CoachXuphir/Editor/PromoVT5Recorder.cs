#if COACH_RECORDER
using System;
using System.Globalization;
using System.IO;
using CoachXuphir.Promo;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Merekam video promo VT 5 dengan Unity Recorder: 1080×1920, 30 fps tetap, MP4 H.264, tepat 1800 frame
    /// per hook. Audio promo dicampur deterministik oleh PromoAudioMix (sampel per sampel dari timeline) dan
    /// ditulis ke WAV; tools/vt5 menggabungkannya ke MP4 sebagai AAC dengan ffmpeg, jadi sinkron tidak
    /// bergantung pada kecepatan render editor.
    ///
    /// Command line (non-batch, perlu GPU):
    ///   Unity -projectPath unity -executeMethod CoachXuphir.EditorTools.PromoVT5Recorder.Cli -promoHooks A,B,C -promoOut &lt;folder&gt;
    /// </summary>
    [InitializeOnLoad]
    public static class PromoVT5Recorder
    {
        private const string KeyQueue = "PromoVT5.queue";
        private const string KeyOut = "PromoVT5.out";
        private const string KeyCli = "PromoVT5.cli";
        private const string KeyCurrent = "PromoVT5.current";
        private const string KeyStarted = "PromoVT5.started";

        private static RecorderController controller;
        private static bool rolled;
        private static int rollFrame;
        private static double playSince;

        static PromoVT5Recorder()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("Coach Xuphir/Promo VT5/Rekam hook A, B, C (recordings/vt5/raw)")]
        public static void RecordMenu() => Begin("A,B,C", DefaultOut(), false);

        [MenuItem("Coach Xuphir/Promo VT5/Rekam hook A saja")]
        public static void RecordAMenu() => Begin("A", DefaultOut(), false);

        public static void Cli()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string def)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : def;
            }
            Begin(Arg("-promoHooks", "A,B,C"), Arg("-promoOut", DefaultOut()), true);
        }

        private static string DefaultOut() => Path.GetFullPath(Path.Combine(PromoTimeline.DefaultRepoRoot(), "recordings", "vt5", "raw"));

        private static void Begin(string hooks, string outDir, bool cli)
        {
            Directory.CreateDirectory(outDir);
            SessionState.SetString(KeyQueue, hooks);
            SessionState.SetString(KeyOut, outDir);
            SessionState.SetBool(KeyCli, cli);
            EditorSceneManager.OpenScene(PromoVT5Setup.ScenePath);
            Next();
        }

        private static void Next()
        {
            var queue = SessionState.GetString(KeyQueue, "");
            if (string.IsNullOrEmpty(queue))
            {
                Debug.Log("[PromoVT5Recorder] semua hook selesai");
                if (SessionState.GetBool(KeyCli, false)) EditorApplication.Exit(0);
                return;
            }
            var parts = queue.Split(',');
            var hook = parts[0].Trim();
            SessionState.SetString(KeyQueue, string.Join(",", parts, 1, parts.Length - 1));
            SessionState.SetString(KeyCurrent, hook);
            SessionState.SetBool(KeyStarted, true);
            Environment.SetEnvironmentVariable("XUPHIR_PROMO_WAIT", "1");
            Environment.SetEnvironmentVariable("XUPHIR_PROMO_MUTE", "1");
            Environment.SetEnvironmentVariable("XUPHIR_PROMO_HOOK", hook);
            Environment.SetEnvironmentVariable("XUPHIR_PROMO_OUT", SessionState.GetString(KeyOut, DefaultOut()));
            Debug.Log($"[PromoVT5Recorder] hook {hook}: masuk Play");
            EditorApplication.isPlaying = true;
        }

        private static void Fail(string why)
        {
            Debug.LogError("[PromoVT5Recorder] " + why);
            File.AppendAllText(Path.Combine(SessionState.GetString(KeyOut, DefaultOut()), "recorder_errors.txt"), DateTime.Now.ToString("s") + " " + why + "\n");
            StopController();
            SessionState.SetString(KeyQueue, "");
            if (SessionState.GetBool(KeyCli, false)) EditorApplication.Exit(1);
            else EditorApplication.isPlaying = false;
        }

        private static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode)
            {
                rolled = false;
                playSince = EditorApplication.timeSinceStartup;
            }
            if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(KeyStarted, false))
            {
                SessionState.SetBool(KeyStarted, false);
                // Antrean habis: keluar sekarang juga (delayCall bisa tidak terpicu bila editor tidak fokus).
                if (string.IsNullOrEmpty(SessionState.GetString(KeyQueue, "")))
                {
                    Next();
                    return;
                }
                EditorApplication.delayCall += Next;
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || !SessionState.GetBool(KeyStarted, false)) return;
            var d = PromoDirector.Instance;
            if (d != null && d == waitingFor) return;
            if (d == null && waitingFor != null) return;
            waitingFor = null;
            if (!rolled)
            {
                if (d != null && d.FailReason != null)
                {
                    Fail(d.FailReason);
                    return;
                }
                if (EditorApplication.timeSinceStartup - playSince > 180)
                {
                    Fail("PromoDirector tidak siap dalam 180 detik");
                    return;
                }
                if (d == null || !d.Ready) return;
                StartController(d);
                d.Roll();
                rollFrame = Time.frameCount;
                rolled = true;
                return;
            }
            if (d == null)
            {
                Fail("PromoDirector hilang saat merekam");
                return;
            }
            if (!d.Finished) return;
            StopController();
            var hook = SessionState.GetString(KeyCurrent, "?");
            var meta = Path.Combine(SessionState.GetString(KeyOut, DefaultOut()), $"VT5_hook{hook}_recorder.json");
            File.WriteAllText(meta, string.Format(CultureInfo.InvariantCulture,
                "{{\"hook\":\"{0}\",\"rollFrame\":{1},\"frames\":{2},\"fps\":{3}}}\n", hook, rollFrame, d.Frame, d.Timeline.Fps));
            Debug.Log($"[PromoVT5Recorder] hook {hook} selesai ({d.Frame} frame)");
            // Hook berikutnya direkam di sesi Play yang sama (scene dimuat ulang): editor yang tidak fokus
            // bisa berhenti berdetak di Edit Mode, sedangkan Play Mode tetap jalan (runInBackground).
            var queue = SessionState.GetString(KeyQueue, "");
            if (!string.IsNullOrEmpty(queue))
            {
                var parts = queue.Split(',');
                var next = parts[0].Trim();
                SessionState.SetString(KeyQueue, string.Join(",", parts, 1, parts.Length - 1));
                SessionState.SetString(KeyCurrent, next);
                Environment.SetEnvironmentVariable("XUPHIR_PROMO_HOOK", next);
                rolled = false;
                waitingFor = d;
                playSince = EditorApplication.timeSinceStartup;
                Debug.Log($"[PromoVT5Recorder] hook {next}: muat ulang scene");
                EditorSceneManager.LoadSceneInPlayMode(PromoVT5Setup.ScenePath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                return;
            }
            SessionState.SetBool(KeyStarted, false);
            Debug.Log("[PromoVT5Recorder] semua hook selesai");
            if (SessionState.GetBool(KeyCli, false)) EditorApplication.Exit(0);
            else EditorApplication.isPlaying = false;
        }

        /// <summary>Director hook sebelumnya: diabaikan sampai scene baru membuat director baru.</summary>
        private static PromoDirector waitingFor;

        private static void StartController(PromoDirector d)
        {
            var outDir = SessionState.GetString(KeyOut, DefaultOut());
            var hook = SessionState.GetString(KeyCurrent, "A");
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = "VT5_hook" + hook;
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
            };
            movie.CaptureAudio = false;
            movie.ImageInputSettings = new GameViewInputSettings
            {
                OutputWidth = d.Timeline.Width,
                OutputHeight = d.Timeline.Height,
            };
            movie.OutputFile = Path.Combine(outDir, "VT5_hook" + hook + "_video").Replace('\\', '/');
            settings.AddRecorderSettings(movie);
            settings.SetRecordModeToManual();
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.FrameRate = d.Timeline.Fps;
            settings.CapFrameRate = true;
            controller = new RecorderController(settings);
            controller.PrepareRecording();
            if (!controller.StartRecording()) Fail("Recorder gagal mulai");
        }

        private static void StopController()
        {
            if (controller != null && controller.IsRecording()) controller.StopRecording();
            controller = null;
        }
    }
}
#endif
