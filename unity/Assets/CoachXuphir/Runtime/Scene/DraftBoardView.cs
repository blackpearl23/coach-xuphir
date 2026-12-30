using System;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Draft Board di dinding belakang: 9 logo tim (grid 3×3) yang menyala saat tim itu mengambil pemain.
    /// Slot dibuat otomatis di <see cref="slotsRoot"/> dari data teams.json; logo memakai gambar dari
    /// server bila <c>logo</c> diisi, atau kotak warna + nama tim sebagai placeholder.
    /// </summary>
    public sealed class DraftBoardView : MonoBehaviour
    {
        [Tooltip("Permukaan papan. Slot disusun di bidang XY lokal, menghadap -Z lokal (ke kamera).")]
        public Transform slotsRoot;
        public Vector2 boardSize = new Vector2(1.5f, 1.1f);
        public int columns = 3;

        /// <summary>Plakat tim di model ruangan asli (DraftBoard &gt; Plaque_01..09).</summary>
        [Serializable]
        public sealed class Plaque
        {
            public Transform root;
            public Renderer body;
            public Renderer bulb;
            public Transform logoAnchor;
            [Tooltip("Quad logo di LogoAnchor (nonaktif sampai logo tim tersedia).")]
            public Renderer logo;
        }

        [Header("Plakat (ruangan asli). Kosong = papan placeholder buatan kode.")]
        public Plaque[] plaques = new Plaque[0];
        [Tooltip("Lama plakat menyala saat timnya mendraft (detik).")]
        public float plaqueFlashSeconds = 2f;
        public Color bulbOn = new Color(1f, 0.9f, 0.6f);
        public float bulbIdle = 0.25f;

        public bool UsesPlaques => plaques != null && plaques.Length > 0;

        private sealed class Slot
        {
            public TeamInfo Team;
            public Renderer Panel;
            public Color Color;
            public float Flash;
            public float Blink;
            public int Picks;
            public Text Count;
            public Renderer Bulb;
            public int PlaqueIndex = -1;
        }

        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Indeks plakat (0-based) untuk tim, -1 bila tidak ada.</summary>
        public int PlaqueOf(string teamId) => teamId != null && slots.TryGetValue(teamId, out var s) ? s.PlaqueIndex : -1;

        /// <summary>Plakat sedang menyala (flash) untuk tim ini.</summary>
        public bool IsLit(string teamId) => teamId != null && slots.TryGetValue(teamId, out var s) && s.Flash > 0;

        /// <summary>
        /// Pemetaan tim → plakat: <c>plaque</c> (1..9) di teams.json bila ada dan belum dipakai, sisanya plakat kosong
        /// pertama sesuai urutan tim. Dipisah supaya bisa dites tanpa scene.
        /// </summary>
        public static int[] MapPlaques(IList<TeamInfo> teams, int plaqueCount)
        {
            var map = new int[teams.Count];
            var used = new bool[plaqueCount];
            for (var i = 0; i < teams.Count; i++)
            {
                map[i] = -1;
                var p = teams[i].Plaque - 1;
                if (p >= 0 && p < plaqueCount && !used[p])
                {
                    map[i] = p;
                    used[p] = true;
                }
            }
            for (var i = 0; i < teams.Count; i++)
            {
                if (map[i] >= 0) continue;
                for (var p = 0; p < plaqueCount; p++)
                    if (!used[p])
                    {
                        map[i] = p;
                        used[p] = true;
                        break;
                    }
            }
            return map;
        }

        private readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();

        public void SetTeams(IList<TeamInfo> teams, DisplayConnection conn, string assetsBase, ImageCache images)
        {
            var keep = new Dictionary<string, int>();
            foreach (var s in slots) keep[s.Key] = s.Value.Picks;
            if (UsesPlaques)
            {
                SetPlaqueTeams(teams, keep, conn, assetsBase, images);
                return;
            }
            if (slotsRoot == null) slotsRoot = transform;
            for (var i = slotsRoot.childCount - 1; i >= 0; i--) Destroy(slotsRoot.GetChild(i).gameObject);
            slots.Clear();
            if (teams == null || teams.Count == 0) return;

            var rows = Mathf.CeilToInt(teams.Count / (float)columns);
            var cell = new Vector2(boardSize.x / columns, boardSize.y / rows);
            for (var i = 0; i < teams.Count; i++)
            {
                var team = teams[i];
                var c = i % columns;
                var r = i / columns;
                var center = new Vector3(-boardSize.x / 2 + cell.x * (c + 0.5f), boardSize.y / 2 - cell.y * (r + 0.5f), 0);
                var color = Palette.Hex(team.Color, Color.gray);

                var root = new GameObject("Team_" + team.Id).transform;
                root.SetParent(slotsRoot, false);
                root.localPosition = center;
                var panel = Mats.Primitive(PrimitiveType.Cube, "Panel", root, new Vector3(0, 0, -0.01f), new Vector3(cell.x * 0.88f, cell.y * 0.84f, 0.02f), color * 0.55f);

                var canvas = Ui.WorldCanvas(root, "Label", new Vector2(400, 300), cell.x * 0.88f / 400f, 2);
                canvas.transform.localPosition = new Vector3(0, 0, -0.025f);
                var logo = Ui.Raw(canvas.transform, "Logo", 120, 20, 160, 160, new Color(1, 1, 1, 0));
                var name = Ui.Label(canvas.transform, "Name", 0, 170, 400, 90, team.Name, 64, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
                Ui.Outline(name);
                var count = Ui.Label(canvas.transform, "Count", 300, 4, 96, 60, "", 44, TextAnchor.UpperRight, Palette.Accent, FontStyle.Bold);
                if (!string.IsNullOrEmpty(team.Logo) && conn != null && images != null)
                {
                    images.Get(conn.Asset(assetsBase, team.Logo).AbsoluteUri, tex =>
                    {
                        if (logo == null || tex == null) return;
                        logo.texture = tex;
                        logo.color = Color.white;
                        images.Pin(conn.Asset(assetsBase, team.Logo).AbsoluteUri);
                    });
                }

                var slot = new Slot { Team = team, Panel = panel.GetComponent<Renderer>(), Color = color, Count = count };
                if (keep.TryGetValue(team.Id, out var picks)) slot.Picks = picks;
                slot.Count.text = slot.Picks > 0 ? slot.Picks.ToString() : "";
                slots[team.Id] = slot;
            }
        }

        private void SetPlaqueTeams(IList<TeamInfo> teams, Dictionary<string, int> keep, DisplayConnection conn, string assetsBase, ImageCache images)
        {
            slots.Clear();
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var p in plaques)
                if (p != null && p.logo != null) p.logo.gameObject.SetActive(false);
            if (teams == null || teams.Count == 0) return;
            var map = MapPlaques(teams, plaques.Length);
            for (var i = 0; i < teams.Count; i++)
            {
                if (map[i] < 0 || plaques[map[i]] == null || plaques[map[i]].body == null)
                {
                    Debug.LogWarning($"[CoachXuphir] Draft Board: tim {teams[i].Id} tidak dapat plakat (hanya {plaques.Length}).");
                    continue;
                }
                var plaque = plaques[map[i]];
                var team = teams[i];
                var mat = plaque.body.sharedMaterial;
                var color = mat != null && mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : Palette.Hex(team.Color, Color.gray);
                var slot = new Slot { Team = team, Panel = plaque.body, Bulb = plaque.bulb, Color = color, PlaqueIndex = map[i] };
                if (keep.TryGetValue(team.Id, out var picks)) slot.Picks = picks;
                slots[team.Id] = slot;
                if (!string.IsNullOrEmpty(team.Logo) && conn != null && images != null && plaque.logo != null)
                {
                    var url = conn.Asset(assetsBase, team.Logo).AbsoluteUri;
                    var logo = plaque.logo;
                    images.Get(url, tex =>
                    {
                        if (logo == null || tex == null) return;
                        images.Pin(url);
                        var b = new MaterialPropertyBlock();
                        b.SetTexture(BaseMapId, tex);
                        b.SetColor(BaseColorId, Color.white);
                        logo.SetPropertyBlock(b);
                        logo.gameObject.SetActive(true);
                    });
                }
                Debug.Log($"[CoachXuphir] Draft Board: {team.Name} → Plaque_{map[i] + 1:00}");
            }
        }

        /// <summary>Tim mengambil pemain: logo menyala terang beberapa detik (plakat: <see cref="plaqueFlashSeconds"/>).</summary>
        public void Flash(string teamId, float seconds = 4f)
        {
            if (teamId == null || !slots.TryGetValue(teamId, out var s)) return;
            s.Flash = UsesPlaques ? plaqueFlashSeconds : seconds;
            s.Picks++;
            if (s.Count != null) s.Count.text = s.Picks.ToString();
        }

        /// <summary>Bidding war / Draft Day: tim-tim pesaing berkedip.</summary>
        public void Contest(IEnumerable<string> teamIds, float seconds = 2.5f)
        {
            if (teamIds == null) return;
            foreach (var id in teamIds)
                if (id != null && slots.TryGetValue(id, out var s)) s.Blink = seconds;
        }

        /// <summary>Musim Baru / sesi baru: hitungan pick dikosongkan.</summary>
        public void ResetPicks()
        {
            foreach (var s in slots.Values)
            {
                s.Picks = 0;
                if (s.Count != null) s.Count.text = "";
            }
        }

        public Vector3 SlotPosition(string teamId)
            => teamId != null && slots.TryGetValue(teamId, out var s) ? s.Panel.transform.position : transform.position;

        private void Update()
        {
            if (UsesPlaques)
            {
                UpdatePlaques();
                return;
            }
            foreach (var s in slots.Values)
            {
                var glow = 0f;
                if (s.Flash > 0)
                {
                    s.Flash -= Time.deltaTime;
                    glow = Mathf.Max(glow, 0.65f + 0.35f * Mathf.Sin(Time.time * 10f));
                }
                if (s.Blink > 0)
                {
                    s.Blink -= Time.deltaTime;
                    glow = Mathf.Max(glow, Mathf.Repeat(Time.time * 4f, 1f) < 0.5f ? 0.8f : 0.1f);
                }
                var c = Color.Lerp(s.Color * 0.55f, s.Color, glow);
                Mats.Tint(s.Panel, c, s.Color * glow * 0.9f);
            }
        }
    
        private void UpdatePlaques()
        {
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var s in slots.Values)
            {
                var glow = 0f;
                var bulb = bulbIdle;
                if (s.Flash > 0)
                {
                    s.Flash -= Time.deltaTime;
                    glow = 1.4f;
                    // Bulb berkedip cepat selama plakat menyala.
                    bulb = Mathf.Repeat(Time.time * 6f, 1f) < 0.5f ? 3f : 0.1f;
                }
                if (s.Blink > 0)
                {
                    s.Blink -= Time.deltaTime;
                    var on = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
                    bulb = Mathf.Max(bulb, on ? 2f : 0.1f);
                    glow = Mathf.Max(glow, on ? 0.5f : 0f);
                }
                s.Panel.GetPropertyBlock(block);
                block.SetColor(EmissionId, s.Color * glow);
                s.Panel.SetPropertyBlock(block);
                if (s.Bulb != null)
                {
                    s.Bulb.GetPropertyBlock(block);
                    block.SetColor(EmissionId, bulbOn * bulb);
                    s.Bulb.SetPropertyBlock(block);
                }
            }
        }
    }
}
