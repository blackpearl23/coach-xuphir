using System.Collections.Generic;

namespace CoachXuphir.Core
{
    /// <summary>Kotak layar dalam piksel 1080×1920, titik (0,0) di kiri atas.</summary>
    public readonly struct Zone
    {
        public readonly string Name;
        public readonly float X;
        public readonly float Y;
        public readonly float W;
        public readonly float H;

        public Zone(string name, float x, float y, float w, float h)
        {
            Name = name;
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        public float Right => X + W;
        public float Bottom => Y + H;

        public bool Overlaps(Zone o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;

        public override string ToString() => $"{Name} x {X}-{Right}, y {Y}-{Bottom}";
    }

    /// <summary>
    /// Tata letak HUD sesuai tabel zona aman TikTok di PRD. HudView membangun UI dari angka ini, dan
    /// test memastikan tidak ada elemen di zona atas (UI TikTok) maupun zona bawah ±35% (komentar/gift).
    /// </summary>
    public static class HudLayout
    {
        public const float Width = 1080;
        public const float Height = 1920;
        /// <summary>0–180 px: nama akun dan tombol follow TikTok.</summary>
        public const float TopReserved = 180;
        /// <summary>Bawah ±35% layar: komentar dan tombol gift TikTok.</summary>
        public const float BottomReservedFrom = Height * 0.65f;

        /// <summary>Atas-tengah: judul, event aktif, bar energi, status sesi.</summary>
        public static readonly Zone Title = new Zone("Title", 150, 188, 780, 236);
        /// <summary>Kanan atas: antrian (header + 5 baris).</summary>
        public static readonly Zone Queue = new Zone("Queue", 742, 430, 318, 320);
        /// <summary>Kiri tengah: Session Top 3 (header + 3 baris).</summary>
        public static readonly Zone Top3 = new Zone("Top3", 20, 640, 370, 292);
        /// <summary>Tengah: teks hasil draft.</summary>
        public static readonly Zone Banner = new Zone("Banner", 40, 940, 1000, 96);
        /// <summary>Tengah bawah (di atas zona komentar): bubble dialog Coach.</summary>
        public static readonly Zone Bubble = new Zone("Bubble", 60, 1044, 960, 196);
        /// <summary>Kiri atas di bawah judul: ucapan gift.</summary>
        public static readonly Zone Toast = new Zone("Toast", 20, 438, 600, 74);

        public static IReadOnlyList<Zone> All { get; } = new[] { Title, Queue, Top3, Banner, Bubble, Toast };

        /// <summary>Hanya status koneksi/debug untuk operator yang boleh di zona bawah.</summary>
        public static readonly Zone Status = new Zone("Status", 20, Height - 70, 1040, 50);
    }
}
