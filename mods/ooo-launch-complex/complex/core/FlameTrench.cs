using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>The flame opening and east-running deflector, in site metres. Its firebrick and steel profile
/// follows art/complex/m_pad.py, including the curved plate between the rail bay and the trench floor.</summary>
public sealed class FlameTrench(SiteLayout layout)
{
    private readonly float _deck = (float)layout.DeckZ;
    private readonly float _halfOpening = (float)layout.Platform.FlameHole / 2;
    private readonly float _slab = (float)layout.Rail.TopZ - .17f;
    private readonly float _crestZ = (float)layout.Platform.UndersideZ - .3f;
    private const float CrestX = -5.5f, TangentX = 6f, Reach = 55f;

    public float HalfWidth { get; } = (float)layout.Pad.TrenchWidth / 2 - .22f;
    public float Mouth { get; } = (float)layout.Pad.TrenchEast;
    public float BayEast { get; } = (float)layout.Pad.Bay.East;

    /// <summary>Top of the deflector (not the rail slab), then the firebrick floor east of the bay.</summary>
    public float Floor(float x)
    {
        if (x >= BayEast) return x <= layout.Rail.EndX + .4 ? _slab + .03f : 0;
        float bottom = _slab + .35f;
        if (x >= TangentX) return bottom;
        float rise = _crestZ - bottom;
        float radius = ((TangentX - CrestX) * (TangentX - CrestX) + rise * rise) / (2 * rise);
        float run = Math.Max(x, CrestX) - TangentX;
        return bottom + radius - MathF.Sqrt(Math.Max(0, radius * radius - run * run));
    }

    public readonly record struct Impact(float X, float Y, float Weight);

    /// <summary>Clip the nozzle's expanding cone at the deck opening, then follow its ray to the slope.
    /// Near misses receive only fractional coverage; horizontal, ascending, distant and blocked rays contribute nothing.</summary>
    public bool Intercept(Vector3 nozzle, Vector3 unitDirection, float exitRadius, out Impact impact)
    {
        impact = default;
        if (!float.IsFinite(nozzle.X + nozzle.Y + nozzle.Z + unitDirection.X + unitDirection.Y + unitDirection.Z + exitRadius)
            || unitDirection.Z >= -.35f || nozzle.Z < _deck - .25f) return false;
        float distance = Math.Max(0, (_deck - nozzle.Z) / unitDirection.Z);
        if (distance >= Reach) return false;
        Vector3 entry = nozzle + unitDirection * distance;
        float radius = Math.Clamp(exitRadius + .035f * distance, .1f, 2.5f);
        float coverage = Overlap(entry.X, radius) * Overlap(entry.Y, radius);
        if (coverage <= 0) return false;

        // A strongly oblique jet must still meet the steel or trench. Project the portion
        // of the jet entering the opening and bisect its first contact with the curved floor.
        entry.X = Math.Clamp(entry.X, -_halfOpening, _halfOpening);
        entry.Y = Math.Clamp(entry.Y, -_halfOpening, _halfOpening);
        float lo = 0, hi = (_deck + .5f) / -unitDirection.Z;
        for (int i = 0; i < 10; ++i)
        {
            float mid = (lo + hi) / 2;
            Vector3 point = entry + unitDirection * mid;
            if (point.Z > Floor(point.X)) lo = mid;
            else hi = mid;
        }
        Vector3 hit = entry + unitDirection * hi;
        if (hit.X < CrestX - radius || hit.X > BayEast + radius || Math.Abs(hit.Y) > HalfWidth + radius) return false;
        float range = Math.Clamp(1 - distance / Reach, 0, 1);
        impact = new Impact(Math.Clamp(hit.X, CrestX, BayEast), Math.Clamp(hit.Y, -HalfWidth, HalfWidth),
            coverage * range * range * -unitDirection.Z);
        return true;
    }

    private float Overlap(float coordinate, float radius) => Math.Clamp((_halfOpening + radius - Math.Abs(coordinate)) / (2 * radius), 0, 1);
}
