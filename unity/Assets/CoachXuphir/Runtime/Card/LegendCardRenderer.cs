using System.Diagnostics;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoachXuphir
{
    /// <summary>
    /// Merender kartu Legend lengkap (kartu glb + potret avatar) ke tekstur 512×768 untuk Wall of Legend.
    /// Satu salinan kartu di layer Portrait, jauh di bawah ruangan, dengan kamera ortografis sendiri.
    /// Potret: bila kartu pemain ini sedang tampil, teksturnya dipakai langsung (tanpa render ulang); bila tidak
    /// (legend lama, uji), avatar dirender sekali ke RenderTexture sementara.
    /// </summary>
    public sealed class LegendCardRenderer : MonoBehaviour
    {
        public const int Width = 512;
        public const int Height = 768;

        public AvatarPortraitRenderer portraits;
        public Vector3 position = new Vector3(0, -400, 0);

        private PlayerCardView card;
        private Camera cam;

        /// <summary>Waktu CPU render kartu terakhir (ms).</summary>
        public float LastMs { get; private set; }
        public int Rendered { get; private set; }

        public static LegendCardRenderer Create(Transform parent, PlayerCardView prefab, AvatarPortraitRenderer portraits)
        {
            if (prefab == null) return null;
            var go = new GameObject("LegendCardRenderer");
            if (parent != null) go.transform.SetParent(parent, false);
            var r = go.AddComponent<LegendCardRenderer>();
            r.portraits = portraits;
            r.Init(prefab);
            return r;
        }

        private void Init(PlayerCardView prefab)
        {
            var layer = AvatarPortraitRenderer.Layer;
            transform.position = position;
            transform.rotation = Quaternion.identity;
            card = Instantiate(prefab, transform);
            card.name = "LegendCard";
            card.transform.localPosition = Vector3.zero;
            card.transform.localRotation = Quaternion.identity;
            foreach (var t in card.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            card.Build();
            foreach (var t in card.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            card.portraits = null; // potret dipasang manual
            card.gameObject.SetActive(false);

            var camGo = new GameObject("LegendCardCamera");
            camGo.layer = layer;
            camGo.transform.SetParent(transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.cullingMask = AvatarPortraitRenderer.Mask;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#120E06");
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 4;
            cam.allowHDR = false;
        }

        /// <summary>Render kartu Legend (pemanggil menghancurkan hasilnya).</summary>
        public Texture2D Render(LegendEntry legend, BootstrapData data, int width = Width, int height = Height)
        {
            var sw = Stopwatch.StartNew();
            var d = data ?? BootstrapData.Defaults();
            card.gameObject.SetActive(true);
            RenderTexture tempPortrait = null, tempHead = null;
            try
            {
                var tierId = "legend";
                card.ShowInstant(legend.Name, legend.Role, tierId, legend.Ovr, legend.Stats, d, null, legend.Team, PlayerExpression.Senang);
                AttachPortrait(legend, ref tempPortrait, ref tempHead);
                Frame(width / (float)height);
                var tex = Capture(width, height);
                tex.name = "legend_" + legend.Id;
                Rendered++;
                return tex;
            }
            finally
            {
                card.gameObject.SetActive(false);
                if (tempPortrait != null) RenderTexture.ReleaseTemporary(tempPortrait);
                if (tempHead != null) RenderTexture.ReleaseTemporary(tempHead);
                sw.Stop();
                LastMs = (float)sw.Elapsed.TotalMilliseconds;
            }
        }

        private void AttachPortrait(LegendEntry legend, ref RenderTexture tempPortrait, ref RenderTexture tempHead)
        {
            if (portraits == null) return;
            for (var s = 0; s < AvatarPortraitRenderer.Slots; s++)
                if (!string.IsNullOrEmpty(legend.UserId) && portraits.SlotUser(s) == legend.UserId)
                {
                    card.SetPortraitTextures(portraits.PortraitTexture(s), portraits.HeadTexture(s));
                    return;
                }
            var avatarId = portraits.AvatarFor(legend.UserId, legend.Role);
            tempPortrait = RenderTexture.GetTemporary(AvatarPortraitRenderer.PortraitSize, AvatarPortraitRenderer.PortraitSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            tempHead = RenderTexture.GetTemporary(AvatarPortraitRenderer.HeadSize, AvatarPortraitRenderer.HeadSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var ok = portraits.RenderInto(tempPortrait, avatarId, PlayerExpression.Senang, "legend", false);
            ok &= portraits.RenderInto(tempHead, avatarId, PlayerExpression.Normal, "legend", true);
            if (ok) card.SetPortraitTextures(tempPortrait, tempHead);
        }

        /// <summary>Kamera ortografis memuat seluruh Front Legend (sinar dan mahkota di luar bingkai ikut).</summary>
        private void Frame(float aspect)
        {
            var front = card.ActiveLayout?.front;
            var r = front != null ? front.GetComponentInChildren<Renderer>() : null;
            var b = r != null ? r.bounds : new Bounds(card.transform.position, new Vector3(0.6f, 0.8f, 0.01f));
            cam.aspect = aspect;
            var size = Mathf.Max(b.size.y / 2f, b.size.x / aspect / 2f);
            cam.orthographicSize = size * 1.02f;
            // Depan kartu menghadap -Z dunia (pivot identitas, model diputar 180°).
            cam.transform.position = new Vector3(b.center.x, b.center.y, b.center.z - 1.5f);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
        }

        private Texture2D Capture(int w, int h)
        {
            Canvas.ForceUpdateCanvases();
            if (AvatarPortraitRenderer.Headless) return new Texture2D(w, h, TextureFormat.RGB24, false);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
