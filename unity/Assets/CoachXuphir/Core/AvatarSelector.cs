using System.Collections.Generic;

namespace CoachXuphir.Core
{
    /// <summary>Keputusan pemilihan avatar (untuk log Console dan test).</summary>
    public readonly struct AvatarChoice
    {
        /// <summary>Id avatar terpilih (misal "jungle_b"); null bila katalog kosong.</summary>
        public readonly string Id;
        /// <summary>Role yang dipakai untuk memilih (hasil undian server bila penonton memilih scout/all).</summary>
        public readonly string Role;
        public readonly uint Hash;
        /// <summary>Role tidak dikenal katalog: dipilih dari semua avatar.</summary>
        public readonly bool AnyRole;

        public AvatarChoice(string id, string role, uint hash, bool anyRole)
        {
            Id = id;
            Role = role;
            Hash = hash;
            AnyRole = anyRole;
        }

        public override string ToString() => $"{Id} (role {Role}{(AnyRole ? ", role tidak dikenal → semua avatar" : "")}, hash {Hash:x8})";
    }

    /// <summary>
    /// Memilih avatar pemain dari role penonton: salah satu varian role itu, deterministik dari hash userId
    /// (FNV-1a 32-bit atas UTF-16, sama di semua mesin dan sesi, tidak seperti string.GetHashCode).
    /// Role scout/all memakai role hasil undian server (field role di turn.start).
    /// </summary>
    public static class AvatarSelector
    {
        public static readonly string[] Roles = { "jungle", "roam", "gold", "exp", "mid" };

        /// <summary>Role yang dipakai untuk avatar: role turn.start, kecuali scout/all/kosong → role yang diminta bila valid.</summary>
        public static string EffectiveRole(string role, string requestedRole = null)
        {
            if (IsConcrete(role)) return role;
            if (IsConcrete(requestedRole)) return requestedRole;
            return role;
        }

        public static bool IsConcrete(string role) => role != null && System.Array.IndexOf(Roles, role) >= 0;

        public static uint Hash(string s)
        {
            unchecked
            {
                var h = 2166136261u;
                if (s != null)
                    foreach (var c in s)
                    {
                        h ^= (byte)c;
                        h *= 16777619u;
                        h ^= (byte)(c >> 8);
                        h *= 16777619u;
                    }
                return h;
            }
        }

        /// <summary>
        /// Pilih dari pasangan (id, role) katalog. Varian role diurutkan menurut id supaya hasil tidak
        /// bergantung urutan katalog. Role tidak dikenal → dipilih dari semua avatar.
        /// </summary>
        public static AvatarChoice Pick(string userId, string role, IReadOnlyList<KeyValuePair<string, string>> catalog)
        {
            var hash = Hash(userId ?? "");
            var candidates = new List<string>();
            if (catalog != null)
                foreach (var kv in catalog)
                    if (kv.Value == role) candidates.Add(kv.Key);
            var any = candidates.Count == 0;
            if (any && catalog != null)
                foreach (var kv in catalog) candidates.Add(kv.Key);
            if (candidates.Count == 0) return new AvatarChoice(null, role, hash, true);
            candidates.Sort(System.StringComparer.Ordinal);
            return new AvatarChoice(candidates[(int)(hash % (uint)candidates.Count)], role, hash, any);
        }
    }
}
