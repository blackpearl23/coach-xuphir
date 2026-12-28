using UnityEngine;

namespace CoachXuphir
{
    /// <summary>Warna dan label tampilan. Warna tim datang dari teams.json lewat bootstrap.</summary>
    public static class Palette
    {
        public static readonly Color Ink = new Color(0.07f, 0.07f, 0.09f, 1f);
        public static readonly Color PanelBg = new Color(0.05f, 0.05f, 0.07f, 0.72f);
        public static readonly Color Accent = Hex("#E8A33D");
        public static readonly Color TextMain = new Color(0.96f, 0.95f, 0.92f, 1f);
        public static readonly Color TextDim = new Color(0.72f, 0.72f, 0.74f, 1f);

        public static readonly Color AmbientNormal = Hex("#FFE2B8");
        public static readonly Color AmbientNgamuk = Hex("#FF3B30");
        public static readonly Color AmbientHappyHour = Hex("#FFC94A");

        public static Color Hex(string hex) => Hex(hex, Color.magenta);

        public static Color Hex(string hex, Color fallback)
            => !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;

        /// <summary>Warna jersey per role.</summary>
        public static Color Role(string role)
        {
            switch (role)
            {
                case "jungle": return Hex("#3FA34D");
                case "roam": return Hex("#3D7DD8");
                case "gold": return Hex("#E3B23C");
                case "exp": return Hex("#D8553D");
                case "mid": return Hex("#8E5CD9");
                default: return Hex("#9AA0A6");
            }
        }

        public static string RoleShort(string role)
        {
            switch (role)
            {
                case "jungle": return "JG";
                case "roam": return "ROAM";
                case "gold": return "GOLD";
                case "exp": return "EXP";
                case "mid": return "MID";
                default: return "SCOUT";
            }
        }

        /// <summary>Warna frame per tier (PRD: hitam retak, abu-abu, perunggu, perak, emas, ungu, hitam-emas).</summary>
        public static Color Tier(string tier)
        {
            switch (tier)
            {
                case "darksystem": return Hex("#16161A");
                case "rookie": return Hex("#8E949B");
                case "prospect": return Hex("#B0703C");
                case "rising": return Hex("#C9CED6");
                case "pro": return Hex("#E8B830");
                case "mpl": return Hex("#8A4FD8");
                case "legend": return Hex("#111111");
                default: return Hex("#555555");
            }
        }

        /// <summary>Warna sorot (teks tier, glow) per tier.</summary>
        public static Color TierAccent(string tier)
        {
            switch (tier)
            {
                case "darksystem": return Hex("#E0302E");
                case "rookie": return Hex("#C7CCD1");
                case "prospect": return Hex("#E09A5E");
                case "rising": return Hex("#EEF2F7");
                case "pro": return Hex("#FFD65A");
                case "mpl": return Hex("#C59BFF");
                case "legend": return Hex("#F2C14E");
                default: return Color.white;
            }
        }

        public static int TierRank(string tier)
        {
            switch (tier)
            {
                case "darksystem": return 0;
                case "rookie": return 1;
                case "prospect": return 2;
                case "rising": return 3;
                case "pro": return 4;
                case "mpl": return 5;
                case "legend": return 6;
                default: return -1;
            }
        }

        public static string LaneLabel(int lane) => lane >= 2 ? "LANGSUNG" : lane == 1 ? "PRIORITY" : "";

        public static Color LaneColor(int lane) => lane >= 2 ? Hex("#FF6B3D") : Hex("#E8A33D");

        public static Color WithAlpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);
    }
}
