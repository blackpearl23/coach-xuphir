using CoachXuphir.Core;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Ruang Scouting. Semua posisi yang dipakai timeline giliran adalah anchor Transform di sini,
    /// jadi ruangan placeholder bisa diganti prefab ruangan asli: tambahkan RoomView ke prefab itu
    /// dan isi anchor-nya di Inspector (lihat unity/README.md).
    /// </summary>
    public sealed class RoomView : MonoBehaviour
    {
        [Header("Pintu")]
        [Tooltip("Engsel pintu (diputar pada sumbu Y).")]
        public Transform doorPivot;
        [Tooltip("Banner motto di atas papan map (Banner_Motto); ayunan halus dimatikan lewat config.yaml room.bannerSway.")]
        public BannerSway banner;
        public float doorOpenAngle = -105f;
        [Tooltip("Lampu lorong: sedikit lebih terang saat pintu terbuka (opsional).")]
        public Light hallwayLight;
        public float hallwayClosedIntensity = 0.6f;
        public float hallwayOpenIntensity = 1.4f;
        [Tooltip("Titik di luar pintu: avatar muncul dan menghilang di sini.")]
        public Transform outsidePoint;
        [Tooltip("Titik tepat di dalam pintu.")]
        public Transform insidePoint;

        /// <summary>Daftar titik jalur (Inspector).</summary>
        [Serializable]
        public sealed class Route
        {
            public Transform[] points = new Transform[0];
        }

        [Header("Jalur marker (ruangan asli): luar pintu → dalam → … → dekat kursi; keluar = jalur yang sama terbalik")]
        [Tooltip("Per slot: titik setelah outsidePoint sampai titik terakhir sebelum kursi. Kosong = jalur lajur placeholder.")]
        public Route[] routes = new Route[0];
        [Tooltip("Per slot: tidak ada kursi (berdiri gugup di titik 'seats').")]
        public bool[] standingSeats = new bool[0];
        [Tooltip("Tinggi dudukan kursi pemain dan Coach (m). ≤ 0 = bawaan prefab avatar.")]
        public float playerSeatHeight = -1;
        public float coachSeatHeight = -1;

        [Header("Kursi pemain (slot 0 = tunggal/kiri, slot 1 = Double Scout)")]
        [Tooltip("Titik antara pintu dan kursi, per slot.")]
        public Transform[] approachPoints = new Transform[2];
        [Tooltip("Posisi + arah hadap avatar saat duduk, per slot.")]
        public Transform[] seats = new Transform[2];

        [Header("Jalur keluar (terpisah dari jalur masuk; bertemu hanya di pintu)")]
        [Tooltip("Titik pertama dari kursi menuju pintu, per slot.")]
        public Transform[] exitApproachPoints = new Transform[2];
        [Tooltip("Titik bersama sebelum pintu.")]
        public Transform exitJoinPoint;
        [Tooltip("Di dalam pintu, lajur keluar.")]
        public Transform exitInsidePoint;
        [Tooltip("Di luar pintu, lajur keluar: avatar kembali ke pool di sini.")]
        public Transform exitOutsidePoint;

        [Header("Selebrasi: singgah di samping Draft Board sebelum keluar")]
        [Tooltip("Titik antara kursi dan Draft Board (memutari meja), per slot.")]
        public Transform[] boardApproachPoints = new Transform[2];
        [Tooltip("Tempat berdiri di samping Draft Board (arah hadap = rotasi), per slot.")]
        public Transform[] boardSideSpots = new Transform[2];

        [Header("Coach dan kartu")]
        public Transform coachSpot;
        [Tooltip("Posisi kartu saat reveal (menghadap kamera: sumbu +Z menjauhi penonton).")]
        public Transform cardAnchor;
        [Tooltip("Posisi dua kartu saat Double Scout.")]
        public Transform[] cardSplitAnchors = new Transform[2];
        [Tooltip("Posisi kartu saat hasil draft (bergeser supaya Coach terlihat).")]
        public Transform cardResultAnchor;

        [Header("Draft Board dan Wall of Legend")]
        public DraftBoardView draftBoard;
        public WallOfLegendView wallOfLegend;
        [Tooltip("Tempat berdiri pemain Pro ke atas di samping Draft Board.")]
        public Transform[] standSpots = new Transform[3];

        [Header("Kamera (5 shot)")]
        public Transform shotDoor;
        public Transform shotWide;
        public Transform shotCoach;
        public Transform shotWall;
        [Tooltip("Opsional: pasangan _Pos/_Target + FOV per shot (ruangan asli, Cinemachine).")]
        public ShotRig[] shotRigs = new ShotRig[0];

        [Header("Efek ruangan (opsional)")]
        public ScoutRoomFx fx;

        [Tooltip("Collider benda padat ruangan (dinding, meja, kursi, lemari, ...): dipakai uji tembus pemain.")]
        public Collider[] solids = new Collider[0];

        public bool UsesRoutes => routes != null && routes.Length > 0 && routes[0] != null && routes[0].points.Length > 0;

        public ShotRig Rig(Shot shot)
        {
            if (shotRigs != null)
                foreach (var r in shotRigs)
                    if (r != null && r.shot == shot && r.position != null) return r;
            return null;
        }

        public bool IsStandingSeat(int slot) => standingSeats != null && slot >= 0 && slot < standingSeats.Length && standingSeats[slot];

        private Coroutine doorRoutine;
        private float doorAngle;
        private Quaternion doorClosedRotation = Quaternion.identity;

        private void Awake()
        {
            if (doorPivot != null) doorClosedRotation = doorPivot.localRotation;
            if (hallwayLight != null) hallwayLight.intensity = hallwayClosedIntensity;
        }

        public bool DoorOpen { get; private set; }

        /// <summary>Lama animasi buka 0→80°: mengikuti panjang klip door_open (±1,5 dtk), 1,5 dtk bila klip belum ada.</summary>
        public static float DoorOpenSeconds => ClipSeconds(SfxId.DoorOpen, 1.5f);
        /// <summary>Lama animasi tutup: panjang klip door_close bila sudah ada, kalau belum 0,8 dtk.</summary>
        public static float DoorCloseSeconds => ClipSeconds(SfxId.DoorClose, 0.8f);

        private static float ClipSeconds(string id, float fallback)
        {
            var lib = SfxLibrary.Load();
            var clip = lib != null ? lib.Find(id)?.First : null;
            return clip != null ? Mathf.Clamp(clip.length, 0.6f, 2.5f) : fallback;
        }

        /// <summary>Buka/tutup pintu. <paramref name="seconds"/> &lt; 0 = ikut panjang klip suaranya.</summary>
        public void SetDoor(bool open, float seconds = -1f)
        {
            if (doorPivot == null || DoorOpen == open) return;
            DoorOpen = open;
            if (seconds < 0f) seconds = open ? DoorOpenSeconds : DoorCloseSeconds;
            // Suara tepat saat daun pintu mulai berputar. Dipicu ulang sebelum selesai: suara yang masih berbunyi tidak diulang.
            // door_close belum ada filenya (placeholder): dilewati tanpa error.
            SfxPlayer.TryPlayIfIdle(open ? SfxId.DoorOpen : SfxId.DoorClose);
            if (doorRoutine != null) StopCoroutine(doorRoutine);
            doorRoutine = StartCoroutine(Door(open ? doorOpenAngle : 0f, seconds));
        }

        /// <summary>Sudut pintu sekarang (derajat, 0 = tertutup).</summary>
        public float DoorAngle => doorAngle;
        /// <summary>Pintu benar-benar tertutup (tidak sedang bergerak).</summary>
        public bool DoorClosed => !DoorOpen && Mathf.Abs(doorAngle) < 0.5f;
        /// <summary>Seberapa terbuka (0 = tertutup, 1 = 80°).</summary>
        public float DoorOpenFraction => Mathf.Abs(doorOpenAngle) > 0.01f ? Mathf.Clamp01(doorAngle / doorOpenAngle) : 1f;
        /// <summary>Cukup terbuka untuk dilewati avatar (≥ 75%). Kalau belum, avatar menunggu sebentar di depan pintu.</summary>
        public bool DoorPassable => doorPivot == null || DoorOpen && DoorOpenFraction >= 0.75f;
        /// <summary>Titik ambang pintu (tengah antara titik luar dan dalam pintu, dunia); null bila pintu tidak ada.</summary>
        public Vector3? Doorway => doorPivot != null && insidePoint != null && outsidePoint != null
            ? Vector3.Lerp(insidePoint.position, outsidePoint.position, 0.5f)
            : (Vector3?)null;

        private IEnumerator Door(float target, float seconds)
        {
            var from = doorAngle;
            yield return Tween.Run(seconds, k =>
            {
                doorAngle = Mathf.LerpUnclamped(from, target, k);
                doorPivot.localRotation = doorClosedRotation * Quaternion.Euler(0, doorAngle, 0);
                if (hallwayLight != null && Mathf.Abs(doorOpenAngle) > 0.01f)
                    hallwayLight.intensity = Mathf.Lerp(hallwayClosedIntensity, hallwayOpenIntensity, Mathf.Clamp01(doorAngle / doorOpenAngle));
            }, Ease.OutCubic);
            doorRoutine = null;
        }

        public Vector3 Seat(int slot) => Pick(seats, slot).position;
        public Quaternion SeatFacing(int slot) => Pick(seats, slot).rotation;
        public Vector3 Approach(int slot) => Pick(approachPoints, slot).position;

        /// <summary>Jalur masuk dari luar pintu ke kursi slot.</summary>
        public List<Vector3> EnterPath(int slot) => EnterPath(slot, out _, out _);

        /// <summary>
        /// Jalur masuk dari luar pintu ke kursi slot. Segmen <paramref name="gateFrom"/>..<paramref name="gateTo"/>
        /// (0 = dari luar pintu ke titik pertama) hanya dilewati satu avatar sekali waktu.
        /// </summary>
        public List<Vector3> EnterPath(int slot, out int gateFrom, out int gateTo)
        {
            gateFrom = EnterGateSegment;
            if (!UsesRoutes)
            {
                gateTo = EnterGateSegment;
                return new List<Vector3> { insidePoint.position, Approach(slot), Seat(slot) };
            }
            var path = RoutePoints(slot);
            // Lorong bersama (pintu sampai titik dekat kursi) dipakai bergantian; segmen ke kursi bebas.
            gateTo = path.Count - 1;
            path.Add(Seat(slot));
            return path;
        }

        private List<Vector3> RoutePoints(int slot)
        {
            var r = routes[Mathf.Clamp(slot, 0, routes.Length - 1)];
            if (r == null || r.points.Length == 0) r = routes[0];
            var list = new List<Vector3>();
            foreach (var t in r.points)
                if (t != null) list.Add(t.position);
            return list;
        }

        /// <summary>Pintu hanya dilewati satu avatar sekali waktu.</summary>
        public readonly DoorGate Gate = new DoorGate();

        /// <summary>Segmen jalur masuk yang melewati pintu (luar → dalam).</summary>
        public const int EnterGateSegment = 0;

        /// <summary>
        /// Jalur keluar ke luar pintu lewat lajur keluar (bukan lajur masuk). <paramref name="fromBoard"/>: mulai dari
        /// samping Draft Board (memutari meja dulu). <paramref name="gateSegment"/> = segmen yang melewati pintu.
        /// </summary>
        public List<Vector3> ExitPath(int slot, bool fromBoard, out int gateSegment) => ExitPath(slot, fromBoard, out _, out gateSegment);

        /// <summary>Seperti <see cref="ExitPath(int,bool,out int)"/>, dengan rentang segmen yang memakai gerbang pintu.</summary>
        public List<Vector3> ExitPath(int slot, bool fromBoard, out int gateFrom, out int gateTo)
        {
            if (UsesRoutes)
            {
                // Jalur masuk yang sama, terbalik; lorong dipakai bergantian dari awal sampai luar pintu.
                var back = RoutePoints(slot);
                back.Reverse();
                back.Add(outsidePoint.position);
                gateFrom = 0;
                gateTo = back.Count - 1;
                return back;
            }
            var placeholder = PlaceholderExit(slot, fromBoard);
            gateFrom = gateTo = placeholder.Count - 1;
            return placeholder;
        }

        private List<Vector3> PlaceholderExit(int slot, bool fromBoard)
        {
            var path = new List<Vector3>();
            if (fromBoard && Pick(boardApproachPoints, slot) != null) path.Add(Pick(boardApproachPoints, slot).position);
            var exitApproach = Pick(exitApproachPoints, slot);
            if (exitApproach != null && (!fromBoard || slot > 0)) path.Add(exitApproach.position);
            else if (exitApproach == null) path.Add(Approach(slot));
            if (exitJoinPoint != null) path.Add(exitJoinPoint.position);
            path.Add((exitInsidePoint != null ? exitInsidePoint : insidePoint).position);
            path.Add((exitOutsidePoint != null ? exitOutsidePoint : outsidePoint).position);
            return path;
        }

        /// <summary>Jalur dari kursi ke samping Draft Board; null bila ruangan tidak punya anchor-nya.</summary>
        public List<Vector3> BoardPath(int slot, out Quaternion facing)
        {
            var spot = boardSideSpots != null && slot < boardSideSpots.Length ? boardSideSpots[slot] : null;
            if (spot == null && !UsesRoutes) spot = Pick(boardSideSpots, slot);
            if (spot == null && !UsesRoutes) spot = Pick(standSpots, slot);
            facing = spot != null ? spot.rotation : Quaternion.identity;
            if (spot == null) return null;
            var path = new List<Vector3>();
            var approach = Pick(boardApproachPoints, slot);
            if (approach != null) path.Add(approach.position);
            path.Add(spot.position);
            return path;
        }

        /// <summary>Panjang jalur dari titik awal (meter).</summary>
        public static float Length(Vector3 from, IList<Vector3> path)
        {
            var total = 0f;
            var prev = from;
            foreach (var p in path)
            {
                total += Vector3.Distance(prev, p);
                prev = p;
            }
            return total;
        }

        private static Transform Pick(Transform[] list, int i)
        {
            if (list == null || list.Length == 0) return null;
            var t = list[Mathf.Clamp(i, 0, list.Length - 1)];
            return t != null ? t : list[0];
        }
    }
}

namespace CoachXuphir
{
    /// <summary>Satu shot kamera dari marker ruangan: posisi, titik bidik, FOV vertikal.</summary>
    [Serializable]
    public sealed class ShotRig
    {
        public Shot shot;
        public Transform position;
        public Transform target;
        [Range(10, 100)] public float fov = 50;
        [Tooltip("Opsional: CinemachineCamera yang sudah ada di prefab untuk shot ini.")]
        public Behaviour virtualCamera;
    }
}
