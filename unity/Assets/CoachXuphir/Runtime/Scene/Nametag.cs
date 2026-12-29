using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Nametag di atas kepala avatar: foto profil TikTok (bingkai warna role) + nama + role. Selalu menghadap
    /// kamera, dan digeser supaya tidak masuk zona UI TikTok (atas 0–180 px, bawah ≥ 65%). Dibuat sekali per
    /// avatar di pool lalu diisi ulang tiap giliran (<see cref="Set"/> / <see cref="Clear"/>).
    /// Foto dimuat async lewat ImageCache; bila gagal atau kosong tampil ikon role.
    /// </summary>
    public sealed class Nametag : MonoBehaviour
    {
        private const float MetersPerPx = 0.0012f;
        private const float HeightPx = 120;

        private CanvasGroup group;
        private Transform content;
        private Image frame;
        private Image stripe;
        private RawImage photo;
        private Text nameLabel;
        private Text roleLabel;
        private float alpha = 1;
        private float targetAlpha = 1;
        private float fadeSpeed = 4;
        private int version;

        /// <summary>Geser terakhir karena zona aman (px layar 1080×1920, positif = ke bawah).</summary>
        public float SafeShiftPx { get; private set; }
        public string Shown => nameLabel != null ? nameLabel.text : null;
        /// <summary>Foto profil sudah tampil (bukan ikon role).</summary>
        public bool HasPhoto { get; private set; }

        public static Nametag Create(Transform anchor)
        {
            var go = new GameObject("Nametag");
            go.transform.SetParent(anchor, false);
            go.transform.localPosition = Vector3.zero;
            var tag = go.AddComponent<Nametag>();
            tag.Build();
            return tag;
        }

        /// <summary>Cara lama (satu kali pakai).</summary>
        public static Nametag Create(Transform anchor, string name, string roleLabel, Color roleColor, string avatarUrl, ImageCache images, string roleId = null)
        {
            var tag = Create(anchor);
            tag.Set(name, roleLabel, roleId, roleColor, avatarUrl, images);
            return tag;
        }

        private void Build()
        {
            // 520x120 px, 0,0012 m/px → 0,62 m lebar.
            var canvas = Ui.WorldCanvas(transform, "Canvas", new Vector2(520, HeightPx), MetersPerPx, 5);
            content = canvas.transform;
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            var bg = Ui.Fill(content, "Bg", new Color(0.04f, 0.04f, 0.06f, 0.82f));
            stripe = Ui.Panel(bg.transform, "RoleStripe", 0, 0, 12, 120, Color.white);
            frame = Ui.Panel(bg.transform, "PhotoFrame", 18, 6, 108, 108, Color.white);
            photo = Ui.Raw(frame.transform, "Photo", 5, 5, 98, 98, Color.white);
            nameLabel = Ui.Label(bg.transform, "Name", 136, 8, 370, 62, "", 42, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold, bestFit: true);
            roleLabel = Ui.Label(bg.transform, "Role", 136, 68, 370, 44, "", 30, TextAnchor.MiddleLeft, Color.white);
        }

        /// <summary>Isi nametag. Foto dimuat async; selama belum ada (atau gagal) tampil ikon role.</summary>
        public void Set(string displayName, string role, string roleId, Color roleColor, string avatarUrl, ImageCache images)
        {
            var v = ++version;
            nameLabel.text = Ui.Clip(displayName ?? "", 22);
            roleLabel.text = role ?? "";
            roleLabel.color = roleColor;
            stripe.color = roleColor;
            frame.color = roleColor;
            ShowIcon(roleId, roleColor);
            alpha = targetAlpha = 1;
            if (group != null) group.alpha = 1;
            if (string.IsNullOrEmpty(avatarUrl) || images == null) return;
            images.Get(avatarUrl, tex =>
            {
                if (this == null || v != version || tex == null) return;
                photo.texture = tex;
                photo.color = Color.white;
                photo.uvRect = new Rect(0, 0, 1, 1);
                HasPhoto = true;
            });
        }

        private void ShowIcon(string roleId, Color roleColor)
        {
            HasPhoto = false;
            photo.texture = RoleIcons.Get(roleId);
            // Ikon putih di atas bingkai warna role (RawImage transparan di luar bentuk ikon).
            photo.color = Color.Lerp(Color.white, roleColor, 0.15f);
        }

        /// <summary>Kosongkan saat avatar kembali ke pool (callback foto lama diabaikan).</summary>
        public void Clear()
        {
            version++;
            nameLabel.text = "";
            roleLabel.text = "";
            photo.texture = null;
            HasPhoto = false;
            SafeShiftPx = 0;
            alpha = targetAlpha = 1;
            if (content != null) content.localPosition = Vector3.zero;
        }

        public void Fade(float to, float seconds)
        {
            targetAlpha = to;
            fadeSpeed = seconds <= 0 ? 1000 : 1f / seconds;
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
                KeepInSafeZone(cam);
            }
            alpha = Mathf.MoveTowards(alpha, targetAlpha, fadeSpeed * Time.deltaTime);
            if (group != null) group.alpha = alpha;
        }

        /// <summary>Geser nametag (di sepanjang sumbu atas kamera) bila tepinya masuk zona UI TikTok.</summary>
        private void KeepInSafeZone(Camera cam)
        {
            if (content == null) return;
            var center = transform.position;
            var v = cam.WorldToViewportPoint(center);
            if (v.z <= 0.05f)
            {
                content.localPosition = Vector3.zero;
                return;
            }
            // Tinggi nametag dalam piksel bingkai 1080×1920 pada jarak ini.
            var worldPerPx = 2f * v.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / HudLayout.Height;
            var halfPx = HeightPx * MetersPerPx * 0.5f / worldPerPx;
            var centerPx = (1 - v.y) * HudLayout.Height;
            var shift = HudLayout.NametagShift(centerPx - halfPx, centerPx + halfPx);
            SafeShiftPx = shift;
            // Ruang lokal nametag: +Y = atas kamera; geser ke bawah = -Y.
            content.localPosition = new Vector3(0, -shift * worldPerPx / Mathf.Max(1e-5f, transform.lossyScale.y), 0);
        }
    }
}
