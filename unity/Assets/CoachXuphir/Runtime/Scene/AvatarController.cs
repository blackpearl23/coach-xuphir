using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Menggerakkan satu avatar penonton (view mana pun) di sepanjang jalur. Model asli tidak perlu
    /// root motion: posisi diatur di sini, view hanya memutar animasi.
    /// </summary>
    public sealed class AvatarController : MonoBehaviour
    {
        public PlayerAvatarViewBase View { get; private set; }
        public Nametag Nametag { get; private set; }
        public string UserId { get; private set; }
        public string Tier { get; set; }
        public bool Leaving { get; private set; }

        private Coroutine route;

        public static AvatarController Create(PlayerAvatarViewBase view, Nametag nametag, string userId)
        {
            var c = view.gameObject.AddComponent<AvatarController>();
            c.View = view;
            c.Nametag = nametag;
            c.UserId = userId;
            return c;
        }

        /// <summary>Jalan melewati titik-titik dalam <paramref name="duration"/> detik, lalu hadap <paramref name="finalFacing"/>.</summary>
        public Coroutine WalkPath(IList<Vector3> points, float duration, Quaternion? finalFacing, Action done = null)
        {
            if (route != null) StopCoroutine(route);
            route = StartCoroutine(WalkRoutine(points, duration, finalFacing, done));
            return route;
        }

        public void Teleport(Vector3 pos, Quaternion rot)
        {
            transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Jalan keluar lewat jalur, lalu hancurkan objek.</summary>
        public void Leave(IList<Vector3> points, float duration, Action atDoor = null)
        {
            Leaving = true;
            if (Nametag != null) Nametag.Fade(0, duration * 0.8f);
            WalkPath(points, duration, null, () =>
            {
                atDoor?.Invoke();
                Destroy(gameObject);
            });
        }

        private IEnumerator WalkRoutine(IList<Vector3> points, float duration, Quaternion? finalFacing, Action done)
        {
            var path = new List<Vector3> { transform.position };
            foreach (var p in points) path.Add(p);
            var total = 0f;
            for (var i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            duration = Mathf.Max(0.05f, duration);
            var speed = total / duration;
            View.SetMoveSpeed(speed);
            if (total > 0.01f) View.Play(AvatarGesture.Walk);

            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                var len = Vector3.Distance(a, b);
                if (len < 0.001f) continue;
                var dir = (b - a).normalized;
                var flat = new Vector3(dir.x, 0, dir.z);
                var look = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : transform.rotation;
                var seg = 0f;
                while (seg < len)
                {
                    seg = Mathf.Min(len, seg + speed * Time.deltaTime);
                    transform.position = Vector3.Lerp(a, b, seg / len);
                    transform.rotation = Quaternion.Slerp(transform.rotation, look, 1 - Mathf.Exp(-10 * Time.deltaTime));
                    yield return null;
                }
            }
            View.SetMoveSpeed(0);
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
    }
}
