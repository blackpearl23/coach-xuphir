using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Wall of Legend: bingkai kartu Legend, maksimal <see cref="capacity"/> terbaru (sisanya tetap di
    /// SQLite server). Saat tersambung, server mengirim ulang legend.add untuk isi dinding, jadi
    /// dinding tetap terisi setelah aplikasi direstart.
    /// </summary>
    public sealed class WallOfLegendView : MonoBehaviour
    {
        [Tooltip("Bidang dinding. Bingkai disusun di XY lokal, menghadap -Z lokal.")]
        public Transform framesRoot;
        public int capacity = 30;
        public int columns = 6;
        public Vector2 frameSize = new Vector2(0.34f, 0.48f);
        public Vector2 spacing = new Vector2(0.06f, 0.07f);

        private sealed class Frame
        {
            public long Id;
            public GameObject Root;
            public Renderer Border;
            public float Glow;
        }

        // Terbaru di depan.
        private readonly List<Frame> frames = new List<Frame>();
        private readonly HashSet<long> ids = new HashSet<long>();

        public int Count => frames.Count;

        /// <summary>Titik fokus kamera: bingkai terbaru (atau tengah dinding).</summary>
        public Vector3 Focus => frames.Count > 0 ? frames[0].Root.transform.position : (framesRoot != null ? framesRoot.position : transform.position);

        public void Clear()
        {
            foreach (var f in frames) Destroy(f.Root);
            frames.Clear();
            ids.Clear();
        }

        /// <returns>true bila legend ini baru ditambahkan (bukan duplikat dari sambung ulang).</returns>
        public bool Add(LegendEntry legend, BootstrapData data, ImageCache images, bool highlight)
        {
            if (legend == null || ids.Contains(legend.Id)) return false;
            if (framesRoot == null) framesRoot = transform;
            ids.Add(legend.Id);
            var f = Build(legend, data, images);
            f.Glow = highlight ? 6f : 0f;
            frames.Insert(0, f);
            while (frames.Count > capacity)
            {
                var old = frames[frames.Count - 1];
                frames.RemoveAt(frames.Count - 1);
                ids.Remove(old.Id);
                Destroy(old.Root);
            }
            Layout();
            return true;
        }

        private void Layout()
        {
            var rows = Mathf.CeilToInt(capacity / (float)columns);
            var w = columns * frameSize.x + (columns - 1) * spacing.x;
            var h = rows * frameSize.y + (rows - 1) * spacing.y;
            for (var i = 0; i < frames.Count; i++)
            {
                var c = i % columns;
                var r = i / columns;
                var x = -w / 2 + frameSize.x / 2 + c * (frameSize.x + spacing.x);
                var y = h / 2 - frameSize.y / 2 - r * (frameSize.y + spacing.y);
                frames[i].Root.transform.localPosition = new Vector3(x, y, 0);
            }
        }

        private Frame Build(LegendEntry legend, BootstrapData data, ImageCache images)
        {
            var root = new GameObject("Legend_" + legend.Id);
            root.transform.SetParent(framesRoot, false);
            var border = Mats.Primitive(PrimitiveType.Cube, "Border", root.transform, new Vector3(0, 0, -0.005f), new Vector3(frameSize.x, frameSize.y, 0.02f), Palette.TierAccent("legend"));
            Mats.Primitive(PrimitiveType.Cube, "Inner", root.transform, new Vector3(0, 0, -0.016f), new Vector3(frameSize.x * 0.88f, frameSize.y * 0.91f, 0.004f), Palette.Tier("legend"));

            // 340x480 px → 0,001 m/px.
            var canvas = Ui.WorldCanvas(root.transform, "Card", new Vector2(300, 440), frameSize.x * 0.88f / 300f, 1);
            canvas.transform.localPosition = new Vector3(0, 0, -0.02f);
            var t = canvas.transform;
            var gold = Palette.TierAccent("legend");
            var photo = Ui.Raw(t, "Photo", 60, 20, 180, 180, Palette.Role(legend.Role) * 0.8f);
            var initial = Ui.Label(photo.transform, "Initial", 0, 0, 180, 180, Ui.Initials(legend.Name), 90, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (!string.IsNullOrEmpty(legend.AvatarUrl) && images != null)
            {
                images.Pin(legend.AvatarUrl);
                images.Get(legend.AvatarUrl, tex =>
                {
                    if (photo == null || tex == null) return;
                    photo.texture = tex;
                    photo.color = Color.white;
                    initial.enabled = false;
                });
            }
            Ui.Label(t, "Ovr", 0, 205, 300, 90, legend.Ovr.ToString(), 84, TextAnchor.MiddleCenter, gold, FontStyle.Bold);
            Ui.Label(t, "Name", 10, 292, 280, 60, Ui.Clip(legend.Name, 18), 40, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Label(t, "Role", 10, 345, 280, 40, data?.RoleLabel(legend.Role) ?? legend.Role, 30, TextAnchor.MiddleCenter, Palette.Role(legend.Role));
            var team = legend.Team != null ? data?.TeamName(legend.Team) ?? legend.Team : "";
            Ui.Label(t, "Team", 10, 385, 280, 44, team, 32, TextAnchor.MiddleCenter, Palette.Hex(data?.Team(legend.Team)?.Color, gold), FontStyle.Bold);
            return new Frame { Id = legend.Id, Root = root, Border = border.GetComponent<Renderer>() };
        }

        private void Update()
        {
            foreach (var f in frames)
            {
                var gold = Palette.TierAccent("legend");
                var shimmer = 0.15f + 0.1f * Mathf.Sin(Time.time * 2f + f.Id);
                var glow = shimmer;
                if (f.Glow > 0)
                {
                    f.Glow -= Time.deltaTime;
                    glow = 0.6f + 0.4f * Mathf.Sin(Time.time * 8f);
                }
                Mats.Tint(f.Border, null, gold * glow);
            }
        }
    }
}
