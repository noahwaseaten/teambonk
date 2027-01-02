using System.Collections.Generic;
using System.Numerics;

namespace TeamBonk.Common;

/// <summary>Where a player stood before, for whoever is stuck. Always a little further back, never out of the place they are in.</summary>
public sealed class StepsBack
{
    private const float Apart = 8f;

    /// <summary>Nobody walks that far between two looks: a door, a portal or the next stage.</summary>
    private const float Jump = 60f;
    private const int Most = 40;

    private readonly List<Vector3> steps = new();
    private Vector3? last;

    public void Stand(Vector3 at, bool isOnGround)
    {
        if (last is { } before && Vector3.Distance(before, at) > Jump)
        {
            steps.Clear();
        }

        last = at;
        if (!isOnGround || (steps.Count > 0 && Vector3.Distance(steps[^1], at) < Apart))
        {
            return;
        }

        steps.Add(at);
        if (steps.Count > Most)
        {
            steps.RemoveAt(0);
        }
    }

    /// <summary>Forgets it too, so that asking again goes further back.</summary>
    public Vector3? Take(Vector3 from)
    {
        while (steps.Count > 0)
        {
            var step = steps[^1];
            steps.RemoveAt(steps.Count - 1);
            if (Vector3.Distance(step, from) >= Apart)
            {
                last = step;
                return step;
            }
        }

        return null;
    }

    public void Clear()
    {
        steps.Clear();
        last = null;
    }
}
