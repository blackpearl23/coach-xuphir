using System.Collections.Generic;

namespace CoachXuphir.Core
{
    /// <summary>Ekspresi avatar pemain; satu tekstur faces/face_*.png per nilai.</summary>
    public enum PlayerExpression
    {
        Normal,
        Senang,
        Kecewa,
        Kaget,
    }

    /// <summary>Cara avatar keluar ruangan setelah hasil draft.</summary>
    public enum PlayerExit
    {
        /// <summary>Berdiri, jalan keluar biasa (Prospect/Rising Star).</summary>
        Biasa,
        /// <summary>Selebrasi (tangan ke atas, lompat kecil), singgah di samping Draft Board, lalu keluar.</summary>
        Selebrasi,
        /// <summary>Berdiri pelan, kepala menunduk, jalan keluar lebih lambat.</summary>
        Lesu,
    }

    /// <summary>Reaksi avatar terhadap hasil kartunya.</summary>
    public readonly struct PlayerReaction
    {
        public readonly PlayerExit Exit;
        /// <summary>Kaget dulu (lengan naik setengah, badan mundur) sebelum selebrasi (Legend).</summary>
        public readonly bool SurprisedFirst;
        public readonly PlayerExpression Expression;
        /// <summary>Ekspresi kedua setelah <see cref="ThenAfterSeconds"/>; null = tetap.</summary>
        public readonly PlayerExpression? Then;
        public readonly double ThenAfterSeconds;
        /// <summary>Lama ekspresi kedua; 0 = sampai keluar.</summary>
        public readonly double ThenForSeconds;

        public PlayerReaction(PlayerExit exit, bool surprisedFirst, PlayerExpression expression,
            PlayerExpression? then = null, double thenAfterSeconds = 0, double thenForSeconds = 0)
        {
            Exit = exit;
            SurprisedFirst = surprisedFirst;
            Expression = expression;
            Then = then;
            ThenAfterSeconds = thenAfterSeconds;
            ThenForSeconds = thenForSeconds;
        }

        public override string ToString() =>
            $"{(SurprisedFirst ? "Kaget → " : "")}{Exit} / {Expression}{(Then.HasValue ? $" → {Then} ({ThenAfterSeconds:0.#} dtk)" : "")}";
    }

    /// <summary>Tabel tier → reaksi avatar pemain (dites di PlayerReactionsTests).</summary>
    public static class PlayerReactions
    {
        private static readonly Dictionary<string, PlayerReaction> Table = new Dictionary<string, PlayerReaction>
        {
            ["darksystem"] = new PlayerReaction(PlayerExit.Lesu, false, PlayerExpression.Kecewa),
            ["rookie"] = new PlayerReaction(PlayerExit.Lesu, false, PlayerExpression.Kecewa),
            ["prospect"] = new PlayerReaction(PlayerExit.Biasa, false, PlayerExpression.Normal, PlayerExpression.Senang, 0.8, 1.4),
            ["rising"] = new PlayerReaction(PlayerExit.Biasa, false, PlayerExpression.Normal, PlayerExpression.Senang, 0.8, 1.4),
            ["pro"] = new PlayerReaction(PlayerExit.Selebrasi, false, PlayerExpression.Senang),
            ["mpl"] = new PlayerReaction(PlayerExit.Selebrasi, false, PlayerExpression.Senang),
            ["legend"] = new PlayerReaction(PlayerExit.Selebrasi, true, PlayerExpression.Kaget, PlayerExpression.Senang, 1.2),
        };

        /// <summary>Tier tidak dikenal: keluar biasa dengan wajah normal.</summary>
        public static readonly PlayerReaction Fallback = new PlayerReaction(PlayerExit.Biasa, false, PlayerExpression.Normal);

        public static bool TryGet(string tier, out PlayerReaction reaction) =>
            Table.TryGetValue(tier ?? "", out reaction);

        public static PlayerReaction ForTier(string tier) => TryGet(tier, out var r) ? r : Fallback;
    }
}
