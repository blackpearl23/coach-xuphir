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
    /// Kartu pemain dari <c>Assets/UI/Cards/player_card.glb</c> → <c>Assets/UI/Cards/Generated/PlayerCard.prefab</c>:
    /// material URP Unlit transparan (alpha blend) dari textures/card_*.png, slot dari card_slots.json, komponen
    /// <see cref="PlayerCardView"/>, aset <see cref="CardTierStyle"/> per tier, layer "Portrait", dan PrefabCatalog.card.
    /// Dijalankan otomatis sekali saat editor dibuka bila prefab belum ada / versi lama.
    /// </summary>
    [InitializeOnLoad]
    public static class CardSetup
    {
        public const string CardsDir = "Assets/UI/Cards";
        public const string ModelPath = CardsDir + "/player_card.glb";
        public const string SlotsPath = CardsDir + "/card_slots.json";
        public const string TexturesDir = CardsDir + "/textures";
        public const string GeneratedDir = CardsDir + "/Generated";
        public const string MaterialsDir = GeneratedDir + "/Materials";
        public const string PrefabPath = GeneratedDir + "/PlayerCard.prefab";
        public const string StylesDir = "Assets/CoachXuphir/Resources/" + CardTierStyle.ResourceFolder;
        public const string Version = "Card_v1";
        private const string SessionKey = "CoachXuphir.CardSetup." + Version;

        public static readonly string[] Faces = { "darksystem", "rookie", "prospect", "rising", "pro", "mpl", "legend" };

        static CardSetup()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoSetup;
        }

        private static void AutoSetup()
        {
            if (SessionState.GetBool(SessionKey, false)) return;
            if (!File.Exists(ModelPath) || (IsCurrent() && LayerReady())) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            SessionState.SetBool(SessionKey, true);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            {
                Debug.LogWarning($"[CoachXuphir] {ModelPath} belum terimpor sebagai model (glTFast). Jalankan Coach Xuphir → Kartu → Buat Prefab Kartu.");
                return;
            }
            Debug.Log("[CoachXuphir] Prefab kartu belum ada / versi lama: membuat dari player_card.glb …");
            BuildAll();
        }

        /// <summary>Prefab versi terbaru dan terdaftar di PrefabCatalog.</summary>
        public static bool IsCurrent()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (go == null || ScoutRoomSetup.Find(go.transform, Version) == null) return false;
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            return catalog != null && catalog.card != null;
        }

        public static bool LayerReady() => LayerMask.NameToLayer(AvatarPortraitRenderer.LayerName) >= 0;

        [MenuItem("Coach Xuphir/Kartu/Buat Prefab Kartu (dari player_card.glb)")]
        public static void BuildAll()
        {
            EnsureLayer(AvatarPortraitRenderer.LayerName);
            EnsureStyles();
            var prefab = BuildPrefab();
            if (prefab != null) RegisterInCatalog(prefab);
        }

        [MenuItem("Coach Xuphir/Kartu/Pakai Kartu Cadangan (buatan kode)")]
        public static void UseFallback()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            if (catalog == null) return;
            catalog.card = null;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[CoachXuphir] PrefabCatalog.card dikosongkan: kartu cadangan buatan kode dipakai lagi.");
        }

        /// <summary>-batchmode -executeMethod CoachXuphir.EditorTools.CardSetup.BatchSetup</summary>
        public static void BatchSetup()
        {
            try
            {
                AssetDatabase.Refresh();
                EnsureLayer(AvatarPortraitRenderer.LayerName);
                EnsureStyles();
                var prefab = BuildPrefab();
                if (prefab == null) { EditorApplication.Exit(1); return; }
                RegisterInCatalog(prefab);
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        // --- Layer, gaya tier, katalog ----------------------------------------------------------------

        /// <summary>Tambahkan layer ke Tags and Layers (slot user pertama yang kosong) bila belum ada.</summary>
        public static void EnsureLayer(string name)
        {
            if (LayerMask.NameToLayer(name) >= 0) return;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var layers = so.FindProperty("layers");
            for (var i = 8; i < layers.arraySize; i++)
            {
                var p = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(p.stringValue)) continue;
                p.stringValue = name;
                so.ApplyModifiedProperties();
                Debug.Log($"[CoachXuphir] Layer '{name}' ditambahkan di slot {i}.");
                return;
            }
            Debug.LogWarning($"[CoachXuphir] Tidak ada slot layer kosong untuk '{name}'.");
        }

        /// <summary>Aset CardTierStyle per tier (yang sudah ada tidak ditimpa, supaya warna bisa diatur di Inspector).</summary>
        public static void EnsureStyles()
        {
            CoachModelSetup.EnsureFolder(StylesDir);
            foreach (var tier in CardTierStyle.Tiers)
            {
                var path = $"{StylesDir}/CardTier_{tier}.asset";
                if (AssetDatabase.LoadAssetAtPath<CardTierStyle>(path) != null) continue;
                var s = CardTierStyle.CreateDefault(tier);
                AssetDatabase.CreateAsset(s, path);
            }
            AssetDatabase.SaveAssets();
            CardTierStyle.ClearCache();
        }

        public static void RegisterInCatalog(GameObject prefab)
        {
            CoachModelSetup.EnsureFolder(Path.GetDirectoryName(CoachModelSetup.CatalogPath)?.Replace('\\', '/'));
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CoachModelSetup.CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CoachModelSetup.CatalogPath);
            }
            catalog.card = prefab.GetComponent<PlayerCardView>();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CoachXuphir] PrefabCatalog.card = {PrefabPath}.");
        }

        // --- Tekstur dan material ---------------------------------------------------------------------

        /// <summary>
        /// Tekstur kartu: piksel transparan di PNG berwarna magenta (alpha 0); "Alpha Is Transparency" mengisinya dengan
        /// warna tetangga supaya filter bilinear/mipmap tidak memberi pinggiran pink.
        /// </summary>
        private static Texture2D ImportCardTexture(string name)
        {
            var path = $"{TexturesDir}/card_{name}.png";
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return null;
            var changed = false;
            void Set<T>(T now, T want, Action apply)
            {
                if (EqualityComparer<T>.Default.Equals(now, want)) return;
                apply();
                changed = true;
            }
            Set(imp.textureType, TextureImporterType.Default, () => imp.textureType = TextureImporterType.Default);
            Set(imp.alphaIsTransparency, true, () => imp.alphaIsTransparency = true);
            Set(imp.alphaSource, TextureImporterAlphaSource.FromInput, () => imp.alphaSource = TextureImporterAlphaSource.FromInput);
            Set(imp.sRGBTexture, true, () => imp.sRGBTexture = true);
            Set(imp.mipmapEnabled, true, () => imp.mipmapEnabled = true);
            Set(imp.filterMode, FilterMode.Trilinear, () => imp.filterMode = FilterMode.Trilinear);
            Set(imp.wrapMode, TextureWrapMode.Clamp, () => imp.wrapMode = TextureWrapMode.Clamp);
            Set(imp.maxTextureSize, 2048, () => imp.maxTextureSize = 2048);
            Set(imp.textureCompression, TextureImporterCompression.CompressedHQ, () => imp.textureCompression = TextureImporterCompression.CompressedHQ);
            Set(imp.npotScale, TextureImporterNPOTScale.None, () => imp.npotScale = TextureImporterNPOTScale.None);
            if (changed) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Shader UnlitShader() => Shader.Find("Universal Render Pipeline/Unlit") ?? CoachModelSetup.UrpShader();

        /// <summary>URP Unlit transparan (alpha blend), Cull Back: sisi depan tidak terlihat dari belakang.</summary>
        private static Material CardMaterial(string name, Texture2D tex)
        {
            CoachModelSetup.EnsureFolder(MaterialsDir);
            var path = $"{MaterialsDir}/Card_{name}.mat";
            var shader = UnlitShader();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "Card_" + name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1);
            mat.SetFloat("_Blend", 0);
            mat.SetFloat("_AlphaClip", 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CoreMaterial(Color color)
        {
            CoachModelSetup.EnsureFolder(MaterialsDir);
            var path = $"{MaterialsDir}/Card_core.mat";
            var shader = UnlitShader();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "Card_core" };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 0);
            mat.SetFloat("_Cull", (float)CullMode.Off);
            mat.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // --- Prefab ----------------------------------------------------------------------------------

        public static GameObject BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[CoachXuphir] {ModelPath} tidak bisa dimuat sebagai model (glTFast).");
                return null;
            }
            if (!File.Exists(SlotsPath))
            {
                Debug.LogError($"[CoachXuphir] {SlotsPath} tidak ada.");
                return null;
            }
            var slots = Json.Parse(File.ReadAllText(SlotsPath)).AsObj();
            CoachModelSetup.EnsureFolder(GeneratedDir);
            var materials = new Dictionary<string, Material>();
            foreach (var f in Faces) materials[f] = CardMaterial(f, ImportCardTexture(f));
            materials["back"] = CardMaterial("back", ImportCardTexture("back"));
            materials["core"] = CoreMaterial(Palette.Hex("#4A1018"));
            AssetDatabase.SaveAssets();

            var root = new GameObject("PlayerCard");
            try
            {
                var pivot = new GameObject("Pivot").transform;
                pivot.SetParent(root.transform, false);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Model";
                inst.transform.SetParent(pivot, false);
                // Depan glb = +Z; penonton ada di -Z anchor kartu.
                inst.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var cardRoot = ScoutRoomSetup.Find(inst.transform, "PlayerCard") ?? inst.transform;

                var view = root.AddComponent<PlayerCardView>();
                view.pivot = pivot;
                view.model = cardRoot;
                foreach (var face in Faces)
                {
                    var front = ScoutRoomSetup.Find(inst.transform, "Front_" + face);
                    if (front == null) throw new InvalidDataException($"player_card.glb: Front_{face} tidak ada.");
                    Assign(front, materials[face], 0);
                    var info = slots.Obj(face);
                    if (info == null) throw new InvalidDataException($"card_slots.json: tier {face} tidak ada.");
                    var size = info.Arr("quad_size_m");
                    var center = info.Arr("quad_center_m");
                    var layout = new PlayerCardView.FrontLayout
                    {
                        tier = face,
                        front = front.gameObject,
                        quadSize = new Vector2(F(size[0]), F(size[1])),
                        // glTFast membalik X: pusat lokal Unity = (-x, y).
                        quadCenter = new Vector2(-F(center[0]), F(center[1])),
                    };
                    var slotObj = info.Obj("slots");
                    foreach (var kv in slotObj)
                    {
                        var r = kv.Value.AsObj().Arr("rect_pct");
                        layout.slots.Add(new PlayerCardView.SlotRect { name = kv.Key, pct = new Vector4(F(r[0]), F(r[1]), F(r[2]), F(r[3])) });
                        if (ScoutRoomSetup.Find(front, "Slot_" + kv.Key) == null)
                            Debug.LogWarning($"[CoachXuphir] player_card.glb: Front_{face}/Slot_{kv.Key} tidak ada.");
                    }
                    view.fronts.Add(layout);
                    front.gameObject.SetActive(face == "rookie");
                }
                var back = ScoutRoomSetup.Find(inst.transform, "Back");
                var core = ScoutRoomSetup.Find(inst.transform, "Core");
                if (back != null) Assign(back, materials["back"], 0);
                if (core != null) Assign(core, materials["core"], 0);
                view.back = back != null ? back.gameObject : null;
                view.core = core != null ? core.gameObject : null;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                var marker = new GameObject(Version);
                marker.transform.SetParent(root.transform, false);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[CoachXuphir] Prefab kartu dibuat: {PrefabPath} ({view.fronts.Count} tier, {view.fronts[0].slots.Count} slot per tier).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static float F(object o) => Convert.ToSingle(o);

        private static void Assign(Transform node, Material mat, int depth)
        {
            foreach (var r in node.GetComponentsInChildren<Renderer>(true))
            {
                // Hanya mesh node ini (bukan anak Slot_*, yang kosong).
                if (r.transform != node && r.transform.parent != node) continue;
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }
    }
}
