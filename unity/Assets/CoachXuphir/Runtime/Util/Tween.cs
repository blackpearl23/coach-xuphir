using System;
using System.Collections;
using UnityEngine;

namespace CoachXuphir
{
    public static class Ease
    {
        public static float OutCubic(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);
        public static float InOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
        }
        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1;
            return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2);
        }
        public static float Pulse(float t) => Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
    }

    /// <summary>Tween berbasis coroutine. Waktu memakai Time.deltaTime (frame rate dibatasi 60 fps).</summary>
    public static class Tween
    {
        public static IEnumerator Run(float duration, Action<float> step, Func<float, float> ease = null)
        {
            ease ??= Ease.InOutCubic;
            if (duration <= 0)
            {
                step(1);
                yield break;
            }
            var t = 0f;
            while (t < duration)
            {
                step(ease(t / duration));
                yield return null;
                t += Time.deltaTime;
            }
            step(1);
        }

        public static IEnumerator Wait(float seconds)
        {
            var t = 0f;
            while (t < seconds)
            {
                yield return null;
                t += Time.deltaTime;
            }
        }

        public static IEnumerator Move(Transform tr, Vector3 to, float duration, Func<float, float> ease = null)
        {
            var from = tr.position;
            return Run(duration, k => tr.position = Vector3.LerpUnclamped(from, to, k), ease);
        }

        public static IEnumerator MoveLocal(Transform tr, Vector3 to, float duration, Func<float, float> ease = null)
        {
            var from = tr.localPosition;
            return Run(duration, k => tr.localPosition = Vector3.LerpUnclamped(from, to, k), ease);
        }

        public static IEnumerator Scale(Transform tr, Vector3 to, float duration, Func<float, float> ease = null)
        {
            var from = tr.localScale;
            return Run(duration, k => tr.localScale = Vector3.LerpUnclamped(from, to, k), ease);
        }

        public static IEnumerator RotateLocal(Transform tr, Quaternion to, float duration, Func<float, float> ease = null)
        {
            var from = tr.localRotation;
            return Run(duration, k => tr.localRotation = Quaternion.SlerpUnclamped(from, to, k), ease);
        }
    }
}
