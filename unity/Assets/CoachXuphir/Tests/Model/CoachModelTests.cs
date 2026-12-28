using System;
using System.Linq;
using CoachXuphir.Core;
using CoachXuphir.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    // Model Coach asli (butuh Unity + glTFast; tidak ikut runner .NET). Window → General → Test Runner → EditMode.
    public class CoachModelTests
    {
        private GameObject instance;
        private CoachAnimator anim;
        private FaceController face;

        private static GameObject Prefab()
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(CoachModelSetup.PrefabPath);
            Assert.IsNotNull(p, $"{CoachModelSetup.PrefabPath} belum ada: Coach Xuphir → Model Coach → Buat Prefab CoachXuphir");
            return p;
        }

        [SetUp]
        public void SetUp()
        {
            instance = (GameObject)PrefabUtility.InstantiatePrefab(Prefab());
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            anim = instance.GetComponent<CoachAnimator>();
            face = instance.GetComponent<FaceController>();
        }

        [TearDown]
        public void TearDown()
        {
            if (instance != null) Object.DestroyImmediate(instance);
        }

        [Test]
        public void Model_glb_terimpor()
        {
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(CoachModelSetup.ModelPath),
                "coach_xuphir.glb belum terimpor sebagai model (paket com.unity.cloud.gltfast?)");
        }

        [Test]
        public void Semua_tulang_ditemukan()
        {
            Assert.IsNotNull(anim, "CoachAnimator tidak ada di prefab");
            Assert.IsNotNull(anim.root, "root");
            var bones = anim.Bones;
            for (var i = 0; i < CoachAnimator.BoneNames.Length; i++)
            {
                Assert.IsNotNull(bones[i], $"tulang {CoachAnimator.BoneNames[i]} tidak ditemukan");
                Assert.AreEqual(CoachAnimator.BoneNames[i], bones[i].name);
            }
            Assert.AreEqual(anim.body, anim.head.parent, "head anak body");
            Assert.AreEqual(anim.armUpperR, anim.armLowerR.parent, "arm_lower_R anak arm_upper_R");
            Assert.AreEqual(string.Empty, anim.FindBones());
        }

        [Test]
        public void Lengan_kiri_di_sisi_kiri_karakter()
        {
            // glTFast membalik X: _L (kiri karakter) ada di -X Unity, karakter menghadap +Z.
            Assert.Less(anim.armUpperL.localPosition.x, 0);
            Assert.Greater(anim.armUpperR.localPosition.x, 0);
        }

        [Test]
        public void Semua_tekstur_wajah_terload_dan_pixel_art()
        {
            foreach (CoachExpression e in Enum.GetValues(typeof(CoachExpression)))
            {
                var path = CoachModelSetup.FacePath(e);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.IsNotNull(tex, path);
                Assert.AreEqual(tex, face.TextureFor(e), $"FaceController.{e} tidak menunjuk {path}");
                Assert.AreEqual(FilterMode.Point, tex.filterMode, path);
                Assert.AreEqual(1, tex.mipmapCount, path + " mipmap harus mati");
                Assert.IsTrue(tex.isReadable, path + " perlu Read/Write untuk kedipan");
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression, path);
            }
            Assert.IsTrue(face.AllTexturesAssigned);
        }

        [Test]
        public void Material_URP_dengan_base_map()
        {
            Assert.IsNotNull(face.faceRenderer, "renderer wajah");
            var faceMat = face.faceRenderer.sharedMaterials[face.faceMaterialIndex];
            Assert.AreEqual("CoachFace", faceMat.name);
            StringAssert.StartsWith("Universal Render Pipeline/", faceMat.shader.name);
            Assert.AreEqual(face.normal, faceMat.GetTexture("_BaseMap"));
            foreach (var r in instance.GetComponentsInChildren<Renderer>())
            foreach (var m in r.sharedMaterials)
            {
                Assert.IsNotNull(m, r.name);
                StringAssert.StartsWith("Universal Render Pipeline/", m.shader.name, $"{r.name}/{m.name}");
                Assert.IsNotNull(m.GetTexture("_BaseMap"), $"{r.name}/{m.name} tanpa base map");
            }
        }

        [Test]
        public void Prefab_terdaftar_di_katalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            Assert.IsNotNull(catalog, CoachModelSetup.CatalogPath);
            Assert.IsInstanceOf<BlockyCoachView>(catalog.coach, "slot coach masih kapsul biru");
        }

        [Test]
        public void Setiap_gestur_dan_tier_punya_state_animasi()
        {
            var states = Enum.GetValues(typeof(CoachGesture)).Cast<CoachGesture>().Select(BlockyCoachView.StateFor).ToList();
            CollectionAssert.AllItemsAreUnique(states, "satu gestur satu state");
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(CoachState)), states, "semua 9 state terpakai");
            foreach (var tier in CoachReactions.Tiers)
            {
                var r = CoachReactions.ForTier(tier);
                Assert.IsNotNull(face.TextureFor(r.Expression), $"{tier}: tekstur {r.Expression}");
                if (r.Then.HasValue) Assert.IsNotNull(face.TextureFor(r.Then.Value), $"{tier}: tekstur {r.Then}");
            }
            foreach (CoachState s in Enum.GetValues(typeof(CoachState)))
                Assert.AreEqual(s, anim.Tuning(s).state, $"tuning {s}");
        }

        // --- Pose (forward kinematics pada model sungguhan) -----------------------------------------

        private Vector3 Hand(Transform lowerArm) => lowerArm.TransformPoint(new Vector3(0, -0.28f, 0));
        private Vector3 FaceCenter => anim.head.TransformPoint(new Vector3(0, 0.25f, 0.25f));

        [Test]
        public void Duduk_pinggul_di_dudukan_kaki_ke_depan()
        {
            anim.Sample(CoachState.Idle, 0);
            Assert.AreEqual(0.56f, anim.legL.position.y, 0.03f, "pinggul setinggi dudukan kursi (0,55 m)");
            var foot = anim.legL.TransformPoint(new Vector3(0, -0.65f, 0));
            Assert.Greater(foot.z - anim.legL.position.z, 0.55f, "kaki lurus ke depan (di bawah meja)");
        }

        [Test]
        public void Facepalm_tangan_kanan_menutup_wajah()
        {
            anim.Sample(CoachState.Facepalm, 1.3f);
            Assert.Less(Vector3.Distance(Hand(anim.armLowerR), FaceCenter), 0.12f);
        }

        [Test]
        public void TepukTangan_kedua_tangan_bertemu_di_depan_dada()
        {
            // Frekuensi tepuk 2,6 Hz: tangan bertemu di t = (k + 0,5) / 2,6.
            anim.Sample(CoachState.TepukTangan, 0.5f / 2.6f + 1 / 2.6f);
            var l = Hand(anim.armLowerL);
            var r = Hand(anim.armLowerR);
            Assert.Less(Vector3.Distance(l, r), 0.14f, $"L {l} R {r}");
            Assert.Greater(l.z - anim.body.position.z, 0.25f, "di depan badan (model digeser -0,30 di prefab)");
        }

        [Test]
        public void Heboh_berdiri_dan_tangan_di_atas_kepala()
        {
            anim.Sample(CoachState.Heboh, 1.0f);
            Assert.Greater(anim.legL.position.y, 0.62f, "berdiri dari kursi");
            Assert.Greater(Hand(anim.armLowerL).y, anim.head.position.y + 0.3f);
            Assert.Greater(Hand(anim.armLowerR).y, anim.head.position.y + 0.3f);
        }

        [Test]
        public void Menunjuk_lengan_kanan_lurus_ke_kamera()
        {
            anim.Sample(CoachState.Menunjuk, 1.0f);
            var dir = (Hand(anim.armLowerR) - anim.armUpperR.position).normalized;
            Assert.Greater(Vector3.Dot(dir, Vector3.forward), 0.95f, $"arah {dir}");
        }

        [Test]
        public void Geleng_kepala_kiri_kanan()
        {
            float Yaw(float t)
            {
                anim.Sample(CoachState.Geleng, t);
                return Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(anim.head.forward, Vector3.up), Vector3.up);
            }
            var d = anim.Tuning(CoachState.Geleng).duration;
            Assert.Greater(Yaw(d / 12), 10);
            Assert.Less(Yaw(d / 12 * 3), -10);
        }

        // --- Wajah -------------------------------------------------------------------------------

        [Test]
        public void Kedip_menutup_mata_dengan_garis()
        {
            var blink = FaceController.MakeBlink(face.normal, face.eyeLeft, face.eyeRight);
            var src = FaceController.ReadPixels(face.normal);
            var px = blink.GetPixels32();
            int W = face.normal.width, H = face.normal.height;
            Color32 At(Color32[] p, int x, int yTop) => p[(H - 1 - yTop) * W + x];
            // face_normal: mata di baris 10–11 (dari atas), kolom 5–6 dan 13–14.
            Assert.Less(At(src, 5, 10).r, 80, "fixture: piksel mata asli gelap");
            Assert.Greater(At(px, 5, 10).r, 200, "baris atas mata jadi kulit");
            Assert.Less(At(px, 5, 11).r, 80, "garis mata tertutup di baris bawah");
            Assert.Less(At(px, 13, 11).r, 80);
            Assert.AreEqual(At(src, 3, 7), At(px, 3, 7), "alis tidak berubah");
            Object.DestroyImmediate(blink);
        }

        [Test]
        public void Ekspresi_sementara_kembali_ke_dasar_dan_dasar_Ngamuk()
        {
            face.SetBaseExpression(CoachExpression.Marah);
            Assert.AreEqual(CoachExpression.Marah, face.Active);
            face.SetExpression(CoachExpression.Senang, 0);
            Assert.AreEqual(CoachExpression.Senang, face.Shown);
            face.SetExpression(face.Base, 0);
            Assert.AreEqual(CoachExpression.Marah, face.Shown);
            face.SetBaseExpression(CoachExpression.Normal);
            Assert.AreEqual(CoachExpression.Normal, face.Active);
        }
    }
}
