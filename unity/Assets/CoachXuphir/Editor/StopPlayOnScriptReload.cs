using UnityEditor;
using UnityEngine;

namespace CoachXuphir.EditorTools
{
    /// <summary>
    /// Bila script dikompilasi ulang saat Play, Unity melanjutkan Play dengan referensi runtime yang hilang
    /// (koneksi Game Server, delegate, objek yang dibangun di Awake). Klien display tidak bisa melanjutkan
    /// dari keadaan itu, jadi Play dihentikan; tekan Play lagi untuk menyambung ulang.
    /// </summary>
    [InitializeOnLoad]
    internal static class StopPlayOnScriptReload
    {
        static StopPlayOnScriptReload()
        {
            if (!EditorApplication.isPlaying) return;
            Debug.LogWarning("[CoachXuphir] Script dikompilasi ulang saat Play; Play dihentikan. Tekan Play lagi.");
            EditorApplication.isPlaying = false;
        }
    }
}
