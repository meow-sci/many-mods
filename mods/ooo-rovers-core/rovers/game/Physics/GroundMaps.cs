using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The ground of one rover, step by step (docs/rovers/integration.md, "One step" 3): the map in use, and the next map,
/// made ahead with the same small budget while the rover drives on past <see cref="HeightTiles.ReanchorDistance"/>,
/// then switched to once it holds all the ground the patch needs. So no step while driving samples more than the
/// lookahead budget plus the patch's new edge. One writer only; no allocation after construction.
/// </summary>
internal sealed class GroundMaps
{
    private HeightTiles _next;

    public GroundMaps(float spacing, double reanchorDistance = 1000)
    {
        Current = new HeightTiles(spacing, reanchorDistance: reanchorDistance);
        _next = new HeightTiles(spacing, reanchorDistance: reanchorDistance);
    }

    public HeightTiles Current { get; private set; }

    public float Spacing => Current.Spacing;

    /// <summary>The next map is being made.</summary>
    public bool Preparing { get; private set; }

    /// <summary>Times the map moved under the rover; of those, times it had to be made at once (rover too fast).</summary>
    public int Switches { get; private set; }
    public int ForcedSwitches { get; private set; }

    /// <summary>Terrain samples this step, over both maps.</summary>
    public int SamplesThisStep => Current.SampledNow + Current.SampledAhead + _next.SampledNow + _next.SampledAhead;

    /// <summary>Forgets both maps, for a new body.</summary>
    public void Reset()
    {
        Current.Reset();
        _next.Reset();
        Preparing = false;
    }

    /// <summary>
    /// One step: the patch over <paramref name="need"/> (the ground under the wheels, in the body's fixed frame as a
    /// set of points with a radius each) and the margin around it, then the lookahead. With
    /// <paramref name="fillPatch"/> false only the lookahead is made: a rover still coming down from the air uses the
    /// time to fill the ground it will land on.
    /// </summary>
    public void Step<T>(GroundPatch patch, ReadOnlySpan<Vec3d> hubsCcf, ReadOnlySpan<float> needPad, float margin, Vec3d roverCcf,
        Vec3d velocityCcf, double lookAheadSeconds, Quaternion ccfToSolver, T terrain, bool fillPatch = true) where T : ITerrainRadius
    {
        Current.BeginStep();
        _next.BeginStep();
        if (!Current.HasAnchor)
        {
            Current.EnsureAnchor(roverCcf);
        }
        else if (Current.IsFar(roverCcf))
        {
            if (!Preparing)
            {
                _next.AnchorFrom(Current, roverCcf);
                Preparing = true;
            }
            Rects(_next, hubsCcf, needPad, margin, out _, out MapRect wantNext);
            bool ready = _next.AllCached(wantNext);
            // Far past the hand-over point the old map's plane drifts from the ground: switch even if not ready.
            bool forced = !ready && Current.DistanceFromAnchor(roverCcf) > 2 * Current.ReanchorDistance;
            if (ready || forced)
            {
                (Current, _next) = (_next, Current);
                Preparing = false;
                Switches++;
                if (forced) ForcedSwitches++;
            }
        }
        else if (Preparing)
        {
            // Turned back before the hand-over: that map was laid for a place the rover no longer goes.
            Preparing = false;
        }

        Rects(Current, hubsCcf, needPad, margin, out MapRect need, out MapRect want);
        if (fillPatch) Current.FillPatch(patch, need, want, roverCcf, ccfToSolver, terrain);
        HeightTiles ahead = Preparing ? _next : Current;
        if (Preparing) Rects(_next, hubsCcf, needPad, margin, out _, out want);
        double dx = Vec3d.Dot(velocityCcf, ahead.East) * lookAheadSeconds, dy = Vec3d.Dot(velocityCcf, ahead.North) * lookAheadSeconds;
        // While the next map is made the lookahead budget goes to it, from where the rover is now.
        if (Preparing) ahead.FillAhead(want, 0, 0, terrain);
        else ahead.FillAhead(want, dx, dy, terrain);
    }

    private static void Rects(HeightTiles map, ReadOnlySpan<Vec3d> hubsCcf, ReadOnlySpan<float> needPad, float margin, out MapRect need,
        out MapRect want)
    {
        need = MapRect.Empty;
        for (int i = 0; i < hubsCcf.Length; i++)
        {
            map.ToMap(hubsCcf[i], out double x, out double y, out _);
            need = need.Add(x, y, needPad[i]);
        }
        want = need.Grow(margin);
    }
}
