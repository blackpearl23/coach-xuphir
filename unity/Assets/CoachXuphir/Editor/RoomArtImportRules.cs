using System;
using UnityEditor;
using UnityEngine;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Setelan import gambar ruangan (<c>Assets/Art/Room/*.png</c>, mis. banner_motto.png): Default, Alpha Is Transparency,
    /// Max Size 2048, kompresi High Quality, Bilinear, Mip Maps, Clamp.
    /// </summary>
    public sealed class RoomArtImportRules : AssetPostprocessor
    {
        public const string Folder = "Assets/Art/Room/";

        public static bool Applies(string path) =>
            !string.IsNullOrEmpty(path) && path.Replace('\\', '/').StartsWith(Folder, StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        private void OnPreprocessTexture()
        {
            if (Applies(assetPath)) Apply((TextureImporter)assetImporter);
        }

        public static bool Apply(TextureImporter t)
        {
            var changed = false;
            void Set<T>(T now, T want, Action<T> set)
            {
                if (Equals(now, want)) return;
                set(want);
                changed = true;
            }
            Set(t.textureType, TextureImporterType.Default, v => t.textureType = v);
            Set(t.alphaSource, TextureImporterAlphaSource.FromInput, v => t.alphaSource = v);
            Set(t.alphaIsTransparency, true, v => t.alphaIsTransparency = v);
            Set(t.maxTextureSize, 2048, v => t.maxTextureSize = v);
            Set(t.textureCompression, TextureImporterCompression.CompressedHQ, v => t.textureCompression = v);
            Set(t.filterMode, FilterMode.Bilinear, v => t.filterMode = v);
            Set(t.mipmapEnabled, true, v => t.mipmapEnabled = v);
            Set(t.wrapMode, TextureWrapMode.Clamp, v => t.wrapMode = v);
            Set(t.sRGBTexture, true, v => t.sRGBTexture = v);
            return changed;
        }

        /// <summary>Terapkan ulang ke gambar yang sudah terimpor sebelum aturan ini ada.</summary>
        public static void ReimportAll()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Applies(path) && AssetImporter.GetAtPath(path) is TextureImporter t && Apply(t)) t.SaveAndReimport();
            }
        }
    }
}
