using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Menggerakkan satu avatar penonton (view mana pun) di sepanjang jalur. Model asli tidak perlu
    /// root motion: posisi diatur di sini, view hanya memutar animasi. Dibuat sekali per instance di
    /// <see cref="PlayerAvatarPool"/> lalu dipakai ulang tiap giliran.
    /// </summary>
    public sealed class AvatarController : MonoBehaviour
    {
        public PlayerAvatarViewBase View { get; private set; }
        public Nametag Nametag { get; private set; }
        public string UserId { get; private set; }
        public string Tier { get; set; }
        public int Slot { get; set; }
        public bool Leaving { get; private set; }
        public bool Walking => route != null;
        /// <summary>Sedang memegang gerbang pintu/lorong.</summary>
        public bool HoldsGate => heldGate != null;
        /// <summary>Waktu (Time.time) saat mulai keluar; untuk memilih avatar keluar yang paling lama.</summary>
        public float LeftAt { get; private set; }
        /// <summary>Pengali kecepatan (pool mempercepat avatar yang keluar bila ada yang menunggu masuk).</summary>
        public float SpeedFactor { get; set; } = 1;
        /// <summary>Selama bernilai true avatar berhenti di tempat (menunggu pintu cukup terbuka). Diisi PlayerStage.</summary>
        public Func<AvatarController, bool> Hold { get; set; }
        /// <summary>Sedang berhenti karena <see cref="Hold"/>.</summary>
        public bool Holding { get; private set; }
        /// <summary>Kecepatan jalan saat ini (m/s, 0 saat menunggu).</summary>
        public float CurrentSpeed { get; private set; }

        [Tooltip("Batas kecepatan jalan (m/s).")]
        public float minSpeed = 0.6f;
        public float maxSpeed = 2.8f;

        private Coroutine route;
        private DoorGate heldGate;
        private DoorGate reservedGate;

        public static AvatarController Attach(PlayerAvatarViewBase view, Nametag nametag)
        {
            // Bukan "??": Unity mengembalikan objek "null palsu" untuk komponen yang tidak ada di editor.
            var c = view.gameObject.GetComponent<AvatarController>();
            if (c == null) c = view.gameObject.AddComponent<AvatarController>();
            c.View = view;
            c.Nametag = nametag;
            // Langkah kaki ikut animasi (FootDown), suaranya per avatar.
            AvatarFootsteps.Attach(view);
            return c;
        }

        /// <summary>Mulai dipakai untuk penonton baru.</summary>
        public void Begin(string userId, int slot)
        {
            Stop();
            UserId = userId;
            Slot = slot;
            Tier = null;
            Leaving = false;
            SpeedFactor = 1;
            Hold = null;
        }

        /// <summary>Hentikan jalur (dan lepaskan pintu) tanpa mengubah posisi.</summary>
        public void Stop() => Stop(false);

        private void Stop(bool keepReservation)
        {
            if (route != null) StopCoroutine(route);
            route = null;
            Holding = false;
            CurrentSpeed = 0;
            ReleaseGate();
            if (!keepReservation && reservedGate != null)
            {
                reservedGate.Unreserve(this);
                reservedGate = null;
            }
            if (View != null) View.SetMoveSpeed(0);
        }

        public void Teleport(Vector3 pos, Quaternion rot) => transform.SetPositionAndRotation(pos, rot);

        /// <summary>
        /// Jalan melewati titik-titik, sampai dalam ±<paramref name="duration"/> detik (kecepatan dihitung ulang
        /// dari sisa jarak/sisa waktu, jadi waktu menunggu pintu dikejar), lalu hadap <paramref name="finalFacing"/>.
        /// Segmen bernomor <paramref name="gateSegment"/> (0 = dari posisi sekarang ke titik pertama) hanya dilewati
        /// satu avatar sekali waktu (pintu).
        /// </summary>
        public Coroutine WalkPath(IList<Vector3> points, float duration, Quaternion? finalFacing, Action done = null,
            bool playWalk = true, DoorGate gate = null, int gateSegment = -1)
            => WalkPath(points, duration, finalFacing, done, playWalk, gate, gateSegment, gateSegment);

        /// <summary>Seperti di atas; gerbang dipegang dari segmen <paramref name="gateFrom"/> sampai selesai <paramref name="gateTo"/>.</summary>
        public Coroutine WalkPath(IList<Vector3> points, float duration, Quaternion? finalFacing, Action done,
            bool playWalk, DoorGate gate, int gateFrom, int gateTo)
        {
            var reserved = reservedGate;
            Stop(keepReservation: true);
            reservedGate = reserved;
            route = StartCoroutine(WalkRoutine(points, duration, finalFacing, done, playWalk, gate, gateFrom, Mathf.Max(gateFrom, gateTo)));
            return route;
        }

        /// <summary>
        /// Avatar yang akan keluar memesan gerbang lebih dulu (sebelum berdiri), supaya avatar baru menunggu di luar
        /// pintu dan tidak berpapasan di lorong.
        /// </summary>
        public void ReserveGate(DoorGate gate)
        {
            if (gate == null) return;
            reservedGate = gate;
            gate.Reserve(this);
        }

        /// <summary>Tandai keluar (pool boleh mempercepat/mengembalikannya). <paramref name="fadeSeconds"/> &gt; 0: nametag memudar.</summary>
        public void MarkLeaving(float fadeSeconds)
        {
            Leaving = true;
            LeftAt = Time.time;
            if (Nametag != null && fadeSeconds > 0) Nametag.Fade(0, fadeSeconds);
        }

        private IEnumerator WalkRoutine(IList<Vector3> points, float duration, Quaternion? finalFacing, Action done,
            bool playWalk, DoorGate gate, int gateFrom, int gateTo)
        {
            var path = new List<Vector3> { transform.position };
            foreach (var p in points) path.Add(p);
            var startRot = transform.rotation;
            var total = 0f;
            for (var i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            var deadline = Time.time + Mathf.Max(0.05f, duration);
            var remaining = total;
            if (total > 0.01f && playWalk) View.Play(AvatarGesture.Walk);

            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                var len = Vector3.Distance(a, b);
                if (gate != null && i - 1 == gateFrom)
                {
                    while (!gate.TryEnter(this))
                    {
                        CurrentSpeed = 0;
                        View.SetMoveSpeed(0);
                        yield return null;
                    }
                    heldGate = gate;
                    if (reservedGate == gate)
                    {
                        gate.Unreserve(this);
                        reservedGate = null;
                    }
                }
                if (len >= 0.001f)
                {
                    var dir = (b - a).normalized;
                    var flat = new Vector3(dir.x, 0, dir.z);
                    var look = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : transform.rotation;
                    var seg = 0f;
                    var first = i == 1;
                    var last = i == path.Count - 1 && finalFacing.HasValue;
                    Quaternion? zoneFrom = null;
                    while (seg < len)
                    {
                        if (Hold != null && Hold(this))
                        {
                            // Pintu belum cukup terbuka: tunggu di depannya (kaki diam, tanpa suara langkah).
                            Holding = true;
                            CurrentSpeed = 0;
                            View.SetMoveSpeed(0);
                            yield return null;
                            continue;
                        }
                        Holding = false;
                        var left = Mathf.Max(0.25f, deadline - Time.time);
                        var speed = Mathf.Clamp(remaining / left, minSpeed, maxSpeed) * Mathf.Max(0.1f, SpeedFactor);
                        View.SetMoveSpeed(speed);
                        CurrentSpeed = speed;
                        var step = Mathf.Min(len - seg, speed * Time.deltaTime);
                        seg += step;
                        remaining -= step;
                        transform.position = Vector3.Lerp(a, b, seg / len);
                        transform.rotation = TurnOnPath(first, last, seg, len, startRot, look, finalFacing, ref zoneFrom,
                            Quaternion.Slerp(transform.rotation, look, 1 - Mathf.Exp(-10 * Time.deltaTime)));
                        yield return null;
                    }
                }
                if (heldGate != null && i - 1 == gateTo) ReleaseGate();
            }
            View.SetMoveSpeed(0);
            CurrentSpeed = 0;
            Holding = false;
            if (finalFacing.HasValue)
            {
                var from = transform.rotation;
                var t = 0f;
                while (t < 0.25f)
                {
                    t += Time.deltaTime;
                    transform.rotation = Quaternion.Slerp(from, finalFacing.Value, t / 0.25f);
                    yield return null;
                }
                transform.rotation = finalFacing.Value;
            }
            if (View.Current == AvatarGesture.Walk) View.Play(AvatarGesture.Idle);
            route = null;
            done?.Invoke();
        }

        /// <summary>Jarak (m) untuk berputar dari arah awal ke arah jalan di segmen pertama, dan ke arah akhir di segmen terakhir:
        /// avatar tidak tiba di kursi menghadap arah jalan (lengan menyerempet meja) lalu baru berputar di tempat.</summary>
        public const float TurnBlendDistance = 0.4f;
        public const float TurnDelayDistance = 0.12f;

        /// <summary>Arah hadap di titik <paramref name="seg"/> pada segmen sepanjang <paramref name="len"/> (dipakai juga oleh test tabrakan).</summary>
        public static Quaternion TurnOnPath(bool first, bool last, float seg, float len, Quaternion start, Quaternion look,
            Quaternion? finalFacing, ref Quaternion? zoneFrom, Quaternion free)
        {
            // Segmen pertama: melangkah lurus TurnDelayDistance dulu (menjauh dari meja/kursi), baru berbalik ke arah jalan.
            var want = first && seg < TurnBlendDistance
                ? Quaternion.Slerp(start, look, Mathf.Clamp01((seg - TurnDelayDistance) / (TurnBlendDistance - TurnDelayDistance)))
                : free;
            if (!last || !finalFacing.HasValue) return want;
            var rest = len - seg;
            if (rest >= TurnBlendDistance) return want;
            if (!zoneFrom.HasValue) zoneFrom = want;
            return Quaternion.Slerp(zoneFrom.Value, finalFacing.Value, 1 - rest / TurnBlendDistance);
        }

        private void ReleaseGate()
        {
            if (heldGate == null) return;
            heldGate.Release(this);
            heldGate = null;
        }

        private void OnDisable() => Stop();
    }

    /// <summary>Pintu yang hanya boleh dilewati satu avatar sekali waktu (jalur masuk dan keluar bertemu di sini).</summary>
    public sealed class DoorGate
    {
        private AvatarController owner;
        private readonly List<AvatarController> reserved = new List<AvatarController>();

        public bool Busy => owner != null && owner.isActiveAndEnabled;
        public AvatarController Owner => Busy ? owner : null;
        /// <summary>Ada avatar keluar yang sudah memesan (atau sedang memakai) lorong.</summary>
        public bool Claimed => Busy || ReservedByOther(null);

        public bool TryEnter(AvatarController who)
        {
            if (owner == who) return true;
            if (Busy) return false;
            // Pesanan avatar keluar didahulukan.
            if (!reserved.Contains(who) && ReservedByOther(who)) return false;
            owner = who;
            return true;
        }

        public void Reserve(AvatarController who)
        {
            if (who != null && !reserved.Contains(who)) reserved.Add(who);
        }

        public void Unreserve(AvatarController who) => reserved.Remove(who);

        private bool ReservedByOther(AvatarController who)
        {
            reserved.RemoveAll(r => r == null || !r.isActiveAndEnabled);
            foreach (var r in reserved)
                if (r != who) return true;
            return false;
        }

        public void Release(AvatarController who)
        {
            if (owner == who) owner = null;
        }
    }
}
