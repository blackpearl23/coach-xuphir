using UnityEngine;
#if COACH_CINEMACHINE
using Unity.Cinemachine;
#endif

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
        public Vector3 coachFocusOffset = DefaultCoachFocusOffset;
        /// <summary>Bawaan: wajah Coach di sepertiga atas frame, di atas bubble dialog.</summary>
        public static readonly Vector3 DefaultCoachFocusOffset = new Vector3(0, -0.18f, 0);
        [Tooltip("Tinggi kartu (meter) dan porsi tinggi layar yang diisinya pada shot Kartu.")]
        public float cardHeight = 0.92f;
        public float cardFill = 0.58f;
        [Tooltip("Lebar yang harus muat di shot Kartu (meter): 1 kartu ≈ 0,62, Double Scout ≈ 1,25.")]
        public float cardSpan = 0.62f;
        [Tooltip("FOV vertikal untuk shot tanpa rig (ruangan placeholder).")]
        public float defaultFov = 50;
        [Tooltip("Pakai Cinemachine (CinemachineCamera per shot) bila paketnya terpasang dan ruangan punya rig.")]
        public bool useCinemachine = true;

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

        /// <summary>Ganti objek yang diikuti shot pintu (avatar baru keluar dari pool setelah cut).</summary>
        public void FollowDoorTarget(Transform target)
        {
            if (shot == Shot.Door) follow = target;
        }

        public void Snap()
        {
            if (cam == null) return;
            Desired(shot, out var pos, out var rot, out var fov);
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
#if COACH_CINEMACHINE
            SnapCinemachine();
#endif
        }

        /// <summary>Sedang memakai CinemachineCamera (bukan kamera manual).</summary>
        public bool UsingCinemachine
        {
            get
            {
#if COACH_CINEMACHINE
                return brain != null;
#else
                return false;
#endif
            }
        }

        /// <summary>Pose shot saat ini (posisi, arah, FOV vertikal) — dipakai test dan lembar shot.</summary>
        public void ShotPose(Shot s, out Vector3 pos, out Quaternion rot, out float fov) => Desired(s, out pos, out rot, out fov);

        private void LateUpdate()
        {
            if (cam == null || room == null) return;
            time += Time.deltaTime;
#if COACH_CINEMACHINE
            if (UpdateCinemachine()) return;
#endif
            Desired(shot, out var pos, out var rot, out var fov);
            // Pendekatan eksponensial: ~95% sampai target dalam waktu blend.
            var k = blend <= 0 ? 1 : 1 - Mathf.Exp(-3f * Time.deltaTime / blend);
            var t = cam.transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, pos, k), Quaternion.Slerp(t.rotation, rot, k));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, k);
        }

        /// <summary>Shot dari marker ruangan (_Pos/_Target + FOV); false bila ruangan tidak punya rig shot ini.</summary>
        private bool RigPose(Shot s, out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = default;
            rot = Quaternion.identity;
            fov = defaultFov;
            var rig = room != null ? room.Rig(s) : null;
            if (rig == null) return false;
            pos = rig.position.position;
            var look = rig.target != null ? rig.target.position : pos + rig.position.forward;
            fov = rig.fov;
            switch (s)
            {
                case Shot.Door:
                    // Ikuti avatar yang masuk, tapi tetap condong ke arah pintu.
                    if (follow != null) look = Vector3.Lerp(look, follow.position + Vector3.up * 1.1f, 0.65f);
                    break;
                case Shot.Card:
                {
                    var c = cardFocus != null ? cardFocus : room.cardAnchor;
                    if (c != null)
                    {
                        look = c.position;
                        var dist = Vector3.Distance(pos, look);
                        var aspect = cam != null ? Mathf.Max(0.1f, cam.aspect) : 9f / 16f;
                        var needH = Mathf.Max(cardHeight / cardFill, cardSpan / 0.88f / aspect);
                        fov = Mathf.Clamp(2 * Mathf.Atan(needH / (2 * dist)) * Mathf.Rad2Deg, 20, 90);
                    }
                    break;
                }
                case Shot.Wall:
                    if (room.wallOfLegend != null) look = Vector3.Lerp(look, room.wallOfLegend.Focus, 0.7f);
                    break;
            }
            var dir = look - pos;
            rot = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir) : rig.position.rotation;
            return true;
        }

        private void Desired(Shot s, out Vector3 pos, out Quaternion rot, out float fov)
        {
            if (RigPose(s, out pos, out rot, out fov)) return;
            fov = defaultFov;
            var fallback = room != null && room.shotWide != null ? room.shotWide : transform;
            pos = fallback.position;
            rot = fallback.rotation;
            if (room == null) return;
            switch (s)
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
    
#if COACH_CINEMACHINE
        private CinemachineBrain brain;
        private readonly System.Collections.Generic.Dictionary<Shot, (CinemachineCamera cam, Transform aim)> vcams =
            new System.Collections.Generic.Dictionary<Shot, (CinemachineCamera, Transform)>();
        private Shot liveShot = (Shot)(-1);

        /// <summary>CinemachineCamera untuk shot (test).</summary>
        public CinemachineCamera VirtualCamera(Shot s) => vcams.TryGetValue(s, out var v) ? v.cam : null;

        private bool EnsureCinemachine()
        {
            if (brain != null) return true;
            if (!useCinemachine || room == null || cam == null || room.shotRigs == null || room.shotRigs.Length == 0) return false;
            foreach (var rig in room.shotRigs)
            {
                if (rig == null || rig.position == null || vcams.ContainsKey(rig.shot)) continue;
                var vc = rig.virtualCamera as CinemachineCamera;
                if (vc == null)
                {
                    var go = new GameObject("CM_" + rig.shot);
                    go.transform.SetParent(room.transform, false);
                    vc = go.AddComponent<CinemachineCamera>();
                    go.AddComponent<CinemachineHardLookAt>();
                }
                // Titik bidik bergerak (avatar di pintu, kartu, bingkai terbaru): transform bantu yang diatur tiap frame.
                var aim = new GameObject("Aim").transform;
                aim.SetParent(vc.transform.parent, false);
                vc.LookAt = aim;
                vc.Priority = 0;
                vcams[rig.shot] = (vc, aim);
            }
            if (vcams.Count == 0) return false;
            brain = cam.GetComponent<CinemachineBrain>();
            if (brain == null) brain = cam.gameObject.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0);
            Debug.Log($"[CoachXuphir] Kamera: {vcams.Count} CinemachineCamera dari marker ruangan.");
            return true;
        }

        private bool UpdateCinemachine()
        {
            if (!EnsureCinemachine()) return false;
            foreach (var kv in vcams)
            {
                Desired(kv.Key, out var pos, out var rot, out var fov);
                var vc = kv.Value.cam;
                vc.transform.position = pos;
                kv.Value.aim.position = pos + rot * Vector3.forward * 3f;
                var lens = vc.Lens;
                lens.FieldOfView = fov;
                lens.NearClipPlane = 0.05f;
                lens.FarClipPlane = 60;
                vc.Lens = lens;
            }
            if (liveShot != shot && vcams.ContainsKey(shot))
            {
                brain.DefaultBlend = blend <= 0
                    ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0)
                    : new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blend);
                foreach (var kv in vcams) kv.Value.cam.Priority = kv.Key == shot ? 20 : 0;
                liveShot = shot;
            }
            return true;
        }

        private void SnapCinemachine()
        {
            if (!EnsureCinemachine()) return;
            liveShot = (Shot)(-1);
            var b = blend;
            blend = 0;
            UpdateCinemachine();
            blend = b;
        }
#endif
    }
}
