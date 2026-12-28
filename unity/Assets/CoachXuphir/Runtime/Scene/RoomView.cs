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
        public float doorOpenAngle = -105f;
        [Tooltip("Titik di luar pintu: avatar muncul dan menghilang di sini.")]
        public Transform outsidePoint;
        [Tooltip("Titik tepat di dalam pintu.")]
        public Transform insidePoint;

        [Header("Kursi pemain (slot 0 = tunggal/kiri, slot 1 = Double Scout)")]
        [Tooltip("Titik antara pintu dan kursi, per slot.")]
        public Transform[] approachPoints = new Transform[2];
        [Tooltip("Posisi + arah hadap avatar saat duduk, per slot.")]
        public Transform[] seats = new Transform[2];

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

        private Coroutine doorRoutine;
        private float doorAngle;

        public bool DoorOpen { get; private set; }

        public void SetDoor(bool open, float seconds = 0.6f)
        {
            if (doorPivot == null || DoorOpen == open) return;
            DoorOpen = open;
            if (doorRoutine != null) StopCoroutine(doorRoutine);
            doorRoutine = StartCoroutine(Door(open ? doorOpenAngle : 0f, seconds));
        }

        private IEnumerator Door(float target, float seconds)
        {
            var from = doorAngle;
            yield return Tween.Run(seconds, k =>
            {
                doorAngle = Mathf.LerpUnclamped(from, target, k);
                doorPivot.localRotation = Quaternion.Euler(0, doorAngle, 0);
            }, Ease.OutCubic);
            doorRoutine = null;
        }

        public Vector3 Seat(int slot) => Pick(seats, slot).position;
        public Quaternion SeatFacing(int slot) => Pick(seats, slot).rotation;
        public Vector3 Approach(int slot) => Pick(approachPoints, slot).position;

        /// <summary>Jalur masuk dari luar pintu ke kursi slot.</summary>
        public List<Vector3> EnterPath(int slot) => new List<Vector3> { insidePoint.position, Approach(slot), Seat(slot) };

        /// <summary>Jalur keluar dari posisi sekarang ke luar pintu.</summary>
        public List<Vector3> ExitPath(Vector3 from)
        {
            var path = new List<Vector3>();
            // Dari kursi/Draft Board lewat titik approach terdekat supaya tidak menembus meja.
            var best = approachPoints[0];
            foreach (var a in approachPoints)
                if (a != null && Vector3.Distance(from, a.position) < Vector3.Distance(from, best.position)) best = a;
            path.Add(best.position);
            path.Add(insidePoint.position);
            path.Add(outsidePoint.position);
            return path;
        }

        private static Transform Pick(Transform[] list, int i)
        {
            if (list == null || list.Length == 0) return null;
            return list[Mathf.Clamp(i, 0, list.Length - 1)] ?? list[0];
        }
    }
}
