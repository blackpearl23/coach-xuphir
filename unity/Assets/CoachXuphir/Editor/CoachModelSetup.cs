using System;
using System.IO;
using System.Linq;
using CoachXuphir.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CoachXuphir.EditorTools
{
    /// <summary>Tekstur pixel art di Assets/Characters dan Assets/Environment: Point, tanpa kompresi, tanpa mipmap, Read/Write (untuk kedipan).</summary>
    internal sealed class CharacterTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(CoachModelSetup.CharactersDir + "/", StringComparison.Ordinal)
                && !assetPath.StartsWith(ScoutRoomSetup.EnvDir + "/", StringComparison.Ordinal)) return;
            CoachModelSetup.ApplyPixelArt((TextureImporter)assetImporter);
        }
    }

    /// <summary>
    /// Model Coach asli (Assets/Characters/coach_xuphir.glb, diimpor glTFast): membuat material URP,
    /// prefab CoachXuphir.prefab, mendaftarkannya di PrefabCatalog (menggantikan kapsul biru), dan scene uji.
    /// Dijalankan otomatis sekali saat prefab belum ada; bisa diulang dari menu Coach Xuphir → Model Coach.
    /// </summary>
    [InitializeOnLoad]
    public static class CoachModelSetup
    {
        public const string CharactersDir = "Assets/Characters";
        public const string ModelPath = CharactersDir + "/coach_xuphir.glb";
        public const string AtlasPath = CharactersDir + "/coach_atlas.png";
        public const string FacesDir = CharactersDir + "/faces";
        public const string MaterialsDir = CharactersDir + "/Materials";
        public const string PrefabPath = CharactersDir + "/CoachXuphir.prefab";
        public const string TestScenePath = "Assets/Scenes/CoachTest.unity";
        public const string CatalogPath = "Assets/CoachXuphir/Resources/" + PrefabCatalog.ResourcePath + ".asset";

        /// <summary>Geser model ke belakang (z lokal) supaya pinggul di dudukan kursi; CoachSpot ada di antara meja dan kursi.</summary>
        public static readonly Vector3 ModelOffset = new Vector3(0, 0, -0.30f);

        /// <summary>Nama file wajah per <see cref="CoachExpression"/> (urutan sama).</summary>
        public static string FacePath(CoachExpression e) => $"{FacesDir}/face_{e.ToString().ToLowerInvariant()}.png";

        static CoachModelSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool("CoachXuphir.ModelSetup.v2", false)) return;
            if (File.Exists(PrefabPath) || !File.Exists(ModelPath)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool("CoachXuphir.ModelSetup.v2", true);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            {
                Debug.LogWarning($"[CoachXuphir] {ModelPath} belum terimpor sebagai model. Pastikan paket com.unity.cloud.gltfast terpasang " +
                                 "(Window → Package Manager), lalu jalankan Coach Xuphir → Model Coach → Buat Prefab CoachXuphir.");
                return;
            }
            Debug.Log("[CoachXuphir] Prefab Coach belum ada: membuat dari coach_xuphir.glb …");
            BuildAll();
        }

        // --- Menu ----------------------------------------------------------------------------------

        [MenuItem("Coach Xuphir/Model Coach/Buat Prefab CoachXuphir (+ scene CoachTest)")]
        public static void BuildAll()
        {
            var prefab = BuildPrefab();
            if (prefab == null) return;
            RegisterInCatalog(prefab);
            BuildTestScene(prefab);
        }

        [MenuItem("Coach Xuphir/Model Coach/Terapkan Setelan Tekstur Pixel Art")]
        public static void FixTextures()
        {
            var n = 0;
            // Cari lewat file .png, bukan "t:Texture2D": tekstur yang salah impor (mis. Cubemap) tetap ikut diperbaiki.
            foreach (var file in Directory.GetFiles(CharactersDir, "*.png", SearchOption.AllDirectories))
            {
                var path = file.Replace('\\', '/');
                if (AssetImporter.GetAtPath(path) is TextureImporter ti && ApplyPixelArt(ti))
                {
                    ti.SaveAndReimport();
                    n++;
                }
            }
            Debug.Log($"[CoachXuphir] Setelan pixel art diterapkan ulang pada {n} tekstur.");
        }

        /// <summary>Untuk -batchmode -executeMethod: prefab + katalog + scene uji, keluar dengan kode 1 bila gagal.</summary>
        public static void BatchSetup()
        {
            try
            {
                AssetDatabase.Refresh();
                FixTextures();
                var prefab = BuildPrefab();
                if (prefab == null) { EditorApplication.Exit(1); return; }
                RegisterInCatalog(prefab);
                BuildTestScene(prefab);
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        // --- Tekstur -------------------------------------------------------------------------------

        /// <summary>Setelan pixel art. Mengembalikan true bila ada yang diubah.</summary>
        public static bool ApplyPixelArt(TextureImporter ti)
        {
            // textureShape wajib Texture2D: meta minimal (tanpa setelan) bisa ter-upgrade jadi Cube.
            var changed = ti.textureType != TextureImporterType.Default
                          || ti.textureShape != TextureImporterShape.Texture2D
                          || ti.filterMode != FilterMode.Point
                          || ti.textureCompression != TextureImporterCompression.Uncompressed
                          || ti.mipmapEnabled
                          || !ti.isReadable
                          || ti.wrapMode != TextureWrapMode.Clamp
                          || ti.npotScale != TextureImporterNPOTScale.None;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.isReadable = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.sRGBTexture = true;
            return changed;
        }

        /// <summary>Muat tekstur; bila belum siap (impor tertunda / meta lama), impor ulang paksa sekali.</summary>
        internal static Texture2D LoadTexture(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t != null || !File.Exists(path)) return t;
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) ApplyPixelArt(ti);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // --- Material ------------------------------------------------------------------------------

        public static Shader UrpShader()
        {
            return Shader.Find("Universal Render Pipeline/Lit")
                   ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                   ?? Shader.Find("Standard");
        }

        internal static Material EnsureMaterial(string name, Texture2D baseMap, string dir = MaterialsDir)
        {
            EnsureFolder(dir);
            var path = $"{dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = UrpShader();
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseMap);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // --- Prefab --------------------------------------------------------------------------------

        /// <summary>Buat/ulang Assets/Characters/CoachXuphir.prefab. Null bila model belum terimpor.</summary>
        public static GameObject BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[CoachXuphir] {ModelPath} tidak bisa dimuat sebagai model. Pasang paket com.unity.cloud.gltfast " +
                               "(Window → Package Manager → + → Add package by name) lalu ulangi.");
                return null;
            }
            var atlas = LoadTexture(AtlasPath);
            var faces = Enum.GetValues(typeof(CoachExpression)).Cast<CoachExpression>()
                .ToDictionary(e => e, e => LoadTexture(FacePath(e)));
            var missing = faces.Where(kv => kv.Value == null).Select(kv => FacePath(kv.Key)).ToList();
            if (atlas == null) missing.Insert(0, AtlasPath);
            if (missing.Count > 0)
            {
                Debug.LogError("[CoachXuphir] Tekstur tidak ditemukan: " + string.Join(", ", missing));
                return null;
            }
            var atlasMat = EnsureMaterial("CoachAtlas", atlas);
            var faceMat = EnsureMaterial("CoachFace", faces[CoachExpression.Normal]);

            var root = new GameObject("CoachXuphir");
            try
            {
                var inst = PrefabUtility.InstantiatePrefab(model) as GameObject;
                if (inst == null) inst = Object.Instantiate(model);
                if (PrefabUtility.IsPartOfPrefabInstance(inst))
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Model";
                inst.transform.SetParent(root.transform, false);
                inst.transform.localPosition = ModelOffset;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                // Material URP: wajah (material bernama ...Face...) → CoachFace, lainnya → CoachAtlas.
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
                if (faceRenderer == null) Debug.LogWarning("[CoachXuphir] Material CoachFace tidak ditemukan di model; ekspresi tidak akan tampil.");

                var anim = root.AddComponent<CoachAnimator>();
                var missingBones = anim.FindBones();
                if (missingBones.Length > 0) Debug.LogError($"[CoachXuphir] Tulang tidak ditemukan di model: {missingBones}");

                var face = root.AddComponent<FaceController>();
                face.normal = faces[CoachExpression.Normal];
                face.bicara = faces[CoachExpression.Bicara];
                face.kaget = faces[CoachExpression.Kaget];
                face.senang = faces[CoachExpression.Senang];
                face.kecewa = faces[CoachExpression.Kecewa];
                face.marah = faces[CoachExpression.Marah];
                face.faceRenderer = faceRenderer;
                face.faceMaterialIndex = faceIndex;

                var view = root.AddComponent<BlockyCoachView>();
                view.animator = anim;
                view.face = face;
                if (anim.head != null)
                {
                    var headAnchor = new GameObject("HeadAnchor").transform;
                    headAnchor.SetParent(anim.head, false);
                    headAnchor.localPosition = new Vector3(0, 0.32f, 0.1f);
                    view.SetHeadAnchor(headAnchor);
                }

                EnsureFolder(Path.GetDirectoryName(PrefabPath)?.Replace('\\', '/'));
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out var ok);
                if (!ok || prefab == null)
                {
                    Debug.LogError($"[CoachXuphir] Gagal menyimpan {PrefabPath}");
                    return null;
                }
                Debug.Log($"[CoachXuphir] Prefab Coach dibuat: {PrefabPath} (material URP {atlasMat.shader.name}).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Isi slot coach di PrefabCatalog (buat katalog bila belum ada; slot lain dibiarkan).</summary>
        public static void RegisterInCatalog(GameObject prefab)
        {
            EnsureFolder(Path.GetDirectoryName(CatalogPath)?.Replace('\\', '/'));
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.coach = prefab.GetComponent<BlockyCoachView>();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CoachXuphir] PrefabCatalog.coach = {PrefabPath} (kapsul biru tidak dipakai lagi).");
        }

        /// <summary>Scene uji Assets/Scenes/CoachTest.unity dengan CoachTestBench.</summary>
        public static void BuildTestScene(GameObject prefab)
        {
            if (EditorApplication.isPlaying) return;
            var active = SceneManager.GetActiveScene();
            if (!Application.isBatchMode && active.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var bench = new GameObject("CoachTest").AddComponent<CoachTestBench>();
            bench.coachPrefab = prefab.GetComponent<BlockyCoachView>();
            EnsureFolder(Path.GetDirectoryName(TestScenePath)?.Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, TestScenePath);
            Debug.Log($"[CoachXuphir] Scene uji dibuat: {TestScenePath}");
            if (!Application.isBatchMode && !string.IsNullOrEmpty(active.path) && active.path != TestScenePath)
                EditorSceneManager.OpenScene(active.path);
        }

        public static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
