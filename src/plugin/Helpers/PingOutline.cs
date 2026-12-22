using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Actors.Enemies;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The game's own outline look, on anything. Its <c>Outline</c> component exists only on things a player has been close to, and only
    /// one fits on an object, so this adds the same two materials without it and takes its own away again. Both can be on at once.
    /// </summary>
    internal sealed class PingOutline
    {
        private const float Always = 8f; // CompareFunction: also seen through a hill
        private const int LastSolidQueue = 2500;
        private const float CheckSeconds = 0.2f;

        /// <summary>Meshes that the game's component, or this class, has made ready.</summary>
        private static readonly HashSet<int> prepared = [];

        /// <summary>Signs that only the minimap shows, and the part of the boss portal that is under the ground.</summary>
        private static readonly string[] hidden = ["Minimap", "BottomPiece"];

        private readonly List<Renderer> renderers = [];
        private readonly Material mask;
        private readonly Material fill;
        private float nextCheck;

        internal bool IsShown => renderers.Count > 0;

        internal PingOutline(Component thing, Enemy enemy, Color colour)
        {
            var found = enemy != null ? [enemy.renderer] : thing != null ? thing.RuntimeGetComponentsInChildren<Renderer>() : [];
            var meshes = found.Where(r => r != null && r.enabled && !hidden.Any(r.name.StartsWith) && r.RuntimeGetSharedMaterial() != null
                && (r.GetComponent<MeshRenderer>() != null || r.GetComponent<SkinnedMeshRenderer>() != null)).ToArray();
            var solid = meshes.Where(r => r.RuntimeGetSharedMaterial().renderQueue <= LastSolidQueue).ToArray(); // not glows, domes and signs
            renderers.AddRange(solid.Length > 0 ? solid : meshes);

            if (!IsShown)
            {
                return;
            }

            Top = renderers.Max(r => r.bounds.max.y);
            if (enemy == null)
            {
                renderers.ForEach(Prepare);
            }

            mask = new Material(Resources.Load<Material>("Materials/OutlineMask"));
            fill = new Material(Resources.Load<Material>("Materials/OutlineFill"));
            mask.SetFloat("_ZTest", Always);
            fill.SetFloat("_ZTest", Always);
            fill.SetColor("_OutlineColor", colour);
        }

        /// <summary>The highest point, in the world.</summary>
        internal float Top { get; }

        /// <summary>
        /// The outline follows smoothed normals that the game's component writes into a mesh when it starts, along with one part that
        /// covers the whole mesh. Without them half the outline is missing. So let it start once, on a stand-in with the same mesh.
        /// </summary>
        private static void Prepare(Renderer renderer)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !prepared.Add(filter.sharedMesh.GetInstanceID()))
            {
                return;
            }

            var standIn = new GameObject("TeamBonkOutline");
            standIn.transform.position = Vector3.down * 5000f;
            standIn.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            standIn.AddComponent<MeshRenderer>().RuntimeSetSharedMaterials(renderer.RuntimeGetSharedMaterials());
            standIn.AddComponent<Outline>();
            Object.Destroy(standIn);
        }

        internal void Show(float width)
        {
            if (!IsShown)
            {
                return;
            }

            fill.SetFloat("_OutlineWidth", width);
            if (Time.unscaledTime < nextCheck)
            {
                return;
            }

            // An enemy that is hit flashes white and gets its materials back without ours.
            nextCheck = Time.unscaledTime + CheckSeconds;
            foreach (var renderer in renderers)
            {
                if (renderer != null)
                {
                    var materials = renderer.RuntimeGetSharedMaterials();
                    if (!materials.Any(IsOurs))
                    {
                        renderer.RuntimeSetSharedMaterials([.. materials, mask, fill]);
                    }
                }
            }
        }

        internal void Remove()
        {
            foreach (var renderer in renderers)
            {
                if (renderer != null)
                {
                    renderer.RuntimeSetSharedMaterials(renderer.RuntimeGetSharedMaterials().Where(m => !IsOurs(m)).ToArray());
                }
            }

            renderers.Clear();
            Object.Destroy(mask);
            Object.Destroy(fill);
        }

        private bool IsOurs(Material material) => material != null && (material.GetInstanceID() == mask.GetInstanceID() || material.GetInstanceID() == fill.GetInstanceID());
    }
}
