using System;
using System.Collections.Generic;

namespace MeowSci.Home2.Core;

/// <summary>Roads with two rows of lights each. Along the axis: a road at each angle; round the drum: one at each x, within each span.</summary>
internal sealed record LightRows
{
    public required string Along { get; init; }

    /// <summary>From the road's centre line to the middle of a light on either side.</summary>
    public required double SideM { get; init; }
    public double[] AnglesDeg { get; init; } = [];
    public double FirstM { get; init; }
    public double LastM { get; init; }
    public double SpacingM { get; init; }
    public double[] XsM { get; init; } = [];
    public double SpacingDeg { get; init; }
    public double[][] SpansDeg { get; init; } = [];
}

/// <summary>The square lights in the roads; painted dark, so that only lit ones cost anything.</summary>
internal sealed record RoadLightRows
{
    public required double SizeM { get; init; }
    public required double LiftM { get; init; }
    public required LightRows[] Rows { get; init; }
}

/// <summary>The lamps along each tube of the wall.</summary>
internal sealed record TubeLightRow
{
    /// <summary>From the edge of the roof down the ramp to a lamp's middle.</summary>
    public required double InsetM { get; init; }
    public required double FirstM { get; init; }
    public required double LastM { get; init; }
    public required double SpacingM { get; init; }

    /// <summary>How many show where the weight is.</summary>
    public const int Lit = 5;

    /// <summary>The x of the lamps nearest to a weight, in rising order: at the end of the row the last ones.</summary>
    public double[] Nearest(double weightX)
    {
        int count = (int)Math.Round((LastM - FirstM) / SpacingM) + 1, lit = Math.Min(Lit, count);
        int first = Math.Clamp((int)Math.Round((weightX - FirstM) / SpacingM) - lit / 2, 0, count - lit);
        var places = new double[lit];
        for (int i = 0; i < lit; i++) places[i] = FirstM + (first + i) * SpacingM;
        return places;
    }
}

/// <summary>One light in a road, in the drum's frame.</summary>
internal readonly record struct RoadLight(double X, double Angle, Vec3 Place);

/// <summary>Two lights opposite each other, one on each side of a road; they go on and off together.</summary>
/// <param name="Centre">On the road's centre line between them: from here it is measured what is near.</param>
/// <param name="Step">Its number along its road.</param>
internal readonly record struct RoadLightPair(Vec3 Centre, RoadLight One, RoadLight Other, int Step)
{
    /// <summary>The one that is a safety light too: half of all lights, on alternating sides of the road.</summary>
    public RoadLight Safety => (Step & 1) == 0 ? One : Other;
}

/// <summary>The lamps on the beams over the ends of the spokes.</summary>
internal static class EndLamps
{
    /// <summary>Two for each beam of an end, in the drum's frame.</summary>
    /// <param name="side">-1 for the docking end, 1 for the other.</param>
    public static IEnumerable<Vec3> Of(DrumDims dims, int side)
    {
        EndBeams beams = dims.EndBeams;
        for (int i = 0; i < 2 * dims.SpokeCount; i++)
        {
            double a = (dims.SpokePhaseDeg + i / 2 * 360.0 / dims.SpokeCount) * Math.PI / 180.0, aside = (i % 2 == 0 ? -1 : 1) * beams.LampAsideM;
            yield return new Vec3(side * (dims.LengthM / 2.0 + beams.LampOutM), beams.RadiusM * Math.Cos(a) - aside * Math.Sin(a),
                beams.RadiusM * Math.Sin(a) + aside * Math.Cos(a));
        }
    }
}

/// <summary>All the lights in the roads, in pairs, found by where they are.</summary>
internal sealed class RoadLightMap
{
    private const double CellM = 10.0;

    private readonly Dictionary<(int, int), List<int>> _cells = [];
    private readonly int _around;

