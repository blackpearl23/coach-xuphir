using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Pose khusus video promo di atas animator blocky (Coach dan avatar): ditulis setelah animator
    /// (LateUpdate urutan 500) dan dicampur dengan bobot yang naik/turun halus. Pose bisa berupa sudut Euler
    /// relatif pose ikat (sama seperti CoachAnimator) atau "bidik": lengan diarahkan ke titik dunia
    /// (menunjuk banner, menyodorkan map), jadi tidak bergantung pada arah sumbu setelah import glTF.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class PromoPose : MonoBehaviour
    {
        public static readonly string[] BoneNames = BlockyAnimator.BoneNames;
        public const int Body = 0, Head = 1, ArmUpperL = 2, ArmLowerL = 3, ArmUpperR = 4, ArmLowerR = 5, LegL = 6, LegR = 7;

        public readonly Transform[] Bones = new Transform[8];
        private readonly Quaternion[] bind = new Quaternion[8];
        private Vector3 armAxisL, armAxisR;
        private bool ready;

        public string Active { get; private set; }
        public float Weight { get; private set; }
        public float BlendSeconds = 0.18f;

        private string pose;
        private float until = -1;
        private float startedAt;
        private Func<Vector3> aimTarget;
        private float nodAt = -99;

        /// <summary>Waktu promo (detik) — diisi PromoDirector supaya gerak berulang sinkron dengan frame rekaman.</summary>
        public Func<float> Clock;

        private float Now => Clock != null ? Clock() : Time.time;

        /// <summary>Panggil sebelum animator berjalan pertama kali (pose ikat = rotasi lokal saat ini).</summary>
        public void Init()
        {
            for (var i = 0; i < 8; i++)
            {
                Bones[i] = PropAttach.FindDeep(transform, BoneNames[i]);
                bind[i] = Bones[i] != null ? Bones[i].localRotation : Quaternion.identity;
            }
            if (Bones[ArmUpperL] != null && Bones[ArmLowerL] != null)
                armAxisL = Bones[ArmUpperL].InverseTransformDirection(Bones[ArmLowerL].position - Bones[ArmUpperL].position).normalized;
            if (Bones[ArmUpperR] != null && Bones[ArmLowerR] != null)
                armAxisR = Bones[ArmUpperR].InverseTransformDirection(Bones[ArmLowerR].position - Bones[ArmUpperR].position).normalized;
            if (armAxisL == Vector3.zero) armAxisL = Vector3.down;
            if (armAxisR == Vector3.zero) armAxisR = Vector3.down;
            ready = true;
        }

        /// <summary>Mulai pose bernama sampai detik <paramref name="untilSeconds"/> (≤ 0 = sampai diganti).</summary>
        public void Play(string name, float untilSeconds = -1, Func<Vector3> aim = null)
        {
            if (!ready) Init();
            if (pose != name) startedAt = Now;
            pose = name;
            Active = name;
            until = untilSeconds;
            aimTarget = aim;
        }

        public void Stop()
        {
            until = 0;
        }

        public void Clear()
        {
            pose = null;
            Active = null;
            Weight = 0;
        }

        /// <summary>Anggukan kepala datar (sekali, 0,45 dtk).</summary>
        public void Nod() => nodAt = Now;

        private void LateUpdate()
        {
            if (!ready) return;
            var now = Now;
            var on = pose != null && (until <= 0 || now < until);
            var dt = Mathf.Max(1e-4f, Time.deltaTime);
            Weight = Mathf.MoveTowards(Weight, on ? 1 : 0, dt / Mathf.Max(0.02f, BlendSeconds));
            if (!on && Weight <= 0)
            {
                pose = null;
                Active = null;
            }

            var nodK = (now - nodAt) / 0.45f;
            if (nodK >= 0 && nodK < 1 && Bones[Head] != null)
                Bones[Head].localRotation *= Quaternion.Euler(14 * Mathf.Sin(nodK * Mathf.PI), 0, 0);

            if (pose == null || Weight <= 0.0001f) return;
            var t = now - startedAt;
            var w = Ease.InOutCubic(Weight);
            switch (pose)
            {
                case "shout":
                    Euler(Body, new Vector3(-6, 0, 0), w);
                    Euler(Head, new Vector3(-10, 0, 3 * Mathf.Sin(t * 30)), w);
                    Euler(ArmUpperL, new Vector3(-70, 0, -40), w);
                    Euler(ArmUpperR, new Vector3(-70, 0, 40), w);
                    Euler(ArmLowerL, new Vector3(-55, 0, 0), w);
                    Euler(ArmLowerR, new Vector3(-55, 0, 0), w);
                    break;
                case "read":
                    // Map dipegang dua tangan di depan dada; kepala menunduk membaca.
                    Euler(Head, new Vector3(14, 0, 0), w);
                    Euler(ArmUpperL, new Vector3(-55, 0, 12), w);
                    Euler(ArmUpperR, new Vector3(-55, 0, -12), w);
                    Euler(ArmLowerL, new Vector3(-30, 0, 0), w);
                    Euler(ArmLowerR, new Vector3(-30, 0, 0), w);
                    break;
                case "pointBanner":
                case "point":
                {
                    // Badan menoleh ke target, lengan kanan lurus menunjuk, sedikit menghentak di awal.
                    var target = aimTarget != null ? aimTarget() : transform.position + transform.forward;
                    var flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
                    var yaw = Vector3.SignedAngle(transform.forward, flat, Vector3.up);
                    Euler(Body, new Vector3(-4, Mathf.Clamp(yaw * 0.45f, -60, 60), 0), w);
                    Euler(Head, new Vector3(-6, Mathf.Clamp(yaw * 0.35f, -45, 45), 0), w);
                    var jab = t < 0.6f ? 0.06f * Mathf.Sin(t / 0.6f * Mathf.PI * 2) : 0;
                    Aim(ArmUpperR, armAxisR, target + Vector3.up * jab, w);
                    if (Bones[ArmLowerR] != null) Bones[ArmLowerR].localRotation = Quaternion.Slerp(Bones[ArmLowerR].localRotation, bind[ArmLowerR], w);
                    break;
                }
                case "glance":
                {
                    // Melirik kiri-kanan (orang dalam), badan agak membungkuk.
                    var yaw = 28 * Mathf.Sin(t * Mathf.PI * 2 * 1.4f);
                    Euler(Head, new Vector3(4, yaw, 0), w);
                    Euler(Body, new Vector3(6, yaw * 0.2f, 0), w);
                    break;
                }
                case "rubHands":
                {
                    // Nilai awal dari paket Mode Orang Dalam (BACA-DULU), lengan bawah bergantian ±6° pada 4 Hz.
                    var rub = 6 * Mathf.Sin(t * Mathf.PI * 2 * 4);
                    Euler(Body, new Vector3(5, 0, 0), w);
                    Euler(Head, new Vector3(6, 0, 9), w);
                    Euler(ArmUpperL, new Vector3(-40, 0, -12), w);
                    Euler(ArmUpperR, new Vector3(-40, 0, 12), w);
                    Euler(ArmLowerL, new Vector3(-75 + rub, -45, 0), w);
                    Euler(ArmLowerR, new Vector3(-75 - rub, 45, 0), w);
                    break;
                }
                case "holdCard":
                    Euler(Body, new Vector3(-3, -8, 0), w);
                    Euler(Head, new Vector3(-4, -10, 0), w);
                    if (aimTarget != null) Aim(ArmUpperR, armAxisR, aimTarget(), w);
                    else Euler(ArmUpperR, new Vector3(-120, 0, 20), w);
                    Euler(ArmLowerR, new Vector3(-20, 0, 0), w);
                    break;
                case "holdChest":
                    // Map ijazah didekap di dada, dada membusung bangga.
                    Euler(Body, new Vector3(-6, 0, 0), w);
                    Euler(Head, new Vector3(-8, 0, 0), w);
                    Euler(ArmUpperR, new Vector3(-28, 0, -18), w);
                    Euler(ArmLowerR, new Vector3(-95, 0, -30), w);
                    break;
                case "offer":
                {
                    // Menyodorkan prop di tangan kanan ke target (dada Coach).
                    var target = aimTarget != null ? aimTarget() : transform.position + transform.forward * 1.2f + Vector3.up * 1.0f;
                    Euler(Body, new Vector3(10, 0, 0), w);
                    Aim(ArmUpperR, armAxisR, target, w);
                    if (Bones[ArmLowerR] != null) Bones[ArmLowerR].localRotation = Quaternion.Slerp(Bones[ArmLowerR].localRotation, bind[ArmLowerR] * Quaternion.Euler(-12, 0, 0), w);
                    break;
                }
                case "freeze":
                    Euler(Body, new Vector3(-5, 0, 0), w);
                    Euler(Head, new Vector3(-6, 0, 0), w);
                    Euler(ArmUpperL, new Vector3(-12, 0, -10), w);
                    Euler(ArmUpperR, new Vector3(-12, 0, 10), w);
                    break;
                case "headDown":
                    Euler(Head, new Vector3(26 + 2 * Mathf.Sin(t * 3), 0, 0), w);
                    Euler(Body, new Vector3(9, 0, 0), w);
                    Euler(ArmUpperL, new Vector3(-8, 0, 6), w);
                    Euler(ArmUpperR, new Vector3(-8, 0, -6), w);
                    break;
                case "pocket":
                    Euler(Body, new Vector3(2, -14, 0), w);
                    Euler(Head, new Vector3(4, -10, 0), w);
                    break;
                case "peek":
                {
                    // Mengintip dari balik pintu: badan miring, kepala miring, sedikit maju-mundur.
                    var bob = Mathf.Sin(t * 2.4f) * 2;
                    Euler(Body, new Vector3(4, 0, 16 + bob), w);
                    Euler(Head, new Vector3(-4, 0, 10), w);
                    Euler(ArmUpperR, new Vector3(-40, 0, 25), w);
                    break;
                }
            }
        }

        /// <summary>Campur Euler relatif pose ikat ke rotasi animator saat ini.</summary>
        private void Euler(int bone, Vector3 euler, float w)
        {
            var b = Bones[bone];
            if (b == null) return;
            b.localRotation = Quaternion.Slerp(b.localRotation, bind[bone] * Quaternion.Euler(euler), w);
        }

        /// <summary>Putar tulang supaya sumbu lengannya (arah ke siku) menunjuk ke titik dunia.</summary>
        private void Aim(int bone, Vector3 localAxis, Vector3 target, float w)
        {
            var b = Bones[bone];
            if (b == null) return;
            var current = b.TransformDirection(localAxis);
            var want = (target - b.position).normalized;
            if (want.sqrMagnitude < 1e-6f) return;
            var full = Quaternion.FromToRotation(current, want) * b.rotation;
            b.rotation = Quaternion.Slerp(b.rotation, full, w);
        }

        /// <summary>Posisi dunia titik di depan dada (untuk target bidik orang lain).</summary>
        public Vector3 Chest => Bones[Body] != null ? Bones[Body].position + Vector3.up * 0.25f + transform.forward * 0.25f : transform.position + Vector3.up;

        public Vector3 HeadPos => Bones[Head] != null ? Bones[Head].position : transform.position + Vector3.up * 1.5f;
    }
}
