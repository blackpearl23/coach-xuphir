using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Pool avatar pemain: semua instance dibuat sekali saat start (10 avatar dari AvatarCatalog, atau
    /// kapsul placeholder bila katalog kosong), nonaktif semua. Maksimal <see cref="maxActive"/> aktif
    /// bersamaan (yang masuk + yang keluar); tidak ada Instantiate/Destroy per giliran.
    /// Pilihan avatar dari role + hash userId (<see cref="AvatarSelector"/>) ditulis ke Console.
    /// </summary>
    public sealed class PlayerAvatarPool : MonoBehaviour
    {
        [Tooltip("Batas avatar aktif bersamaan (yang masuk + yang keluar).")]
        [Range(1, 4)] public int maxActive = 2;
        [Tooltip("Jumlah kapsul placeholder bila AvatarCatalog kosong.")]
        public int placeholderCount = 4;
        public bool logChoices = true;

        public sealed class Item
        {
            public string Id;
            public string Role;
            public PlayerAvatarViewBase View;
            public AvatarController Controller;
            public Nametag Nametag;
            public bool Active;
        }

        private readonly List<Item> items = new List<Item>();
        private List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
        private ImageCache images;
        private System.Func<BootstrapData> data;

        public IReadOnlyList<Item> Items => items;
        public int Capacity => items.Count;
        public int ActiveCount { get; private set; }
        /// <summary>Jumlah aktif tertinggi sejak start (untuk test dan overlay F1).</summary>
        public int MaxActiveSeen { get; private set; }
        public int Acquired { get; private set; }
        public int Released { get; private set; }
        public int Forced { get; private set; }
        public bool UsesCatalog { get; private set; }
        public AvatarChoice LastChoice { get; private set; }

        /// <summary>Buat semua instance. <paramref name="fallbackPrefab"/> dipakai bila katalog kosong (slot playerAvatar PrefabCatalog).</summary>
        public void Build(AvatarCatalog catalog, PlayerAvatarViewBase fallbackPrefab, ImageCache imageCache, System.Func<BootstrapData> bootstrap)
        {
            images = imageCache;
            data = bootstrap;
            if (catalog != null)
                foreach (var e in catalog.avatars)
                {
                    if (e == null || e.prefab == null) continue;
                    var view = Instantiate(e.prefab, transform);
                    view.name = "Player_" + e.id;
                    if (view is BlockyPlayerView blocky && blocky.face != null)
                    {
                        // Katalog adalah sumber tekstur wajah; prefab boleh kosong.
                        if (e.faceNormal != null) blocky.face.normal = e.faceNormal;
                        if (e.faceSenang != null) blocky.face.senang = e.faceSenang;
                        if (e.faceKecewa != null) blocky.face.kecewa = e.faceKecewa;
                        if (e.faceKaget != null) blocky.face.kaget = e.faceKaget;
                    }
                    Add(e.id, e.role, view);
                }
            UsesCatalog = items.Count > 0;
            if (!UsesCatalog)
                for (var i = 0; i < Mathf.Max(maxActive, placeholderCount); i++)
                {
                    var view = fallbackPrefab != null ? Instantiate(fallbackPrefab, transform) : PlaceholderFactory.BuildAvatar(transform);
                    view.name = "PlayerAvatar_" + i;
                    Add("placeholder_" + i, null, view);
                }
            pairs = new List<KeyValuePair<string, string>>();
            foreach (var it in items) pairs.Add(new KeyValuePair<string, string>(it.Id, it.Role));
            Debug.Log($"[CoachXuphir] Pool avatar: {items.Count} instance ({(UsesCatalog ? "AvatarCatalog" : "placeholder")}), maks {maxActive} aktif.");
        }

        private void Add(string id, string role, PlayerAvatarViewBase view)
        {
            var tag = Nametag.Create(view.NametagAnchor);
            var item = new Item
            {
                Id = id,
                Role = role,
                View = view,
                Controller = AvatarController.Attach(view, tag),
                Nametag = tag,
            };
            view.gameObject.SetActive(false);
            items.Add(item);
        }

        public bool CanAcquire => ActiveCount < maxActive;

        /// <summary>
        /// Ambil avatar untuk penonton. False bila batas aktif tercapai (panggil lagi nanti).
        /// <paramref name="forceId"/>: pakai avatar tertentu (scene uji).
        /// </summary>
        public bool TryAcquire(TurnPlayer p, int slot, out AvatarController controller, string forceId = null, string context = null)
        {
            controller = null;
            if (!CanAcquire || items.Count == 0) return false;

            var role = AvatarSelector.EffectiveRole(p.Role, p.RequestedRole);
            var choice = forceId != null
                ? new AvatarChoice(forceId, role, AvatarSelector.Hash(p.UserId ?? ""), false)
                : AvatarSelector.Pick(p.UserId, UsesCatalog ? role : null, pairs);
            var item = Find(choice.Id);
            string note = null;
            if (item == null || item.Active)
            {
                // Varian pilihan sedang dipakai (masih keluar): varian lain role yang sama, lalu avatar bebas mana pun.
                var alt = FirstFree(role) ?? FirstFree(null);
                if (alt == null) return false;
                note = $"{choice.Id} sedang dipakai → {alt.Id}";
                item = alt;
            }

            item.Active = true;
            ActiveCount++;
            MaxActiveSeen = Mathf.Max(MaxActiveSeen, ActiveCount);
            Acquired++;
            LastChoice = choice;

            var c = item.Controller;
            c.Begin(p.UserId, slot);
            var d = data?.Invoke() ?? BootstrapData.Defaults();
            var roleColor = Palette.Role(role);
            c.View.SetJersey(roleColor);
            item.Nametag.Set(p.Name, d.RoleLabel(role), role, roleColor, p.AvatarUrl, images);
            item.View.gameObject.SetActive(true);
            item.View.ResetForPool();
            controller = c;

            if (logChoices)
            {
                var asked = p.RequestedRole != null && p.RequestedRole != role ? $", diminta {p.RequestedRole}" : "";
                Debug.Log($"[CoachXuphir] Avatar {context ?? ""}slot {slot}: {p.Name} ({p.UserId}) role {role}{asked} → {item.Id}" +
                          $" [hash {choice.Hash:x8}{(choice.AnyRole ? ", role tak dikenal" : "")}]{(note != null ? " (" + note + ")" : "")}; aktif {ActiveCount}/{maxActive}");
            }
            return true;
        }

        /// <summary>Kembalikan ke pool: pose, ekspresi, dan nametag direset, objek dinonaktifkan.</summary>
        public void Release(AvatarController controller)
        {
            var item = Find(controller);
            if (item == null || !item.Active) return;
            item.Active = false;
            ActiveCount--;
            Released++;
            item.Controller.Stop();
            item.View.ResetForPool();
            item.Nametag.Clear();
            item.View.transform.localScale = Vector3.one;
            item.View.gameObject.SetActive(false);
        }

        /// <summary>Ada penonton menunggu masuk: percepat avatar yang sedang keluar.</summary>
        public void Hurry(float factor = 1.8f)
        {
            foreach (var it in items)
                if (it.Active && it.Controller.Leaving) it.Controller.SpeedFactor = factor;
        }

        /// <summary>
        /// Kembalikan satu avatar yang sedang keluar lebih awal. <paramref name="onlyHidden"/>: hanya bila tidak
        /// terlihat kamera mana pun (sudah lewat pintu). Mengembalikan true bila ada yang dikembalikan.
        /// </summary>
        public bool ReleaseLeaver(bool onlyHidden)
        {
            Item best = null;
            foreach (var it in items)
            {
                if (!it.Active || !it.Controller.Leaving) continue;
                if (onlyHidden && IsVisible(it.View)) continue;
                if (best == null || it.Controller.LeftAt < best.Controller.LeftAt) best = it;
            }
            if (best == null) return false;
            if (!onlyHidden)
            {
                Forced++;
                Debug.Log($"[CoachXuphir] Avatar {best.Id} dikembalikan ke pool lebih awal (penonton berikutnya menunggu, aktif {ActiveCount}/{maxActive}).");
            }
            Release(best.Controller);
            return true;
        }

        public bool IsActive(AvatarController c) => Find(c)?.Active ?? false;

        public IEnumerable<AvatarController> ActiveControllers()
        {
            foreach (var it in items)
                if (it.Active) yield return it.Controller;
        }

        public Item Find(string id)
        {
            foreach (var it in items)
                if (it.Id == id) return it;
            return null;
        }

        private Item Find(AvatarController c)
        {
            foreach (var it in items)
                if (it.Controller == c) return it;
            return null;
        }

        private Item FirstFree(string role)
        {
            foreach (var it in items)
                if (!it.Active && (role == null || it.Role == role)) return it;
            return null;
        }

        private static bool IsVisible(PlayerAvatarViewBase view)
        {
            foreach (var r in view.GetComponentsInChildren<Renderer>())
                if (r.isVisible) return true;
            return false;
        }
    }
}
