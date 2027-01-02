using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What shows how far a grave's ring reaches: a dome and flames around its foot. Both stand on the same rim, which lies on the
    /// ground all the way around. The game's own dome and ring are flat, and on a slope half in the air, half in the hill.
    /// </summary>
    internal sealed class GraveRing
    {
        private const int Corners = 192;
        private const int Rows = 12;
        private const float DomeHeight = 9f;
        private const float StepOut = 1f; // metres between two looks at the ground
        private const float StepUp = 1.5f; // what one could still walk or hop up on
        /// <summary>Down a ledge it hangs, and who stands below counts. Further down is another place.</summary>
        internal const float DeepestDrop = 12f;
        private const float SteepestGround = 0.55f; // the upward part of its normal
        private const float FlameHeight = 2.4f;
        private const float FlameLean = 1.08f; // outwards at the top
        private const float Skirt = 1.5f; // of the dome, into the ground
        private const float Touch = 1.5f;

        private readonly Vector3 centre;
        private readonly Vector3[] rim = new Vector3[Corners];
        private readonly bool[] isOverNothing = new bool[Corners];
        private readonly float[] reach = new float[Corners];
        private float domeHeight = DomeHeight;
        private readonly GameObject root = new("TeamBonkGraveRing");
        private readonly System.Collections.Generic.List<Object> made = [];

        internal MeshRenderer Dome { get; }

        internal GraveRing(Vector3 centre, float radius, Color colour, bool hasDome = true)
        {
            this.centre = centre;
            root.transform.position = centre;
            LayRim(radius);

            if (ShrineParts.Ring != null)
            {
                var flames = Keep(new Material(ShrineParts.Ring.GetComponent<ParticleSystemRenderer>().sharedMaterial));
                flames.SetColor("_Tint", colour);
                AddFlames(flames);
            }
            else
            {
                AddLine(colour);
            }

            if (hasDome && ShrineParts.DomeLook != null)
            {
                var look = Keep(new Material(ShrineParts.DomeLook));
                look.SetColor("_MainColor", colour);
                look.SetFloat("_IntersectionPower", Touch);
#if DEBUG
                if (float.TryParse(System.Environment.GetEnvironmentVariable("TB_RINGTOUR"), out var touch))
                {
                    look.SetFloat("_IntersectionPower", touch);
                }
#endif
                Dome = AddDome(look);
            }
        }

        /// <summary>
        /// From the grave outwards, step by step along the ground, as one would walk: that finds neither the tops of trees nor what is on
        /// a cliff. Where there is no way on, it stays at the height it has.
        /// </summary>
        private void LayRim(float radius)
        {
            var steps = Mathf.CeilToInt(radius / StepOut);
            var heights = new float[Corners];
            var isInCrypt = GameManager.Instance.isCrypt;
            var walls = 0;
            if (isInCrypt && Physics.Raycast(centre + Vector3.up, Vector3.up, out var ceiling, DomeHeight, GameManager.Instance.whatIsGround))
            {
                domeHeight = Mathf.Max(2.5f, ceiling.distance + 0.7f);
            }

            for (var i = 0; i < Corners; i++)
            {
                var way = Quaternion.Euler(0f, i * 360f / Corners, 0f) * Vector3.forward;
                var height = centre.y;
                reach[i] = radius;
                for (var step = 1; step <= steps; step++)
                {
                    // In a tunnel it ends at the walls: behind them nobody would see it.
                    if (isInCrypt)
                    {
                        var before = centre + (way * (radius * (step - 1) / steps));
                        before.y = height + StepUp;
                        if (Physics.Raycast(before, way, out var wall, radius / steps, GameManager.Instance.whatIsGround) && Mathf.Abs(wall.normal.y) < SteepestGround)
                        {
                            reach[i] = Mathf.Max(1f, (radius * (step - 1) / steps) + wall.distance - 0.3f);
                            walls++;
                            break;
                        }
                    }

                    var from = centre + (way * (radius * step / steps));
                    from.y = height + StepUp;
                    if (Physics.Raycast(from, Vector3.down, out var ground, height + StepUp - centre.y + DeepestDrop, GameManager.Instance.whatIsGround))
                    {
                        height = ground.normal.y > SteepestGround ? ground.point.y : height;
                        isOverNothing[i] = false;
                    }
                    else
                    {
                        isOverNothing[i] = true;
                    }
                }

                heights[i] = height;
                rim[i] = centre + (way * reach[i]);
            }

            if (isInCrypt)
            {
                Plugin.Log.LogInfo($"[revive] a ring in a crypt: {walls} of {Corners} corners end at a wall, {domeHeight:F1} high.");
            }

            // Over small bumps, not through them, and round where it goes up and down.
            heights = Around(heights, 3, near => near.Max());
            heights = Around(Around(heights, 4, near => near.Average()), 4, near => near.Average());
            for (var i = 0; i < Corners; i++)
            {
                rim[i].y = heights[i];
            }
        }

        /// <summary>What is shown is what counts: not behind the wall of a tunnel, give or take a step.</summary>
        internal bool Reaches(Vector3 at)
        {
            var from = at - centre;
            var corner = Mathf.RoundToInt(Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg * Corners / 360f);
            return new Vector2(from.x, from.z).magnitude <= reach[(corner + Corners) % Corners] + (GameManager.Instance.isCrypt ? 1f : 0f);
        }

        private static float[] Around(float[] all, int reach, System.Func<System.Collections.Generic.IEnumerable<float>, float> pick) =>
            all.Select((_, i) => pick(Enumerable.Range(i - reach, (reach * 2) + 1).Select(n => all[(n + Corners) % Corners]))).ToArray();

        private void AddFlames(Material look)
        {
            var points = new Vector3[(Corners + 1) * 2];
            var places = new Vector2[points.Length];
            for (var i = 0; i <= Corners; i++)
            {
                var foot = rim[i % Corners] - centre;
                points[i] = foot;
                points[i + Corners + 1] = new Vector3(foot.x * FlameLean, foot.y + FlameHeight, foot.z * FlameLean);
                places[i] = new Vector2((float)i / Corners, 0f);
                places[i + Corners + 1] = new Vector2((float)i / Corners, 1f);
            }

            Build("Flames", points, places, null, Net(1, true), look);
        }

        /// <summary>Half a ball that is pulled down to the ground at its foot, everywhere as far as it takes.</summary>
        private MeshRenderer AddDome(Material look)
        {
            var points = new Vector3[(Corners + 1) * (Rows + 2)];
            var places = new Vector2[points.Length];
            var normals = new Vector3[points.Length];
            for (var row = -1; row <= Rows; row++)
            {
                var up = Mathf.Max(0, row) * Mathf.PI / 2f / Rows;
                for (var i = 0; i <= Corners; i++)
                {
                    var foot = rim[i % Corners] - centre;
                    var flat = new Vector3(foot.x, 0f, foot.z);
                    var at = ((row + 1) * (Corners + 1)) + i;
                    points[at] = (flat * Mathf.Cos(up)) + (Vector3.up * (Mathf.Lerp(foot.y, domeHeight, Mathf.Sin(up)) - (row < 0 && !isOverNothing[i % Corners] ? Skirt : 0f)));
                    normals[at] = ((flat.normalized * Mathf.Cos(up)) + (Vector3.up * Mathf.Sin(up))).normalized;
                }
            }

            return Build("Dome", points, places, normals, Net(Rows + 1, false), look);
        }

        /// <param name="isTwoSided">Seen from inside, too, in a material that shows only the front.</param>
        private static int[] Net(int rows, bool isTwoSided)
        {
            var triangles = new int[rows * Corners * (isTwoSided ? 12 : 6)];
            var n = 0;
            for (var row = 0; row < rows; row++)
            {
                for (var i = 0; i < Corners; i++)
                {
                    var a = (row * (Corners + 1)) + i;
                    var (b, c, d) = (a + 1, a + Corners + 1, a + Corners + 2);
                    foreach (var corner in isTwoSided ? new[] { a, b, c, b, d, c, a, c, b, b, c, d } : new[] { a, b, c, b, d, c })
                    {
                        triangles[n++] = corner;
                    }
                }
            }

            return triangles;
        }

        private MeshRenderer Build(string name, Vector3[] points, Vector2[] places, Vector3[] normals, int[] triangles, Material look)
        {
            var mesh = Keep(new Mesh { name = "TeamBonk" + name });
            Set(mesh, nameof(Mesh.vertices), points);
            Set(mesh, nameof(Mesh.uv), places);
            if (normals != null)
            {
                Set(mesh, nameof(Mesh.normals), normals);
            }

            Set(mesh, nameof(Mesh.triangles), triangles);
            var part = new GameObject(name);
            part.transform.SetParent(root.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = look;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        /// <summary>The running game takes its own kind of array here, not the one this is compiled against.</summary>
        private static void Set<T>(Mesh mesh, string property, T[] values) where T : unmanaged =>
            AccessTools.PropertySetter(typeof(Mesh), property).Invoke(mesh, [new Il2CppStructArray<T>(values)]);

        /// <summary>Without the game's flames a plain line shows the way around.</summary>
        private void AddLine(Color colour)
        {
            var line = root.AddComponent<LineRenderer>();
            line.sharedMaterial = Keep(new Material(Shader.Find("Sprites/Default")));
            line.widthMultiplier = 0.2f;
            line.startColor = line.endColor = colour;
            line.loop = true;
            line.positionCount = Corners;
            for (var i = 0; i < Corners; i++)
            {
                line.SetPosition(i, rim[i] + (Vector3.up * 0.12f));
            }
        }

        private T Keep<T>(T thing) where T : Object
        {
            made.Add(thing);
            return thing;
        }

        internal bool IsGone => root == null;

        internal void Remove()
        {
            Object.Destroy(root);
            made.ForEach(Object.Destroy);
        }
    }
}
