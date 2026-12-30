using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CoachXuphir.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Setelan import SFX (<c>Assets/Audio/SFX/sfx/sfx_*.wav|mp3</c> dan <c>Assets/Audio/SFX/footsteps/footstep_wood_*.wav</c>):
    /// Decompress On Load, Preload, Force To Mono.
    /// </summary>
    public sealed class SfxImportRules : AssetPostprocessor
    {
        public const string Folder = "Assets/Audio/SFX/sfx/";
        public const string FootstepFolder = "Assets/Audio/SFX/footsteps/";

        public static bool Applies(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            path = path.Replace('\\', '/');
            var name = Path.GetFileName(path);
            var audio = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
            if (!audio) return false;
            if (path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase))
                return name.StartsWith("sfx_", StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', Folder.Length) < 0;
            if (path.StartsWith(FootstepFolder, StringComparison.OrdinalIgnoreCase))
                return name.StartsWith("footstep_", StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', FootstepFolder.Length) < 0;
            return false;
        }

        private void OnPreprocessAudio()
        {
            if (!Applies(assetPath)) return;
            Apply((AudioImporter)assetImporter);
        }

        public static bool Apply(AudioImporter imp)
        {
            var changed = false;
            if (!imp.forceToMono) { imp.forceToMono = true; changed = true; }
            var s = imp.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad || !s.preloadAudioData)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.preloadAudioData = true;
                imp.defaultSampleSettings = s;
                changed = true;
            }
            if (imp.loadInBackground) { imp.loadInBackground = false; changed = true; }
            return changed;
        }
    }

    /// <summary>
    /// Menyiapkan audio: SfxLibrary (id dari nama file tanpa "sfx_"), AudioMixer Master &gt; Voice, SFX (−6 dB), Music
    /// dengan volume grup di-expose dan Duck Volume sidechain dari Voice (SFX −4 dB, Music −8 dB, attack 50 ms,
    /// release 300 ms), dan memindahkan folder demo/ ke demo~ (diabaikan Unity, tidak masuk build).
    /// Otomatis saat editor dibuka bila aset belum ada; manual lewat menu Coach Xuphir → Audio.
    /// </summary>
    [InitializeOnLoad]
    public static class AudioSetup
    {
        public const string SfxFolder = "Assets/Audio/SFX/sfx";
        public const string DemoFolder = "Assets/Audio/SFX/demo";
        public const string FootstepFolder = "Assets/Audio/SFX/footsteps";
        /// <summary>Contoh suara (demo_*.wav) di footsteps/ dipindah ke sini: diabaikan Unity, tidak ikut build.</summary>
        public const string FootstepDemoFolder = FootstepFolder + "/demo~";
        public const string ResourcesDir = "Assets/CoachXuphir/Resources/CoachXuphir";
        public const string LibraryPath = ResourcesDir + "/SfxLibrary.asset";
        public const string MixerPath = ResourcesDir + "/CoachXuphirMixer.mixer";
        private const string SessionKey = "CoachXuphir.AudioSetup.v1";

        static AudioSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool(SessionKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool(SessionKey, true);
            if (!AssetDatabase.IsValidFolder(SfxFolder)) return;
            var lib = AssetDatabase.LoadAssetAtPath<SfxLibrary>(LibraryPath);
            var needs = lib == null || AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath) == null || AssetDatabase.IsValidFolder(DemoFolder) ||
                        lib.version < SfxLibrary.CurrentVersion || SfxId.All().Any(id => lib.Find(id) == null) ||
                        Directory.Exists(FootstepFolder) && Directory.GetFiles(FootstepFolder, "demo_*").Length > 0 ||
                        BuildFiles().Any(kv => lib.Find(kv.Key) == null || lib.Find(kv.Key).ClipCount < kv.Value.Count);
            if (needs) Run(false);
        }

        [MenuItem("Coach Xuphir/Audio/Siapkan SFX + Mixer")]
        public static void Menu() => Run(true);

        [MenuItem("Coach Xuphir/Audio/Buat Ulang Mixer")]
        public static void RebuildMixer()
        {
            AssetDatabase.DeleteAsset(MixerPath);
            Run(true);
        }

        /// <summary>Batch: <c>-executeMethod CoachXuphir.EditorTools.AudioSetup.BatchSetup</c>.</summary>
        public static void BatchSetup()
        {
            var ok = Run(false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool Run(bool dialog)
        {
            MoveDemoOut();
            ReimportSfx();
            var lib = BuildLibrary();
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            var ducks = lib != null && lib.mixerDucks;
            if (mixer == null)
            {
                mixer = BuildMixer(out ducks, out var log);
                Debug.Log("[CoachXuphir] AudioMixer: " + log);
            }
            if (lib != null && lib.mixerDucks != ducks)
            {
                lib.mixerDucks = ducks;
                EditorUtility.SetDirty(lib);
            }
            AssetDatabase.SaveAssets();
            var withClip = lib != null ? lib.entries.Count(e => e.ClipCount > 0) : 0;
            var msg = $"SfxLibrary {lib?.entries.Count ?? 0} id ({withClip} dengan klip), mixer {(mixer != null ? "ada" : "GAGAL")}, " +
                      $"ducking {(ducks ? "sidechain Duck Volume di mixer" : "dari kode")}.";
            Debug.Log("[CoachXuphir] Audio: " + msg);
            if (dialog) EditorUtility.DisplayDialog("Coach Xuphir: Audio", msg, "OK");
            return lib != null && mixer != null;
        }

        /// <summary>demo/ → demo~ (folder berakhiran ~ tidak di-import Unity, jadi tidak ikut build).</summary>
        public static void MoveDemoOut()
        {
            // footsteps/demo_*.wav → footsteps/demo~/ (rekaman contoh jalan masuk lalu keluar lesu, hanya untuk didengar).
            if (Directory.Exists(FootstepFolder))
            {
                var demos = Directory.GetFiles(FootstepFolder, "demo_*").Where(f => !f.EndsWith(".meta")).ToArray();
                if (demos.Length > 0)
                {
                    Directory.CreateDirectory(FootstepDemoFolder);
                    foreach (var f in demos)
                    {
                        var dst = Path.Combine(FootstepDemoFolder, Path.GetFileName(f));
                        if (File.Exists(dst)) File.Delete(f);
                        else File.Move(f, dst);
                        if (File.Exists(f + ".meta")) File.Delete(f + ".meta");
                    }
                    AssetDatabase.Refresh();
                    Debug.Log("[CoachXuphir] Audio: demo langkah kaki dipindah ke footsteps/demo~ (tidak masuk build).");
                }
            }

            var full = Path.GetFullPath(DemoFolder);
            if (!Directory.Exists(full)) return;
            var target = full + "~";
            if (Directory.Exists(target))
            {
                foreach (var f in Directory.GetFiles(full))
                {
                    var dst = Path.Combine(target, Path.GetFileName(f));
                    if (f.EndsWith(".meta")) File.Delete(f);
                    else if (!File.Exists(dst)) File.Move(f, dst);
                    else File.Delete(f);
                }
                Directory.Delete(full, true);
            }
            else
            {
                foreach (var meta in Directory.GetFiles(full, "*.meta", SearchOption.AllDirectories)) File.Delete(meta);
                Directory.Move(full, target);
            }
            if (File.Exists(full + ".meta")) File.Delete(full + ".meta");
            AssetDatabase.Refresh();
            Debug.Log("[CoachXuphir] Audio: folder demo dipindah ke demo~ (tidak di-import, tidak masuk build).");
        }

        private static string[] AudioFolders() =>
            new[] { SfxFolder, FootstepFolder }.Where(AssetDatabase.IsValidFolder).ToArray();

        private static void ReimportSfx()
        {
            var folders = AudioFolders();
            if (folders.Length == 0) return;
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", folders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!SfxImportRules.Applies(path)) continue;
                if (AssetImporter.GetAtPath(path) is AudioImporter imp && SfxImportRules.Apply(imp)) imp.SaveAndReimport();
            }
        }

        /// <summary>
        /// Id dari nama file: sfx_card_spin.wav → card_spin, sfx_door_open.mp3 → door_open,
        /// footstep_wood_07.wav → footstep_wood (varian bernomor = satu id dengan banyak klip).
        /// </summary>
        public static string IdOf(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith("sfx_", StringComparison.OrdinalIgnoreCase)) name = name.Substring(4);
            var cut = name.LastIndexOf('_');
            if (cut > 0 && cut < name.Length - 1 && name.Skip(cut + 1).All(char.IsDigit) && name.StartsWith("footstep_", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, cut);
            return name;
        }

        /// <summary>File audio per id (klip bervarian diurutkan menurut nama).</summary>
        private static Dictionary<string, List<AudioClip>> BuildFiles()
        {
            var files = new Dictionary<string, List<AudioClip>>();
            var folders = AudioFolders();
            if (folders.Length == 0) return files;
            foreach (var path in AssetDatabase.FindAssets("t:AudioClip", folders).Select(AssetDatabase.GUIDToAssetPath).Where(SfxImportRules.Applies).OrderBy(p => p, StringComparer.Ordinal))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;
                var id = IdOf(path);
                if (!files.TryGetValue(id, out var list)) files[id] = list = new List<AudioClip>();
                list.Add(clip);
            }
            return files;
        }

        public static SfxLibrary BuildLibrary()
        {
            Directory.CreateDirectory(ResourcesDir);
            var lib = AssetDatabase.LoadAssetAtPath<SfxLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SfxLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            var files = BuildFiles();
            var ids = SfxId.All().ToList();
            foreach (var id in files.Keys.OrderBy(k => k)) if (!ids.Contains(id)) ids.Add(id);
            var upgrade = lib.version < SfxLibrary.CurrentVersion;
            foreach (var id in ids)
            {
                var e = lib.Find(id);
                if (e == null)
                {
                    e = SfxLibrary.NewEntry(id);
                    lib.entries.Add(e);
                }
                else if (upgrade && (id == SfxId.FootstepWood || id == SfxId.DoorOpen))
                {
                    // v2: langkah kaki dan pintu dari placeholder menjadi klip asli, nilai bawaannya baru.
                    SfxLibrary.ApplyDefaults(e);
                }
                if (e.clips == null) e.clips = new List<AudioClip>();
                // Migrasi: klip tunggal lama → daftar klip.
                if (e.clip != null)
                {
                    if (!e.clips.Contains(e.clip)) e.clips.Insert(0, e.clip);
                    e.clip = null;
                }
                e.clips.RemoveAll(c => c == null);
                // Tambah klip yang belum ada (tidak pernah menghapus pilihan manual di Inspector).
                if (files.TryGetValue(id, out var found))
                    foreach (var c in found)
                        if (!e.clips.Contains(c)) e.clips.Add(c);
                // TODO(audio): door_close belum punya file; entri tetap ada dengan klip kosong dan dilewati tanpa error.
                e.placeholder = SfxId.Placeholders.Contains(id) && e.ClipCount == 0;
            }
            lib.version = SfxLibrary.CurrentVersion;
            EditorUtility.SetDirty(lib);
            return lib;
        }

        // --- AudioMixer (API editor internal Unity lewat reflection) ---------------------------------

        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static Type T(string name) => typeof(Editor).Assembly.GetType("UnityEditor.Audio." + name) ??
                                              AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.Audio." + name)).FirstOrDefault(t => t != null);

        private static object Call(object target, string method, params object[] args)
        {
            var type = target as Type ?? target.GetType();
            var m = type.GetMethods(All).FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
            if (m == null) throw new MissingMethodException(type.Name, method);
            return m.Invoke(target is Type ? null : target, args);
        }

        private static object Get(object target, string prop)
        {
            var p = target.GetType().GetProperty(prop, All);
            if (p != null) return p.GetValue(target);
            var f = target.GetType().GetField(prop, All);
            if (f != null) return f.GetValue(target);
            throw new MissingMemberException(target.GetType().Name, prop);
        }

        private static void Set(object target, string prop, object value)
        {
            var p = target.GetType().GetProperty(prop, All);
            if (p != null) { p.SetValue(target, value); return; }
            var f = target.GetType().GetField(prop, All);
            if (f != null) { f.SetValue(target, value); return; }
            throw new MissingMemberException(target.GetType().Name, prop);
        }

        public static AudioMixer BuildMixer(out bool ducks, out string log)
        {
            ducks = false;
            var sb = new StringBuilder();
            object mixer;
            try
            {
                var ctrl = T("AudioMixerController");
                mixer = Call(ctrl, "CreateMixerControllerAtPath", MixerPath);
                if (mixer == null) throw new Exception("CreateMixerControllerAtPath null");
            }
            catch (Exception e)
            {
                log = "tidak bisa membuat mixer: " + Inner(e).Message;
                return null;
            }

            var master = Get(mixer, "masterGroup");
            var snapshot = Get(mixer, "TargetSnapshot") ?? Get(mixer, "startSnapshot");
            var groups = new Dictionary<string, object>();
            try
            {
                foreach (var name in new[] { AudioMix.VoiceGroup, AudioMix.SfxGroup, AudioMix.MusicGroup })
                {
                    var g = Call(mixer, "CreateNewGroup", name, false);
                    Call(mixer, "AddChildToParent", g, master);
                    groups[name] = g;
                }
                Call(groups[AudioMix.SfxGroup], "SetValueForVolume", mixer, snapshot, AudioMix.SfxBaseDb);
                sb.Append("grup Voice/SFX/Music; SFX −6 dB; ");
            }
            catch (Exception e)
            {
                log = sb + "grup gagal: " + Inner(e).Message;
                Save(mixer);
                return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            }

            try
            {
                Expose(mixer, groups[AudioMix.VoiceGroup], AudioMix.VoiceParam);
                Expose(mixer, groups[AudioMix.SfxGroup], AudioMix.SfxParam);
                Expose(mixer, groups[AudioMix.MusicGroup], AudioMix.MusicParam);
                sb.Append("volume di-expose; ");
            }
            catch (Exception e)
            {
                sb.Append("expose gagal: " + Inner(e).Message + "; ");
            }

            try
            {
                var duckSfx = AddEffect(mixer, groups[AudioMix.SfxGroup], "Duck Volume", 0);
                var duckMusic = AddEffect(mixer, groups[AudioMix.MusicGroup], "Duck Volume", 0);
                SetDuck(mixer, snapshot, duckSfx, AudioMix.SfxDuckDb, sb);
                SetDuck(mixer, snapshot, duckMusic, AudioMix.MusicDuckDb, sb);
                var voice = groups[AudioMix.VoiceGroup];
                var n = ((Array)Get(voice, "effects")).Length;
                var sendSfx = AddEffect(mixer, voice, "Send", n);
                var sendMusic = AddEffect(mixer, voice, "Send", n + 1);
                Set(sendSfx, "sendTarget", duckSfx);
                Set(sendMusic, "sendTarget", duckMusic);
                Call(sendSfx, "SetValueForMixLevel", mixer, snapshot, 0f);
                Call(sendMusic, "SetValueForMixLevel", mixer, snapshot, 0f);
                ducks = true;
                sb.Append("Duck Volume sidechain dari Voice.");
            }
            catch (Exception e)
            {
                sb.Append("ducking mixer gagal (" + Inner(e).Message + "), memakai ducking dari kode.");
            }
            Save(mixer);
            log = sb.ToString();
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }

        private static void Save(object mixer)
        {
            EditorUtility.SetDirty((Object)mixer);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(MixerPath);
        }

        private static Exception Inner(Exception e) => e is TargetInvocationException t && t.InnerException != null ? t.InnerException : e;

        private static void Expose(object mixer, object group, string name)
        {
            var guid = Call(group, "GetGUIDForVolume");
            var pathType = T("AudioGroupParameterPath");
            var path = Activator.CreateInstance(pathType, All, null, new[] { group, guid }, null);
            Call(mixer, "AddExposedParameter", path);
            var arr = (Array)Get(mixer, "exposedParameters");
            for (var i = 0; i < arr.Length; i++)
            {
                var p = arr.GetValue(i);
                if (!Equals(Get(p, "guid"), guid)) continue;
                Set(p, "name", name);
                arr.SetValue(p, i);
            }
            Set(mixer, "exposedParameters", arr);
        }

        private static object AddEffect(object mixer, object group, string effectName, int index)
        {
            var effType = T("AudioMixerEffectController");
            var eff = Activator.CreateInstance(effType, All, null, new object[] { effectName }, null);
            Call(eff, "PreallocateGUIDs");
            Call(mixer, "AddNewSubAsset", eff, false);
            Call(group, "InsertEffect", eff, index);
            return eff;
        }

        /// <summary>
        /// Duck Volume: threshold −30 dB, ratio dipilih supaya suara Coach (±−16 dBFS) menurunkan grup kira-kira
        /// <paramref name="depthDb"/>; attack 50 ms, release 300 ms.
        /// </summary>
        private static void SetDuck(object mixer, object snapshot, object eff, float depthDb, StringBuilder sb)
        {
            const float threshold = -30f;
            const float voiceLevel = -16f;
            var excess = voiceLevel - threshold;
            var ratio = excess / Mathf.Max(0.1f, excess - Mathf.Abs(depthDb));
            var defs = Definitions("Duck Volume");
            float Scale(string param, float value)
            {
                // Ratio disimpan dalam persen di sebagian versi Unity (200 = 2:1).
                if (param == "Ratio" && defs.TryGetValue(param, out var r) && r.max > 50f) return value * 100f;
                return value;
            }
            void P(string param, float value)
            {
                Call(eff, "SetValueForParameter", mixer, snapshot, param, Scale(param, value));
            }
            P("Threshold", threshold);
            P("Ratio", ratio);
            P("Attack Time", AudioMix.DuckAttack * 1000f);
            P("Release Time", AudioMix.DuckRelease * 1000f);
            P("Make-up Gain", 0f);
            if (defs.ContainsKey("Knee")) P("Knee", 0f);
            sb.Append($"duck {depthDb:0} dB (ratio {ratio:0.00}); ");
        }

        private static Dictionary<string, (float min, float max)> Definitions(string effect)
        {
            var map = new Dictionary<string, (float, float)>();
            try
            {
                var t = T("MixerEffectDefinitions");
                var arr = (Array)Call(t, "GetEffectParameters", effect);
                foreach (var d in arr)
                    map[(string)Get(d, "name")] = ((float)Get(d, "minRange"), (float)Get(d, "maxRange"));
            }
            catch
            {
                // Definisi tidak terbaca: pakai nilai apa adanya.
            }
            return map;
        }
    }
}
