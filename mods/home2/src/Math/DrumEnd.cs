using System;

namespace MeowSci.Home2.Core;

/// <summary>A at -X, B at +X.</summary>
internal enum EndId { A, B }

/// <summary>
/// One of the drum's two docking ends. B is A turned half round about the line of the first spoke, so one set of numbers and one code, those of end A, do for both:
/// sleds, turntable and cabins are worked out in the end's own frame, and <see cref="Turn"/> takes them to the drum's and back.
/// </summary>
/// <remarks>Turned, not mirrored: at B the second and fourth spoke change places against the drum's angles, and the drum turns the other way round.</remarks>
/// <param name="AxisDeg">The first spoke's angle.</param>
internal readonly record struct DrumEnd(EndId Id, double AxisDeg)
{
    public static DrumEnd Of(DrumDims dims, EndId id) => new(id, dims.SpokePhaseDeg);

    /// <summary>The end that a place in the drum's frame is nearer to.</summary>
    public static DrumEnd At(DrumDims dims, Vec3 inDrum) => Of(dims, inDrum.X > 0.0 ? EndId.B : EndId.A);

    public static DrumEnd[] Both(DrumDims dims) => [Of(dims, EndId.A), Of(dims, EndId.B)];

    public bool IsTurned => Id == EndId.B;

    public char Letter => IsTurned ? 'B' : 'A';

    /// <summary>After the names of the drum's connectors and moving sub-parts.</summary>
    public string Suffix => IsTurned ? "B" : "";

    /// <summary>The line the end is turned about, in either frame.</summary>
    public Vec3 Axis
    {
        get
        {
            (double sin, double cos) = Math.SinCos(AxisDeg * Math.PI / 180.0);
            return new Vec3(0, cos, sin);
        }
    }

    /// <summary>A place or a direction from the end's frame to the drum's, or back: the same half turn.</summary>
    public Vec3 Turn(Vec3 v)
    {
        if (!IsTurned) return v;
        Vec3 axis = Axis;
        return 2.0 * Vec3.Dot(v, axis) * axis - v;
    }

    /// <summary>An angle round the axis from one frame to the other.</summary>
    public double TurnDeg(double angleDeg) => IsTurned ? 2.0 * AxisDeg - angleDeg : angleDeg;
}
