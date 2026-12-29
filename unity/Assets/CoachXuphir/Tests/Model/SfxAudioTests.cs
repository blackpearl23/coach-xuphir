using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoachXuphir.Core;
using CoachXuphir.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>Paket SFX chiptune: SfxLibrary, setelan import, AudioMixer (grup, level, ducking), dan pool SfxPlayer.</summary>
    public class SfxAudioTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        private static SfxLibrary Library()
        {
            var lib = AssetDatabase.LoadAssetAtPath<SfxLibrary>(AudioSetup.LibraryPath);
            Assert.IsNotNull(lib, "SfxLibrary belum dibuat (Coach Xuphir → Audio → Siapkan SFX + Mixer)");
            return lib;
        }

        [Test]
        public void Semua_id_punya_klip_kecuali_door_close()
        {
            var lib = Library();
            CollectionAssert.AreEqual(new[] { SfxId.DoorClose }, SfxId.Placeholders);
            foreach (var id in SfxId.All())
            {
                var e = lib.Find(id);
                Assert.IsNotNull(e, "id tidak ada di SfxLibrary: " + id);
                Assert.IsNull(e.clip, "klip lama sudah dipindah ke clips: " + id);
                if (SfxId.Placeholders.Contains(id))
                {
                    Assert.IsTrue(e.placeholder || e.ClipCount > 0, id);
                    continue;
                }
                Assert.Greater(e.ClipCount, 0, "klip kosong: " + id);
                Assert.IsFalse(e.placeholder, id);
                if (id != SfxId.FootstepWood) Assert.AreEqual("sfx_" + id, e.First.name, "id = nama file tanpa sfx_");
            }
            // 25 chiptune + door_open + footstep_wood.
            Assert.AreEqual(27, lib.entries.Count(e => e.ClipCount > 0));
            Assert.AreEqual(SfxLibrary.CurrentVersion, lib.version);
            Assert.AreEqual(Resources.Load<SfxLibrary>(SfxLibrary.ResourcePath), lib, "dimuat dari Resources saat runtime");
        }

        [Test]
        public void Tidak_ada_id_duplikat()
        {
            var ids = Library().entries.Select(e => e.id).ToList();
            CollectionAssert.AllItemsAreUnique(ids);
            CollectionAssert.IsSubsetOf(SfxId.All().ToList(), ids);
        }

        [Test]
        public void Pitch_acak_dan_cooldown_sesuai_permintaan()
        {
            var lib = Library();
            Assert.AreEqual(0.08f, lib.Find(SfxId.OvrCounterTick).pitchRange, 1e-4);
            Assert.AreEqual(0.03f, lib.Find(SfxId.OvrCounterTick).cooldown, 1e-4);
            Assert.AreEqual(0.04f, lib.Find(SfxId.StatTick).pitchRange, 1e-4);
            Assert.AreEqual(0.05f, lib.Find(SfxId.StatTick).cooldown, 1e-4);
            Assert.AreEqual(0f, lib.Find(SfxId.CardSpin).pitchRange);
        }

        [Test]
        public void Footstep_wood_11_klip_pitch_volume_acak_cooldown_per_avatar()
        {
            var e = Library().Find(SfxId.FootstepWood);
            Assert.AreEqual(11, e.ClipCount, "footstep_wood_01..11");
            var names = Enumerable.Range(0, e.ClipCount).Select(i => e.ClipAt(i).name).ToList();
            CollectionAssert.AreEqual(Enumerable.Range(1, 11).Select(i => $"footstep_wood_{i:00}").ToList(), names);
            Assert.AreEqual(0.06f, e.pitchRange, 1e-4, "pitch 0,94–1,06");
            Assert.AreEqual(1f, e.volume, 1e-4);
            Assert.AreEqual(0.15f, e.volumeRandom, 1e-4, "volume 0,85–1,0");
            Assert.AreEqual(0.12f, e.cooldown, 1e-4);
            Assert.IsTrue(e.cooldownPerSource, "cooldown per avatar, bukan global");
            var door = Library().Find(SfxId.DoorOpen);
            Assert.AreEqual(1, door.ClipCount);
            Assert.AreEqual("sfx_door_open", door.First.name);
            Assert.AreEqual(0.9f, door.volume, 1e-4);
        }

        [Test]
        public void PickNext_tidak_pernah_klip_sama_dua_kali_berturut_turut_1000_percobaan()
        {
            var rng = new System.Random(1234);
            var last = -1;
            var seen = new HashSet<int>();
            for (var i = 0; i < 1000; i++)
            {
                var r = (float)rng.NextDouble();
                if (i % 97 == 0) r = 0f;
                if (i % 89 == 0) r = 0.999999f;
                var next = SfxLibrary.PickNext(11, last, r);
                Assert.That(next, Is.InRange(0, 10));
                Assert.AreNotEqual(last, next, "percobaan " + i);
                seen.Add(next);
                last = next;
            }
            Assert.AreEqual(11, seen.Count, "semua 11 klip terpakai");
            Assert.AreEqual(0, SfxLibrary.PickNext(1, 0, 0.5f), "satu klip: selalu 0");
        }

        [Test]
        public void SfxPlayer_footstep_acak_tanpa_ulang_1000_kali()
        {
            var p = Player();
            var e = p.library.Find(SfxId.FootstepWood);
            var sources = p.GetComponents<AudioSource>();
            AudioClip prev = null;
            var last = -1;
            for (var i = 0; i < 1000; i++)
            {
                // Sumber berbeda tiap kali: cooldown per avatar tidak menahan (Time.time tidak maju di Edit Mode).
                Assert.IsTrue(p.PlayFrom(SfxId.FootstepWood, i, 1f, 0f), "percobaan " + i);
                var idx = p.LastClipIndex(SfxId.FootstepWood);
                Assert.AreNotEqual(last, idx, "klip sama dua kali berturut-turut di percobaan " + i);
                var clip = e.ClipAt(idx);
                Assert.AreNotSame(prev, clip);
                Assert.IsTrue(sources.Any(s => s.clip == clip), "klip terpilih benar-benar dipasang");
                prev = clip;
                last = idx;
            }
        }

        [Test]
        public void Cooldown_footstep_per_avatar_Double_Scout_dua_langkah()
        {
            var p = Player();
            Assert.IsTrue(p.PlayFrom(SfxId.FootstepWood, 1, 1f, -0.3f), "avatar 1");
            Assert.IsTrue(p.PlayFrom(SfxId.FootstepWood, 2, 1f, 0.3f), "avatar 2 tetap terdengar (bukan cooldown global)");
            Assert.IsFalse(p.PlayFrom(SfxId.FootstepWood, 1, 1f, 0f), "avatar 1 lagi dalam 0,12 dtk: ditahan");
            Assert.AreEqual(1, p.SkippedCooldown);
            var panned = p.GetComponents<AudioSource>().Where(s => s.isPlaying || s.clip != null).Select(s => s.panStereo).ToList();
            CollectionAssert.Contains(panned, -0.3f);
            CollectionAssert.Contains(panned, 0.3f);
        }

        [Test]
        public void Door_close_kosong_dilewati_tanpa_error()
        {
            var p = Player();
            var e = p.library.Find(SfxId.DoorClose);
            Assert.IsNotNull(e, "entri door_close ada (klip menyusul tanpa ubah kode)");
            if (e.ClipCount > 0) Assert.Ignore("door_close sudah punya klip");
            Assert.IsTrue(e.placeholder);
            Assert.IsFalse(p.Has(SfxId.DoorClose));
            Assert.AreEqual(0f, p.ClipLength(SfxId.DoorClose));
            Assert.DoesNotThrow(() =>
            {
                Assert.IsFalse(p.Play(SfxId.DoorClose));
                p.PlayAt(SfxId.DoorClose, 0.2f);
                Assert.IsFalse(p.PlayFrom(SfxId.DoorClose, 3));
                SfxPlayer.TryPlayIfIdle(SfxId.DoorClose);
                p.Stop(SfxId.DoorClose);
            });
            Assert.AreEqual(SfxPlayer.Instance == p ? 3 : 2, p.SkippedEmpty, "Play + PlayFrom (+ TryPlayIfIdle bila p = Instance)");
            Assert.AreEqual(0.8f, RoomView.DoorCloseSeconds, 1e-4, "tutup 0,8 dtk sampai klipnya ada");
        }

        [Test]
        public void Animasi_buka_pintu_mengikuti_panjang_klip_door_open()
        {
            var clip = Library().Find(SfxId.DoorOpen).First;
            Assert.IsNotNull(clip);
            Assert.That(clip.length, Is.InRange(1.0f, 2.0f), "klip pintu ±1,5 dtk");
            Assert.AreEqual(clip.length, RoomView.DoorOpenSeconds, 1e-3);
        }

        [Test]
        public void Pan_stereo_dari_posisi_X_di_layar()
        {
            Assert.AreEqual(-0.3f, AvatarFootsteps.PanFromViewport(0f), 1e-4);
            Assert.AreEqual(0f, AvatarFootsteps.PanFromViewport(0.5f), 1e-4);
            Assert.AreEqual(0.3f, AvatarFootsteps.PanFromViewport(1f), 1e-4);
            Assert.AreEqual(0.3f, AvatarFootsteps.PanFromViewport(1.7f), 1e-4, "di luar layar tetap ±0,3");
            Assert.AreEqual(Mathf.Pow(10f, -4f / 20f), AvatarFootsteps.SadGain, 1e-4, "Lesu −4 dB");
        }

        [Test]
        public void Wav_diimport_decompress_preload_mono_dan_demo_tidak_di_Assets()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioSetup.SfxFolder });
            Assert.AreEqual(26, guids.Length, "25 wav chiptune + sfx_door_open.mp3");
            var steps = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioSetup.FootstepFolder });
            Assert.AreEqual(11, steps.Length, "footstep_wood_01..11 (demo tidak ikut)");
            foreach (var g in guids.Concat(steps))
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                Assert.IsTrue(SfxImportRules.Applies(path), path);
                var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(imp.forceToMono, path);
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, imp.defaultSampleSettings.loadType, path);
                Assert.IsTrue(imp.defaultSampleSettings.preloadAudioData, path);
            }
            Assert.IsFalse(AssetDatabase.IsValidFolder(AudioSetup.DemoFolder), "folder demo/ tidak boleh di-import (ikut build)");
            Assert.IsEmpty(AssetDatabase.FindAssets("demo_ t:AudioClip"), "wav demo tidak boleh ada di Assets");
            Assert.IsTrue(Directory.Exists(Path.GetFullPath(AudioSetup.DemoFolder + "~")), "demo~ tetap tersimpan untuk didengar");
            Assert.IsTrue(File.Exists(Path.GetFullPath(AudioSetup.FootstepDemoFolder + "/demo_jalan_masuk_lalu_keluar_lesu.wav")),
                "demo langkah kaki di footsteps/demo~ (tidak masuk build)");
            Assert.IsEmpty(Directory.GetFiles(Path.GetFullPath(AudioSetup.FootstepFolder), "demo_*"), "tidak ada demo di folder footsteps yang di-import");
        }

        [Test]
        public void Mixer_Master_Voice_SFX_Music_dengan_SFX_6dB_di_bawah_Voice()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioSetup.MixerPath);
            Assert.IsNotNull(mixer, "AudioMixer belum dibuat");
            var master = mixer.FindMatchingGroups("Master").FirstOrDefault(g => g.name == "Master");
            Assert.IsNotNull(master);
            foreach (var name in new[] { AudioMix.VoiceGroup, AudioMix.SfxGroup, AudioMix.MusicGroup })
            {
                var g = mixer.FindMatchingGroups(name).FirstOrDefault(x => x.name == name);
                Assert.IsNotNull(g, "grup " + name);
            }
            Assert.IsTrue(mixer.GetFloat(AudioMix.VoiceParam, out var v), "VoiceVolume di-expose");
            Assert.IsTrue(mixer.GetFloat(AudioMix.SfxParam, out var s), "SfxVolume di-expose");
            Assert.IsTrue(mixer.GetFloat(AudioMix.MusicParam, out _), "MusicVolume di-expose");
            Assert.AreEqual(-6f, s - v, 0.01f, "SFX −6 dB di bawah Voice");
            Assert.AreEqual(Resources.Load<AudioMixer>(AudioMix.ResourcePath), mixer, "dimuat dari Resources saat runtime");
        }

        [Test]
        public void Mixer_men_duck_SFX_dan_Music_dari_Voice()
        {
            var lib = Library();
            Assert.IsTrue(lib.mixerDucks, "Duck Volume sidechain dibuat di mixer");
            var text = File.ReadAllText(Path.GetFullPath(AudioSetup.MixerPath));
            Assert.AreEqual(2, CountOf(text, "m_EffectName: Duck Volume"), "Duck Volume di SFX dan Music");
            Assert.AreEqual(2, CountOf(text, "m_EffectName: Send"), "2 Send dari Voice");
        }

        private static int CountOf(string s, string sub)
        {
            var n = 0;
            for (var i = s.IndexOf(sub, StringComparison.Ordinal); i >= 0; i = s.IndexOf(sub, i + 1, StringComparison.Ordinal)) n++;
            return n;
        }

        [Test]
        public void Volume_slider_dikalikan_level_dasar()
        {
            try
            {
                AudioMix.SetVolumes(0.5f, 0.5f, 0.25f);
                Assert.AreEqual(20f * Mathf.Log10(0.5f), AudioMix.TargetDb(AudioMix.VoiceParam), 0.01f);
                Assert.AreEqual(-6f + 20f * Mathf.Log10(0.5f), AudioMix.TargetDb(AudioMix.SfxParam), 0.01f);
                Assert.AreEqual(20f * Mathf.Log10(0.25f), AudioMix.TargetDb(AudioMix.MusicParam), 0.01f);
                AudioMix.SetVolumes(0, 1, 1);
                Assert.AreEqual(-80f, AudioMix.TargetDb(AudioMix.VoiceParam), 0.01f, "slider 0 = senyap");
            }
            finally
            {
                AudioMix.SetVolumes(1, 1, 1);
            }
        }

        private SfxPlayer Player()
        {
            var go = new GameObject("SfxUji");
            created.Add(go);
            var p = go.AddComponent<SfxPlayer>();
            p.EnsureInit(); // Awake tidak dipanggil di Edit Mode
            return p;
        }

        [Test]
        public void Pool_12_AudioSource_2D_di_grup_SFX_tanpa_sumber_baru_saat_Play()
        {
            var p = Player();
            var sources = p.GetComponents<AudioSource>();
            Assert.AreEqual(SfxPlayer.PoolSize, sources.Length);
            Assert.AreEqual(12, sources.Length);
            var group = AudioMix.Group(AudioMix.SfxGroup);
            Assert.IsNotNull(group);
            foreach (var s in sources)
            {
                Assert.AreEqual(0f, s.spatialBlend);
                Assert.AreEqual(group, s.outputAudioMixerGroup);
            }
            foreach (var id in SfxId.All()) p.Play(id);
            for (var i = 0; i < 40; i++) p.Play(SfxId.CardSpin);
            Assert.AreEqual(12, p.GetComponents<AudioSource>().Length, "tidak ada AudioSource baru");
        }

        [Test]
        public void Play_tanpa_alokasi_GC()
        {
            var p = Player();
            p.Play(SfxId.CardSpin); // pemanasan (JIT)
            p.Stop(SfxId.CardSpin);
            p.PlayAt(SfxId.TierStamp, 0.5f);
            p.Stop(SfxId.TierStamp);
            p.PlayFrom(SfxId.FootstepWood, 0, 1f, 0.2f);
            p.PlayFrom(SfxId.FootstepWood, 1, 1f, 0.2f);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                p.Play(SfxId.CardSpin);
                p.PlayFrom(SfxId.FootstepWood, i & 1, 1f, 0.2f);
                p.PlayAt(SfxId.TierStamp, 1f);
                p.Stop(SfxId.TierStamp);
            }
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes, "alokasi per Play");
        }

        [Test]
        public void Cooldown_mencegah_tick_menumpuk_dan_placeholder_dilewati()
        {
            var p = Player();
            Assert.IsTrue(p.Play(SfxId.StatTick));
            Assert.IsFalse(p.Play(SfxId.StatTick), "stat_tick cooldown 0,05 dtk");
            Assert.AreEqual(1, p.SkippedCooldown);
            Assert.IsFalse(p.Play(SfxId.DoorClose), "door_close belum ada klip");
            Assert.IsFalse(p.Play("tidak_ada"));
            Assert.AreEqual(1, p.SkippedEmpty);
            Assert.IsTrue(p.Play(SfxId.CardSpin));
        }
    }
}
