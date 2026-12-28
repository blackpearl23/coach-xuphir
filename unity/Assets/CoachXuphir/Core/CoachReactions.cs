using System.Collections.Generic;

namespace CoachXuphir.Core
{
    /// <summary>9 animasi minimal Coach dari PRD. Nama trigger Animator untuk model ber-rig mengikuti nama enum.</summary>
    public enum CoachGesture
    {
        Idle,
        Talk,
        Surprised,
        Clap,
        ShakeHead,
        Facepalm,
        PointCamera,
        StandHype,
        SitRelaxed,
    }

    /// <summary>Ekspresi wajah Coach; satu tekstur faces/face_*.png per nilai.</summary>
    public enum CoachExpression
    {
        Normal,
        Bicara,
        Kaget,
        Senang,
        Kecewa,
        Marah,
    }

    /// <summary>Reaksi Coach terhadap hasil kartu: gestur + ekspresi (opsional berganti ekspresi setelah jeda).</summary>
    public readonly struct CoachReaction
    {
        public readonly CoachGesture Gesture;
        public readonly CoachExpression Expression;
        /// <summary>Ekspresi kedua (misal Kaget lalu Senang); null = tetap.</summary>
        public readonly CoachExpression? Then;
        public readonly double ThenAfterSeconds;
        /// <summary>Anggukan kecil tanpa gestur besar (Prospect/Rising Star).</summary>
        public readonly bool Nod;

        public CoachReaction(CoachGesture gesture, CoachExpression expression, CoachExpression? then = null, double thenAfterSeconds = 0, bool nod = false)
        {
            Gesture = gesture;
            Expression = expression;
            Then = then;
            ThenAfterSeconds = thenAfterSeconds;
            Nod = nod;
        }

        public override string ToString() =>
            $"{Gesture} + {Expression}" + (Then.HasValue ? $" → {Then} ({ThenAfterSeconds:0.#} dtk)" : "") + (Nod ? " + angguk" : "");
    }

    /// <summary>Pemetaan tier → reaksi Coach saat turn.result.</summary>
    public static class CoachReactions
    {
        /// <summary>Semua tier dari config.yaml, urut dari terendah.</summary>
        public static readonly string[] Tiers = { "darksystem", "rookie", "prospect", "rising", "pro", "mpl", "legend" };

        private static readonly Dictionary<string, CoachReaction> ByTier = new Dictionary<string, CoachReaction>
        {
            ["darksystem"] = new CoachReaction(CoachGesture.Facepalm, CoachExpression.Marah),
            ["rookie"] = new CoachReaction(CoachGesture.ShakeHead, CoachExpression.Kecewa),
            ["prospect"] = new CoachReaction(CoachGesture.Talk, CoachExpression.Normal, nod: true),
            ["rising"] = new CoachReaction(CoachGesture.Talk, CoachExpression.Normal, nod: true),
            ["pro"] = new CoachReaction(CoachGesture.Clap, CoachExpression.Senang),
            ["mpl"] = new CoachReaction(CoachGesture.PointCamera, CoachExpression.Kaget, CoachExpression.Senang, 1.2),
            ["legend"] = new CoachReaction(CoachGesture.StandHype, CoachExpression.Kaget, CoachExpression.Senang, 1.0),
        };

        /// <summary>Tier yang tidak dikenal (config baru) diperlakukan seperti Prospect.</summary>
        public static readonly CoachReaction Fallback = new CoachReaction(CoachGesture.Talk, CoachExpression.Normal, nod: true);

        public static bool TryGet(string tier, out CoachReaction reaction) =>
            ByTier.TryGetValue(tier ?? "", out reaction);

        public static CoachReaction ForTier(string tier) => TryGet(tier, out var r) ? r : Fallback;

        /// <summary>Ekspresi sekilas di akhir reveal, sebelum hasil draft keluar.</summary>
        public static CoachExpression PreviewExpression(string tier)
        {
            switch (tier)
            {
                case "legend":
                case "mpl": return CoachExpression.Kaget;
                case "pro": return CoachExpression.Senang;
                case "darksystem": return CoachExpression.Marah;
                case "rookie": return CoachExpression.Kecewa;
                default: return CoachExpression.Normal;
            }
        }
    }
}
