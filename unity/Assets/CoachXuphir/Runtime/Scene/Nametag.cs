using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>Nametag di atas kepala avatar: foto profil TikTok + nama + role. Selalu menghadap kamera.</summary>
    public sealed class Nametag : MonoBehaviour
    {
        private CanvasGroup group;
        private RawImage photo;
        private Text initials;
        private float alpha = 1;
        private float targetAlpha = 1;
        private float fadeSpeed = 4;

        public static Nametag Create(Transform anchor, string name, string roleLabel, Color roleColor, string avatarUrl, ImageCache images)
        {
            var go = new GameObject("Nametag");
            go.transform.SetParent(anchor, false);
            go.transform.localPosition = Vector3.zero;
            var tag = go.AddComponent<Nametag>();
            tag.Build(name, roleLabel, roleColor);
            if (!string.IsNullOrEmpty(avatarUrl) && images != null)
            {
                images.Get(avatarUrl, tex =>
                {
                    if (tag == null || tex == null) return;
                    tag.photo.texture = tex;
                    tag.photo.color = Color.white;
                    tag.initials.enabled = false;
                });
            }
            return tag;
        }

        private void Build(string name, string roleLabel, Color roleColor)
        {
            // 520x120 px, 0,0012 m/px → 0,62 m lebar.
            var canvas = Ui.WorldCanvas(transform, "Canvas", new Vector2(520, 120), 0.0012f, 5);
            var root = canvas.transform;
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            var bg = Ui.Fill(root, "Bg", new Color(0.04f, 0.04f, 0.06f, 0.82f));
            Ui.Panel(bg.transform, "RoleStripe", 0, 0, 12, 120, roleColor);
            photo = Ui.Raw(bg.transform, "Photo", 22, 10, 100, 100, roleColor * 0.8f);
            initials = Ui.Label(photo.transform, "Initial", 0, 0, 100, 100, Ui.Initials(name), 56, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            Ui.Label(bg.transform, "Name", 136, 8, 370, 62, Ui.Clip(name, 22), 42, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Label(bg.transform, "Role", 136, 68, 370, 44, roleLabel, 30, TextAnchor.MiddleLeft, roleColor);
        }

        public void Fade(float to, float seconds)
        {
            targetAlpha = to;
            fadeSpeed = seconds <= 0 ? 1000 : 1f / seconds;
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            alpha = Mathf.MoveTowards(alpha, targetAlpha, fadeSpeed * Time.deltaTime);
            if (group != null) group.alpha = alpha;
        }
    }
}
