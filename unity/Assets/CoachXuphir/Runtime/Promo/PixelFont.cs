using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Font pixel buatan sendiri untuk overlay video promo (tanpa file font berlisensi). Glyph 5×7 dengan
    /// 2 baris ekor (g, j, p, q, y, koma). Teks dirender ke Texture2D 1 texel = 1 pixel font, lalu ditampilkan
    /// dengan pembesaran bulat (filter Point): tebal (setiap pixel digandakan ke kanan) dan outline 1 pixel.
    /// </summary>
    public static class PixelFont
    {
        public const int Rows = 9;
        public const int LineAdvance = 11;
        public const int SpaceAdvance = 4;

        private sealed class Glyph
        {
            public int Width;
            public bool[,] Px;
        }

        private static Dictionary<char, Glyph> glyphs;

        // Baris dipisah '|'; '#' = tinta. Baris 0-6 = tinggi huruf besar, 7-8 = ekor.
        private static readonly Dictionary<char, string> Data = new Dictionary<char, string>
        {
            ['A'] = ".###.|#...#|#...#|#####|#...#|#...#|#...#",
            ['B'] = "####.|#...#|#...#|####.|#...#|#...#|####.",
            ['C'] = ".###.|#...#|#....|#....|#....|#...#|.###.",
            ['D'] = "####.|#...#|#...#|#...#|#...#|#...#|####.",
            ['E'] = "#####|#....|#....|####.|#....|#....|#####",
            ['F'] = "#####|#....|#....|####.|#....|#....|#....",
            ['G'] = ".###.|#...#|#....|#.###|#...#|#...#|.####",
            ['H'] = "#...#|#...#|#...#|#####|#...#|#...#|#...#",
            ['I'] = "###|.#.|.#.|.#.|.#.|.#.|###",
            ['J'] = "..###|...#.|...#.|...#.|#..#.|#..#.|.##..",
            ['K'] = "#...#|#..#.|#.#..|##...|#.#..|#..#.|#...#",
            ['L'] = "#....|#....|#....|#....|#....|#....|#####",
            ['M'] = "#...#|##.##|#.#.#|#.#.#|#...#|#...#|#...#",
            ['N'] = "#...#|##..#|#.#.#|#..##|#...#|#...#|#...#",
            ['O'] = ".###.|#...#|#...#|#...#|#...#|#...#|.###.",
            ['P'] = "####.|#...#|#...#|####.|#....|#....|#....",
            ['Q'] = ".###.|#...#|#...#|#...#|#.#.#|#..#.|.##.#",
            ['R'] = "####.|#...#|#...#|####.|#.#..|#..#.|#...#",
            ['S'] = ".####|#....|#....|.###.|....#|....#|####.",
            ['T'] = "#####|..#..|..#..|..#..|..#..|..#..|..#..",
            ['U'] = "#...#|#...#|#...#|#...#|#...#|#...#|.###.",
            ['V'] = "#...#|#...#|#...#|#...#|#...#|.#.#.|..#..",
            ['W'] = "#...#|#...#|#...#|#.#.#|#.#.#|#.#.#|.#.#.",
            ['X'] = "#...#|#...#|.#.#.|..#..|.#.#.|#...#|#...#",
            ['Y'] = "#...#|#...#|.#.#.|..#..|..#..|..#..|..#..",
            ['Z'] = "#####|....#|...#.|..#..|.#...|#....|#####",

            ['a'] = ".....|.....|.###.|....#|.####|#...#|.####",
            ['b'] = "#....|#....|####.|#...#|#...#|#...#|####.",
            ['c'] = ".....|.....|.###.|#....|#....|#....|.###.",
            ['d'] = "....#|....#|.####|#...#|#...#|#...#|.####",
            ['e'] = ".....|.....|.###.|#...#|#####|#....|.###.",
            ['f'] = "..##|.#..|####|.#..|.#..|.#..|.#..",
            ['g'] = ".....|.....|.####|#...#|#...#|#...#|.####|....#|.###.",
            ['h'] = "#....|#....|####.|#...#|#...#|#...#|#...#",
            ['i'] = "#|.|#|#|#|#|#",
            ['j'] = "..#|...|..#|..#|..#|..#|..#|#.#|.#.",
            ['k'] = "#...|#...|#..#|#.#.|##..|#.#.|#..#",
            ['l'] = "#.|#.|#.|#.|#.|#.|.#",
            ['m'] = ".....|.....|##.#.|#.#.#|#.#.#|#.#.#|#.#.#",
            ['n'] = ".....|.....|####.|#...#|#...#|#...#|#...#",
            ['o'] = ".....|.....|.###.|#...#|#...#|#...#|.###.",
            ['p'] = ".....|.....|####.|#...#|#...#|#...#|####.|#....|#....",
            ['q'] = ".....|.....|.####|#...#|#...#|#...#|.####|....#|....#",
            ['r'] = ".....|.....|#.##.|##..#|#....|#....|#....",
            ['s'] = ".....|.....|.####|#....|.###.|....#|####.",
            ['t'] = ".#..|.#..|####|.#..|.#..|.#..|..##",
            ['u'] = ".....|.....|#...#|#...#|#...#|#...#|.####",
            ['v'] = ".....|.....|#...#|#...#|#...#|.#.#.|..#..",
            ['w'] = ".....|.....|#...#|#...#|#.#.#|#.#.#|.#.#.",
            ['x'] = ".....|.....|#...#|.#.#.|..#..|.#.#.|#...#",
            ['y'] = ".....|.....|#...#|#...#|#...#|#...#|.####|....#|.###.",
            ['z'] = ".....|.....|#####|...#.|..#..|.#...|#####",

            ['0'] = ".###.|#...#|#..##|#.#.#|##..#|#...#|.###.",
            ['1'] = ".#.|##.|.#.|.#.|.#.|.#.|###",
            ['2'] = ".###.|#...#|....#|...#.|..#..|.#...|#####",
            ['3'] = "####.|....#|....#|.###.|....#|....#|####.",
            ['4'] = "...#.|..##.|.#.#.|#..#.|#####|...#.|...#.",
            ['5'] = "#####|#....|####.|....#|....#|#...#|.###.",
            ['6'] = ".###.|#....|#....|####.|#...#|#...#|.###.",
            ['7'] = "#####|....#|...#.|..#..|.#...|.#...|.#...",
            ['8'] = ".###.|#...#|#...#|.###.|#...#|#...#|.###.",
            ['9'] = ".###.|#...#|#...#|.####|....#|....#|.###.",

            ['.'] = ".|.|.|.|.|.|#",
            [','] = ".|.|.|.|.|.|#|#",
            ['!'] = "#|#|#|#|#|.|#",
            ['?'] = ".###.|#...#|....#|...#.|..#..|.....|..#..",
            [':'] = ".|.|#|.|.|.|#",
            [';'] = ".|.|#|.|.|.|#|#",
            ['-'] = "....|....|....|####",
            ['+'] = ".....|..#..|..#..|#####|..#..|..#..",
            ['='] = "....|....|####|....|####",
            ['('] = ".#|#.|#.|#.|#.|#.|.#",
            [')'] = "#.|.#|.#|.#|.#|.#|#.",
            ['/'] = "....#|....#|...#.|..#..|.#...|#....|#....",
            ['"'] = "#.#|#.#",
            ['\''] = "#|#",
            ['_'] = ".....|.....|.....|.....|.....|.....|.....|#####",
            ['%'] = "##..#|##.#.|..#..|.#.##|#..##",
            ['…'] = ".....|.....|.....|.....|.....|.....|#.#.#",
            ['·'] = ".|.|.|#",
            ['@'] = ".###.|#...#|#.###|#.#.#|#.###|#....|.###.",
            ['#'] = ".#.#.|#####|.#.#.|.#.#.|#####|.#.#.",
            ['&'] = ".##..|#..#.|.##..|.#...|#.#.#|#..#.|.##.#",
        };

        private static void Ensure()
        {
            if (glyphs != null) return;
            glyphs = new Dictionary<char, Glyph>();
            foreach (var kv in Data)
            {
                var rows = kv.Value.Split('|');
                var w = 0;
                foreach (var r in rows) w = Mathf.Max(w, r.Length);
                var g = new Glyph { Width = w, Px = new bool[Rows, w] };
                for (var y = 0; y < rows.Length && y < Rows; y++)
                    for (var x = 0; x < rows[y].Length; x++)
                        g.Px[y, x] = rows[y][x] == '#';
                glyphs[kv.Key] = g;
            }
        }

        /// <summary>Huruf yang tidak ada di font diganti padanannya (kutip tipografi, huruf beraksen).</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                switch (c)
                {
                    case '“': case '”': case '„': sb.Append('"'); break;
                    case '‘': case '’': sb.Append('\''); break;
                    case '–': case '—': sb.Append('-'); break;
                    case 'é': case 'è': sb.Append('e'); break;
                    case 'É': sb.Append('E'); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        public static bool Has(char c)
        {
            Ensure();
            return c == ' ' || glyphs.ContainsKey(c);
        }

        private static Glyph Get(char c)
        {
            Ensure();
            if (glyphs.TryGetValue(c, out var g)) return g;
            if (glyphs.TryGetValue(char.ToUpperInvariant(c), out g)) return g;
            return glyphs['?'];
        }

        /// <summary>Lebar satu baris dalam pixel font (tebal, tanpa outline).</summary>
        public static int Measure(string line)
        {
            var w = 0;
            var first = true;
            foreach (var c in line)
            {
                if (c == ' ')
                {
                    w += SpaceAdvance;
                    continue;
                }
                if (!first) w += 1;
                w += Get(c).Width + 1; // +1 tebal
                first = false;
            }
            return w;
        }

        /// <summary>Pecah teks per kata supaya setiap baris ≤ maxWidth pixel font. '\n' memaksa baris baru.</summary>
        public static List<string> Wrap(string text, int maxWidth)
        {
            var lines = new List<string>();
            foreach (var para in Normalize(text).Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    if (word.Length == 0) continue;
                    var tryLine = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && Measure(tryLine) > maxWidth)
                    {
                        lines.Add(line);
                        line = word;
                    }
                    else line = tryLine;
                }
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>Tinggi blok teks (pixel font, tanpa outline).</summary>
        public static int BlockHeight(int lines) => lines <= 0 ? 0 : (lines - 1) * LineAdvance + Rows;

        /// <summary>
        /// Render baris-baris teks rata tengah: isi <paramref name="fill"/>, outline <paramref name="outline"/>
        /// (tebal <paramref name="outlinePx"/>, 8 arah). Tekstur Point, tanpa mipmap.
        /// </summary>
        public static Texture2D Render(IList<string> lines, Color fill, Color outline, int outlinePx = 1, int align = 0)
        {
            var w = 1;
            foreach (var l in lines) w = Mathf.Max(w, Measure(l));
            var h = BlockHeight(lines.Count);
            var pad = outlinePx;
            var tw = w + pad * 2;
            var th = h + pad * 2;
            var ink = new bool[tw, th];
            for (var li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                var lw = Measure(line);
                var x = pad + (align == 0 ? (w - lw) / 2 : align < 0 ? 0 : w - lw);
                var top = pad + li * LineAdvance;
                var first = true;
                foreach (var c in line)
                {
                    if (c == ' ')
                    {
                        x += SpaceAdvance;
                        continue;
                    }
                    if (!first) x += 1;
                    first = false;
                    var g = Get(c);
                    for (var gy = 0; gy < Rows; gy++)
                        for (var gx = 0; gx < g.Width; gx++)
                        {
                            if (!g.Px[gy, gx]) continue;
                            ink[x + gx, top + gy] = true;
                            ink[x + gx + 1, top + gy] = true;
                        }
                    x += g.Width + 1;
                }
            }

            var px = new Color32[tw * th];
            Color32 f = fill, o = outline, clear = new Color32(0, 0, 0, 0);
            for (var y = 0; y < th; y++)
                for (var x = 0; x < tw; x++)
                {
                    Color32 c = clear;
                    if (ink[x, y]) c = f;
                    else if (outlinePx > 0 && Near(ink, x, y, outlinePx, tw, th)) c = o;
                    // Texture2D: baris 0 = bawah.
                    px[(th - 1 - y) * tw + x] = c;
                }
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "PixelText" };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static bool Near(bool[,] ink, int x, int y, int r, int w, int h)
        {
            for (var dy = -r; dy <= r; dy++)
                for (var dx = -r; dx <= r; dx++)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    if (ink[nx, ny]) return true;
                }
            return false;
        }
    }
}
