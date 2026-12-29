using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Ikon role pixel art 12×12 buatan sendiri (bukan aset game): taring (jungle), perisai (roam),
    /// busur dan panah (gold), pedang (exp), orb (mid), bintang (lain). Dipakai di nametag bila foto
    /// profil gagal dimuat atau tidak ada.
    /// </summary>
    public static class RoleIcons
    {
        private static readonly Dictionary<string, string[]> Patterns = new Dictionary<string, string[]>
        {
            ["jungle"] = new[]
            {
                "............",
                ".#.....#....",
                ".##...##....",
                ".###.###....",
                "..#####.....",
                "..#####.....",
                "...###...#..",
                "...###..##..",
                "....#..###..",
                "....#.####..",
                ".......##...",
                "............",
            },
            ["roam"] = new[]
            {
                "............",
                ".##########.",
                ".#........#.",
                ".#..####..#.",
                ".#..####..#.",
                ".#..####..#.",
                ".#........#.",
                "..#......#..",
                "...#....#...",
                "....#..#....",
                ".....##.....",
                "............",
            },
            ["gold"] = new[]
            {
                "............",
                "..##......#.",
                "..#.#....##.",
                "..#..#..#.#.",
                "..#...##....",
                "..#..##.....",
                "..#.##.#....",
                "..###...#...",
                "..##.....#..",
                "..#.......#.",
                "............",
                "............",
            },
            ["exp"] = new[]
            {
                ".....##.....",
                ".....##.....",
                ".....##.....",
                ".....##.....",
                ".....##.....",
                ".....##.....",
                ".....##.....",
                "..########..",
                "..########..",
                ".....##.....",
                ".....##.....",
                "....####....",
            },
            ["mid"] = new[]
            {
                "............",
                "....####....",
                "..########..",
                "..##..####..",
                ".##...#####.",
                ".##########.",
                ".##########.",
                ".##########.",
                "..########..",
                "..########..",
                "....####....",
                "............",
            },
            ["*"] = new[]
            {
                "............",
                ".....##.....",
                ".....##.....",
                "....####....",
                "############",
                ".##########.",
                "..########..",
                "...######...",
                "...##..##...",
                "..##....##..",
                ".##......##.",
                "............",
            },
        };

        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        public static bool Has(string role) => role != null && Patterns.ContainsKey(role);

        /// <summary>Ikon putih di atas transparan (diwarnai oleh latar foto nametag).</summary>
        public static Texture2D Get(string role)
        {
            var key = Has(role) ? role : "*";
            if (Cache.TryGetValue(key, out var tex) && tex != null) return tex;
            var rows = Patterns[key];
            const int n = 12;
            tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "RoleIcon_" + key,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color32[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    px[(n - 1 - y) * n + x] = rows[y][x] == '#' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            Cache[key] = tex;
            return tex;
        }
    }
}
