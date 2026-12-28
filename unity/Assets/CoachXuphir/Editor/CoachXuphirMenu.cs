using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CoachXuphir.EditorTools
{
    /// <summary>Menu "Coach Xuphir" di editor: prefab placeholder, player settings, build Windows.</summary>
    public static class CoachXuphirMenu
    {
        private const string PrefabDir = "Assets/CoachXuphir/Prefabs/Placeholder";
        private const string MaterialDir = PrefabDir + "/Materials";
        private const string CatalogPath = "Assets/CoachXuphir/Resources/" + PrefabCatalog.ResourcePath + ".asset";

        /// <summary>
        /// Simpan placeholder (ruangan, Coach, avatar) sebagai prefab dan daftarkan ke PrefabCatalog.
        /// Setelah itu model bisa diganti langsung di prefab, atau slot katalog diisi prefab model asli.
        /// </summary>
        [MenuItem("Coach Xuphir/Buat Prefab Placeholder")]
        public static void CreatePlaceholderPrefabs()
        {
            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(Path.GetDirectoryName(CatalogPath).Replace('\\', '/'));

            var room = SavePrefab(PlaceholderFactory.BuildRoom().gameObject, "Room");
            var coach = SavePrefab(PlaceholderFactory.BuildCoach().gameObject, "Coach");
            var avatar = SavePrefab(PlaceholderFactory.BuildAvatar().gameObject, "PlayerAvatar");

            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.room = room.GetComponent<RoomView>();
            catalog.coach = coach.GetComponent<CoachViewBase>();
            catalog.playerAvatar = avatar.GetComponent<PlayerAvatarViewBase>();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Selection.activeObject = catalog;
            Debug.Log($"[CoachXuphir] Prefab placeholder disimpan di {PrefabDir}, katalog di {CatalogPath}.");
        }

        [MenuItem("Coach Xuphir/Terapkan Player Settings (1080x1920)")]
        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "Coach Xuphir";
            PlayerSettings.productName = "Coach Xuphir Display";
            PlayerSettings.defaultScreenWidth = 1080;
            PlayerSettings.defaultScreenHeight = 1920;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.forceSingleInstance = true;
            Debug.Log("[CoachXuphir] Player Settings: jendela 1080x1920, run in background.");
        }

        [MenuItem("Coach Xuphir/Build Windows")]
        public static void BuildWindowsMenu() => BuildWindows();

        /// <summary>Juga dipakai dari baris perintah: -executeMethod CoachXuphir.EditorTools.CoachXuphirMenu.BuildWindows</summary>
        public static void BuildWindows()
        {
            ApplyPlayerSettings();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { "Assets/Scenes/Main.unity" };
            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Build", "CoachXuphirDisplay.exe"));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log($"[CoachXuphir] Build {report.summary.result}: {output} ({report.summary.totalSize / (1024 * 1024)} MB)");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static GameObject SavePrefab(GameObject temp, string name)
        {
            try
            {
                SaveMaterials(temp, name);
                var path = $"{PrefabDir}/{name}.prefab";
                return PrefabUtility.SaveAsPrefabAsset(temp, path);
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        /// <summary>Material placeholder dibuat di memori; simpan sebagai aset supaya prefab tidak kehilangan warnanya.</summary>
        private static void SaveMaterials(GameObject root, string prefix)
        {
            var saved = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || AssetDatabase.Contains(m)) continue;
                    if (!saved.TryGetValue(m, out var asset))
                    {
                        var path = AssetDatabase.GenerateUniqueAssetPath($"{MaterialDir}/{prefix}_{Sanitize(m.name)}.mat");
                        asset = new Material(m);
                        AssetDatabase.CreateAsset(asset, path);
                        saved[m] = asset;
                    }
                    mats[i] = asset;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
