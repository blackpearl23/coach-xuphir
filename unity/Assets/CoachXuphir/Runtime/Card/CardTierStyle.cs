using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Gaya satu tier kartu: warna utama, glow, dan latar studio potret (gradasi atas → bawah + vignette).
    /// Satu aset per tier di <c>Resources/CoachXuphir/CardTiers/</c> (dibuat menu Coach Xuphir → Kartu → Buat Prefab
    /// Kartu). Tier tanpa aset memakai nilai bawaan dari <see cref="Palette"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Coach Xuphir/Card Tier Style", fileName = "CardTier_")]
    public sealed class CardTierStyle : ScriptableObject
    {
        public const string ResourceFolder = "CoachXuphir/CardTiers";
        public static readonly string[] Tiers = { "darksystem", "rookie", "prospect", "rising", "pro", "mpl", "legend" };

        [Tooltip("darksystem / rookie / prospect / rising / pro / mpl / legend")]
        public string tier;
        [Tooltip("Warna utama kartu (bar stat, teks tier).")]
        public Color primary = Color.gray;
        [Tooltip("Warna glow / sorot.")]
        public Color glow = Color.white;
        [Header("Latar potret avatar")]
        public Color portraitTop = Color.gray;
        public Color portraitBottom = Color.black;
        [Range(0, 1)] public float vignette = 0.45f;

        private static Dictionary<string, CardTierStyle> cache;

        /// <summary>Gaya tier (aset Resources, atau bawaan). Tidak pernah null.</summary>
        public static CardTierStyle For(string tier)
        {
            if (cache == null)
            {
                cache = new Dictionary<string, CardTierStyle>();
                foreach (var s in Resources.LoadAll<CardTierStyle>(ResourceFolder))
                    if (s != null && !string.IsNullOrEmpty(s.tier)) cache[s.tier] = s;
            }
            var key = tier ?? "";
            if (cache.TryGetValue(key, out var style) && style != null) return style;
            style = CreateDefault(key);
            style.hideFlags = HideFlags.DontSave;
            cache[key] = style;
            return style;
        }

        /// <summary>Muat ulang aset (setelah dibuat ulang di editor).</summary>
        public static void ClearCache() => cache = null;

        /// <summary>Nilai bawaan per tier: frame dan sorot dari Palette, latar potret dibuat dari keduanya.</summary>
        public static CardTierStyle CreateDefault(string tier)
        {
            var s = CreateInstance<CardTierStyle>();
            s.name = "CardTier_" + tier;
            s.tier = tier;
            s.primary = Palette.TierAccent(tier);
            s.glow = Palette.TierAccent(tier);
            switch (tier)
            {
                case "darksystem":
                    s.portraitTop = Palette.Hex("#5A1A1C"); s.portraitBottom = Palette.Hex("#120A0C"); s.vignette = 0.6f; break;
                case "rookie":
                    s.portraitTop = Palette.Hex("#C9CDD2"); s.portraitBottom = Palette.Hex("#6E747B"); s.vignette = 0.35f; break;
                case "prospect":
                    s.portraitTop = Palette.Hex("#E8B07A"); s.portraitBottom = Palette.Hex("#7A4522"); s.vignette = 0.4f; break;
                case "rising":
                    s.portraitTop = Palette.Hex("#EEF3FA"); s.portraitBottom = Palette.Hex("#8FA6C4"); s.vignette = 0.35f; break;
                case "pro":
                    s.portraitTop = Palette.Hex("#FFE58A"); s.portraitBottom = Palette.Hex("#B2461F"); s.vignette = 0.4f; break;
                case "mpl":
                    s.portraitTop = Palette.Hex("#C9A2FF"); s.portraitBottom = Palette.Hex("#3B1A78"); s.vignette = 0.45f; break;
                case "legend":
                    s.portraitTop = Palette.Hex("#FFE7A0"); s.portraitBottom = Palette.Hex("#3A2A08"); s.vignette = 0.5f; break;
                default:
                    s.portraitTop = Palette.Hex("#9AA3AE"); s.portraitBottom = Palette.Hex("#30353D"); s.vignette = 0.4f; break;
            }
            return s;
        }
    }
}
