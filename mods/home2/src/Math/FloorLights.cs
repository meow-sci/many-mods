using System;
using System.Collections.Generic;

namespace MeowSci.Home2.Core;

/// <summary>Rows of lights in the roads. Along the axis: one row at each angle; round the drum: one at each x, within each span.</summary>
internal sealed record LightRows
{
    public required string Along { get; init; }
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

/// <summary>All the lights in the roads, found by where they are.</summary>
internal sealed class RoadLightMap
{
    private const double CellM = 10.0;

    private readonly Dictionary<(int, int), List<int>> _cells = [];
    private readonly int _around;

    public RoadLightMap(DrumDims dims, RoadLightRows rows)
    {
        _around = (int)Math.Floor(2.0 * Math.PI * dims.FloorRadiusM / CellM);
        var lights = new List<RoadLight>();
        foreach (LightRows row in rows.Rows)
        {
            if (row.Along == "axis")
            {
                foreach (double angle in row.AnglesDeg)
                    foreach (double x in Steps(row.FirstM, row.LastM, row.SpacingM)) Add(x, angle);
            }
            else
            {
                foreach (double x in row.XsM)
                    foreach (double[] span in row.SpansDeg)
                        foreach (double angle in Steps(span[0], span[1], row.SpacingDeg)) Add(x, angle);
            }
        }
        Lights = lights.ToArray();

        void Add(double x, double angleDeg)
        {
            double angle = angleDeg * Math.PI / 180.0;
            var place = DrumFrame.FromCylindrical(new Cylindrical(x, DrumFrame.FloorRadiusAt(dims, angle), angle));
            (int, int) cell = Cell(x, angle);
            if (!_cells.TryGetValue(cell, out List<int>? list)) _cells[cell] = list = [];
            list.Add(lights.Count);
            lights.Add(new RoadLight(x, angle, place));
        }
    }

    public RoadLight[] Lights { get; }

    /// <summary>Adds every light no further than this from a point.</summary>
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
                foreach (int light in cell)
                    if ((Lights[light].Place - point).Length <= reach) found.Add(light);
            }
    }

    private (int, int) Cell(double x, double angle)
    {
        double turn = angle / (2.0 * Math.PI);
        return ((int)Math.Floor(x / CellM), Math.Min((int)((turn - Math.Floor(turn)) * _around), _around - 1));
    }

    private static IEnumerable<double> Steps(double first, double last, double step)
    {
        int count = (int)Math.Floor((last - first) / step + 1e-6);
        for (int i = 0; i <= count; i++) yield return first + i * step;
    }
}

/// <summary>
/// Which lights are on: those that something moves by, and for a while after it has stopped or gone. There are only so many that can be
/// lit; when more are due, the ones seen last keep theirs.
/// </summary>
internal sealed class MotionLights(int slots)
{
    /// <summary>From a light to the nearest side of what moves, m.</summary>
    public const double ReachM = 2.0;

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
