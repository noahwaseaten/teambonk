using UnityEngine;

namespace TeamBonk.Extensions
{
    internal static class VectorsExtensions
    {
        public static Vector3 ToUnityVector3(this System.Numerics.Vector3 vector)
        {
            // From another computer. One "not a number" spreads to all that the physics computes with it.
            return float.IsFinite(vector.X + vector.Y + vector.Z) ? new Vector3(vector.X, vector.Y, vector.Z) : Vector3.zero;
        }

        public static Quaternion ToUnityQuaternion(this System.Numerics.Quaternion vector)
        {
            return float.IsFinite(vector.X + vector.Y + vector.Z + vector.W) ? new Quaternion(vector.X, vector.Y, vector.Z, vector.W) : Quaternion.identity;
        }

        public static System.Numerics.Vector3 ToNumericsVector3(this Vector3 vector)
        {
            float x = (float)System.Math.Round(vector.x, 2);
            float y = (float)System.Math.Round(vector.y, 2);
            float z = (float)System.Math.Round(vector.z, 2);
            return new System.Numerics.Vector3(x, y, z);
        }

        public static System.Numerics.Quaternion ToNumericsQuaternion(this Quaternion quaternion)
        {
            float x = (float)System.Math.Round(quaternion.x, 2);
            float y = (float)System.Math.Round(quaternion.y, 2);
            float z = (float)System.Math.Round(quaternion.z, 2);
            float w = (float)System.Math.Round(quaternion.w, 2);
            return new System.Numerics.Quaternion(x, y, z, w);
        }

    }
}
