using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What shows how far a grave's ring reaches: a dome, flames around its foot and a line that fills up. All three stand on the same rim,
    /// which lies on the ground all the way around. The game's own dome and ring are flat, and on a slope half in the air, half in the hill.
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
        private readonly GameObject root = new("TeamBonkGraveRing");
        private readonly System.Collections.Generic.List<Object> made = [];
        private readonly LineRenderer done;

        internal MeshRenderer Dome { get; }

        internal GraveRing(Vector3 centre, float radius, Color colour)
        {
            this.centre = centre;
            root.transform.position = centre;
            LayRim(radius);

            var bright = Look();
            var line = Line(bright, 0.2f, new Color(colour.r, colour.g, colour.b, 0.45f));
            line.loop = true;
            line.positionCount = Corners;
            for (var i = 0; i < Corners; i++)
            {
                line.SetPosition(i, rim[i] + (Vector3.up * 0.12f));
            }

            done = Line(bright, 0.4f, Color.Lerp(colour, Color.white, 0.3f));
            if (ShrineParts.Ring != null)
            {
                var flames = Keep(new Material(ShrineParts.Ring.GetComponent<ParticleSystemRenderer>().sharedMaterial));
                flames.SetColor("_Tint", colour);
                AddFlames(flames);
            }

            if (ShrineParts.DomeLook != null)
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
            for (var i = 0; i < Corners; i++)
            {
                var way = Quaternion.Euler(0f, i * 360f / Corners, 0f) * Vector3.forward;
                var height = centre.y;
                for (var step = 1; step <= steps; step++)
                {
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
                rim[i] = centre + (way * radius);
            }

            // Over small bumps, not through them, and round where it goes up and down.
            heights = Around(heights, 3, near => near.Max());
            heights = Around(Around(heights, 4, near => near.Average()), 4, near => near.Average());
            for (var i = 0; i < Corners; i++)
            {
                rim[i].y = heights[i];
            }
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
                    points[at] = (flat * Mathf.Cos(up)) + (Vector3.up * (Mathf.Lerp(foot.y, DomeHeight, Mathf.Sin(up)) - (row < 0 && !isOverNothing[i % Corners] ? Skirt : 0f)));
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

        /// <summary>The glowing material of the Beacon's ring.</summary>
        private Material Look()
        {
            if (ShrineParts.Ring == null)
            {
                return Keep(new Material(Shader.Find("Sprites/Default")));
            }

            var look = Keep(new Material(Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(ShrineParts.Ring, true).First(r => r.name == "IceRing").sharedMaterial));
            look.SetTexture("_TextureSample", Texture2D.whiteTexture);
            return look;
        }

        private LineRenderer Line(Material look, float width, Color colour)
        {
            var line = new GameObject("Line").AddComponent<LineRenderer>();
            line.transform.SetParent(root.transform, false);
            line.useWorldSpace = true;
            line.sharedMaterial = look;
            line.widthMultiplier = width;
            line.startColor = line.endColor = colour;
            line.positionCount = 0;
            return line;
        }

        /// <param name="share">0 to 1: how much of the way around is bright.</param>
        internal void Show(float share)
        {
            var shown = done.positionCount;
            var count = Mathf.RoundToInt(share * Corners);
            count = count == 0 ? 0 : count + 1;
            if (count == shown)
            {
                return;
            }

            done.positionCount = count;
            for (var i = shown; i < count; i++)
            {
                done.SetPosition(i, rim[i % Corners] + (Vector3.up * 0.17f));
            }
        }

        private T Keep<T>(T thing) where T : Object
        {
            made.Add(thing);
            return thing;
        }

        internal void Remove()
        {
            Object.Destroy(root);
            made.ForEach(Object.Destroy);
        }
    }
}
