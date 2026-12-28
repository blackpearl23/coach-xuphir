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

        private sealed class Slot
        {
            public TeamInfo Team;
            public Renderer Panel;
            public Color Color;
            public float Flash;
            public float Blink;
            public int Picks;
            public Text Count;
        }

        private readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();

        public void SetTeams(IList<TeamInfo> teams, DisplayConnection conn, string assetsBase, ImageCache images)
        {
            if (slotsRoot == null) slotsRoot = transform;
            var keep = new Dictionary<string, int>();
            foreach (var s in slots) keep[s.Key] = s.Value.Picks;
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

        /// <summary>Tim mengambil pemain: logo menyala terang beberapa detik.</summary>
        public void Flash(string teamId, float seconds = 4f)
        {
            if (teamId == null || !slots.TryGetValue(teamId, out var s)) return;
            s.Flash = seconds;
            s.Picks++;
            s.Count.text = s.Picks.ToString();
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
                s.Count.text = "";
            }
        }

        public Vector3 SlotPosition(string teamId)
            => teamId != null && slots.TryGetValue(teamId, out var s) ? s.Panel.transform.position : transform.position;

        private void Update()
        {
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
    }
}
