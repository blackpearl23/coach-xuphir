using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CoachXuphir
{
    /// <summary>Post-processing URP (Bloom ringan untuk neon) hanya bila ruangan membawa Volume sendiri.</summary>
    public static class RoomPostProcessing
    {
        public static bool Enable(Camera cam, RoomView room)
        {
            if (cam == null || room == null || room.GetComponentInChildren<Volume>(true) == null) return false;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;
            cam.allowHDR = true;
            return true;
        }
    }
}
