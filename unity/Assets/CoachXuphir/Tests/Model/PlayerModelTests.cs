using System.Collections.Generic;
using System.Linq;
using CoachXuphir.Core;
using CoachXuphir.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoachXuphir.Tests
{
    /// <summary>10 avatar pemain: AvatarCatalog, prefab, tulang, tekstur wajah, pose, dan pool.</summary>
    public class PlayerModelTests
    {
        private static AvatarCatalog Catalog()
        {
            var c = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(PlayerModelSetup.CatalogPath);
            Assert.IsNotNull(c, $"{PlayerModelSetup.CatalogPath} belum ada (menu Coach Xuphir → Avatar Pemain → Buat Prefab + AvatarCatalog)");
            Assert.AreSame(c, AvatarCatalog.Load(), "AvatarCatalog harus di Resources/CoachXuphir");
            return c;
        }

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        private T Spawn<T>(T prefab) where T : Component
        {
            var inst = (T)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            created.Add(inst.gameObject);
            return inst;
        }

        [Test]
        public void Katalog_10_avatar_2_per_role()
        {
            var c = Catalog();
            Assert.AreEqual(10, c.avatars.Count);
            CollectionAssert.AreEqual(PlayerModelSetup.Ids, c.avatars.Select(a => a.id).ToArray());
            foreach (var role in AvatarSelector.Roles)
                Assert.AreEqual(2, c.avatars.Count(a => a.role == role), $"role {role}");
            foreach (var e in c.avatars)
            {
                Assert.IsNotNull(e.prefab, e.id);
                Assert.IsInstanceOf<BlockyPlayerView>(e.prefab, e.id);
                Assert.AreEqual(e.id, ((BlockyPlayerView)e.prefab).avatarId);
            }
        }

        [Test]
        public void Semua_tulang_ditemukan_di_tiap_prefab()
        {
            foreach (var e in Catalog().avatars)
            {
                var view = (BlockyPlayerView)Spawn(e.prefab);
                var anim = view.GetComponent<PlayerAnimator>();
                Assert.IsNotNull(anim, e.id);
                Assert.AreEqual(string.Empty, anim.FindBones(), $"{e.id}: tulang hilang");
                Assert.IsNotNull(anim.root, e.id);
                var bones = anim.Bones;
                for (var i = 0; i < BlockyAnimator.BoneNames.Length; i++)
                    Assert.AreEqual(BlockyAnimator.BoneNames[i], bones[i].name, e.id);
                Assert.AreEqual(anim.body, anim.head.parent, $"{e.id}: head anak body");
                Assert.Less(anim.armUpperL.position.x, 0, $"{e.id}: lengan kiri di -X (glTFast)");
                Assert.AreNotSame(view.transform, view.NametagAnchor, $"{e.id}: anchor nametag");
                Assert.Greater(view.NametagAnchor.position.y, anim.head.position.y + 0.3f, $"{e.id}: nametag di atas kepala");
            }
        }

        [Test]
        public void Semua_tekstur_wajah_terload_dan_pixel_art()
        {
            foreach (var e in Catalog().avatars)
                foreach (PlayerExpression x in System.Enum.GetValues(typeof(PlayerExpression)))
                {
                    var tex = e.Face(x);
                    Assert.IsNotNull(tex, $"{e.id} {x}");
                    var path = AssetDatabase.GetAssetPath(tex);
                    Assert.AreEqual(PlayerModelSetup.FacePath(e.id, x), path);
                    var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                    Assert.AreEqual(FilterMode.Point, ti.filterMode, path);
                    Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression, path);
                    Assert.IsFalse(ti.mipmapEnabled, path);
                    Assert.AreEqual(TextureImporterShape.Texture2D, ti.textureShape, path);
                }
            foreach (var id in PlayerModelSetup.Ids)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(PlayerModelSetup.AtlasPath(id));
                Assert.IsNotNull(ti, id);
                Assert.AreEqual(FilterMode.Point, ti.filterMode, id);
                Assert.IsFalse(ti.mipmapEnabled, id);
            }
        }

        [Test]
        public void Material_URP_dengan_base_map()
        {
            foreach (var id in PlayerModelSetup.Ids)
            {
                foreach (var name in new[] { "PlayerAtlas_" + id, "PlayerFace_" + id })
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>($"{PlayerModelSetup.MaterialsDir}/{name}.mat");
                    Assert.IsNotNull(mat, name);
                    StringAssert.StartsWith("Universal Render Pipeline/", mat.shader.name, name);
                    Assert.IsNotNull(mat.GetTexture("_BaseMap"), name);
                }
            }
        }

        [Test]
        public void Ekspresi_mengganti_tekstur_PlayerFace()
        {
            var e = Catalog().avatars[0];
            var view = (BlockyPlayerView)Spawn(e.prefab);
            var face = view.face;
            Assert.IsNotNull(face);
            foreach (PlayerExpression x in System.Enum.GetValues(typeof(PlayerExpression)))
            {
                face.SetExpression(x);
                Assert.AreEqual(e.Face(x), face.CurrentTexture, x.ToString());
            }
            face.ResetExpression();
            Assert.AreEqual(PlayerExpression.Normal, face.Shown);
        }

        // --- Pose -----------------------------------------------------------------------------------

        private PlayerAnimator Animator()
        {
            var view = (BlockyPlayerView)Spawn(Catalog().avatars[0].prefab);
            return view.animator;
        }

        private static Vector3 Hand(Transform lowerArm) => lowerArm.TransformPoint(new Vector3(0, -0.25f, 0));

        [Test]
        public void Duduk_pinggul_di_dudukan_kursi()
        {
            var a = Animator();
            a.Sample(PlayerState.Duduk, 1f);
            Assert.AreEqual(PlaceholderFactory.PlayerSeatTop, a.legL.position.y, 0.03f, "pinggul setinggi dudukan kursi");
            var foot = a.legL.TransformPoint(new Vector3(0, -0.65f, 0));
            Assert.Greater(foot.z - a.legL.position.z, 0.55f, "kaki lurus ke depan");
        }

        [Test]
        public void Jalan_kaki_dan_lengan_berlawanan()
        {
            var a = Animator();
            // Seperempat siklus langkah: kaki kiri paling depan.
            a.Sample(PlayerState.JalanMasuk, 0.55f / 1.4f * 0.5f, 1.4f);
            var footL = a.legL.TransformPoint(new Vector3(0, -0.65f, 0));
            var footR = a.legR.TransformPoint(new Vector3(0, -0.65f, 0));
            var handL = Hand(a.armLowerL);
            var handR = Hand(a.armLowerR);
            Assert.Greater(Mathf.Abs(footL.z - footR.z), 0.3f, "langkah kaki");
            Assert.AreEqual(Mathf.Sign(footL.z - footR.z), -Mathf.Sign(handL.z - handR.z), "lengan berayun berlawanan dengan kaki");
        }

        [Test]
        public void Selebrasi_berdiri_tangan_di_atas_kepala()
        {
            var a = Animator();
            a.Sample(PlayerState.Selebrasi, 0.3f);
            Assert.AreEqual(PlaceholderFactory.PlayerHipHeight, a.legL.position.y, 0.05f, "berdiri");
            Assert.Greater(Hand(a.armLowerL).y, a.head.position.y + 0.25f);
            Assert.Greater(Hand(a.armLowerR).y, a.head.position.y + 0.25f);
        }

        [Test]
        public void Lesu_kepala_menunduk()
        {
            var a = Animator();
            a.Sample(PlayerState.Lesu, 1.5f);
            var faceDir = a.head.forward;
            Assert.Less(faceDir.y, -0.3f, "kepala menunduk");
            Assert.Less(Hand(a.armLowerL).y, a.body.position.y + 0.1f, "lengan menggantung");
        }

        [Test]
        public void Kaget_lengan_naik_setengah()
        {
            var a = Animator();
            var rest = Hand(a.armLowerL).y;
            a.Sample(PlayerState.Kaget, 0.5f);
            var hand = Hand(a.armLowerL).y;
            Assert.Greater(hand, rest + 0.3f, "lengan naik");
            Assert.Less(hand, a.head.position.y + 0.1f, "setengah, tidak di atas kepala");
        }

        // --- Pool -----------------------------------------------------------------------------------

        private PlayerAvatarPool Pool()
        {
            var go = new GameObject("PoolTest");
            created.Add(go);
            var pool = go.AddComponent<PlayerAvatarPool>();
            pool.Build(Catalog(), null, null, null);
            return pool;
        }

        private static TurnPlayer Player(string user, string role) =>
            new TurnPlayer { UserId = user, Name = "Uji " + user, Role = role, RequestedRole = role };

        [Test]
        public void Pool_10_instance_maks_2_aktif()
        {
            var pool = Pool();
            Assert.AreEqual(10, pool.Capacity);
            Assert.IsTrue(pool.Items.All(i => !i.View.gameObject.activeSelf), "semua nonaktif saat start");
            Assert.IsTrue(pool.TryAcquire(Player("a", "mid"), 0, out var a));
            Assert.IsTrue(pool.TryAcquire(Player("b", "gold"), 1, out var b));
            Assert.IsFalse(pool.TryAcquire(Player("c", "exp"), 0, out _), "batas 2 aktif");
            Assert.AreEqual(2, pool.ActiveCount);
            pool.Release(a);
            Assert.IsTrue(pool.TryAcquire(Player("c", "exp"), 0, out var c));
            Assert.AreEqual(2, pool.MaxActiveSeen);
            Assert.AreEqual(10, pool.transform.childCount, "tidak ada Instantiate per giliran");
            pool.Release(b);
            pool.Release(c);
            Assert.AreEqual(0, pool.ActiveCount);
        }

        [Test]
        public void Pool_userId_sama_avatar_sama_dan_varian_lain_bila_dipakai()
        {
            var pool = Pool();
            pool.TryAcquire(Player("penonton-7", "jungle"), 0, out var first);
            var id = first.View.AvatarId;
            StringAssert.StartsWith("jungle_", id);
            pool.Release(first);
            pool.TryAcquire(Player("penonton-7", "jungle"), 0, out var again);
            Assert.AreEqual(id, again.View.AvatarId, "orang yang sama, avatar sama");
            // Avatar itu masih dipakai (misal sedang keluar): pakai varian lain role yang sama.
            pool.TryAcquire(Player("penonton-7", "jungle"), 1, out var other);
            StringAssert.StartsWith("jungle_", other.View.AvatarId);
            Assert.AreNotEqual(id, other.View.AvatarId);
        }

        [Test]
        public void Release_mereset_pose_ekspresi_nametag()
        {
            var pool = Pool();
            pool.TryAcquire(Player("x", "roam"), 0, out var a);
            var view = (BlockyPlayerView)a.View;
            Assert.AreEqual("Uji x", a.Nametag.Shown);
            view.animator.Sample(PlayerState.Selebrasi, 0.5f);
            view.SetExpression(PlayerExpression.Kecewa);
            pool.Release(a);
            Assert.IsFalse(view.gameObject.activeSelf);
            Assert.AreEqual(PlayerExpression.Normal, view.face.Shown);
            Assert.AreEqual(PlayerState.Idle, view.animator.State);
            Assert.AreEqual(Quaternion.identity, view.animator.armUpperL.localRotation, "pose awal");
            Assert.AreEqual("", a.Nametag.Shown);
        }
    }
}
