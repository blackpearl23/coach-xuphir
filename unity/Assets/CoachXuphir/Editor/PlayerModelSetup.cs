using System;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// 10 avatar pemain (Assets/Characters/Players/&lt;id&gt;/player_&lt;id&gt;.glb, diimpor glTFast): material URP
    /// PlayerAtlas_&lt;id&gt; + PlayerFace_&lt;id&gt;, prefab Player_&lt;id&gt;.prefab, dan AvatarCatalog (Resources).
    /// Tekstur memakai setelan pixel art yang sama dengan Coach (CharacterTextureImport, semua di Assets/Characters).
    /// Dijalankan otomatis sekali saat katalog belum ada; bisa diulang dari menu Coach Xuphir → Avatar Pemain.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerModelSetup
    {
        public const string PlayersDir = CoachModelSetup.CharactersDir + "/Players";
        public const string MaterialsDir = PlayersDir + "/Materials";
        public const string CatalogPath = "Assets/CoachXuphir/Resources/" + AvatarCatalog.ResourcePath + ".asset";

        /// <summary>Urutan katalog: 2 varian per role.</summary>
        public static readonly string[] Ids =
            { "jungle_a", "jungle_b", "roam_a", "roam_b", "gold_a", "gold_b", "exp_a", "exp_b", "mid_a", "mid_b" };

        /// <summary>Nametag sedikit di atas rambut (model ±1,9 m).</summary>
        public static readonly Vector3 NametagOffset = new Vector3(0, 2.12f, 0);

        public static string RoleOf(string id) => id.Substring(0, id.IndexOf('_'));
        public static string ModelPath(string id) => $"{PlayersDir}/{id}/player_{id}.glb";
        public static string AtlasPath(string id) => $"{PlayersDir}/{id}/player_{id}_atlas.png";
        public static string FacePath(string id, PlayerExpression e) => $"{PlayersDir}/{id}/faces/face_{e.ToString().ToLowerInvariant()}.png";
        public static string PrefabPath(string id) => $"{PlayersDir}/{id}/Player_{id}.prefab";

        static PlayerModelSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool("CoachXuphir.PlayerSetup.v1", false)) return;
            if (File.Exists(CatalogPath) || !File.Exists(ModelPath(Ids[0]))) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool("CoachXuphir.PlayerSetup.v1", true);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(Ids[0])) == null)
            {
                Debug.LogWarning($"[CoachXuphir] {ModelPath(Ids[0])} belum terimpor sebagai model (paket glTFast?). " +
                                 "Jalankan Coach Xuphir → Avatar Pemain → Buat Prefab + AvatarCatalog setelah impor selesai.");
                return;
            }
            Debug.Log("[CoachXuphir] AvatarCatalog belum ada: membuat 10 prefab avatar pemain …");
            BuildAll();
        }

        [MenuItem("Coach Xuphir/Avatar Pemain/Buat Prefab + AvatarCatalog")]
        public static AvatarCatalog BuildAll()
        {
            var entries = new List<AvatarCatalog.Entry>();
            foreach (var id in Ids)
            {
                var e = BuildPrefab(id);
                if (e != null) entries.Add(e);
            }
            if (entries.Count == 0)
            {
                Debug.LogError("[CoachXuphir] Tidak ada avatar pemain yang bisa dibuat. Cek folder " + PlayersDir);
                return null;
            }
            return WriteCatalog(entries);
        }

        /// <summary>Untuk -batchmode -executeMethod: keluar dengan kode 1 bila ada avatar yang gagal.</summary>
        public static void BatchSetup()
        {
            try
            {
                AssetDatabase.Refresh();
                CoachModelSetup.FixTextures();
                var catalog = BuildAll();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(catalog != null && catalog.avatars.Count == Ids.Length ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static AvatarCatalog.Entry BuildPrefab(string id)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(id));
            if (model == null)
            {
                Debug.LogError($"[CoachXuphir] {ModelPath(id)} tidak bisa dimuat sebagai model (paket com.unity.cloud.gltfast?).");
                return null;
            }
            var atlas = CoachModelSetup.LoadTexture(AtlasPath(id));
            var faces = new Dictionary<PlayerExpression, Texture2D>();
            var missing = new List<string>();
            if (atlas == null) missing.Add(AtlasPath(id));
            foreach (PlayerExpression e in Enum.GetValues(typeof(PlayerExpression)))
            {
                faces[e] = CoachModelSetup.LoadTexture(FacePath(id, e));
                if (faces[e] == null) missing.Add(FacePath(id, e));
            }
            if (missing.Count > 0)
            {
                Debug.LogError($"[CoachXuphir] {id}: tekstur tidak ditemukan: {string.Join(", ", missing)}");
                return null;
            }
            var atlasMat = CoachModelSetup.EnsureMaterial("PlayerAtlas_" + id, atlas, MaterialsDir);
            var faceMat = CoachModelSetup.EnsureMaterial("PlayerFace_" + id, faces[PlayerExpression.Normal], MaterialsDir);

            var root = new GameObject("Player_" + id);
            try
            {
                var inst = PrefabUtility.InstantiatePrefab(model) as GameObject;
                if (inst == null) inst = Object.Instantiate(model);
                if (PrefabUtility.IsPartOfPrefabInstance(inst))
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Model";
                inst.transform.SetParent(root.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                // Material URP: wajah (material bernama ...Face...) → PlayerFace_<id>, lainnya → PlayerAtlas_<id>.
                Renderer faceRenderer = null;
                var faceIndex = -1;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (var i = 0; i < mats.Length; i++)
                    {
                        var isFace = mats[i] != null && mats[i].name.IndexOf("Face", StringComparison.OrdinalIgnoreCase) >= 0;
                        mats[i] = isFace ? faceMat : atlasMat;
                        if (isFace) { faceRenderer = r; faceIndex = i; }
                    }
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
                if (faceRenderer == null) Debug.LogWarning($"[CoachXuphir] {id}: material PlayerFace tidak ditemukan; ekspresi tidak akan tampil.");

                var anim = root.AddComponent<PlayerAnimator>();
                anim.seatDrop = PlaceholderFactory.PlayerHipHeight - PlaceholderFactory.PlayerSeatTop;
                var missingBones = anim.FindBones();
                if (missingBones.Length > 0) Debug.LogError($"[CoachXuphir] {id}: tulang tidak ditemukan: {missingBones}");

                var face = root.AddComponent<PlayerFace>();
                face.normal = faces[PlayerExpression.Normal];
                face.senang = faces[PlayerExpression.Senang];
                face.kecewa = faces[PlayerExpression.Kecewa];
                face.kaget = faces[PlayerExpression.Kaget];
                face.faceRenderer = faceRenderer;
                face.faceMaterialIndex = faceIndex;

                var view = root.AddComponent<BlockyPlayerView>();
                view.avatarId = id;
                view.role = RoleOf(id);
                view.animator = anim;
                view.face = face;
                var tag = new GameObject("NametagAnchor").transform;
                tag.SetParent(root.transform, false);
                tag.localPosition = NametagOffset;
                view.SetNametagAnchor(tag);

                var path = PrefabPath(id);
                CoachModelSetup.EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out var ok);
                if (!ok || prefab == null)
                {
                    Debug.LogError($"[CoachXuphir] Gagal menyimpan {path}");
                    return null;
                }
                return new AvatarCatalog.Entry
                {
                    id = id,
                    role = RoleOf(id),
                    prefab = prefab.GetComponent<BlockyPlayerView>(),
                    faceNormal = faces[PlayerExpression.Normal],
                    faceSenang = faces[PlayerExpression.Senang],
                    faceKecewa = faces[PlayerExpression.Kecewa],
                    faceKaget = faces[PlayerExpression.Kaget],
                };
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static AvatarCatalog WriteCatalog(List<AvatarCatalog.Entry> entries)
        {
            CoachModelSetup.EnsureFolder(Path.GetDirectoryName(CatalogPath)?.Replace('\\', '/'));
            var catalog = AssetDatabase.LoadAssetAtPath<AvatarCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AvatarCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.avatars = entries;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CoachXuphir] AvatarCatalog: {entries.Count} avatar ({CatalogPath}); kapsul abu-abu tidak dipakai lagi.");
            return catalog;
        }
    }
}
