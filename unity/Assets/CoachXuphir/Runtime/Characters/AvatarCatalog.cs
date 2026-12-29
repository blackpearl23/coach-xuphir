using System;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Daftar avatar pemain (10 model di Assets/Characters/Players, 2 varian per role). Disimpan di
    /// <c>Assets/CoachXuphir/Resources/CoachXuphir/AvatarCatalog.asset</c>; dibuat otomatis oleh
    /// menu Coach Xuphir → Avatar Pemain → Buat Prefab + AvatarCatalog.
    /// </summary>
    [CreateAssetMenu(menuName = "Coach Xuphir/Avatar Catalog", fileName = "AvatarCatalog")]
    public sealed class AvatarCatalog : ScriptableObject
    {
        public const string ResourcePath = "CoachXuphir/AvatarCatalog";

        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Id avatar, misal jungle_a.")]
            public string id;
            [Tooltip("jungle / roam / gold / exp / mid")]
            public string role;
            public PlayerAvatarViewBase prefab;
            public Texture2D faceNormal;
            public Texture2D faceSenang;
            public Texture2D faceKecewa;
            public Texture2D faceKaget;

            public Texture2D Face(PlayerExpression e)
            {
                switch (e)
                {
                    case PlayerExpression.Senang: return faceSenang;
                    case PlayerExpression.Kecewa: return faceKecewa;
                    case PlayerExpression.Kaget: return faceKaget;
                    default: return faceNormal;
                }
            }
        }

        public List<Entry> avatars = new List<Entry>();

        public static AvatarCatalog Load() => Resources.Load<AvatarCatalog>(ResourcePath);

        public Entry Find(string id)
        {
            foreach (var e in avatars)
                if (e != null && e.id == id) return e;
            return null;
        }

        /// <summary>Pasangan (id, role) untuk <see cref="AvatarSelector.Pick"/>.</summary>
        public List<KeyValuePair<string, string>> Pairs()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var e in avatars)
                if (e != null && e.prefab != null && !string.IsNullOrEmpty(e.id)) list.Add(new KeyValuePair<string, string>(e.id, e.role));
            return list;
        }
    }
}