    public RoadLightMap(DrumDims dims, RoadLightRows rows)
    {
        _around = (int)Math.Floor(2.0 * Math.PI * dims.FloorRadiusM / CellM);
        var pairs = new List<RoadLightPair>();
        foreach (LightRows row in rows.Rows)
        {
            if (row.Along == "axis")
            {
                double aside = Math.Atan(row.SideM / dims.FloorRadiusM);
                foreach (double angle in row.AnglesDeg)
                    foreach (var (x, step) in Steps(row.FirstM, row.LastM, row.SpacingM)) Add(x, angle, 0.0, aside, step);
            }
            else
            {
                foreach (double x in row.XsM)
                    foreach (double[] span in row.SpansDeg)
                        foreach (var (angle, step) in Steps(span[0], span[1], row.SpacingDeg)) Add(x, angle, row.SideM, 0.0, step);
            }
        }
        Pairs = pairs.ToArray();

        RoadLight At(double x, double angle) => new(x, angle, DrumFrame.FromCylindrical(new Cylindrical(x, DrumFrame.FloorRadiusAt(dims, angle), angle)));

        void Add(double x, double angleDeg, double sideX, double sideAngle, int step)
        {
            double angle = angleDeg * Math.PI / 180.0;
            (int, int) cell = Cell(x, angle);
            if (!_cells.TryGetValue(cell, out List<int>? list)) _cells[cell] = list = [];
            list.Add(pairs.Count);
            pairs.Add(new RoadLightPair(At(x, angle).Place, At(x - sideX, angle - sideAngle), At(x + sideX, angle + sideAngle), step));
        }
    }

    public RoadLightPair[] Pairs { get; }

    /// <summary>Adds every pair whose centre is no further than this from a point.</summary>
    public void Near(Vec3 point, double reach, ICollection<int> found)
    {
        Cylindrical at = DrumFrame.ToCylindrical(point);
        (int column, int row) = Cell(at.X, at.Angle);
        // Seen from nearer the axis a cell of the floor is wider in angle, never narrower: enough cells at the floor are enough.
        int span = (int)Math.Ceiling(reach / CellM) + 1;
        int rows = Math.Min(span, (_around - 1) / 2);
        for (int i = column - span; i <= column + span; i++)
            for (int j = row - rows; j <= row + rows; j++)
            {
                if (!_cells.TryGetValue((i, ((j % _around) + _around) % _around), out List<int>? cell)) continue;
                foreach (int pair in cell)
                    if ((Pairs[pair].Centre - point).Length <= reach) found.Add(pair);
            }
    }

    private (int, int) Cell(double x, double angle)
    {
        double turn = angle / (2.0 * Math.PI);
        return ((int)Math.Floor(x / CellM), Math.Min((int)((turn - Math.Floor(turn)) * _around), _around - 1));
    }

    private static IEnumerable<(double At, int Step)> Steps(double first, double last, double step)
    {
        int count = (int)Math.Floor((last - first) / step + 1e-6);
        for (int i = 0; i <= count; i++) yield return (first + i * step, i);
    }
}

/// <summary>
/// Which lights (in the roads: pairs of them) are on: those that something moves by, and for a while after it has stopped or gone. There are only so many that can be
/// lit; when more are due, the ones seen last keep theirs.
/// </summary>
internal sealed class MotionLights(int slots)
{
    /// <summary>From the road's centre between two lights to the middle of what moves, m.</summary>
    public const double ReachM = 10.0;

    /// <summary>How long a light stays on after the last movement, s.</summary>
    public const double StaySeconds = 10.0;

    /// <summary>A body has moved when it is this far from where it moved last, m: less is it settling on its legs.</summary>
    public const double MotionM = 0.05;

    private readonly Dictionary<int, double> _seen = [];
    private readonly List<int> _out = [];

    /// <summary>The light each slot shows, -1 for none. A light keeps its slot while it is on.</summary>
    public int[] Slots { get; } = Empty(slots);

    public int Due => _seen.Count;

    /// <param name="moved">Lights that something moves by now.</param>
    /// <returns>Whether a slot shows another light than before.</returns>
    public bool Update(double now, IReadOnlyCollection<int> moved)
    {
        foreach (int light in moved) _seen[light] = now;
        _out.Clear();
        foreach (var (light, at) in _seen)
            // A clock that went back is another game.
            if (now - at >= StaySeconds || at > now) _out.Add(light);
        foreach (int light in _out) _seen.Remove(light);

        List<int> due = [.. _seen.Keys];
        if (due.Count > Slots.Length)
        {
            due.Sort((a, b) => _seen[a] != _seen[b] ? _seen[b].CompareTo(_seen[a]) : a.CompareTo(b));
            due.RemoveRange(Slots.Length, due.Count - Slots.Length);
        }
        var wanted = new HashSet<int>(due);
        bool changed = false;
        for (int i = 0; i < Slots.Length; i++)
        {
            if (Slots[i] < 0 || wanted.Remove(Slots[i])) continue;
            Slots[i] = -1;
            changed = true;
        }
        int slot = 0;
        foreach (int light in wanted)
        {
            while (Slots[slot] >= 0) slot++;
            Slots[slot] = light;
            changed = true;
        }
        return changed;
    }

    private static int[] Empty(int count)
    {
        var slots = new int[count];
        Array.Fill(slots, -1);
        return slots;
    }
}
