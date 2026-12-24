using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The wall of light of a Beacon's ring, standing on the ground all the way around. The game's own is one flat piece: on a slope half
    /// of it is in the air and the other half in the hill.
    /// </summary>
    internal static class GroundWall
    {
        private const float Height = 2.4f;
        private const float Lean = 1.1f; // outwards at the top
        private const float Below = 0.5f; // the ground is not straight between two corners

        /// <param name="corners">Points on the ground, once around.</param>
        internal static GameObject Build(Vector3[] corners, Vector3 centre, Material look)
        {
            var count = corners.Length;
            var points = new Vector3[(count + 1) * 2];
            var places = new Vector2[points.Length];
            var triangles = new int[count * 12];
            for (var i = 0; i <= count; i++)
            {
                var foot = corners[i % count] - centre;
                var outwards = new Vector3(foot.x, 0f, foot.z) * (Lean - 1f);
                points[i * 2] = foot + (Vector3.down * Below);
                points[(i * 2) + 1] = foot + outwards + (Vector3.up * Height);
                places[i * 2] = new Vector2((float)i / count, 0f);
                places[(i * 2) + 1] = new Vector2((float)i / count, 1f);
            }

            for (var i = 0; i < count; i++)
            {
                var (a, b, c, d) = (i * 2, (i * 2) + 1, (i * 2) + 2, (i * 2) + 3);
                int[] both = [a, b, c, c, b, d, c, b, a, d, b, c]; // seen from inside and from outside
                both.CopyTo(triangles, i * 12);
            }

            var mesh = new Mesh { name = "TeamBonkGroundWall" };
            Set(mesh, nameof(Mesh.vertices), points);
            Set(mesh, nameof(Mesh.uv), places);
            Set(mesh, nameof(Mesh.triangles), triangles);
            var wall = new GameObject("TeamBonkGroundWall");
            wall.transform.position = centre;
            wall.AddComponent<MeshFilter>().sharedMesh = mesh;
            wall.AddComponent<MeshRenderer>().sharedMaterial = look;
            return wall;
        }

        /// <summary>The running game takes its own kind of array here, not the one this is compiled against.</summary>
        private static void Set<T>(Mesh mesh, string property, T[] values) where T : unmanaged =>
            AccessTools.PropertySetter(typeof(Mesh), property).Invoke(mesh, [new Il2CppStructArray<T>(values)]);
    }
}
