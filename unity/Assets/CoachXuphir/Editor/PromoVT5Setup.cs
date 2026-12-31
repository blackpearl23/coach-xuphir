using System;
using System.IO;
using CoachXuphir.Promo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Gambar prop dan aset promo (<c>Assets/Props/**</c>, <c>Assets/Promo/**</c>) tetap pixel tajam:
    /// Point filter, tanpa kompresi, tanpa mip map.
    /// </summary>
    public sealed class PromoArtImportRules : AssetPostprocessor
    {
        public static bool Applies(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            path = path.Replace('\\', '/');
            return path.StartsWith("Assets/Props/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Assets/Promo/", StringComparison.OrdinalIgnoreCase);
        }

        private void OnPreprocessTexture()
        {
            if (!Applies(assetPath)) return;
            var t = (TextureImporter)assetImporter;
            t.filterMode = FilterMode.Point;
            t.textureCompression = TextureImporterCompression.Uncompressed;
            t.mipmapEnabled = false;
            t.alphaIsTransparency = true;
            t.wrapMode = TextureWrapMode.Clamp;
        }
    }

    /// <summary>
    /// Membangun scene video promo VT 5 (<c>Assets/Scenes/PromoVT5.unity</c>) dan prefab Avatar_Sarjana /
    /// Avatar_Sarjana2 (avatar exp_a / exp_b + topi toga + map ijazah). Scene ini tidak menyentuh Game Server:
    /// GameRoot tidak dibuat bila ada PromoDirector.
    /// Batch: Unity -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.PromoVT5Setup.Batch
    /// </summary>
    public static class PromoVT5Setup
    {
        public const string ScenePath = "Assets/Scenes/PromoVT5.unity";
        public const string PrefabDir = "Assets/Promo/VT5/Prefabs";
        public const string SarjanaPath = PrefabDir + "/Avatar_Sarjana.prefab";
        public const string Sarjana2Path = PrefabDir + "/Avatar_Sarjana2.prefab";
        /// <summary>Referensi prop untuk panel uji di CoachTest (dimuat lewat Resources).</summary>
        public const string PropSetDir = "Assets/Promo/Resources/CoachXuphir";
        public const string PropSetPath = PropSetDir + "/PromoProps.asset";

        private const string Toga = "Assets/Props/topi_toga.glb";
        private const string Ijazah = "Assets/Props/map_ijazah.glb";
        private const string Amplop = "Assets/Props/amplop.glb";
        private const string Money = "Assets/Promo/VT5/OrangDalam/money_bill.glb";
        private const string FaceOd = "Assets/Promo/VT5/OrangDalam/face_orangdalam.png";
        private const string FaceOdTalk = "Assets/Promo/VT5/OrangDalam/face_orangdalam_bicara.png";
        private const string PlayerA = "Assets/Characters/Players/exp_a/Player_exp_a.prefab";
        private const string PlayerB = "Assets/Characters/Players/exp_b/Player_exp_b.prefab";

        [MenuItem("Coach Xuphir/Promo VT5/Bangun scene PromoVT5")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var err = Build();
            if (err != null) EditorUtility.DisplayDialog("Promo VT5", err, "OK");
            else EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Batch()
        {
            string err;
            try
            {
                err = Build();
            }
            catch (Exception e)
            {
                err = e.ToString();
            }
            if (err != null) Debug.LogError("[PromoVT5Setup] " + err);
            else Debug.Log("[PromoVT5Setup] OK " + ScenePath);
            if (Application.isBatchMode) EditorApplication.Exit(err == null ? 0 : 1);
        }

        /// <summary>Bangun prefab dan scene; null bila berhasil, selain itu pesan galat.</summary>
        public static string Build()
        {
            foreach (var p in new[] { "Assets/Props", "Assets/Promo" })
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { p }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (AssetImporter.GetAtPath(path) is TextureImporter t && (t.filterMode != FilterMode.Point || t.textureCompression != TextureImporterCompression.Uncompressed))
                        t.SaveAndReimport();
                }

            var toga = AssetDatabase.LoadAssetAtPath<GameObject>(Toga);
            var ijazah = AssetDatabase.LoadAssetAtPath<GameObject>(Ijazah);
            var amplop = AssetDatabase.LoadAssetAtPath<GameObject>(Amplop);
            var money = AssetDatabase.LoadAssetAtPath<GameObject>(Money);
            if (toga == null || ijazah == null || amplop == null) return "Prop glb tidak ditemukan di Assets/Props (topi_toga, map_ijazah, amplop).";
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(PropSetDir);
            var propSet = AssetDatabase.LoadAssetAtPath<PromoPropSet>(PropSetPath);
            if (propSet == null)
            {
                propSet = ScriptableObject.CreateInstance<PromoPropSet>();
                AssetDatabase.CreateAsset(propSet, PropSetPath);
            }
            propSet.toga = toga;
            propSet.ijazah = ijazah;
            propSet.amplop = amplop;
            EditorUtility.SetDirty(propSet);
            var sarjana = MakeAvatar(PlayerA, SarjanaPath, toga, ijazah, amplop, HandProp.Ijazah);
            var sarjana2 = MakeAvatar(PlayerB, Sarjana2Path, toga, ijazah, amplop, HandProp.None);
            if (sarjana == null || sarjana2 == null) return "Prefab Player_exp_a / Player_exp_b tidak ditemukan.";

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50;
            camGo.AddComponent<AudioListener>();
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50, -30, 0);

            var dir = new GameObject("PromoVT5").AddComponent<PromoDirector>();
            dir.sarjanaPrefab = sarjana;
            dir.sarjana2Prefab = sarjana2;
            dir.togaPrefab = toga;
            dir.ijazahPrefab = ijazah;
            dir.amplopPrefab = amplop;
            dir.moneyPrefab = money;
            dir.faceOrangDalam = AssetDatabase.LoadAssetAtPath<Texture2D>(FaceOd);
            dir.faceOrangDalamBicara = AssetDatabase.LoadAssetAtPath<Texture2D>(FaceOdTalk);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) return "Gagal menyimpan " + ScenePath;
            AssetDatabase.SaveAssets();
            return null;
        }

        private static GameObject MakeAvatar(string basePath, string outPath, GameObject toga, GameObject ijazah, GameObject amplop, HandProp hand)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(basePath);
            if (src == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                var props = inst.GetComponent<PropAttach>() ?? inst.AddComponent<PropAttach>();
                props.togaPrefab = toga;
                props.ijazahPrefab = ijazah;
                props.amplopPrefab = amplop;
                props.hat = true;
                props.hand = hand;
                props.FindBones();
                return PrefabUtility.SaveAsPrefabAsset(inst, outPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }
    }
}
