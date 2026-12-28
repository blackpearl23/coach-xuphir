using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace CoachXuphir
{
    /// <summary>Unduh dan simpan gambar (foto profil TikTok, logo tim). URL gagal tidak dicoba ulang.</summary>
    public sealed class ImageCache : MonoBehaviour
    {
        private readonly Dictionary<string, Texture2D> done = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, List<Action<Texture2D>>> pending = new Dictionary<string, List<Action<Texture2D>>>();
        private readonly HashSet<string> failed = new HashSet<string>();
        private readonly LinkedList<string> order = new LinkedList<string>();
        private readonly HashSet<string> pinned = new HashSet<string>();

        /// <summary>Batas jumlah gambar di memori (foto profil terus bertambah selama live).</summary>
        public int capacity = 200;
        /// <summary>Foto diperkecil ke ukuran ini supaya memori tetap kecil selama live berjam-jam.</summary>
        public int maxSize = 192;

        /// <summary>Gambar yang tidak boleh dibuang (misal foto di Wall of Legend).</summary>
        public void Pin(string url)
        {
            if (!string.IsNullOrEmpty(url)) pinned.Add(url);
        }

        public void Get(string url, Action<Texture2D> callback)
        {
            if (string.IsNullOrEmpty(url) || failed.Contains(url))
            {
                callback?.Invoke(null);
                return;
            }
            if (done.TryGetValue(url, out var tex) && tex != null)
            {
                callback?.Invoke(tex);
                return;
            }
            if (pending.TryGetValue(url, out var list))
            {
                list.Add(callback);
                return;
            }
            pending[url] = new List<Action<Texture2D>> { callback };
            StartCoroutine(Download(url));
        }

        private IEnumerator Download(string url)
        {
            Texture2D tex = null;
            using (var req = UnityWebRequestTexture.GetTexture(url, true))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    tex = DownloadHandlerTexture.GetContent(req);
                    if (tex != null)
                    {
                        tex = Shrink(tex);
                        tex.wrapMode = TextureWrapMode.Clamp;
                        Remember(url, tex);
                    }
                }
                else
                {
                    failed.Add(url);
                }
            }
            if (pending.TryGetValue(url, out var callbacks))
            {
                pending.Remove(url);
                foreach (var cb in callbacks)
                {
                    try { cb?.Invoke(tex); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
        }

        private Texture2D Shrink(Texture2D src)
        {
            if (src.width <= maxSize && src.height <= maxSize) return src;
            var scale = (float)maxSize / Mathf.Max(src.width, src.height);
            var w = Mathf.Max(1, Mathf.RoundToInt(src.width * scale));
            var h = Mathf.Max(1, Mathf.RoundToInt(src.height * scale));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
            dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            dst.Apply(false, true);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(src);
            return dst;
        }

        private void Remember(string url, Texture2D tex)
        {
            done[url] = tex;
            order.AddLast(url);
            // Buang yang paling lama, kecuali yang di-pin. Nametag yang masih tampil memakai foto
            // terbaru, jadi yang terbuang sudah tidak terlihat.
            var guard = order.Count;
            while (order.Count > capacity && guard-- > 0)
            {
                var old = order.First.Value;
                order.RemoveFirst();
                if (pinned.Contains(old))
                {
                    order.AddLast(old);
                    continue;
                }
                if (done.TryGetValue(old, out var t))
                {
                    done.Remove(old);
                    if (t != null) Destroy(t);
                }
            }
        }
    }
}
