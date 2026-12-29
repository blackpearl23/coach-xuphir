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
        public void Semua_id_punya_klip_kecuali_3_placeholder()
        {
            var lib = Library();
            foreach (var id in SfxId.All())
            {
                var e = lib.Find(id);
                Assert.IsNotNull(e, "id tidak ada di SfxLibrary: " + id);
                if (SfxId.Placeholders.Contains(id))
                {
                    Assert.IsTrue(e.placeholder || e.clip != null, id);
                    continue;
                }
                Assert.IsNotNull(e.clip, "klip kosong: " + id);
                Assert.AreEqual("sfx_" + id, e.clip.name, "id = nama file tanpa sfx_");
            }
            Assert.AreEqual(25, lib.entries.Count(e => e.clip != null));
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
        public void Wav_diimport_decompress_preload_mono_dan_demo_tidak_di_Assets()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioSetup.SfxFolder });
            Assert.AreEqual(25, guids.Length);
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(imp.forceToMono, path);
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, imp.defaultSampleSettings.loadType, path);
                Assert.IsTrue(imp.defaultSampleSettings.preloadAudioData, path);
            }
            Assert.IsFalse(AssetDatabase.IsValidFolder(AudioSetup.DemoFolder), "folder demo/ tidak boleh di-import (ikut build)");
            Assert.IsEmpty(AssetDatabase.FindAssets("demo_ t:AudioClip"), "wav demo tidak boleh ada di Assets");
            Assert.IsTrue(Directory.Exists(Path.GetFullPath(AudioSetup.DemoFolder + "~")), "demo~ tetap tersimpan untuk didengar");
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
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                p.Play(SfxId.CardSpin);
                p.Play(SfxId.FootstepWood);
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
            Assert.IsFalse(p.Play(SfxId.DoorOpen), "door_open belum ada klip");
            Assert.IsFalse(p.Play(SfxId.FootstepWood));
            Assert.IsFalse(p.Play("tidak_ada"));
            Assert.AreEqual(2, p.SkippedEmpty);
            Assert.IsTrue(p.Play(SfxId.CardSpin));
        }
    }
}
