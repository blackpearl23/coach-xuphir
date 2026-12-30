using System;
using System.Collections;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Adegan avatar pemain dalam satu giliran: ambil dari pool, jalan masuk dari pintu (lajur masuk) dan duduk,
    /// gugup menunggu, reaksi sesuai tier, lalu keluar lewat lajur keluar (Selebrasi singgah di samping Draft
    /// Board dulu). Avatar berikutnya boleh masuk saat avatar sebelumnya keluar; pintu hanya dilewati satu
    /// avatar sekali waktu (<see cref="DoorGate"/>). Dipakai TurnPresenter dan scene uji CoachTest.
    /// </summary>
    public sealed class PlayerStage : MonoBehaviour
    {
        public RoomView room;
        public PlayerAvatarPool pool;
        /// <summary>Scene uji: paksa avatar tertentu (id katalog) untuk penonton; null = pilih dari role + hash.</summary>
        public Func<TurnPlayer, string> forceAvatar;

        [Header("Masuk")]
        [Tooltip("Jeda masuk pemain kedua (Double Scout).")]
        public float secondSlotDelay = 0.4f;
        [Tooltip("Bila pool penuh: setelah sekian detik menunggu, avatar yang keluar dikembalikan ke pool walau masih terlihat.")]
        public float forceReleaseAfter = 2.5f;

        [Header("Keluar (bagian dari lama fase hasil sebelum mulai keluar)")]
        [Range(0, 1)] public float celebrateExitAt = 0.35f;
        [Range(0, 1)] public float normalExitAt = 0.5f;
        [Range(0, 1)] public float sadExitAt = 0.4f;
        [Tooltip("Kecepatan jalan keluar (m/s).")]
        public float walkSpeed = 1.5f;
        public float celebrateSpeed = 1.9f;
        public float sadSpeed = 0.85f;
        [Tooltip("Lama singgah di samping Draft Board (detik).")]
        public float boardPause = 1.0f;
        [Tooltip("Lama berdiri sebelum jalan: biasa / lesu (pelan).")]
        public float standSeconds = 0.5f;
        public float sadStandSeconds = 1.4f;

        private sealed class Occupant
        {
            public TurnPlayer Player;
            public AvatarController Avatar;
            public string Tier;
            public bool Seated;
            public bool Exiting;
            public PlayerExit? PlannedExit;
            public Coroutine Routine;
        }

        private readonly Dictionary<int, Occupant> slots = new Dictionary<int, Occupant>();
        private float doorCloseAt;

        public bool IntroStarted { get; private set; }
        /// <summary>Penonton yang menunggu avatar bebas di pool.</summary>
        public int Waiting { get; private set; }
        /// <summary>Jumlah avatar yang selesai masuk dan keluar (test).</summary>
        public int Entered { get; private set; }
        public int Exited { get; private set; }
        public int SeatedCount
        {
            get
            {
                var n = 0;
                foreach (var o in slots.Values) if (o.Avatar != null && !o.Exiting) n++;
                return n;
            }
        }

        public AvatarController Avatar(int slot) => slots.TryGetValue(slot, out var o) ? o.Avatar : null;

        /// <summary>Avatar sudah ada untuk slot ini (bisa masih berjalan).</summary>
        public Transform Follow(int slot) => Avatar(slot) != null ? Avatar(slot).transform : null;

        // ------------------------------------------------------------------------------------------

        /// <summary>turn.start: avatar dari pool, jalan masuk lalu duduk dalam <paramref name="enterSeconds"/>.</summary>
        public void BeginTurn(IList<TurnPlayer> players, float enterSeconds, string context = null)
        {
            // Sisa giliran lalu yang belum keluar (mis. hasil terpotong) keluar sekarang.
            ExitAll(null);
            IntroStarted = false;
            foreach (var p in players)
            {
                var slot = Mathf.Clamp(p.Slot, 0, 1);
                var o = new Occupant { Player = p };
                slots[slot] = o;
                o.Routine = StartCoroutine(EnterRoutine(o, slot, slot * secondSlotDelay, enterSeconds, context));
            }
        }

        /// <summary>Komentar Coach dimulai: yang sudah duduk mulai gugup.</summary>
        public void Nervous()
        {
            IntroStarted = true;
            foreach (var o in slots.Values)
                if (o.Avatar != null && o.Seated && !o.Exiting) o.Avatar.View.Play(AvatarGesture.Nervous);
        }

        public void SetTier(int slot, string tier)
        {
            if (!slots.TryGetValue(slot, out var o)) return;
            o.Tier = tier;
            if (o.Avatar != null) o.Avatar.Tier = tier;
        }

        /// <summary>turn.result: reaksi sesuai tier, lalu keluar setelah sebagian fase hasil.</summary>
        public void React(int slot, string tier, float outroSeconds)
        {
            if (!slots.TryGetValue(slot, out var o) || o.Exiting) return;
            SetTier(slot, tier);
            var r = PlayerReactions.ForTier(tier);
            o.PlannedExit = r.Exit;
            if (o.Routine != null) StopCoroutine(o.Routine);
            o.Routine = StartCoroutine(ReactRoutine(o, slot, r, outroSeconds));
        }

        /// <summary>
        /// Semua yang masih di ruangan keluar. <paramref name="kind"/> null = sesuai reaksi tier (atau biasa).
        /// Dipakai di turn.done, giliran dilewati (Lesu), dan awal giliran berikutnya.
        /// </summary>
        public void ExitAll(PlayerExit? kind)
        {
            foreach (var kv in new List<KeyValuePair<int, Occupant>>(slots))
            {
                var o = kv.Value;
                slots.Remove(kv.Key);
                if (o.Exiting) continue;
                if (o.Routine != null) StopCoroutine(o.Routine);
                if (o.Avatar == null)
                {
                    o.Exiting = true; // masih menunggu pool: batalkan.
                    continue;
                }
                o.Routine = StartCoroutine(ExitRoutine(o, kv.Key, kind ?? o.PlannedExit ?? PlayerExit.Biasa));
            }
        }

        /// <summary>Kosongkan seketika (sesi berakhir, scene uji).</summary>
        public void ClearAll()
        {
            StopAllCoroutines();
            slots.Clear();
            Waiting = 0;
            if (pool == null) return;
            foreach (var c in new List<AvatarController>(pool.ActiveControllers())) pool.Release(c);
        }

        public void UseDoor(float seconds)
        {
            if (room == null) return;
            room.SetDoor(true);
            stageOpenedDoor = true;
            doorCloseAt = Mathf.Max(doorCloseAt, Time.time + seconds);
        }

        /// <summary>Pintu dibuka oleh giliran (bukan tombol manual CoachTest): hanya itu yang ditutup otomatis.</summary>
        private bool stageOpenedDoor;

        /// <summary>Jarak berhenti di depan pintu bila belum cukup terbuka (m).</summary>
        public const float DoorHoldDistance = 0.8f;
        /// <summary>Pintu mulai dibuka sekian detik sebelum avatar sampai di ambang (± panjang klip door_open).</summary>
        public static float DoorLeadSeconds => RoomView.DoorOpenSeconds;

        /// <summary>Perkiraan detik sampai avatar tiba di ambang pintu (jarak / kecepatan, minimal <paramref name="nominal"/> m/s).</summary>
        public float DoorEta(AvatarController a, float nominal)
        {
            var door = room != null ? room.Doorway : null;
            if (door == null) return float.MaxValue;
            var d = a.transform.position - door.Value;
            d.y = 0;
            return d.magnitude / Mathf.Max(0.3f, Mathf.Max(a.CurrentSpeed, nominal));
        }

        /// <summary>
        /// Avatar berhenti sebentar di depan pintu bila pintu belum cukup terbuka (≥ 75%): hanya saat memegang lorong,
        /// sudah dekat (≤ 0,8 m) dan masih menuju ambang (belum lewat). Pintu yang belum dibuka dibuka sekarang.
        /// </summary>
        private bool HoldAtDoor(AvatarController a)
        {
            if (room == null || !a.HoldsGate || room.DoorPassable) return false;
            var door = room.Doorway;
            if (door == null) return false;
            var to = door.Value - a.transform.position;
            to.y = 0;
            if (to.magnitude > DoorHoldDistance) return false;
            if (Vector3.Dot(to, a.transform.forward) <= 0f && to.magnitude > 0.05f) return false; // sudah lewat ambang
            if (!room.DoorOpen) UseDoor(DoorLeadSeconds + 1f);
            HeldAtDoor++;
            return true;
        }

        /// <summary>Jumlah frame avatar menunggu pintu (statistik).</summary>
        public int HeldAtDoor { get; private set; }

        private void Update()
        {
            // Tutup lagi setelah lewat: tidak ada yang memegang lorong dan tidak ada avatar di ambang pintu.
            if (room == null) return;
            if (!room.DoorOpen) stageOpenedDoor = false;
            else if (stageOpenedDoor && Time.time > doorCloseAt && !room.Gate.Busy && !NearDoor())
            {
                stageOpenedDoor = false;
                room.SetDoor(false);
            }
        }

        /// <summary>Ada avatar aktif dalam 1,2 m dari titik dalam pintu (masih di ambang).</summary>
        private bool NearDoor()
        {
            if (pool == null || room.insidePoint == null) return false;
            var door = room.insidePoint.position;
            foreach (var c in pool.ActiveControllers())
            {
                var d = c.transform.position - door;
                d.y = 0;
                if (d.magnitude < 1.2f && c.Walking) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------------------------------

        private IEnumerator EnterRoutine(Occupant o, int slot, float delay, float enterSeconds, string context)
        {
            var start = Time.time;
            if (delay > 0) yield return Tween.Wait(delay);

            AvatarController a = null;
            var waited = 0f;
            var counted = false;
            while (!o.Exiting && !pool.TryAcquire(o.Player, slot, out a, forceAvatar?.Invoke(o.Player), context))
            {
                if (!counted)
                {
                    counted = true;
                    Waiting++;
                    Debug.Log($"[CoachXuphir] {o.Player.Name} menunggu di luar pintu: avatar aktif {pool.ActiveCount}/{pool.maxActive}.");
                }
                pool.Hurry();
                if (!pool.ReleaseLeaver(onlyHidden: true) && waited > forceReleaseAfter) pool.ReleaseLeaver(onlyHidden: false);
                waited += Time.deltaTime;
                yield return null;
            }
            if (counted) Waiting--;
            if (o.Exiting || a == null)
            {
                if (a != null) pool.Release(a);
                yield break;
            }
            o.Avatar = a;
            a.Tier = o.Tier;
            if (room.playerSeatHeight > 0) a.View.SetSeatHeight(room.playerSeatHeight);
            a.View.SetStanding(room.IsStandingSeat(slot));

            var outside = room.outsidePoint.position;
            var inside = room.insidePoint.position;
            a.Teleport(outside, Quaternion.LookRotation(new Vector3(inside.x - outside.x, 0, inside.z - outside.z)));
            var left = Mathf.Max(1.6f, enterSeconds - (Time.time - start));

            var done = false;
            var enterPath = room.EnterPath(slot, out var gateFrom, out var gateTo);
            a.Hold = HoldAtDoor;
            a.WalkPath(enterPath, left, room.SeatFacing(slot), () => done = true, true, room.Gate, gateFrom, gateTo);
            // Pintu mulai dibuka ±1,5 dtk (panjang klip door_open) sebelum avatar sampai, setelah avatar mendapat giliran
            // lewat (bukan selama menunggu di luar). Belum cukup terbuka saat tiba: avatar menunggu sebentar (HoldAtDoor).
            var opened = false;
            var nominal = RoomView.Length(a.transform.position, enterPath) / left;
            while (!done && pool.IsActive(a))
            {
                if (!opened && a.HoldsGate && DoorEta(a, nominal) <= DoorLeadSeconds)
                {
                    opened = true;
                    UseDoor(Mathf.Max(1.2f, left * 0.45f) + DoorLeadSeconds);
                }
                yield return null;
            }
            if (!pool.IsActive(a)) yield break;
            o.Seated = true;
            Entered++;
            a.View.Play(IntroStarted ? AvatarGesture.Nervous : AvatarGesture.Sit);
            o.Routine = null;
        }

        private IEnumerator ReactRoutine(Occupant o, int slot, PlayerReaction r, float outroSeconds)
        {
            // Avatar belum sampai kursi (giliran sangat pendek): tunggu sebentar.
            var t0 = Time.time;
            while (o.Avatar == null || !o.Seated)
            {
                if (o.Exiting || Time.time - t0 > 3f) yield break;
                yield return null;
            }
            o.Avatar.View.React(r);
            var at = r.Exit == PlayerExit.Selebrasi ? celebrateExitAt : r.Exit == PlayerExit.Lesu ? sadExitAt : normalExitAt;
            yield return Tween.Wait(Mathf.Max(0.3f, outroSeconds * at - (Time.time - t0)));
            if (slots.TryGetValue(slot, out var cur) && cur == o) slots.Remove(slot);
            o.Routine = StartCoroutine(ExitRoutine(o, slot, r.Exit));
        }

        private IEnumerator ExitRoutine(Occupant o, int slot, PlayerExit kind)
        {
            o.Exiting = true;
            var a = o.Avatar;
            if (a == null) yield break;
            a.Stop();
            a.MarkLeaving(-1);
            // Lorong bersama: pesan dulu supaya avatar baru menunggu di luar sampai yang ini lewat.
            if (room.UsesRoutes) a.ReserveGate(room.Gate);
            var view = a.View;

            // Berdiri dulu (Selebrasi cepat, Lesu pelan).
            switch (kind)
            {
                case PlayerExit.Selebrasi:
                    if (view.Current != AvatarGesture.Celebrate && view.Current != AvatarGesture.Surprised) view.Play(AvatarGesture.Celebrate);
                    // Legend: tunggu Kaget selesai.
                    while (view.Current == AvatarGesture.Surprised && pool.IsActive(a)) yield return null;
                    yield return Tween.Wait(0.4f);
                    break;
                case PlayerExit.Lesu:
                    if (view.Current != AvatarGesture.Sad) view.Play(AvatarGesture.Sad);
                    yield return Tween.Wait(sadStandSeconds);
                    break;
                default:
                    view.Play(AvatarGesture.Idle);
                    yield return Tween.Wait(standSeconds);
                    break;
            }
            if (!pool.IsActive(a)) yield break;

            var fromBoard = false;
            if (kind == PlayerExit.Selebrasi)
            {
                var board = room.BoardPath(slot, out var facing);
                if (board != null)
                {
                    var done = false;
                    a.WalkPath(board, RoomView.Length(a.transform.position, board) / celebrateSpeed, facing, () => done = true, playWalk: false);
                    while (!done && pool.IsActive(a)) yield return null;
                    if (!pool.IsActive(a)) yield break;
                    yield return Tween.Wait(boardPause);
                    fromBoard = true;
                }
            }

            var path = room.ExitPath(slot, fromBoard, out var gateFrom, out var gateTo);
            var speed = kind == PlayerExit.Selebrasi ? celebrateSpeed : kind == PlayerExit.Lesu ? sadSpeed : walkSpeed;
            var seconds = RoomView.Length(a.transform.position, path) / speed;
            if (a.Nametag != null) a.Nametag.Fade(0, seconds * 0.9f);
            var finished = false;
            a.Hold = HoldAtDoor;
            a.WalkPath(path, seconds, null, () => finished = true, kind == PlayerExit.Biasa, room.Gate, gateFrom, gateTo);
            var doorOpened = false;
            while (!finished && pool.IsActive(a))
            {
                // Buka pintu lebih awal: ±1,5 dtk (panjang klip door_open) sebelum sampai, dari jarak dan kecepatan jalan.
                // Lesu jalan lebih pelan, jadi pintu dibuka dari jarak yang lebih dekat.
                var nominal = speed * a.SpeedFactor;
                if (!doorOpened && DoorEta(a, nominal) <= DoorLeadSeconds)
                {
                    doorOpened = true;
                    UseDoor(DoorLeadSeconds + 1.2f / Mathf.Max(0.3f, nominal) + 0.6f);
                }
                yield return null;
            }
            if (pool.IsActive(a))
            {
                Exited++;
                pool.Release(a);
            }
        }
    }
}
