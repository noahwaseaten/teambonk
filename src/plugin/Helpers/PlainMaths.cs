using System;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// For what runs per enemy or projectile and per frame. Under IL2CPP every method, operator and constructor of Vector3 and
    /// Quaternion is a call into the game, which costs far more than the sum it does. Their fields are plain memory.
    /// </summary>
    internal static class PlainMaths
    {
        internal static float SqrDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
            return (x * x) + (y * y) + (z * z);
        }

        /// <param name="t">0 to 1</param>
        internal static Vector3 Lerp(Vector3 a, Vector3 b, float t) =>
            new() { x = a.x + ((b.x - a.x) * t), y = a.y + ((b.y - a.y) * t), z = a.z + ((b.z - a.z) * t) };

        /// <summary>The shorter way round. Between two updates it is as good as a Slerp.</summary>
        internal static Quaternion Turn(Quaternion a, Quaternion b, float t)
        {
            var from = 1f - t;
            var to = (a.x * b.x) + (a.y * b.y) + (a.z * b.z) + (a.w * b.w) < 0f ? -t : t;
            float x = (a.x * from) + (b.x * to), y = (a.y * from) + (b.y * to), z = (a.z * from) + (b.z * to), w = (a.w * from) + (b.w * to);
            var length = MathF.Sqrt((x * x) + (y * y) + (z * z) + (w * w));
            return length < 1e-6f ? b : new() { x = x / length, y = y / length, z = z / length, w = w / length };
        }

        internal static Vector3 Forward(Quaternion q) => new()
        {
            x = 2f * ((q.x * q.z) + (q.w * q.y)),
            y = 2f * ((q.y * q.z) - (q.w * q.x)),
            z = 1f - (2f * ((q.x * q.x) + (q.y * q.y))),
        };

        /// <summary>The same as <c>eulerAngles.y</c> of anything that is not lying on its face, but from -180 to 180.</summary>
        internal static float YawOf(Quaternion q) =>
            MathF.Atan2(2f * ((q.x * q.z) + (q.w * q.y)), 1f - (2f * ((q.x * q.x) + (q.y * q.y)))) * (180f / MathF.PI);

        /// <summary>Around the vertical axis, in degrees.</summary>
        internal static Quaternion Yaw(float degrees)
        {
            var half = degrees * (MathF.PI / 360f);
            return new() { y = MathF.Sin(half), w = MathF.Cos(half) };
        }
    }
}
