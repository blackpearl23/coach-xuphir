using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CoachXuphir
{
    /// <summary>
    /// Klip suara Coach per lineId. File diambil dari Game Server (/media/audio/...) sesuai field
    /// <c>audio</c> di lines.json, jadi Unity tidak perlu tahu path disk. Setelah bootstrap, semua klip
    /// dimuat di latar (beberapa sekaligus) supaya kalimat reaksi bisa diputar tanpa jeda.
    /// </summary>
    public sealed class AudioLibrary : MonoBehaviour
    {
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, List<Action<AudioClip>>> pending = new Dictionary<string, List<Action<AudioClip>>>();
        private readonly HashSet<string> failed = new HashSet<string>();
        private readonly Queue<string> prefetch = new Queue<string>();
        private BootstrapData bootstrap;
        private DisplayConnection connection;
        private int active;

        public int parallelDownloads = 4;
        public int Loaded => clips.Count;
        public int Failed => failed.Count;
        public int Total => bootstrap?.Lines.Count ?? 0;

        public void Configure(BootstrapData data, DisplayConnection conn)
        {
            var reload = bootstrap == null || conn != connection;
            bootstrap = data;
            connection = conn;
            failed.Clear();
            if (!reload) return;
            prefetch.Clear();
            foreach (var id in data.Lines.Keys) if (!clips.ContainsKey(id)) prefetch.Enqueue(id);
        }

        /// <summary>
        /// Ganti daftar kalimat tanpa memutus koneksi (lines.update). Klip yang file audionya berubah
        /// atau kalimatnya dihapus dibuang; kalimat baru dan yang berubah dimuat ulang di latar.
        /// </summary>
        public void UpdateLines(Dictionary<string, LineInfo> lines)
        {
            if (bootstrap == null || lines == null) return;
            var old = bootstrap.Lines;
            bootstrap.Lines = lines;
            foreach (var kv in old)
            {
                if (lines.TryGetValue(kv.Key, out var now) && now.Audio == kv.Value.Audio) continue;
                if (clips.TryGetValue(kv.Key, out var clip))
                {
                    clips.Remove(kv.Key);
                    if (clip != null) Destroy(clip);
                }
                failed.Remove(kv.Key);
            }
            foreach (var id in lines.Keys)
                if (!clips.ContainsKey(id) && !pending.ContainsKey(id) && !failed.Contains(id)) prefetch.Enqueue(id);
        }

        /// <summary>Panjang klip (detik) bila sudah dimuat.</summary>
        public double? Length(string lineId)
            => lineId != null && clips.TryGetValue(lineId, out var c) && c != null ? c.length : (double?)null;

        public AudioClip Peek(string lineId) => lineId != null && clips.TryGetValue(lineId, out var c) ? c : null;

        public void Get(string lineId, Action<AudioClip> callback)
        {
            if (lineId == null || bootstrap == null) { callback?.Invoke(null); return; }
            if (clips.TryGetValue(lineId, out var clip)) { callback?.Invoke(clip); return; }
            if (failed.Contains(lineId)) { callback?.Invoke(null); return; }
            if (pending.TryGetValue(lineId, out var list)) { list.Add(callback); return; }
            pending[lineId] = new List<Action<AudioClip>> { callback };
            StartCoroutine(Load(lineId));
        }

        private void Update()
        {
            while (active < parallelDownloads && prefetch.Count > 0)
            {
                var id = prefetch.Dequeue();
                if (clips.ContainsKey(id) || pending.ContainsKey(id)) continue;
                pending[id] = new List<Action<AudioClip>>();
                StartCoroutine(Load(id));
            }
        }

        private IEnumerator Load(string lineId)
        {
            active++;
            AudioClip clip = null;
            var line = bootstrap.Line(lineId);
            if (line != null && !string.IsNullOrEmpty(line.Audio) && connection != null)
            {
                var url = connection.Asset(bootstrap.AssetsBase, line.Audio).AbsoluteUri;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(url, TypeOf(line.Audio)))
                {
                    req.timeout = 15;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        clip = DownloadHandlerAudioClip.GetContent(req);
                        if (clip != null) clip.name = lineId;
                    }
                    else
                    {
                        Debug.LogWarning($"[audio] gagal memuat {lineId} ({url}): {req.error}");
                    }
                }
            }
            active--;
            if (clip != null) clips[lineId] = clip;
            else failed.Add(lineId);
            if (pending.TryGetValue(lineId, out var callbacks))
            {
                pending.Remove(lineId);
                foreach (var cb in callbacks)
                {
                    try { cb?.Invoke(clip); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
        }

        public static AudioType TypeOf(string path)
        {
            switch (Path.GetExtension(path ?? "").ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".mp3": return AudioType.MPEG;
                case ".wav": return AudioType.WAV;
                default: return AudioType.UNKNOWN;
            }
        }
    }
}
