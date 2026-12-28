using UnityEngine;

namespace CoachXuphir
{
    /// <summary>5 shot dari PRD.</summary>
    public enum Shot
    {
        Door,
        Wide,
        Coach,
        Card,
        Wall,
    }

    /// <summary>
    /// Kamera placeholder pengganti Cinemachine: 5 shot dengan blend halus. Pose shot diambil dari anchor
    /// RoomView; shot Kartu dihitung dari ukuran kartu dan FOV supaya kartu selalu terbaca di layar 9:16.
    /// Bila nanti memakai Cinemachine, cukup ganti komponen ini: TurnPresenter hanya memanggil <see cref="Cut"/>.
    /// </summary>
    public sealed class CameraDirector : MonoBehaviour
    {
        public Camera cam;
        public RoomView room;
        [Tooltip("Titik kepala Coach; shot Coach diarahkan ke sini bila diisi.")]
        public Transform coachFocus;
        [Tooltip("Geser titik bidik shot Coach (m). Negatif Y = kepala lebih ke atas di frame, menyisakan ruang bubble.")]
        public Vector3 coachFocusOffset = new Vector3(0, -0.12f, 0);
        [Tooltip("Tinggi kartu (meter) dan porsi tinggi layar yang diisinya pada shot Kartu.")]
        public float cardHeight = 0.92f;
        public float cardFill = 0.58f;
        [Tooltip("Lebar yang harus muat di shot Kartu (meter): 1 kartu ≈ 0,62, Double Scout ≈ 1,25.")]
        public float cardSpan = 0.62f;

        private Shot shot = Shot.Wide;
        private Transform follow;
        private Transform cardFocus;
        private float blend = 0.6f;
        private float time;

        public Shot Current => shot;

        /// <param name="blendSeconds">0 = potong langsung.</param>
        /// <param name="target">Door: avatar yang diikuti. Card: titik tengah kartu.</param>
        public void Cut(Shot next, float blendSeconds = 0.6f, Transform target = null)
        {
            shot = next;
            blend = blendSeconds;
            time = 0;
            if (next == Shot.Door) follow = target;
            if (next == Shot.Card) cardFocus = target;
            if (blendSeconds <= 0) Snap();
        }

        public void Snap()
        {
            if (cam == null) return;
            Desired(out var pos, out var rot);
            cam.transform.SetPositionAndRotation(pos, rot);
        }

        private void LateUpdate()
        {
            if (cam == null || room == null) return;
            time += Time.deltaTime;
            Desired(out var pos, out var rot);
            // Pendekatan eksponensial: ~95% sampai target dalam waktu blend.
            var k = blend <= 0 ? 1 : 1 - Mathf.Exp(-3f * Time.deltaTime / blend);
            var t = cam.transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, pos, k), Quaternion.Slerp(t.rotation, rot, k));
        }

        private void Desired(out Vector3 pos, out Quaternion rot)
        {
            var fallback = room != null && room.shotWide != null ? room.shotWide : transform;
            pos = fallback.position;
            rot = fallback.rotation;
            if (room == null) return;
            switch (shot)
            {
                case Shot.Door:
                    if (room.shotDoor == null) break;
                    pos = room.shotDoor.position;
                    rot = follow != null
                        ? Quaternion.LookRotation(follow.position + Vector3.up * 0.9f - pos)
                        : room.shotDoor.rotation;
                    break;
                case Shot.Wide:
                    if (room.shotWide == null) break;
                    // Drift pelan supaya shot lebar tidak terasa mati.
                    var drift = new Vector3(Mathf.Sin(Time.time * 0.21f) * 0.12f, Mathf.Sin(Time.time * 0.17f) * 0.05f, 0);
                    pos = room.shotWide.position + room.shotWide.rotation * drift;
                    rot = room.shotWide.rotation;
                    break;
                case Shot.Coach:
                    if (room.shotCoach == null) break;
                    pos = room.shotCoach.position + new Vector3(0, 0, Mathf.Min(time, 4f) * 0.03f);
                    rot = room.shotCoach.rotation;
                    // Arahkan ke kepala Coach yang sebenarnya (model asli bisa lebih tinggi/rendah dari placeholder).
                    if (coachFocus != null) rot = Quaternion.LookRotation(coachFocus.position + coachFocusOffset - pos);
                    break;
                case Shot.Card:
                {
                    var c = cardFocus != null ? cardFocus : room.cardAnchor;
                    if (c == null || cam == null) break;
                    var halfTan = Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2);
                    var byHeight = cardHeight / cardFill / (2 * halfTan);
                    var byWidth = cardSpan / 0.88f / (2 * halfTan * Mathf.Max(0.1f, cam.aspect));
                    var dist = Mathf.Max(byHeight, byWidth);
                    // Kartu menghadap -Z lokal (sumbu +Z menjauhi penonton).
                    pos = c.position - c.forward * dist + Vector3.up * 0.02f;
                    rot = Quaternion.LookRotation(c.position - pos);
                    break;
                }
                case Shot.Wall:
                {
                    var wall = room.wallOfLegend;
                    if (wall == null || wall.framesRoot == null) break;
                    var focus = wall.Focus;
                    pos = focus - wall.framesRoot.forward * 1.6f + Vector3.up * 0.05f;
                    rot = Quaternion.LookRotation(focus - pos);
                    break;
                }
            }
        }
    }
}
